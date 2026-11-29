using FluentAssertions;
using Moq;
using NINA.Equipment.Equipment.MySafetyMonitor;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.WPF.Base.Interfaces.Mediator;
using NUnit.Framework;
using System.IO;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ──────────────────────────────────────────────────────────────
    // WhenUnsafe (WBU) — re-entry behaviour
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
    // UNSAFE, ResetAll and re-run the WBU body. Implemented as a
    // `while (true)` loop in `When.Execute()`:
    //
    //   while (true) {
    //       ...
    //       await TriggerRunner.Run(progress, token);
    //       if (!(this is WhenUnsafe) || Check()) {
    //           break;
    //       }
    //       TriggerRunner.ResetAll();
    //   }
    //
    // These tests cover:
    //   1. The static CheckSafe helper that drives the loop
    //   2. The source code itself contains the re-entry loop
    //   3. The static WasSafe state transitions correctly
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
            // Reset shared static state — WhenUnsafe.WasSafe is a static
            // flag so tests interfere if not reset.
            WhenUnsafe.WasSafe = true;
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();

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
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        private WhenUnsafe Create() {
            return new WhenUnsafe(_safetyMock.Object, _seqMock.Object, _appStatusMock.Object,
                _switchMock.Object, _weatherMock.Object, _cameraMock.Object, _telescopeMock.Object);
        }

        private void SetSafety(bool connected, bool isSafe) {
            _safetyMock.Setup(m => m.GetInfo())
                .Returns(new SafetyMonitorInfo { Connected = connected, IsSafe = isSafe });
        }

        // --- Static CheckSafe — drives the re-entry loop ---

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
        public void CheckSafe_ReturnsTrue_WhenDisconnectedAndSafeUndefined() {
            // Disconnected and SAFE undefined → safe (documentation 6.3)
            SetSafety(connected: false, isSafe: false);
            var wbu = Create();
            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeTrue();
        }

        [Test]
        public void CheckSafe_UpdatesWasSafe_OnTransition() {
            // Start: WasSafe = true (default)
            WhenUnsafe.WasSafe.Should().BeTrue();

            // Transition to unsafe
            SetSafety(true, false);
            var wbu = Create();
            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object);
            WhenUnsafe.WasSafe.Should().BeFalse();

            // Transition back to safe
            SetSafety(true, true);
            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object);
            WhenUnsafe.WasSafe.Should().BeTrue();
        }

        // --- WBU oscillation pattern (mirror of the bug scenario) ---

        [Test]
        public void CheckSafe_TracksOscillation_UnsafeToSafeToUnsafe() {
            // This is the exact pattern from the collision report:
            // UNSAFE → SAFE (WBU body runs ONCE SAFE) → UNSAFE again
            var wbu = Create();

            SetSafety(true, false);  // UNSAFE — triggers WBU
            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeFalse();
            WhenUnsafe.WasSafe.Should().BeFalse();

            SetSafety(true, true);   // SAFE — ONCE SAFE opens roof
            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeTrue();
            WhenUnsafe.WasSafe.Should().BeTrue();

            SetSafety(true, false);  // UNSAFE again — WBU must re-enter!
            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeFalse();
            WhenUnsafe.WasSafe.Should().BeFalse();
        }

        // --- Instance Check() — the predicate the loop calls ---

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
        public void Check_ReturnsTrue_WhenDisconnectedAndSafeUndefined() {
            SetSafety(false, false);
            Create().Check().Should().BeTrue();
        }
    }

    // ----------------------------------------------------------
    // Source-level regression — the re-entry loop must be present
    // in When.Execute().  If someone refactors and removes the
    // `while (true)` + `if (!(this is WhenUnsafe) || Check())`
    // pattern, the roof-collision bug returns.
    //
    // We assert against the source file rather than the IL because
    // the loop logic is intentionally specific and rewriting it in
    // any other shape would also break the contract.
    // ----------------------------------------------------------
    [TestFixture]
    public class WhenUnsafeReEntryLoopSourceTests {

        private static string ReadWhenCommon() {
            // Walk up from the test binary until we find SequencerPlus\Instructions\Safety\WhenCommon.cs
            string dir = TestContext.CurrentContext.TestDirectory;
            for (int i = 0; i < 10 && dir != null; i++) {
                string candidate = Path.Combine(dir, "SequencerPlus", "Instructions", "Safety", "WhenCommon.cs");
                if (File.Exists(candidate)) return File.ReadAllText(candidate);
                dir = Path.GetDirectoryName(dir);
            }
            Assert.Fail("Could not locate SequencerPlus/Instructions/Safety/WhenCommon.cs");
            return "";  // unreachable
        }

        [Test]
        public void Execute_ContainsWhileTrueLoop() {
            // The re-entry mechanism is a `while (true)` inside Execute.
            ReadWhenCommon().Should().MatchRegex(@"while\s*\(\s*true\s*\)");
        }

        [Test]
        public void Execute_ContainsReEntryGuardCondition() {
            // The loop must break only when:
            //   - this is NOT a WhenUnsafe, OR
            //   - safety check has returned to safe (Check() returns true)
            //
            // The exact pattern is:
            //   if (!(this is WhenUnsafe) || Check()) {
            //       break;
            //   }
            //
            // Without this guard the WBU exits after one body run, and the
            // telescope/roof collision becomes possible again.
            ReadWhenCommon().Should().MatchRegex(
                @"if\s*\(\s*!\s*\(\s*this\s+is\s+WhenUnsafe\s*\)\s*\|\|\s*Check\s*\(\s*\)\s*\)");
        }

        [Test]
        public void Execute_ContainsResetAllBeforeReEntry() {
            // After a non-breaking iteration, the body must be reset
            // before being re-run; otherwise instructions already marked
            // FINISHED would be skipped on the second pass.
            ReadWhenCommon().Should().MatchRegex(@"TriggerRunner\.ResetAll\s*\(\s*\)");
        }

        [Test]
        public void Execute_ResetAllIsInsideTheReEntryPath() {
            // Verify ordering: ResetAll() appears AFTER the break-guard
            // (i.e. only reached when the loop is going to re-enter).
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
    // End-to-end re-entry test — uses a subclass of WhenUnsafe to
    // override Check() and a counting container to verify how many
    // times TriggerRunner.Run() is invoked.
    //
    // Pattern: Check() returns false the first time (still UNSAFE)
    // and true the second time (became SAFE again).  The Execute
    // loop must call TriggerRunner.Run twice.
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

            // Telescope mediator must respond to GetInfo() (CheckSlewing calls it)
            _telescopeMock.Setup(m => m.GetInfo())
                .Returns(new NINA.Equipment.Equipment.MyTelescope.TelescopeInfo {
                    Connected = false, CanSlew = false, Slewing = false
                });
        }

        [TearDown]
        public void TearDown() {
            WhenUnsafe.WasSafe = true;
        }

        /// <summary>
        /// Subclass that lets the test control Check() return values
        /// in sequence, and exposes Execute publicly.  Also exposes the
        /// protected TriggerRunner setter via SetTriggerRunner so the
        /// test can install an empty container as the body to run.
        /// </summary>
        private sealed class TestableWhenUnsafe : WhenUnsafe {
            public System.Collections.Generic.Queue<bool> CheckResults = new();
            public volatile bool AlwaysUnsafe;
            public int CheckCallCount = 0;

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
            // Check() returns true on first call → loop breaks immediately
            var sut = Create();
            sut.CheckResults.Enqueue(true);
            sut.SetTriggerRunner(new SequentialContainer());   // empty runner — Run() is a no-op

            await ((When)sut).Execute(null!, CancellationToken.None);

            sut.CheckCallCount.Should().Be(1, "loop should check once and break");
        }

        [Test]
        public async Task Execute_ReEnters_WhenStillUnsafe() {
            // Check sequence: false (still unsafe — re-enter), true (now safe — break)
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
            // Realistic oscillation: unsafe → unsafe → safe (3 iterations)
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
            // InFlight flag must be reset in the finally block even when
            // the loop runs multiple times.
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
