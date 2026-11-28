using FluentAssertions;
using NUnit.Framework;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ──────────────────────────────────────────────────────────────
    // IfTimeout
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class IfTimeoutTests {

        [Test]
        public void Constructor_TimeDefaultIsTen() {
            new IfTimeout().Time.Should().Be(10);
        }

        [Test]
        public void Constructor_ConditionIsNotNull() {
            new IfTimeout().Condition.Should().NotBeNull();
        }

        [Test]
        public void Constructor_InstructionsIsNotNull() {
            new IfTimeout().Instructions.Should().NotBeNull();
        }

        [Test]
        public void Constructor_DropIntoIfCommandIsNotNull() {
            new IfTimeout().DropIntoIfCommand.Should().NotBeNull();
        }

        [Test]
        public void Time_Setter() {
            var sut = new IfTimeout();
            sut.Time = 30;
            sut.Time.Should().Be(30);
        }

        [Test]
        public void Clone_PreservesTime() {
            var sut = new IfTimeout { Time = 60 };
            var clone = (IfTimeout)sut.Clone();
            clone.Time.Should().Be(60);
        }

        [Test]
        public void Clone_ReturnsIfTimeoutInstance() {
            new IfTimeout().Clone().Should().BeOfType<IfTimeout>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = new IfTimeout();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void ToString_ContainsIfTimeout() {
            new IfTimeout().ToString().Should().Contain("IfTimeout");
        }

        [Test]
        public void TimedOut_DefaultIsFalse() {
            new IfTimeout().TimedOut.Should().BeFalse();
        }
    }

    // ──────────────────────────────────────────────────────────────
    // RepeatUntilAllSucceed
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class RepeatUntilAllSucceedTests {

        [Test]
        public void Constructor_WaitExpressionIsNotNull() {
            new RepeatUntilAllSucceed().WaitExpression.Should().NotBeNull();
        }

        [Test]
        public void Constructor_WaitDefinitionDefaultIs60() {
            // Constructor sets WaitExpression.Definition to "60"
            new RepeatUntilAllSucceed().WaitExpression.Definition.Should().Be("60");
        }

        [Test]
        public void Constructor_InstructionsIsNotNull() {
            new RepeatUntilAllSucceed().Instructions.Should().NotBeNull();
        }

        [Test]
        public void Constructor_IssuesIsEmpty() {
            new RepeatUntilAllSucceed().Issues.Should().BeEmpty();
        }

        [Test]
        public void Clone_ReturnsRepeatUntilAllSucceedInstance() {
            new RepeatUntilAllSucceed().Clone().Should().BeOfType<RepeatUntilAllSucceed>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = new RepeatUntilAllSucceed();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void Clone_PreservesWaitDefinition() {
            var sut = new RepeatUntilAllSucceed();
            sut.WaitExpression.Definition = "120";
            var clone = (RepeatUntilAllSucceed)sut.Clone();
            clone.WaitExpression.Definition.Should().Be("120");
        }

        [Test]
        public void ToString_ContainsRepeatUntilAllSucceed() {
            new RepeatUntilAllSucceed().ToString().Should().Contain("RepeatUntilAllSucceed");
        }

        [Test]
        public void Validate_ReturnsTrue_WhenUnattachedAndNoInstructions() {
            // Empty WaitExpr evaluates to 0 — wait time message — but with "60" default it passes
            var sut = new RepeatUntilAllSucceed();
            sut.Validate().Should().BeTrue();
        }
    }

    // ──────────────────────────────────────────────────────────────
    // ForEachInArray
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class ForEachInArrayTests {

        [Test]
        public void Constructor_IdentifierIsEmpty() {
            new ForEachInArray().Identifier.Should().BeEmpty();
        }

        [Test]
        public void Constructor_IndexVariableIsEmpty() {
            new ForEachInArray().IndexVariable.Should().BeEmpty();
        }

        [Test]
        public void Constructor_ValueVariableIsEmpty() {
            new ForEachInArray().ValueVariable.Should().BeEmpty();
        }

        [Test]
        public void Identifier_SetterRoundTrip() {
            var sut = new ForEachInArray();
            sut.Identifier = "myArray";
            sut.Identifier.Should().Be("myArray");
        }

        [Test]
        public void Identifier_NullCoercesToEmpty() {
            var sut = new ForEachInArray();
            sut.Identifier = null;
            sut.Identifier.Should().BeEmpty();
        }

        [Test]
        public void IndexVariable_Setter() {
            var sut = new ForEachInArray();
            sut.IndexVariable = "idx";
            sut.IndexVariable.Should().Be("idx");
        }

        [Test]
        public void ValueVariable_Setter() {
            var sut = new ForEachInArray();
            sut.ValueVariable = "val";
            sut.ValueVariable.Should().Be("val");
        }

        [Test]
        public void ValidateArguments_ReturnsMessage_WhenIndexVariableIsEmpty() {
            var sut = new ForEachInArray();
            sut.ValueVariable = "val";
            sut.Identifier    = "arr";
            sut.ValidateArguments().Should().Contain("index variable");
        }

        [Test]
        public void ValidateArguments_ReturnsMessage_WhenValueVariableIsEmpty() {
            var sut = new ForEachInArray();
            sut.IndexVariable = "idx";
            sut.Identifier    = "arr";
            sut.ValidateArguments().Should().Contain("value variable");
        }

        [Test]
        public void ValidateArguments_ReturnsMessage_WhenIdentifierIsEmpty() {
            var sut = new ForEachInArray();
            sut.IndexVariable = "idx";
            sut.ValueVariable = "val";
            sut.ValidateArguments().Should().Contain("Array");
        }

        [Test]
        public void ValidateArguments_ReturnsMessage_WhenIdentifierIsInvalid() {
            var sut = new ForEachInArray();
            sut.IndexVariable = "idx";
            sut.ValueVariable = "val";
            sut.Identifier    = "1bad";
            sut.ValidateArguments().Should().Contain("alphanumeric");
        }

        [Test]
        public void ValidateArguments_ReturnsNull_WhenAllFieldsValid() {
            var sut = new ForEachInArray();
            sut.IndexVariable = "idx";
            sut.ValueVariable = "val";
            sut.Identifier    = "myArray";
            sut.ValidateArguments().Should().BeNull();
        }

        [Test]
        public void ValidateArguments_AcceptsPlaceholderIdentifier() {
            // Placeholder-bearing identifiers skip the alphanumeric check
            var sut = new ForEachInArray();
            sut.IndexVariable = "idx";
            sut.ValueVariable = "val";
            sut.Identifier    = "arr_{Target}";
            sut.ValidateArguments().Should().BeNull();
        }

        [Test]
        public void Validate_ReturnsTrue_WhenUnattached() {
            // IsAttachedToRoot() returns false → early return true
            new ForEachInArray().Validate().Should().BeTrue();
        }

        [Test]
        public void ToString_ContainsForEachInArray() {
            new ForEachInArray().ToString().Should().Contain("ForEachInArray");
        }

        [Test]
        public void ValidSymbol_Pattern_MatchesAlphanumeric() {
            System.Text.RegularExpressions.Regex.IsMatch("myArray", ForEachInArray.VALID_SYMBOL).Should().BeTrue();
        }

        [Test]
        public void ValidSymbol_Pattern_RejectsLeadingDigit() {
            System.Text.RegularExpressions.Regex.IsMatch("1bad", ForEachInArray.VALID_SYMBOL).Should().BeFalse();
        }
    }
}
