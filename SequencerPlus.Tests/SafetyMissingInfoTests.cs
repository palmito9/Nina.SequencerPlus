using FluentAssertions;
using Moq;
using NINA.Equipment.Equipment.MySafetyMonitor;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem.Expressions;

namespace NINA.Plugin.SequencerPlus.Tests {

    // NINA's safety monitor mediator returns no information until its safety monitor panel has registered. The shared
    // safety check (When Becomes Unsafe, Once Safe, Wait Until Safe +) and Wait Until Safe +'s validation read it
    // unguarded and threw; missing information now counts as a monitor that is not connected (documentation 6.3).
    [TestFixture]
    public class SafetyMissingInfoTests {

        private Mock<ISafetyMonitorMediator> safety = null!;
        private SafetyMonitorInfo? info;

        [SetUp]
        public void SetUp() {
            WhenUnsafe.WasSafe = true;
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
            info = null;
            safety = new Mock<ISafetyMonitorMediator>();
            safety.Setup(m => m.GetInfo()).Returns(() => info!);
        }

        [TearDown]
        public void TearDown() {
            WhenUnsafe.WasSafe = true;
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        private WaitUntilSafe InScope(out SequentialContainer scope) {
            var root = new SequenceRootContainer();
            scope = new SequentialContainer();
            scope.AttachNewParent(root);
            var sut = new WaitUntilSafe(safety.Object, new Mock<ISequenceMediator>().Object, new Mock<IProfileService>().Object) {
                WaitInterval = TimeSpan.FromMilliseconds(10)
            };
            scope.Add(sut);
            return sut;
        }

        [Test]
        public void CheckSafe_NoInformation_IsSafe_AsANotConnectedMonitor() {
            var sut = InScope(out _);

            WhenUnsafe.CheckSafe(sut, safety.Object).Should().BeTrue();
        }

        [Test]
        public void CheckSafe_NoInformation_ExecutedSafeZero_IsUnsafe() {
            var sut = InScope(out var scope);
            _ = new Variable("SAFE", "0", scope);

            WhenUnsafe.CheckSafe(sut, safety.Object).Should().BeFalse();
        }

        [Test]
        public void CheckSafe_ConnectedUnsafeMonitor_IsStillUnsafe() {
            info = new SafetyMonitorInfo { Connected = true, IsSafe = false };
            var sut = InScope(out _);

            WhenUnsafe.CheckSafe(sut, safety.Object).Should().BeFalse();
        }

        [Test]
        public void WaitUntilSafe_Validate_NoInformation_FlagsMissingMonitorAndMissingSafe() {
            var sut = InScope(out _);

            sut.Validate().Should().BeFalse();
            sut.Issues.Should().ContainSingle();
        }

        [Test]
        public void WaitUntilSafe_Validate_NoInformation_AcceptsADefinedSafe() {
            var sut = InScope(out var scope);
            _ = new Variable("SAFE", "1", scope);

            sut.Validate().Should().BeTrue();
            sut.Issues.Should().BeEmpty();
        }

        [Test]
        public async Task WaitUntilSafe_NoInformation_ContinuesAtOnce() {
            var sut = InScope(out _);

            Func<Task> run = () => sut.Execute(null!, CancellationToken.None);

            await run.Should().CompleteWithinAsync(TimeSpan.FromSeconds(5));
        }
    }
}
