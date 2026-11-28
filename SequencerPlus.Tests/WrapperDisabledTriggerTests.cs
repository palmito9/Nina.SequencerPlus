using FluentAssertions;
using Moq;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Equipment.Equipment.MySafetyMonitor;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NUnit.Framework;

namespace NINA.Plugin.SequencerPlus.Tests {

    // A trigger disabled inside DIY Trigger, Conditional Trigger or Safe Trigger must not make the wrapper fire,
    // the way NINA skips a disabled trigger; Safe Trigger treats missing safety information as unsafe.
    [TestFixture]
    public class WrapperDisabledTriggerTests {

        private sealed class AlwaysTrigger : SequenceTrigger {
            public override object Clone() => new AlwaysTrigger();
            public override Task Execute(ISequenceContainer context, IProgress<ApplicationStatus> progress, CancellationToken token) => Task.CompletedTask;
            public override bool ShouldTrigger(ISequenceItem previousItem, ISequenceItem nextItem) => true;
            public override bool ShouldTriggerAfter(ISequenceItem previousItem, ISequenceItem nextItem) => true;
        }

        private static (T wrapper, AlwaysTrigger wrapped) Wrap<T>(T wrapper) where T : SequenceTrigger {
            var wrapped = new AlwaysTrigger();
            wrapped.AttachNewParent(wrapper.TriggerRunner);
            wrapper.TriggerRunner.Triggers.Add(wrapped);
            return (wrapper, wrapped);
        }

        private static SafeTrigger Safe(SafetyMonitorInfo? info) {
            var safety = new Mock<ISafetyMonitorMediator>();
            safety.Setup(m => m.GetInfo()).Returns(info!);
            return new SafeTrigger(safety.Object);
        }

        [Test]
        public void Diy_EnabledWrappedTrigger_Fires() {
            var (sut, _) = Wrap(new DIYTrigger());

            sut.ShouldTrigger(null, null).Should().BeTrue();
            sut.ShouldTriggerAfter(null, null).Should().BeTrue();
        }

        [Test]
        public void Diy_DisabledWrappedTrigger_DoesNotFire() {
            var (sut, wrapped) = Wrap(new DIYTrigger());
            wrapped.Status = SequenceEntityStatus.DISABLED;

            sut.ShouldTrigger(null, null).Should().BeFalse();
            sut.ShouldTriggerAfter(null, null).Should().BeFalse();
        }

        [Test]
        public void Conditional_DisabledWrappedTrigger_DoesNotFire() {
            var (sut, wrapped) = Wrap(new ConditionalTrigger());
            sut.IfExpr = new Expr(sut, "1");
            wrapped.Status = SequenceEntityStatus.DISABLED;

            sut.ShouldTrigger(null, null).Should().BeFalse();
            sut.ShouldTriggerAfter(null, null).Should().BeFalse();
        }

        [Test]
        public void Safe_EnabledWrappedTriggerAndSafe_Fires() {
            var (sut, _) = Wrap(Safe(new SafetyMonitorInfo { Connected = true, IsSafe = true }));

            sut.ShouldTrigger(null, null).Should().BeTrue();
            sut.ShouldTriggerAfter(null, null).Should().BeTrue();
        }

        [Test]
        public void Safe_DisabledWrappedTrigger_DoesNotFire() {
            var (sut, wrapped) = Wrap(Safe(new SafetyMonitorInfo { Connected = true, IsSafe = true }));
            wrapped.Status = SequenceEntityStatus.DISABLED;

            sut.ShouldTrigger(null, null).Should().BeFalse();
            sut.ShouldTriggerAfter(null, null).Should().BeFalse();
        }

        [Test]
        public void Safe_NoSafetyInformation_DoesNotFireAndDoesNotThrow() {
            var (sut, _) = Wrap(Safe(null));

            sut.ShouldTrigger(null, null).Should().BeFalse();
            sut.ShouldTriggerAfter(null, null).Should().BeFalse();
        }
    }
}
