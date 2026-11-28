using FluentAssertions;
using Moq;
using NINA.Equipment.Equipment.MySafetyMonitor;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.Mediator;
using NUnit.Framework;
using System.Diagnostics;
using System.IO;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ──────────────────────────────────────────────────────────────
    // WhenUnsafe (WBU) — re-entry behaviour (ported from develop)
    //
    // BUG HISTORY: A telescope/roof collision was caused by WBU
    // exiting after one execution even though conditions had become
    // unsafe AGAIN during its own body. Sequence:
    //   1. UNSAFE → WBU triggers
    //   2. WBU body contains an ONCE SAFE that opens the roof when
    //      SAFE conditions return
    //   3. Conditions oscillate: SAFE → UNSAFE while the roof is
    //      opening
    //   4. WBU finishes without re-running → mount un-parks while the
    //      roof is still open → collision
    //
    // FIX: After the WBU body completes, re-check safety. If still
    // UNSAFE, pause one second, ResetAll and re-run the WBU body.
    // Implemented as a `while (true)` loop in `When.Execute()`:
    //
    //   while (true) {
    //       ...
    //       await TriggerRunner.Run(progress, token);
    //       if (!(this is WhenUnsafe) || Check()) {
    //           break;
    //       }
    //       await Task.Delay(TimeSpan.FromSeconds(1), token);
    //       TriggerRunner.ResetAll();
    //   }
    //
    // The one-second pause keeps a body that finishes at once from
    // re-running without pause while conditions stay unsafe.
    // ──────────────────────────────────────────────────────────────

    // ----------------------------------------------------------
    // WhenUnsafe.CheckSafe — the predicate the re-entry loop uses
    // ----------------------------------------------------------
    [TestFixture]
    public class WhenUnsafeCheckSafeTests {

        private Mock<ISafetyMonitorMediator>     _safetyMock    = null!;
        private Mock<ISequenceMediator>           _seqMock       = null!;
        private Mock<IApplicationStatusMediator>  _appStatusMock = null!;
        private Mock<ISwitchMediator>             _switchMock    = null!;
        private Mock<IWeatherDataMediator>        _weatherMock   = null!;
        private Mock<ICameraMediator>             _cameraMock    = null!;
        private Mock<ITelescopeMediator>          _telescopeMock = null!;

        [SetUp]
        public void SetUp() {
            WhenUnsafe.WasSafe = true;
            Symbol.SymbolCache.Clear();

            _safetyMock    = new Mock<ISafetyMonitorMediator>();
            _seqMock       = new Mock<ISequenceMediator>();
            _appStatusMock = new Mock<IApplicationStatusMediator>();
            _switchMock    = new Mock<ISwitchMediator>();
            _weatherMock   = new Mock<IWeatherDataMediator>();
            _cameraMock    = new Mock<ICameraMediator>();
            _telescopeMock = new Mock<ITelescopeMediator>();
        }

        [TearDown]
        public void TearDown() {
            WhenUnsafe.WasSafe = true;
            Symbol.SymbolCache.Clear();
        }

        private WhenUnsafe Create() {
            return new WhenUnsafe(_safetyMock.Object, _seqMock.Object, _appStatusMock.Object,
                _switchMock.Object, _weatherMock.Object, _cameraMock.Object, _telescopeMock.Object);
        }

        private void SetSafety(bool connected, bool isSafe) {
            _safetyMock.Setup(m => m.GetInfo())
                .Returns(new SafetyMonitorInfo { Connected = connected, IsSafe = isSafe });
        }

        [Test]
        public void CheckSafe_ReturnsTrue_WhenConnectedAndSafe() {
            SetSafety(connected: true, isSafe: true);
            var wbu = Create();
            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeTrue();
        }

        [Test]
        public void CheckSafe_ReturnsFalse_WhenConnectedAndUnsafe() {
            SetSafety(connected: true, isSafe: false);
            var wbu = Create();
            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeFalse();
        }

        [Test]
        public void CheckSafe_ReturnsFalse_WhenDisconnected() {
            SetSafety(connected: false, isSafe: true);
            var wbu = Create();
            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeFalse();
        }

        [Test]
        public void CheckSafe_UpdatesWasSafe_OnTransition() {
            WhenUnsafe.WasSafe.Should().BeTrue();

            SetSafety(true, false);
            var wbu = Create();
            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object);
            WhenUnsafe.WasSafe.Should().BeFalse();

            SetSafety(true, true);
            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object);
            WhenUnsafe.WasSafe.Should().BeTrue();
        }

        [Test]
        public void CheckSafe_TracksOscillation_UnsafeToSafeToUnsafe() {
            var wbu = Create();

            SetSafety(true, false);
            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeFalse();
            WhenUnsafe.WasSafe.Should().BeFalse();

            SetSafety(true, true);
            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeTrue();
            WhenUnsafe.WasSafe.Should().BeTrue();

            SetSafety(true, false);
            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeFalse();
            WhenUnsafe.WasSafe.Should().BeFalse();
        }

        [Test]
        public void Check_ReturnsTrue_WhenSafe() {
            SetSafety(true, true);
            Create().Check().Should().BeTrue();
        }

        [Test]
        public void Check_ReturnsFalse_WhenUnsafe() {
            SetSafety(true, false);
            Create().Check().Should().BeFalse();
        }

        [Test]
        public void Check_ReturnsFalse_WhenDisconnected() {
            SetSafety(false, true);
            Create().Check().Should().BeFalse();
        }
    }

    // ----------------------------------------------------------
    // Source-level regression — the re-entry loop must be present
    // in When.Execute().
    // ----------------------------------------------------------
    [TestFixture]
    public class WhenUnsafeReEntryLoopSourceTests {

        private static string ReadWhenCommon() {
            string? dir = TestContext.CurrentContext.TestDirectory;
            for (int i = 0; i < 10 && dir != null; i++) {
                string candidate = Path.Combine(dir, "SequencerPlus", "Instructions", "WhenCommon.cs");
                if (File.Exists(candidate)) return File.ReadAllText(candidate);
                dir = Path.GetDirectoryName(dir);
            }
            Assert.Fail("Could not locate SequencerPlus/Instructions/WhenCommon.cs");
            return "";
        }

        [Test]
        public void Execute_ContainsWhileTrueLoop() {
            ReadWhenCommon().Should().MatchRegex(@"while\s*\(\s*true\s*\)");
        }

        [Test]
        public void Execute_ContainsReEntryGuardCondition() {
            ReadWhenCommon().Should().MatchRegex(
                @"if\s*\(\s*!\s*\(\s*this\s+is\s+WhenUnsafe\s*\)\s*\|\|\s*Check\s*\(\s*\)\s*\)");
        }

        [Test]
        public void Execute_ContainsResetAllBeforeReEntry() {
            ReadWhenCommon().Should().MatchRegex(@"TriggerRunner\.ResetAll\s*\(\s*\)");
        }

        [Test]
        public void Execute_ResetAllIsInsideTheReEntryPath() {
            string text = ReadWhenCommon();
            int execIdx  = text.IndexOf("public async Task Execute(IProgress<ApplicationStatus>");
            int loopIdx  = text.IndexOf("while", execIdx);
            int guardIdx = text.IndexOf("this is WhenUnsafe", loopIdx);
            int resetIdx = text.IndexOf("TriggerRunner.ResetAll", guardIdx);

            execIdx.Should().BePositive("Execute method must be present");
            loopIdx.Should().BeGreaterThan(execIdx, "while loop must be inside Execute");
            guardIdx.Should().BeGreaterThan(loopIdx, "break-guard must be inside the loop");
            resetIdx.Should().BeGreaterThan(guardIdx, "ResetAll must come AFTER the guard");
        }
    }

    // ----------------------------------------------------------
    // End-to-end re-entry tests — a subclass of WhenUnsafe controls
    // Check() and installs an empty container as the body.
    // ----------------------------------------------------------
    [TestFixture]
    public class WhenUnsafeReEntryExecutionTests {

        private Mock<ISafetyMonitorMediator>     _safetyMock    = null!;
        private Mock<ISequenceMediator>           _seqMock       = null!;
        private Mock<IApplicationStatusMediator>  _appStatusMock = null!;
        private Mock<ISwitchMediator>             _switchMock    = null!;
        private Mock<IWeatherDataMediator>        _weatherMock   = null!;
        private Mock<ICameraMediator>             _cameraMock    = null!;
        private Mock<ITelescopeMediator>          _telescopeMock = null!;

        [SetUp]
        public void SetUp() {
            WhenUnsafe.WasSafe = true;
            _safetyMock    = new Mock<ISafetyMonitorMediator>();
            _seqMock       = new Mock<ISequenceMediator>();
            _appStatusMock = new Mock<IApplicationStatusMediator>();
            _switchMock    = new Mock<ISwitchMediator>();
            _weatherMock   = new Mock<IWeatherDataMediator>();
            _cameraMock    = new Mock<ICameraMediator>();
            _telescopeMock = new Mock<ITelescopeMediator>();

            _telescopeMock.Setup(m => m.GetInfo())
                .Returns(new NINA.Equipment.Equipment.MyTelescope.TelescopeInfo {
                    Connected = false, CanSlew = false, Slewing = false
                });
        }

        [TearDown]
        public void TearDown() {
            WhenUnsafe.WasSafe = true;
        }

        private sealed class TestableWhenUnsafe : WhenUnsafe {
            public System.Collections.Generic.Queue<bool> CheckResults = new();
            public volatile bool AlwaysUnsafe;
            public int CheckCallCount;

            public TestableWhenUnsafe(ISafetyMonitorMediator safetyMediator, ISequenceMediator sequenceMediator,
                IApplicationStatusMediator applicationStatusMediator, ISwitchMediator switchMediator,
                IWeatherDataMediator weatherMediator, ICameraMediator cameraMediator, ITelescopeMediator telescopeMediator)
                : base(safetyMediator, sequenceMediator, applicationStatusMediator, switchMediator,
                    weatherMediator, cameraMediator, telescopeMediator) { }

            public void SetTriggerRunner(SequentialContainer container) {
                TriggerRunner = container;
            }

            public override bool Check() {
                Interlocked.Increment(ref CheckCallCount);
                if (AlwaysUnsafe) return false;
                return CheckResults.Count > 0 ? CheckResults.Dequeue() : true;
            }
        }

        private TestableWhenUnsafe Create() =>
            new TestableWhenUnsafe(_safetyMock.Object, _seqMock.Object, _appStatusMock.Object,
                _switchMock.Object, _weatherMock.Object, _cameraMock.Object, _telescopeMock.Object);

        [Test]
        public async Task Execute_BreaksImmediately_WhenAlreadySafe() {
            var sut = Create();
            sut.CheckResults.Enqueue(true);
            sut.SetTriggerRunner(new SequentialContainer());

            await ((When)sut).Execute(null!, CancellationToken.None);

            sut.CheckCallCount.Should().Be(1, "loop should check once and break");
        }

        [Test]
        public async Task Execute_ReEnters_WhenStillUnsafe() {
            var sut = Create();
            sut.CheckResults.Enqueue(false);
            sut.CheckResults.Enqueue(true);
            sut.SetTriggerRunner(new SequentialContainer());

            await ((When)sut).Execute(null!, CancellationToken.None);

            sut.CheckCallCount.Should().Be(2,
                "loop must re-check after first body completes, then break on safe");
        }

        [Test]
        public async Task Execute_ReEntersMultipleTimes_WhenOscillating() {
            var sut = Create();
            sut.CheckResults.Enqueue(false);
            sut.CheckResults.Enqueue(false);
            sut.CheckResults.Enqueue(true);
            sut.SetTriggerRunner(new SequentialContainer());

            await ((When)sut).Execute(null!, CancellationToken.None);

            sut.CheckCallCount.Should().Be(3,
                "WBU must keep re-running while conditions remain unsafe");
        }

        [Test]
        public async Task Execute_ClearsInFlight_OnExit() {
            var sut = Create();
            sut.CheckResults.Enqueue(false);
            sut.CheckResults.Enqueue(true);
            sut.SetTriggerRunner(new SequentialContainer());

            await ((When)sut).Execute(null!, CancellationToken.None);

            sut.InFlight.Should().BeFalse("InFlight must be cleared after Execute completes");
        }

        [Test]
        public async Task Execute_PausesOneSecondPerPass_WhileStillUnsafe() {
            var sut = Create();
            sut.CheckResults.Enqueue(false);
            sut.CheckResults.Enqueue(false);
            sut.CheckResults.Enqueue(true);
            sut.SetTriggerRunner(new SequentialContainer());

            var watch = Stopwatch.StartNew();
            await ((When)sut).Execute(null!, CancellationToken.None);
            watch.Stop();

            sut.CheckCallCount.Should().Be(3);
            watch.Elapsed.Should().BeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(1900),
                "each of the two re-runs while still unsafe waits one second first");
        }

        [Test]
        public async Task Execute_StillUnsafe_DoesNotSpin() {
            var sut = Create();
            sut.AlwaysUnsafe = true;
            sut.SetTriggerRunner(new SequentialContainer());
            using var cts = new CancellationTokenSource();

            var run = ((When)sut).Execute(null!, cts.Token);
            await Task.Delay(500);
            int checksWithinHalfASecond = Volatile.Read(ref sut.CheckCallCount);
            cts.Cancel();

            await FluentActions.Awaiting(() => run).Should().ThrowAsync<OperationCanceledException>();
            checksWithinHalfASecond.Should().BeLessThanOrEqualTo(1,
                "a body that finishes at once must not be re-run without a pause while still unsafe");
        }

        [Test]
        public async Task Execute_CancelDuringThePause_EndsPromptlyAndClearsInFlight() {
            var sut = Create();
            sut.AlwaysUnsafe = true;
            sut.SetTriggerRunner(new SequentialContainer());
            using var cts = new CancellationTokenSource();

            var run = ((When)sut).Execute(null!, cts.Token);
            await Task.Delay(200);
            var watch = Stopwatch.StartNew();
            cts.Cancel();

            await FluentActions.Awaiting(() => run).Should().ThrowAsync<OperationCanceledException>();
            watch.Stop();
            watch.Elapsed.Should().BeLessThan(TimeSpan.FromMilliseconds(500), "the pause must observe cancellation");
            sut.InFlight.Should().BeFalse();
        }
    }
}
