using FluentAssertions;
using Newtonsoft.Json.Linq;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem.Utility;
using NINA.Sequencer.Serialization;
using NINA.Sequencer.Trigger;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Row 49: Sequencer Powerups 3.5 to 3.11 (March to December 2023) saved the predicate of When, If, If/Then/Else and
    // Loop While only as Predicate text. Powerups 3.12 moved it into an Expr (IfExpr, PredicateExpr) and kept a write-only
    // Predicate setter that put such text into the Expr, as v3 does for these four and Wait Until. A Powerups file is
    // converted to Sequencer+ names as the Options page does, then loaded through NINA's converter with Sequencer+'s
    // upgrader, as NINA loads a file.
    [TestFixture]
    public class OldPredicateTextUpgradeTests {

        public enum Kind { When, If, IfThenElse, LoopWhile, WaitUntil }

        private const string OldText = "TIME > 60";
        private const string UpgradedText = "NINA_Uptime > 60";

        private const string SequentialStrategyType = "NINA.Sequencer.Container.ExecutionStrategy.SequentialStrategy, NINA.Sequencer";
        private const string ConditionCollectionType = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.Conditions.ISequenceCondition, NINA.Sequencer]], System.ObjectModel";
        private const string TriggerCollectionType = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.Trigger.ISequenceTrigger, NINA.Sequencer]], System.ObjectModel";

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

        private static SequenceJsonConverter Converter() {
            var factory = new MockingSequencerFactory();
            factory.Upgraders.Add(new SequencerPlusUpgrader { Name = "SequencerPlus", AssemblyName = "NINA.Plugin.SequencerPlus" });
            return new SequenceJsonConverter(factory);
        }

        private static JObject Ref(string id) => new JObject { ["$ref"] = id };

        private static JObject Collection(string id, string type, params JObject[] values) =>
            new JObject { ["$id"] = id, ["$type"] = type, ["$values"] = new JArray(values) };

        private static JObject PowerupsIfContainer(string id, string name, string parentRef, params JObject[] items) => new JObject {
            ["$id"] = id,
            ["$type"] = "WhenPlugin.When.IfContainer, WhenPlugin",
            ["Strategy"] = new JObject { ["$type"] = SequentialStrategyType },
            ["Name"] = name,
            ["Items"] = Collection(id + "0", UpgraderPipelineIntegrationTests.ItemCollectionType, items),
            ["Parent"] = Ref(parentRef)
        };

        private static JObject PowerupsBreak(string id, string parentRef) =>
            new JObject { ["$id"] = id, ["$type"] = "WhenPlugin.When.Break, WhenPlugin", ["Parent"] = Ref(parentRef) };

        // The item as Powerups 3.11 saved it (its When, If, IfThenElse and LoopWhile classes; Wait Until in the same shape):
        // the predicate as Predicate text, with iPredicateValue beside it. exprText adds the Expr that Powerups 3.12 and v3
        // write, which holds the predicate since then.
        private static JObject Item(Kind kind, JToken predicate, string? exprText) {
            var item = kind switch {
                Kind.When => new JObject {
                    ["$id"] = "10",
                    ["$type"] = "WhenPlugin.When.WhenSwitch, WhenPlugin",
                    ["OnceOnly"] = false,
                    ["Predicate"] = predicate,
                    ["Instructions"] = PowerupsIfContainer("11", "When", "1"),
                    ["Parent"] = Ref("1")
                },
                Kind.If => new JObject {
                    ["$id"] = "10",
                    ["$type"] = "WhenPlugin.When.IfConstant, WhenPlugin",
                    ["Predicate"] = predicate,
                    ["iPredicateValue"] = "0",
                    ["Condition"] = JValue.CreateNull(),
                    ["Instructions"] = PowerupsIfContainer("11", "If", "10", PowerupsBreak("12", "11")),
                    ["Parent"] = Ref("1"),
                    ["ErrorBehavior"] = 0,
                    ["Attempts"] = 1
                },
                Kind.IfThenElse => new JObject {
                    ["$id"] = "10",
                    ["$type"] = "WhenPlugin.When.IfThenElse, WhenPlugin",
                    ["ElseInstructions"] = PowerupsIfContainer("13", "If/Then/Else", "1", PowerupsBreak("14", "13")),
                    ["Predicate"] = predicate,
                    ["iPredicateValue"] = "0",
                    ["Condition"] = JValue.CreateNull(),
                    ["Instructions"] = PowerupsIfContainer("11", "If/Then/Else", "1", PowerupsBreak("12", "11")),
                    ["Parent"] = Ref("1"),
                    ["ErrorBehavior"] = 0,
                    ["Attempts"] = 1
                },
                Kind.LoopWhile => new JObject {
                    ["$id"] = "10",
                    ["$type"] = "WhenPlugin.When.LoopWhile, WhenPlugin",
                    ["Predicate"] = predicate,
                    ["iPredicateValue"] = "0",
                    ["Parent"] = Ref("1")
                },
                _ => new JObject {
                    ["$id"] = "10",
                    ["$type"] = "WhenPlugin.When.WaitUntil, WhenPlugin",
                    ["Predicate"] = predicate,
                    ["Parent"] = Ref("1"),
                    ["ErrorBehavior"] = 0,
                    ["Attempts"] = 1
                }
            };
            if (exprText != null) {
                item[kind == Kind.LoopWhile || kind == Kind.WaitUntil ? "PredicateExpr" : "IfExpr"] = new JObject {
                    ["$id"] = "19",
                    ["$type"] = "WhenPlugin.When.Expr, WhenPlugin",
                    ["Expression"] = exprText,
                    ["Type"] = "Any"
                };
            }
            return item;
        }

        private static JObject PowerupsSequence(JObject item, Kind kind) => new JObject {
            ["$id"] = "1",
            ["$type"] = "NINA.Sequencer.Container.SequentialContainer, NINA.Sequencer",
            ["Strategy"] = new JObject { ["$type"] = SequentialStrategyType },
            ["Name"] = "root",
            ["Conditions"] = kind == Kind.LoopWhile ? Collection("2", ConditionCollectionType, item) : Collection("2", ConditionCollectionType),
            ["Items"] = kind == Kind.If || kind == Kind.IfThenElse || kind == Kind.WaitUntil
                ? Collection("3", UpgraderPipelineIntegrationTests.ItemCollectionType, item)
                : Collection("3", UpgraderPipelineIntegrationTests.ItemCollectionType),
            ["Triggers"] = kind == Kind.When ? Collection("4", TriggerCollectionType, item) : Collection("4", TriggerCollectionType)
        };

        private static ISequenceContainer Load(JObject item, Kind kind) {
            string powerups = PowerupsSequence(item, kind).ToString();
            string converted = SequenceConversion.Convert(powerups, SequenceConversion.Direction.ToSequencerPlus);
            converted.Should().NotContain("WhenPlugin", "the Options page's conversion renames every Powerups type");
            return Converter().Deserialize(converted);
        }

        private static string LoadedDefinition(ISequenceContainer root, Kind kind) {
            switch (kind) {
                case Kind.When:
                    return ((ITriggerable)root).GetTriggersSnapshot().Should().ContainSingle()
                        .Which.Should().BeOfType<WhenSwitch>().Subject.PredicateExpression.Definition;
                case Kind.If:
                    return root.GetItemsSnapshot().Should().ContainSingle()
                        .Which.Should().BeOfType<ConditionalContainer>().Subject.PredicateExpression.Definition;
                case Kind.IfThenElse:
                    return root.GetItemsSnapshot().Should().ContainSingle()
                        .Which.Should().BeOfType<IfThenElse>().Subject.PredicateExpression.Definition;
                case Kind.LoopWhile:
                    return ((IConditionable)root).GetConditionsSnapshot().Should().ContainSingle()
                        .Which.Should().BeOfType<LoopWhile>().Subject.PredicateExpression.Definition;
                default:
                    return root.GetItemsSnapshot().Should().ContainSingle()
                        .Which.Should().BeOfType<WaitUntil>().Subject.PredicateExpression.Definition;
            }
        }

        [TestCase(Kind.When)]
        [TestCase(Kind.If)]
        [TestCase(Kind.IfThenElse)]
        [TestCase(Kind.LoopWhile)]
        [TestCase(Kind.WaitUntil)]
        public void PredicateText_BecomesTheExpression(Kind kind) {
            var root = Load(Item(kind, OldText, null), kind);

            LoadedDefinition(root, kind).Should().Be(UpgradedText,
                "v3's write-only Predicate setter put this text into the expression, so v3 loaded it; its symbols are upgraded as any v3 expression's");
        }

        [TestCase(Kind.When)]
        [TestCase(Kind.If)]
        [TestCase(Kind.IfThenElse)]
        [TestCase(Kind.LoopWhile)]
        [TestCase(Kind.WaitUntil)]
        public void NumberAsPredicateText_BecomesTheExpression(Kind kind) {
            var root = Load(Item(kind, "1", null), kind);

            LoadedDefinition(root, kind).Should().Be("1",
                "Powerups saved the expression as text, a bare number too; v4 saves its cached value as a number, or as NaN or Infinity");
        }

        [TestCase(Kind.When)]
        [TestCase(Kind.If)]
        [TestCase(Kind.IfThenElse)]
        [TestCase(Kind.LoopWhile)]
        [TestCase(Kind.WaitUntil)]
        public void ExpressionInTheExpr_WinsOverPredicateText(Kind kind) {
            var root = Load(Item(kind, "Other > 1", OldText), kind);

            LoadedDefinition(root, kind).Should().Be(UpgradedText,
                "v3 set Predicate before it read the Expr, so the Expr's expression won");
        }

        [TestCase(Kind.When)]
        [TestCase(Kind.If)]
        [TestCase(Kind.IfThenElse)]
        [TestCase(Kind.LoopWhile)]
        [TestCase(Kind.WaitUntil)]
        public void V3Shape_StillTakesTheExpr(Kind kind) {
            var root = Load(Item(kind, JValue.CreateNull(), OldText), kind);

            LoadedDefinition(root, kind).Should().Be(UpgradedText, "v3 and Powerups 3.12 on write a null Predicate beside the Expr");
        }

        // NINA's PredicateExpression is newer than either v3 form, so it is kept when Predicate text stands beside it. A When
        // is not among these: next to v3 data its PredicateExpression is dropped (patches 01 and 01b).
        [TestCase(Kind.If)]
        [TestCase(Kind.IfThenElse)]
        [TestCase(Kind.LoopWhile)]
        [TestCase(Kind.WaitUntil)]
        public void PredicateExpressionBesideTheText_IsKept(Kind kind) {
            var item = Item(kind, "Other > 1", null);
            item["PredicateExpression"] = new JObject {
                ["$id"] = "18",
                ["$type"] = "NINA.Sequencer.Logic.Expression, NINA.Sequencer",
                ["Definition"] = "Kept > 1"
            };

            var root = Load(item, kind);

            LoadedDefinition(root, kind).Should().Be("Kept > 1");
        }

        // A Powerups 4 If (NINA 3.3) carries NINA's PredicateExpression, and the expression again as Predicate text: as in
        // the DOM3.3 files in N.I.N.A DEV. Its PredicateExpression is kept; here the two differ to tell them apart.
        [Test]
        public void Powerups4If_KeepsItsPredicateExpression() {
            var item = new JObject {
                ["$id"] = "10",
                ["$type"] = "WhenPlugin.When.IfConstant, WhenPlugin",
                ["ShowConditionsAndTriggers"] = false,
                ["Instructions"] = JValue.CreateNull(),
                ["PredicateExpression"] = new JObject {
                    ["$id"] = "11",
                    ["$type"] = "NINA.Sequencer.Logic.Expression, NINA.Sequencer",
                    ["Definition"] = "Kept > 1"
                },
                ["Strategy"] = new JObject { ["$type"] = SequentialStrategyType },
                ["Name"] = "If",
                ["Items"] = Collection("12", UpgraderPipelineIntegrationTests.ItemCollectionType, PowerupsBreak("13", "10")),
                ["Parent"] = Ref("1"),
                ["ErrorBehavior"] = 0,
                ["Attempts"] = 1,
                ["Predicate"] = "Other > 1",
                ["PredicateDefinition"] = "Kept > 1"
            };

            var root = Load(item, Kind.If);

            LoadedDefinition(root, Kind.If).Should().Be("Kept > 1");
        }
    }
}
