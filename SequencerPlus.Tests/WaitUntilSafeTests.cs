using FluentAssertions;
using Moq;
using NINA.Equipment.Equipment.MySafetyMonitor;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem.Expressions;
using NUnit.Framework;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus.Tests {

    [TestFixture]
    public class WaitUntilSafeTests {

        private Mock<ISafetyMonitorMediator> safety = null!;
        private int checks;
        private Func<int, SafetyMonitorInfo> monitor = _ => new SafetyMonitorInfo { Connected = true, IsSafe = true };

        [SetUp]
        public void SetUp() {
            WhenUnsafe.WasSafe = true;
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
            checks = 0;
            safety = new Mock<ISafetyMonitorMediator>();
            safety.Setup(m => m.GetInfo()).Returns(() => monitor(checks++));
        }

        [TearDown]
        public void TearDown() {
            WhenUnsafe.WasSafe = true;
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        private static SafetyMonitorInfo Connected(bool isSafe) => new SafetyMonitorInfo { Connected = true, IsSafe = isSafe };

        private static SafetyMonitorInfo NotConnected() => new SafetyMonitorInfo { Connected = false, IsSafe = false };

        private WaitUntilSafe Create() =>
            new WaitUntilSafe(safety.Object, new Mock<ISequenceMediator>().Object, new Mock<IProfileService>().Object) {
                WaitInterval = TimeSpan.FromMilliseconds(10)
            };

        private WaitUntilSafe InScope(out SequentialContainer scope) {
            var root = new SequenceRootContainer();
            scope = new SequentialContainer();
            scope.AttachNewParent(root);
            var sut = Create();
            scope.Add(sut);
            return sut;
        }

        [Test]
        public async Task WaitsUntilTheMonitorReportsSafe() {
            monitor = n => Connected(isSafe: n >= 3);
            var sut = InScope(out _);

            await sut.Execute(null!, CancellationToken.None);

            checks.Should().Be(4, "it checks once, then again after each wait until the monitor reports safe");
        }

        [Test]
        public async Task ContinuesAtOnce_WithoutMonitorAndWithoutSafe() {
            monitor = _ => NotConnected();
            var sut = InScope(out _);

            await sut.Execute(null!, CancellationToken.None);

            checks.Should().Be(1);
        }

        [Test]
        public async Task KeepsWaitingWhileSafeIsZero_ThoughTheMonitorReportsSafe() {
            monitor = _ => Connected(isSafe: true);
            var sut = InScope(out var scope);
            _ = new Variable("SAFE", "0", scope);
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

            await FluentActions.Awaiting(() => sut.Execute(null!, cts.Token))
                .Should().ThrowAsync<OperationCanceledException>();
            checks.Should().BeGreaterThan(1);
        }

        [Test]
        public async Task DoesNotWait_WhenItHasNoParent() {
            monitor = _ => Connected(isSafe: false);
            var sut = Create();

            await sut.Execute(null!, CancellationToken.None);

            checks.Should().Be(1);
        }

        [Test]
        public void Validate_FlagsMissingMonitorAndMissingSafe() {
            monitor = _ => NotConnected();
            var sut = InScope(out _);

            sut.Validate().Should().BeFalse();
            sut.Issues.Should().ContainSingle();
        }

        [Test]
        public void Validate_SaysMonitorAndSafeAreMissing_AsWritten() {
            monitor = _ => NotConnected();
            var sut = InScope(out _);

            sut.Validate();

            sut.Issues.Should().Equal("Safety Monitor not connected and SAFE not defined");
        }

        [Test]
        public void Validate_AcceptsMissingMonitor_WhenSafeIsDefined() {
            monitor = _ => NotConnected();
            var sut = InScope(out var scope);
            var safe = new Variable("SAFE", "1", scope);
            safe.ResetProgress();

            sut.Validate().Should().BeTrue();
            sut.Issues.Should().BeEmpty();
        }

        [Test]
        public void Validate_AcceptsAConnectedMonitor() {
            monitor = _ => Connected(isSafe: false);
            var sut = InScope(out _);

            sut.Validate().Should().BeTrue();
        }
    }
}
