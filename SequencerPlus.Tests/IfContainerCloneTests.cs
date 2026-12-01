using FluentAssertions;
using Moq;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer.Conditions;

namespace NINA.Plugin.SequencerPlus.Tests {

    // IfContainer, the inner instruction list of When, Once Safe, If Fails, DIY Meridian Flip and others, copied only
    // its instructions. It now also copies its conditions and triggers, as NINA's own container does; Once Safe no
    // longer adds its two conditions back itself.
    [TestFixture]
    public class IfContainerCloneTests {

        private static IfContainer WithConditionsAndTrigger() {
            var sut = new IfContainer();
            sut.Add(new CountingInstruction());
            sut.Add(new LoopCondition { Iterations = 3 });
            sut.Add(new TimeSpanCondition { Minutes = 5 });
            sut.Add(new ConditionalTrigger());
            return sut;
        }

        [Test]
        public void Clone_CopiesConditionsAndTriggers() {
            var sut = WithConditionsAndTrigger();

            var clone = sut.Clone();

            clone.Conditions.Should().HaveCount(2);
            clone.Conditions[0].Should().BeOfType<LoopCondition>().And.NotBeSameAs(sut.Conditions[0]);
            ((LoopCondition)clone.Conditions[0]).Iterations.Should().Be(3);
            clone.Conditions[1].Should().BeOfType<TimeSpanCondition>().And.NotBeSameAs(sut.Conditions[1]);
            clone.Triggers.Should().ContainSingle().Which.Should().BeOfType<ConditionalTrigger>().And.NotBeSameAs(sut.Triggers[0]);
        }

        [Test]
        public void Clone_AttachesTheCopiesToTheClone() {
            var clone = WithConditionsAndTrigger().Clone();

            clone.Items.Should().OnlyContain(item => item.Parent == clone);
            clone.Conditions.Should().OnlyContain(condition => condition.Parent == clone);
            clone.Triggers.Should().OnlyContain(trigger => trigger.Parent == clone);
        }

        [Test]
        public void Clone_LeavesTheOriginalAsItWas() {
            var sut = WithConditionsAndTrigger();

            sut.Clone();

            sut.Conditions.Should().HaveCount(2).And.OnlyContain(condition => condition.Parent == sut);
            sut.Triggers.Should().ContainSingle().Which.Parent.Should().BeSameAs(sut);
        }

        [Test]
        public void OnceSafe_CopiesKeepExactlyItsTwoConditions() {
            var sut = new OnceSafe(new Mock<ISafetyMonitorMediator>().Object);

            var copy = (OnceSafe)sut.Clone();
            var copyOfCopy = (OnceSafe)copy.Clone();

            foreach (var onceSafe in new[] { copy, copyOfCopy }) {
                onceSafe.Instructions.Conditions.Should().HaveCount(2, "the loop for one pass and the safety monitor gate, once each");
                onceSafe.Instructions.Conditions[0].Should().BeOfType<LoopCondition>().Which.Iterations.Should().Be(1);
                onceSafe.Instructions.Conditions[1].Should().BeOfType<SafetyMonitorCondition>();
                onceSafe.Instructions.Conditions.Should().OnlyContain(condition => condition.Parent == onceSafe.Instructions);
            }
        }
    }
}
