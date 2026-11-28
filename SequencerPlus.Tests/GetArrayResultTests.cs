using FluentAssertions;
using NINA.Core.Model;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem.Expressions;
using NUnit.Framework;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // Get from Array writes only into a Variable, scoped or global, as v3 did and as NINA's
    // Set Variable does.  A Constant has no current value apart from its definition, so writing
    // into it rewrote the constant itself.  The element is written with the invariant culture:
    // NINA parses a definition invariantly and accepts thousands separators, so "1,5" read back as 15.
    // ----------------------------------------------------------
    [TestFixture]
    public class GetArrayResultTests {

        private const string ArrayName = "getArrayResultTests";

        [SetUp]
        public void SetUp() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
            PluginGlobals.Arrays.Remove(ArrayName);
        }

        [TearDown]
        public void TearDown() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
            PluginGlobals.Arrays.Remove(ArrayName);
        }

        // NINA finds and evaluates symbols only in a scope that is attached to a sequence root.
        private static SequentialContainer Scope() {
            var root = new SequenceRootContainer();
            var scope = new SequentialContainer();
            scope.AttachNewParent(root);
            return scope;
        }

        private static void ArrayHolding(object element) {
            var array = new PluginGlobals.Array();
            array["0"] = element;
            PluginGlobals.Arrays[ArrayName] = array;
        }

        private static GetArray GetInto(SequentialContainer scope, string result) {
            var get = new GetArray { Identifier = ArrayName, ResultVariable = result };
            get.IndexExpression.Definition = "0";
            get.AttachNewParent(scope);
            return get;
        }

        // Built in the order of a loaded sequence: the name first, then the parent, which registers it.
        private static GlobalConstant DefineConstant(SequentialContainer scope, string name, string definition) {
            var constant = new GlobalConstant { Identifier = name };
            constant.Expr = new Expression(definition, scope, constant);
            constant.AttachNewParent(scope);
            return constant;
        }

        [Test]
        public async Task ScopedVariable_ReceivesTheElement() {
            var scope = Scope();
            var variable = new Variable("garScoped", "0", scope);
            ArrayHolding(42d);

            await GetInto(scope, "garScoped").Execute(null, CancellationToken.None);

            variable.Expr.Value.Should().Be(42);
        }

        [Test]
        public async Task GlobalVariable_ReceivesTheElement() {
            var scope = Scope();
            var variable = new GlobalVariable("garGlobal", "0", scope);
            ArrayHolding(42d);

            await GetInto(scope, "garGlobal").Execute(null, CancellationToken.None);

            variable.Expr.Value.Should().Be(42);
        }

        [Test]
        public async Task Constant_IsRefusedAndKeepsItsValue() {
            var scope = Scope();
            var constant = DefineConstant(scope, "garConstant", "30");
            ArrayHolding(45d);
            var get = GetInto(scope, "garConstant");

            await FluentActions.Awaiting(() => get.Execute(null, CancellationToken.None))
                .Should().ThrowAsync<SequenceEntityFailedException>().WithMessage("'garConstant' is a Constant*");
            constant.Expr.Definition.Should().Be("30");
        }

        [Test]
        public void Constant_IsFlaggedBeforeTheRun() {
            var scope = Scope();
            DefineConstant(scope, "garFlagged", "30");
            var get = GetInto(scope, "garFlagged");

            get.Validate().Should().BeFalse();
            get.Issues.Should().ContainSingle().Which.Should().StartWith("'garFlagged' is a Constant");
        }

        [Test]
        public void Variable_IsNotFlagged() {
            var scope = Scope();
            new GlobalVariable("garNotFlagged", "0", scope);
            var get = GetInto(scope, "garNotFlagged");

            get.Validate().Should().BeTrue();
        }

        [Test]
        public async Task UnknownName_StillFailsAsNotDefined() {
            var scope = Scope();
            ArrayHolding(1d);
            var get = GetInto(scope, "garMissing");

            await FluentActions.Awaiting(() => get.Execute(null, CancellationToken.None))
                .Should().ThrowAsync<SequenceEntityFailedException>().WithMessage("Result Variable is not defined: garMissing");
        }

        [TestCase(1.5, "1.5")]
        [TestCase(-2.25, "-2.25")]
        [SetCulture("de-DE")]
        public async Task DecimalElement_IsWrittenInvariantly(double element, string definition) {
            var scope = Scope();
            var variable = new GlobalVariable("garDecimal", "0", scope);
            ArrayHolding(element);

            await GetInto(scope, "garDecimal").Execute(null, CancellationToken.None);

            variable.Expr.Definition.Should().Be(definition);
            variable.Expr.Value.Should().Be(element);
        }
    }
}
