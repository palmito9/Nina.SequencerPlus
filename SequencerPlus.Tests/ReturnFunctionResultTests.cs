using FluentAssertions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem.Expressions;
using NUnit.Framework;
using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // Return sets the caller's result Variable to the returned value: the number or the text,
    // never ValueString's display text.
    // ----------------------------------------------------------
    [TestFixture]
    public class ReturnFunctionResultTests {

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

        // A caller instruction set with the result Variable, a Call Function in it, and a Return in that call.
        private static (Variable result, ReturnFunction ret) Build(string returnDefinition) {
            var root = new SequenceRootContainer();
            var caller = new SequentialContainer();
            caller.AttachNewParent(root);
            var result = new Variable("cfResult", "-1", caller);
            var call = new CallFunction((ISequenceMediator)null) { Result = "cfResult" };
            caller.Add(call);
            var ret = new ReturnFunction();
            call.Add(ret);
            ret.ReturnValueDefinition = returnDefinition;
            return (result, ret);
        }

        [Test]
        public async Task RecentTime_IsReturnedAsTheNumber() {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var (result, ret) = Build(now.ToString(CultureInfo.InvariantCulture));

            await ret.Execute(null!, CancellationToken.None);

            result.Expr.Error.Should().BeNull("a time is a number, not its clock text");
            result.Expr.Value.Should().Be(now);
        }

        [Test]
        public async Task Number_IsReturnedAsTheNumber() {
            var (result, ret) = Build("2.5");

            await ret.Execute(null!, CancellationToken.None);

            result.Expr.Value.Should().Be(2.5);
        }

        [Test]
        public async Task Text_IsReturnedAsTheText() {
            var (result, ret) = Build("'hello'");

            await ret.Execute(null!, CancellationToken.None);

            result.Expr.StringValue.Should().Be("hello");
        }
    }
}
