using FluentAssertions;
using Newtonsoft.Json.Linq;
using NINA.Sequencer;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Expressions;
using NINA.Sequencer.Serialization;
using NUnit.Framework;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // The oldest v3 SetConstant shape (2023-Q3_Test_Constants.json) names the constant in
    // "Constant" and holds its value in "CValueExpr" (and the evaluated copy in "CValue").
    // ----------------------------------------------------------
    [TestFixture]
    public class LegacyConstantUpgradeTests {

        private const string SetConstantType = "NINA.Plugin.SequencerPlus.SetConstant, NINA.Plugin.SequencerPlus";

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

        private static JObject LegacyConstant(string name, string value) => new JObject {
            ["$id"] = "11",
            ["$type"] = SetConstantType,
            ["Constant"] = name,
            ["CValueExpr"] = value,
            ["CValue"] = value,
            ["Parent"] = new JObject { ["$ref"] = "1" },
            ["ErrorBehavior"] = 0,
            ["Attempts"] = 1
        };

        [Test]
        public void Stage1_LegacyConstant_KeepsNameAndValue() {
            var json = LegacyConstant("test", "1");
            var upgrader = new SequencerPlusUpgrader { Name = "test", AssemblyName = "test" };
            var ctx = new SequenceUpgradeContext {
                Serializer = Newtonsoft.Json.JsonSerializer.CreateDefault(), RequestedType = typeof(ISequenceItem),
                Json = json, OriginalTypeString = SetConstantType, Factory = null
            };

            var result = (JObject)upgrader.Upgrade(ctx, SequenceUpgradeStage.BeforeCreate, null);

            result["$type"]!.ToString().Should().Be("NINA.Sequencer.SequenceItem.Expressions.Variable, NINA.Sequencer");
            result["Identifier"]!.ToString().Should().Be("test");
            result["OriginalDefinition"]!.ToString().Should().Be("1");
            var names = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Select(result.Properties(), p => p.Name));
            names.IndexOf("Identifier").Should().BeLessThan(names.IndexOf("Parent"),
                "on a real load a name populated after the Parent is lost (2023-Q4_Sequence-HIP 23100.json)");
        }

        // Creates instructions as NINA's SequencerFactory does: clones of the registered prototypes.
        private sealed class PrototypeSequencerFactory : ISequencerFactory {
            public System.Collections.Generic.IList<NINA.Sequencer.Conditions.ISequenceCondition> Conditions { get; } = new System.Collections.Generic.List<NINA.Sequencer.Conditions.ISequenceCondition>();
            public System.Collections.Generic.IList<NINA.Sequencer.Container.ISequenceContainer> Container { get; } = new System.Collections.Generic.List<NINA.Sequencer.Container.ISequenceContainer>();
            public System.Collections.Generic.IList<ISequenceItem> Items { get; } = new System.Collections.Generic.List<ISequenceItem>();
            public System.Collections.Generic.IList<NINA.Sequencer.Trigger.ISequenceTrigger> Triggers { get; } = new System.Collections.Generic.List<NINA.Sequencer.Trigger.ISequenceTrigger>();
            public System.Collections.Generic.IList<NINA.Sequencer.Utility.DateTimeProvider.IDateTimeProvider> DateTimeProviders { get; } = new System.Collections.Generic.List<NINA.Sequencer.Utility.DateTimeProvider.IDateTimeProvider>();
            public System.Collections.Generic.IList<ISequenceEntityUpgrader> Upgraders { get; } = new System.Collections.Generic.List<ISequenceEntityUpgrader>();
            public System.ComponentModel.ICollectionView ItemsView { get; } = null!;
            public System.ComponentModel.ICollectionView InstructionsView { get; } = null!;
            public System.ComponentModel.ICollectionView ConditionsView { get; } = null!;
            public System.ComponentModel.ICollectionView TriggersView { get; } = null!;
            public string ViewFilter { get; set; } = "";
            public T GetCondition<T>() where T : NINA.Sequencer.Conditions.ISequenceCondition => (T)System.Activator.CreateInstance(typeof(T))!;
            public T GetContainer<T>() where T : NINA.Sequencer.Container.ISequenceContainer => (T)System.Activator.CreateInstance(typeof(T))!;
            public T GetItem<T>() where T : ISequenceItem =>
                (T)(System.Linq.Enumerable.FirstOrDefault(Items, x => x.GetType() == typeof(T))?.Clone() ?? default(T)!);
            public T GetTrigger<T>() where T : NINA.Sequencer.Trigger.ISequenceTrigger => (T)System.Activator.CreateInstance(typeof(T))!;
        }

        [Test]
        public void LegacyConstant_LoadsAsAVariableWithNameAndValue() {
            var factory = new PrototypeSequencerFactory();
            factory.Items.Add(new Variable());
            factory.Upgraders.Add(new SequencerPlusUpgrader { Name = "SequencerPlus", AssemblyName = "NINA.Plugin.SequencerPlus" });
            var rootJson = new JObject {
                ["$id"] = "1",
                ["$type"] = "NINA.Sequencer.Container.SequentialContainer, NINA.Sequencer",
                ["Strategy"] = new JObject { ["$type"] = "NINA.Sequencer.Container.ExecutionStrategy.SequentialStrategy, NINA.Sequencer" },
                ["Name"] = "root",
                ["Items"] = new JObject {
                    ["$id"] = "2",
                    ["$type"] = UpgraderPipelineIntegrationTests.ItemCollectionType,
                    ["$values"] = new JArray(LegacyConstant("legacyName", "42"))
                }
            };

            var root = new SequenceJsonConverter(factory).Deserialize(rootJson.ToString());

            var variable = root.Items.Should().ContainSingle().Which.Should().BeOfType<Variable>().Subject;
            variable.Identifier.Should().Be("legacyName");
            variable.OriginalDefinition.Should().Be("42");
        }
    }
}
