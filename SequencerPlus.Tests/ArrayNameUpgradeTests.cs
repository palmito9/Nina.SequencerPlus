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
    // is the plain name, so the quotes of a string literal must go.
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
        public void UnquotedName_IsUnchanged() {
            var init = new InitializeArray();
            Stage8(init, "InitializeArray", new JObject { ["iNameExpr"] = Expr("plainName") });

            init.Identifier.Should().Be("plainName");
        }

        [Test]
        public void ExpressionWithSeveralLiterals_IsUnchanged() {
            var init = new InitializeArray();
            Stage8(init, "InitializeArray", new JObject { ["iNameExpr"] = Expr("'a' + 'b'") });

            init.Identifier.Should().Be("'a' + 'b'", "only a single string literal is a plain name");
        }
    }
}
