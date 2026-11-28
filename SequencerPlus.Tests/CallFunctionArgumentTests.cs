using FluentAssertions;
using NINA.Core.Model;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NUnit.Framework;
using System;
using System.Globalization;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // Call Function passes each argument as a Variable whose definition is the argument's
    // value: the number or the text, never ValueString's display text.
    // ----------------------------------------------------------
    [TestFixture]
    public class CallFunctionArgumentTests {

        [SetUp]
        public void SetUp() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        [TearDown]
        public void TearDown() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        // NINA evaluates an expression only in a context that is attached to a sequence root.
        private static SequentialContainer Scope() {
            var root = new SequenceRootContainer();
            var scope = new SequentialContainer();
            scope.AttachNewParent(root);
            return scope;
        }

        private static Expression Evaluated(string definition, double defaultValue = double.NaN) {
            var e = new Expression(definition, Scope()) { Default = defaultValue };
            e.Evaluate();
            return e;
        }

        private static Expression ReadBack(string definition) {
            var e = new Expression(definition, Scope());
            e.Evaluate();
            return e;
        }

        [Test]
        public void ZeroEqualToTheDefault_IsPassedAsZero() {
            var arg = Evaluated("0", defaultValue: 0);

            arg.ValueString.Should().Be("{0}", "this is the display text that used to be passed");
            CallFunction.ArgumentDefinition("a", arg).Should().Be("0");
        }

        [Test]
        public void RecentTime_IsPassedAsTheNumber() {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var arg = Evaluated(now.ToString(CultureInfo.InvariantCulture));

            CallFunction.ArgumentDefinition("t", arg).Should().Be(now.ToString(CultureInfo.InvariantCulture));
        }

        [Test]
        public void ParenthesizedNumber_IsPassedAsTheNumber() {
            CallFunction.ArgumentDefinition("n", Evaluated("(5)")).Should().Be("5");
        }

        [Test]
        public void FractionalNumber_RoundTripsInvariantly() {
            string definition = CallFunction.ArgumentDefinition("x", Evaluated("1.5 / 3"));

            ReadBack(definition).Value.Should().Be(0.5);
        }

        [Test]
        public void Text_IsPassedAsAStringLiteralWithTheSameText() {
            string definition = CallFunction.ArgumentDefinition("s", Evaluated("'hello'"));

            definition.Should().Be("\"hello\"");
            ReadBack(definition).StringValue.Should().Be("hello");
        }

        [Test]
        public void TextWithQuoteAndBackslash_ReadsBackUnchanged() {
            var arg = new Expression("", null) { StringValue = "it's C:\\temp", Value = double.NegativeInfinity };

            string definition = CallFunction.ArgumentDefinition("s", arg);

            var back = ReadBack(definition);
            back.Error.Should().BeNull();
            back.StringValue.Should().Be("it's C:\\temp");
        }

        [Test]
        public void EmptyArgument_IsEmptyText() {
            CallFunction.ArgumentDefinition("s", Evaluated("")).Should().Be("\"\"");
        }

        [Test]
        public void ArgumentInError_FailsTheCall() {
            var arg = Evaluated("cfUndefinedSymbolForArgument");
            arg.Error.Should().NotBeNull();

            FluentActions.Invoking(() => CallFunction.ArgumentDefinition("a", arg))
                .Should().Throw<SequenceEntityFailedException>().WithMessage("*a*");
        }
    }
}
