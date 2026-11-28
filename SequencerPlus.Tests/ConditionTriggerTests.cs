using FluentAssertions;
using NUnit.Framework;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ──────────────────────────────────────────────────────────────
    // ConditionalTrigger (ISequenceTrigger)
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class ConditionalTriggerTests {

        [Test]
        public void Constructor_DoesNotThrow() {
            FluentActions.Invoking(() => new ConditionalTrigger()).Should().NotThrow();
        }

        [Test]
        public void Constructor_InFlightIsFalse() {
            new ConditionalTrigger().InFlight.Should().BeFalse();
        }

        [Test]
        public void Constructor_DropIntoDIYTriggersCommandIsNotNull() {
            new ConditionalTrigger().DropIntoDIYTriggersCommand.Should().NotBeNull();
        }

        [Test]
        public void PredicateExpression_IsNotNull() {
            new ConditionalTrigger().PredicateExpression.Should().NotBeNull();
        }

        [Test]
        public void PredicateDefinition_RoundTrip() {
            var sut = new ConditionalTrigger();
            sut.PredicateDefinition = "1+1";
            sut.PredicateDefinition.Should().Be("1+1");
        }

        [Test]
        public void TriggerRunner_HasNoTriggersInitially() {
            // ConditionalTrigger starts with an empty TriggerRunner — there is no inner trigger
            new ConditionalTrigger().TriggerRunner.Triggers.Should().BeEmpty();
        }

        [Test]
        public void Issues_CanBeAssigned() {
            var sut = new ConditionalTrigger();
            var list = new System.Collections.Generic.List<string> { "test issue" };
            sut.Issues = list;
            sut.Issues.Should().Contain("test issue");
        }

        // ----------------------------------------------------------
        // Validate() — regression coverage for a real production bug.
        // Before the fix, ConditionalTrigger.Validate() dereferenced the
        // private `predicateExpression` field directly. When called on a
        // freshly-constructed trigger (before the PredicateExpression
        // property had been accessed), the field was null and
        // Expression.ValidateExpressions(IList, params Expression[])
        // crashed with NullReferenceException. Fixed by guarding the call
        // with `if (predicateExpression != null)`.
        // ----------------------------------------------------------

        [Test]
        public void Validate_DoesNotThrow_WhenFreshlyConstructed() {
            // Regression: previously threw NRE because predicateExpression
            // was a null field passed into Expression.ValidateExpressions.
            FluentActions.Invoking(() => new ConditionalTrigger().Validate()).Should().NotThrow();
        }

        [Test]
        public void Validate_ReturnsFalse_WhenNoInnerTrigger() {
            // TriggerRunner is empty on construction → must add "Trigger" issue.
            new ConditionalTrigger().Validate().Should().BeFalse();
        }

        [Test]
        public void Validate_IssuesContainTriggerMessage_WhenNoInnerTrigger() {
            var sut = new ConditionalTrigger();
            sut.Validate();
            sut.Issues.Should().Contain(s => s.Contains("Trigger"));
        }

        [Test]
        public void Clone_ReturnsConditionalTriggerInstance() {
            new ConditionalTrigger().Clone().Should().BeOfType<ConditionalTrigger>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = new ConditionalTrigger();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void Clone_PredicateExpressionIsNewInstance() {
            var sut = new ConditionalTrigger();
            sut.PredicateDefinition = "someExpr";
            var clone = (ConditionalTrigger)sut.Clone();
            clone.PredicateExpression.Should().NotBeSameAs(sut.PredicateExpression);
        }

        [Test]
        public void ToString_ContainsConditionalTrigger() {
            new ConditionalTrigger().ToString().Should().Contain("ConditionalTrigger");
        }

        [Test]
        public void ShouldTrigger_ReturnsFalse_WhenNoInnerTrigger() {
            var sut = new ConditionalTrigger();
            sut.ShouldTrigger(null!, null!).Should().BeFalse();
        }

        [Test]
        public void ShouldTriggerAfter_ReturnsFalse_WhenNoInnerTrigger() {
            var sut = new ConditionalTrigger();
            sut.ShouldTriggerAfter(null!, null!).Should().BeFalse();
        }
    }
}
