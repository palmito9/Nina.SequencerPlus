using FluentAssertions;
using Moq;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.Mediator;

namespace NINA.Plugin.SequencerPlus.Tests {

    // A When without an expression showed no issue and fired, also from its 5 s interrupt check. The documentation
    // (4.7) has it fire when its expression is true; like NINA's Conditional Instruction Set, it now requires one.
    [TestFixture]
    public class WhenEmptyPredicateTests {

        private const string ExpressionRequired = "When requires an expression.";

        private static WhenSwitch Create(string predicate) {
            var sut = new WhenSwitch(new Mock<ISafetyMonitorMediator>().Object, new Mock<ISequenceMediator>().Object,
                new Mock<IApplicationStatusMediator>().Object, new Mock<ISwitchMediator>().Object,
                new Mock<IWeatherDataMediator>().Object, new Mock<ICameraMediator>().Object,
                new Mock<ITelescopeMediator>().Object);
            sut.PredicateExpression.Definition = predicate;
            return sut;
        }

        [TestCase("")]
        [TestCase("   ")]
        public void EmptyPredicate_NeverFires(string predicate) {
            var sut = Create(predicate);

            sut.Check().Should().BeTrue("Check is true while the When must not fire");
            sut.ShouldTrigger(null, null).Should().BeFalse("an empty expression is not true");
        }

        [TestCase("")]
        [TestCase("   ")]
        public void EmptyPredicate_ReportsThatAnExpressionIsRequired(string predicate) {
            var sut = Create(predicate);

            sut.Validate().Should().BeFalse();
            sut.Issues.Should().Contain(ExpressionRequired);
        }

        [Test]
        public void TruePredicate_StillFires() {
            Create("1").ShouldTrigger(null, null).Should().BeTrue();
        }

        [Test]
        public void FalsePredicate_StillDoesNotFire() {
            Create("0").ShouldTrigger(null, null).Should().BeFalse();
        }

        [Test]
        public void Predicate_HasNoExpressionRequiredIssue() {
            var sut = Create("1");

            sut.Validate();

            sut.Issues.Should().NotContain(ExpressionRequired);
        }

        [Test]
        public void ConditionalTrigger_EmptyPredicate_StillGetsNoExpressionIssue() {
            // D2: a Conditional Trigger without an expression never skips the trigger it wraps.
            var sut = new ConditionalTrigger();

            sut.Validate();

            sut.Issues.Should().NotContain(issue => issue.Contains("requires an expression"));
        }
    }
}
