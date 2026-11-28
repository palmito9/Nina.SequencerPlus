using FluentAssertions;
using NINA.Sequencer.Logic;
using NUnit.Framework;
using System.ComponentModel.Composition;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ──────────────────────────────────────────────────────────────
    // ReturnFunction — construction & Validate (regression coverage)
    //
    // Validate() must not throw when the returnExpr field is still null.
    // Previously, ReturnFunction.Validate() called
    //   NinaExpression.ValidateExpressions(list, returnExpr)
    // unconditionally; that crashes with NullReferenceException when
    // returnExpr has not been lazily initialised by the ReturnExpr getter.
    // Fixed by guarding the call with `if (returnExpr != null)`.
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class ReturnFunctionLifecycleTests {

        [Test]
        public void Constructor_DoesNotThrow() {
            FluentActions.Invoking(() => new ReturnFunction()).Should().NotThrow();
        }

        [Test]
        public void Constructor_IssuesIsEmpty() {
            new ReturnFunction().Issues.Should().BeEmpty();
        }

        [Test]
        public void Validate_DoesNotThrow_WhenFreshlyConstructed() {
            // Regression: previously threw NRE because returnExpr was a
            // null field passed into NinaExpression.ValidateExpressions.
            FluentActions.Invoking(() => new ReturnFunction().Validate()).Should().NotThrow();
        }

        [Test]
        public void Validate_ReturnsTrue_WhenFreshlyConstructed() {
            new ReturnFunction().Validate().Should().BeTrue();
        }

        [Test]
        public void Validate_IssuesEmpty_WhenFreshlyConstructed() {
            var sut = new ReturnFunction();
            sut.Validate();
            sut.Issues.Should().BeEmpty();
        }

        [Test]
        public void ToString_ContainsReturnFunction() {
            new ReturnFunction().ToString().Should().Contain("ReturnFunction");
        }

        [Test]
        public void Clone_ReturnsReturnFunctionInstance() {
            new ReturnFunction().Clone().Should().BeOfType<ReturnFunction>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = new ReturnFunction();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void ReturnExpr_LazyInitialised() {
            // Accessing the property must return a non-null Expression
            new ReturnFunction().ReturnExpr.Should().NotBeNull();
        }

        [Test]
        public void ReturnExpr_TypeIsDouble() {
            new ReturnFunction().ReturnExpr.Type.Should().Be("Double");
        }
    }

    // ──────────────────────────────────────────────────────────────
    // EncodeNCalcString
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class EncodeNCalcStringTests {

        [TestCase("Hello",        "\"Hello\"")]
        [TestCase("",             "\"\"")]
        [TestCase("say \"hi\"",   "\"say \\\"hi\\\"\"")]
        [TestCase("a\\b",         "\"a\\\\b\"")]
        [TestCase("a\\\"b",       "\"a\\\\\\\"b\"")]
        public void ProducesCorrectNCalcStringLiteral(string raw, string expected) {
            ReturnFunction.EncodeNCalcString(raw).Should().Be(expected);
        }

        [Test]
        public void ResultIsAlwaysDoubleQuoted() {
            var result = ReturnFunction.EncodeNCalcString("anything");
            result.Should().StartWith("\"").And.EndWith("\"");
        }

        [Test]
        public void EmptyStringProducesEmptyNCalcLiteral() {
            ReturnFunction.EncodeNCalcString("").Should().Be("\"\"");
        }

        [Test]
        public void BackslashIsDoubled() {
            ReturnFunction.EncodeNCalcString(@"C:\path").Should().Be(@"""C:\\path""");
        }

        [Test]
        public void QuoteIsEscaped() {
            ReturnFunction.EncodeNCalcString("it's \"quoted\"")
                .Should().Be("\"it's \\\"quoted\\\"\"");
        }
    }

    // ──────────────────────────────────────────────────────────────
    // Result-variable name: "_" prefix stripping
    // The stripping logic is inline in Execute():
    //   if (resultVar != null && resultVar.StartsWith("_")) resultVar = resultVar.Substring(1);
    // Replicated here as a local helper for deterministic testing.
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class ResultVarNameStrippingTests {

        private static string? Strip(string? s) {
            if (s != null && s.StartsWith("_")) return s.Substring(1);
            return s;
        }

        [TestCase("res",   "res")]
        [TestCase("_res",  "res")]
        [TestCase("__res", "_res")]  // only the leading underscore is stripped
        [TestCase("_",     "")]
        public void SingleLeadingUnderscoreIsRemoved(string input, string expected) {
            Strip(input).Should().Be(expected);
        }

        [Test]
        public void NullPassesThrough() {
            Strip(null).Should().BeNull();
        }

        [Test]
        public void NoUnderscoreIsUnchanged() {
            Strip("noUnderscore").Should().Be("noUnderscore");
        }
    }

    // ──────────────────────────────────────────────────────────────
    // Variable scope lookup — tests the NINA UserSymbol.FindSymbol
    // API that ReturnFunction.Execute() now delegates to.
    // Uses real NINA classes; no mocks required.
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class VariableScopeLookupTests {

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

        private static NINA.Sequencer.Container.SequenceRootContainer CreateRoot() =>
            new NINA.Sequencer.Container.SequenceRootContainer();

        // ----------------------------------------------------------

        [Test]
        public void FindSymbol_ReturnsNull_WhenNoVariablesDeclared() {
            var root = CreateRoot();
            UserSymbol.FindSymbol("missing", root).Should().BeNull();
        }

        [Test]
        public void FindSymbol_FindsVariableAttachedDirectlyToContainer() {
            var root = CreateRoot();
            var v = new NINA.Sequencer.SequenceItem.Expressions.Variable("myVar", "42", root);

            UserSymbol.FindSymbol("myVar", root).Should().BeSameAs(v);
        }

        [Test]
        public void FindSymbol_ReturnsNull_ForDifferentIdentifier() {
            var root = CreateRoot();
            _ = new NINA.Sequencer.SequenceItem.Expressions.Variable("myVar", "42", root);

            UserSymbol.FindSymbol("other", root).Should().BeNull();
        }

        [Test]
        public void FindSymbol_WalksParentChain() {
            var root   = CreateRoot();
            var child  = new NINA.Sequencer.Container.SequentialContainer();
            root.Add(child);
            var v = new NINA.Sequencer.SequenceItem.Expressions.Variable("myVar", "42", root);

            // Lookup starting from child — should find in parent
            UserSymbol.FindSymbol("myVar", child).Should().BeSameAs(v);
        }

        [Test]
        public void FindSymbol_PrefersNearestScopeMatch() {
            var root  = CreateRoot();
            var child = new NINA.Sequencer.Container.SequentialContainer();
            root.Add(child);

            var far  = new NINA.Sequencer.SequenceItem.Expressions.Variable("x", "1", root);
            var near = new NINA.Sequencer.SequenceItem.Expressions.Variable("x", "2", child);

            UserSymbol.FindSymbol("x", child).Should().BeSameAs(near);
            UserSymbol.FindSymbol("x", root).Should().BeSameAs(far);
        }

        // ----------------------------------------------------------
        // Verify that setting Expr.Definition + Evaluate() works for
        // numeric values — this is what ReturnFunction.Execute() does.
        // ----------------------------------------------------------

        [Test]
        public void Variable_ExprDefinitionSet_UpdatesNumericValue() {
            var root = CreateRoot();
            var v = new NINA.Sequencer.SequenceItem.Expressions.Variable("res", "", root);

            v.Expr.Definition = "99";
            v.Expr.Evaluate();

            v.Expr.Value.Should().Be(99.0);
            v.Expr.Error.Should().BeNull();
        }

        [Test]
        public void Variable_ExprDefinitionSet_UpdatesStringValue() {
            var root = CreateRoot();
            var v = new NINA.Sequencer.SequenceItem.Expressions.Variable("res", "", root);

            // NCalc string literal — the same encoding ReturnFunction.EncodeNCalcString produces
            v.Expr.Definition = "\"Hello World\"";
            v.Expr.Evaluate();

            double.IsNegativeInfinity(v.Expr.Value).Should().BeTrue("string results use -Infinity as sentinel");
            v.Expr.StringValue.Should().Be("Hello World");
        }

        [Test]
        public void Variable_PreDeclaredEmpty_CanBeSetToNumericByReturnFunction() {
            var root = CreateRoot();
            // Simulate CallFunction pre-declaring the result Variable with ""
            var v = new NINA.Sequencer.SequenceItem.Expressions.Variable("result", "", root);

            // Simulate ReturnFunction setting a numeric result
            var sym = UserSymbol.FindSymbol("result", root);
            sym.Should().BeSameAs(v);

            if (sym is NINA.Sequencer.SequenceItem.Expressions.Variable variable) {
                variable.Expr.Definition = "3.14";
                variable.Expr.Evaluate();
            }

            v.Expr.Value.Should().BeApproximately(3.14, 1e-9);
        }

        [Test]
        public void Variable_PreDeclaredEmpty_CanBeSetToStringByReturnFunction() {
            var root = CreateRoot();
            var v = new NINA.Sequencer.SequenceItem.Expressions.Variable("result", "", root);

            var sym = UserSymbol.FindSymbol("result", root);
            if (sym is NINA.Sequencer.SequenceItem.Expressions.Variable variable) {
                variable.Expr.Definition = ReturnFunction.EncodeNCalcString("Messier 42");
                variable.Expr.Evaluate();
            }

            double.IsNegativeInfinity(v.Expr.Value).Should().BeTrue();
            v.Expr.StringValue.Should().Be("Messier 42");
        }
    }
}
