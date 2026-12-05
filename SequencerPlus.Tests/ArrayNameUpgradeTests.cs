using FluentAssertions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NINA.Sequencer;
using NINA.Sequencer.Logic;
using NUnit.Framework;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // v3 evaluated an array's NameExpr, so a quoted name ('dark_gain_array', as in
    // one iteration of darks.template.json) named the array dark_gain_array.  v4's Identifier
    // is the plain name, so the quotes of a string literal must go.  Any other expression
    // named the array by its value (a Variable holding the name): it goes in braces, which
    // v4 expands.
    // ----------------------------------------------------------
    [TestFixture]
    public class ArrayNameUpgradeTests {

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

        private static JObject Expr(string expression) => new JObject {
            ["$type"] = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus", ["Expression"] = expression, ["Type"] = "Any"
        };

        private static void Stage8(object item, string v3Class, JObject json) {
            var upgrader = new SequencerPlusUpgrader { Name = "test", AssemblyName = "test" };
            var ctx = new SequenceUpgradeContext {
                Serializer = new JsonSerializer(), RequestedType = typeof(object), Json = json,
                OriginalTypeString = "NINA.Plugin.SequencerPlus." + v3Class + ", NINA.Plugin.SequencerPlus",
                Factory = new SequencerPlusUpgraderStage8Tests.FakeSequencerFactory()
            };
            upgrader.Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, item);
        }

        [Test]
        public void PutArray_QuotedName_IsThePlainName() {
            var put = new PutArray();
            Stage8(put, "PutArray", new JObject { ["iNameExpr"] = Expr("'dark_gain_array'"), ["iIExpr"] = Expr("0"), ["iVExpr"] = Expr("100") });

            put.Identifier.Should().Be("dark_gain_array");
        }

        [Test]
        public void GetArray_QuotedName_IsThePlainName() {
            var get = new GetArray();
            Stage8(get, "GetArray", new JObject { ["iNameExpr"] = Expr("\"worked_on_targets\""), ["iIExpr"] = Expr("1"), ["iVExpr"] = Expr("target") });

            get.Identifier.Should().Be("worked_on_targets");
        }

        [Test]
        public void InitializeArray_QuotedName_IsThePlainName() {
            var init = new InitializeArray();
            Stage8(init, "InitializeArray", new JObject { ["iNameExpr"] = Expr("'dark_count_array'") });

            init.Identifier.Should().Be("dark_count_array");
        }

        [Test]
        public void ForEachInArray_QuotedName_IsThePlainName() {
            var forEach = new ForEachInArray();
            Stage8(forEach, "ForEachInArray", new JObject { ["iNameExpr"] = Expr("'worked_on_targets'") });

            forEach.Identifier.Should().Be("worked_on_targets");
        }

        [Test]
        public void UnquotedName_IsTheVariablesValue() {
            // v3 gave an unquoted name its value: "Undefined" unless a Variable or Constant held the name.
            var init = new InitializeArray();
            Stage8(init, "InitializeArray", new JObject { ["iNameExpr"] = Expr("arrayName") });

            init.Identifier.Should().Be("{arrayName}");
        }

        [Test]
        public void ExpressionWithSeveralLiterals_GoesInBraces() {
            var init = new InitializeArray();
            Stage8(init, "InitializeArray", new JObject { ["iNameExpr"] = Expr(" 'a' + 'b' ") });

            init.Identifier.Should().Be("{'a' + 'b'}", "only a single string literal is a plain name");
        }

        [Test]
        public void VariableName_InEveryArrayInstruction_GoesInBraces() {
            var put = new PutArray();
            var get = new GetArray();
            var forEach = new ForEachInArray();
            Stage8(put, "PutArray", new JObject { ["iNameExpr"] = Expr("darks"), ["iIExpr"] = Expr("0"), ["iVExpr"] = Expr("100") });
            Stage8(get, "GetArray", new JObject { ["iNameExpr"] = Expr("darks"), ["iIExpr"] = Expr("0"), ["iVExpr"] = Expr("value") });
            Stage8(forEach, "ForEachInArray", new JObject { ["iNameExpr"] = Expr("darks") });

            put.Identifier.Should().Be("{darks}");
            get.Identifier.Should().Be("{darks}");
            forEach.Identifier.Should().Be("{darks}");
        }

        [Test]
        public void V3SymbolsInTheName_AreUpgraded() {
            var init = new InitializeArray();
            Stage8(init, "InitializeArray", new JObject { ["iNameExpr"] = Expr("'T' + TargetName") });

            init.Identifier.Should().Be("{'T' + NINA_TargetName}");
        }

        // NCalc, under v3, also read a symbol written {name} or [name].
        [TestCase("{arrayName}", "{arrayName}")]
        [TestCase("[arrayName]", "{arrayName}")]
        [TestCase("'Data' + {n}", "{'Data' + n}")]
        [TestCase("\"[n]\" + [n]", "{\"[n]\" + n}")]
        public void BracketedSymbol_LosesItsBrackets(string definition, string identifier) {
            var init = new InitializeArray();
            Stage8(init, "InitializeArray", new JObject { ["iNameExpr"] = Expr(definition) });

            init.Identifier.Should().Be(identifier);
        }

        [Test]
        public void BracesV3CouldNotParse_KeepTheName() {
            var init = new InitializeArray();
            Stage8(init, "InitializeArray", new JObject { ["iNameExpr"] = Expr("arr_{n}") });

            init.Identifier.Should().Be("arr_{n}");
        }

        [Test]
        public void EmptyName_StaysEmpty() {
            var init = new InitializeArray();
            Stage8(init, "InitializeArray", new JObject { ["iNameExpr"] = Expr("") });

            init.Identifier.Should().BeNullOrEmpty();
        }

        // Powerups 4 saved the name as a NINA expression; it evaluated it as v3 did.
        [TestCase("'darks'", "darks")]
        [TestCase("darks", "{darks}")]
        public void Powerups4Name_IsUpgradedAsFromV3(string definition, string identifier) {
            var json = new JObject {
                ["$type"] = "NINA.Plugin.SequencerPlus.InitializeArray, NINA.Plugin.SequencerPlus",
                ["NameExprExpression"] = new JObject { ["$type"] = "NINA.Sequencer.Logic.Expression, NINA.Sequencer", ["Definition"] = definition }
            };

            SequencerPlusUpgrader.PreUpgradeInstruction("NINA.Plugin.SequencerPlus.InitializeArray, NINA.Plugin.SequencerPlus", json);

            ((string?)json["Identifier"]).Should().Be(identifier);
        }
    }
}
