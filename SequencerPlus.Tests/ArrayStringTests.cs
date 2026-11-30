using FluentAssertions;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem.Expressions;
using NUnit.Framework;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // Array indices and values can be numbers or strings (documentation §10), as in v3: Put into Array
    // stores a string as its text and takes a string index, and Get from Array reads it back.  A string
    // is written into a Variable as a quoted, escaped literal, so a value such as isn't survives; For Each
    // writes its strings the same way.  For Each in Array evaluates a string element or index as an
    // expression, as v3 did, and assigns its text when it is not a valid expression.
    // ----------------------------------------------------------
    [TestFixture]
    public class ArrayStringTests {

        private const string ArrayName = "arrayStringTests";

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

        private static async Task Initialize(SequentialContainer scope) {
            var initialize = new InitializeArray { Identifier = ArrayName };
            initialize.AttachNewParent(scope);
            await initialize.Execute(null, CancellationToken.None);
        }

        private static async Task Put(SequentialContainer scope, string index, string value) {
            var put = new PutArray { Identifier = ArrayName };
            put.IndexExpression.Definition = index;
            put.ValueExpression.Definition = value;
            put.AttachNewParent(scope);
            await put.Execute(null, CancellationToken.None);
        }

        private static async Task Get(SequentialContainer scope, string index, string result) {
            var get = new GetArray { Identifier = ArrayName, ResultVariable = result };
            get.IndexExpression.Definition = index;
            get.AttachNewParent(scope);
            await get.Execute(null, CancellationToken.None);
        }

        private static void ArrayHolding(object key, object element) {
            var array = new PluginGlobals.Array();
            array[key] = element;
            PluginGlobals.Arrays[ArrayName] = array;
        }

        private static async Task ForEachInArray(SequentialContainer scope, string indexVariable, string valueVariable) {
            var loop = new ForEachInArray { Identifier = ArrayName, IndexVariable = indexVariable, ValueVariable = valueVariable };
            loop.Items.Clear();
            loop.Add(new LoopCondition());
            loop.AttachNewParent(scope);
            await loop.Execute(null, CancellationToken.None);
        }

        private static async Task ForEach(SequentialContainer scope, string variable, string list) {
            var loop = new ForEachList { Variable = variable, ListExpression = list };
            loop.Items.Clear();
            loop.Add(new LoopCondition());
            loop.AttachNewParent(scope);
            loop.Validate();
            await loop.Execute(null, CancellationToken.None);
        }

        // PR #2's round trip, on v4's instructions.
        [Test]
        public async Task InitializePutAndGet_PreserveAStringContainingAnApostropheThroughRealInstructions() {
            var scope = Scope();
            var result = new GlobalVariable("asResult", "\"initial\"", scope);

            await Initialize(scope);
            await Put(scope, "0", "\"isn't\"");
            await Get(scope, "0", "asResult");

            result.Expr.Evaluate();
            result.Expr.Error.Should().BeNull();
            result.Expr.StringValue.Should().Be("isn't");
        }

        [Test]
        public async Task InitializePutAndGet_PreserveANumericValueThroughRealInstructions() {
            var scope = Scope();
            var result = new GlobalVariable("asNumber", "0", scope);

            await Initialize(scope);
            await Put(scope, "0", "42.5");
            await Get(scope, "0", "asNumber");

            result.Expr.Value.Should().Be(42.5);
        }

        [TestCase("\"isn't\"", "isn't")]
        [TestCase("'abc'", "abc")]
        [TestCase("\"say \\\"hi\\\"\"", "say \"hi\"")]
        [TestCase("\"C:\\\\path\"", "C:\\path")]
        public async Task PutArray_StoresAStringAsItsText(string value, string text) {
            var scope = Scope();
            await Initialize(scope);

            await Put(scope, "0", value);

            PluginGlobals.Arrays[ArrayName]["0"].Should().Be(text);
        }

        [Test]
        public async Task PutArray_StoresANumberAsANumber() {
            var scope = Scope();
            await Initialize(scope);

            await Put(scope, "0", "42.5");

            PluginGlobals.Arrays[ArrayName]["0"].Should().Be(42.5d);
        }

        [Test]
        public async Task StringIndex_IsStoredAndReadAsWritten() {
            var scope = Scope();
            var result = new GlobalVariable("asRed", "0", scope);
            await Initialize(scope);

            await Put(scope, "'red'", "7");
            await Get(scope, "'red'", "asRed");

            PluginGlobals.Arrays[ArrayName].Should().ContainKey("red");
            result.Expr.Value.Should().Be(7);
        }

        [TestCase("-1.5", "-1")]
        [TestCase("1.7", "1")]
        public async Task NumericIndex_IsTruncatedTowardZero(string putIndex, string getIndex) {
            var scope = Scope();
            var result = new GlobalVariable("asTruncated", "0", scope);
            await Initialize(scope);

            await Put(scope, putIndex, "7");
            await Get(scope, getIndex, "asTruncated");

            result.Expr.Value.Should().Be(7);
        }

        [TestCase("isn't", "\"isn't\"")]
        [TestCase("say \"hi\"", "\"say \\\"hi\\\"\"")]
        [TestCase("C:\\path", "\"C:\\\\path\"")]
        [TestCase("abc", "\"abc\"")]
        public async Task GetArray_WritesAStringAsAnEscapedLiteral(string element, string definition) {
            var scope = Scope();
            var result = new GlobalVariable("asEscaped", "0", scope);
            ArrayHolding("0", element);

            await Get(scope, "0", "asEscaped");

            result.Expr.Definition.Should().Be(definition);
            result.Expr.Evaluate();
            result.Expr.StringValue.Should().Be(element);
        }

        [Test]
        public async Task GetArray_MissingIndex_GivesMinusOne() {
            var scope = Scope();
            var result = new GlobalVariable("asMissing", "0", scope);
            ArrayHolding("0", 1d);

            await Get(scope, "3", "asMissing");

            result.Expr.Value.Should().Be(-1);
        }

        [TestCase("\"isn't\"", "isn't")]
        [TestCase("'abc'", "abc")]
        public async Task ForEach_AssignsAStringAsAnEscapedLiteral(string list, string text) {
            var scope = Scope();
            var variable = new GlobalVariable("asLoop", "0", scope);

            await ForEach(scope, "asLoop", list);

            variable.Expr.Evaluate();
            variable.Expr.Error.Should().BeNull();
            variable.Expr.StringValue.Should().Be(text);
        }

        [Test]
        public async Task ForEach_ItemThatIsNotAnExpression_IsLeftAsWritten() {
            var scope = Scope();
            var variable = new GlobalVariable("asWritten", "0", scope);

            await ForEach(scope, "asWritten", "abc");

            variable.Expr.Definition.Should().Be("abc");
        }

        [TestCase("abc")]
        [TestCase("isn't")]
        public async Task ForEachInArray_StringElementThatIsNotAnExpression_IsAssignedAsText(string element) {
            var scope = Scope();
            new GlobalVariable("asIndex", "0", scope);
            var value = new GlobalVariable("asValue", "0", scope);
            ArrayHolding("0", element);

            await ForEachInArray(scope, "asIndex", "asValue");

            value.Expr.Evaluate();
            value.Expr.Error.Should().BeNull();
            value.Expr.StringValue.Should().Be(element);
        }

        [TestCase("asOther", 7)]
        [TestCase("2*3", 6)]
        public async Task ForEachInArray_StringElementThatIsAnExpression_IsEvaluated(string element, double expected) {
            var scope = Scope();
            new GlobalVariable("asOther", "7", scope);
            new GlobalVariable("asIndex", "0", scope);
            var value = new GlobalVariable("asValue", "0", scope);
            ArrayHolding("0", element);

            await ForEachInArray(scope, "asIndex", "asValue");

            value.Expr.Value.Should().Be(expected);
        }

        [Test]
        public async Task ForEachInArray_StringIndex_IsAssignedAsText() {
            var scope = Scope();
            var index = new GlobalVariable("asIndex", "0", scope);
            var value = new GlobalVariable("asValue", "0", scope);
            ArrayHolding("red", 5d);

            await ForEachInArray(scope, "asIndex", "asValue");

            index.Expr.Evaluate();
            index.Expr.StringValue.Should().Be("red");
            value.Expr.Value.Should().Be(5);
        }

        [Test]
        public async Task ForEachInArray_NumericElement_IsAssignedAsANumber() {
            var scope = Scope();
            var index = new GlobalVariable("asIndex", "0", scope);
            var value = new GlobalVariable("asValue", "0", scope);
            ArrayHolding("0", 4.5d);

            await ForEachInArray(scope, "asIndex", "asValue");

            index.Expr.Value.Should().Be(0);
            value.Expr.Value.Should().Be(4.5);
        }
    }
}
