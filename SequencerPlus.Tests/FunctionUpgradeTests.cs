using FluentAssertions;
using Newtonsoft.Json.Linq;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Serialization;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Utility.DateTimeProvider;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // v3 Call (Arg1Expr..Arg6Expr, ResultExpr, TemplateName) -> v4 Call Function, and
    // v3 Return (RExpr) -> v4 Return.  v3 passed each non-empty argument to the template as a
    // variable named Arg1..Arg6; Return set the variable that ResultExpr names.
    // ----------------------------------------------------------
    [TestFixture]
    public class FunctionUpgradeTests {

        private const string CallType = "NINA.Plugin.SequencerPlus.Call, NINA.Plugin.SequencerPlus";
        private const string ReturnType = "NINA.Plugin.SequencerPlus.Return, NINA.Plugin.SequencerPlus";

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

        // Clones registered prototypes, as NINA's SequencerFactory does; other containers by Activator.
        private sealed class PrototypeSequencerFactory : ISequencerFactory {
            public IList<ISequenceCondition> Conditions { get; } = new List<ISequenceCondition>();
            public IList<ISequenceContainer> Container { get; } = new List<ISequenceContainer>();
            public IList<ISequenceItem> Items { get; } = new List<ISequenceItem>();
            public IList<ISequenceTrigger> Triggers { get; } = new List<ISequenceTrigger>();
            public IList<IDateTimeProvider> DateTimeProviders { get; } = new List<IDateTimeProvider>();
            public IList<ISequenceEntityUpgrader> Upgraders { get; } = new List<ISequenceEntityUpgrader>();
            public ICollectionView ItemsView { get; } = null!;
            public ICollectionView InstructionsView { get; } = null!;
            public ICollectionView ConditionsView { get; } = null!;
            public ICollectionView TriggersView { get; } = null!;
            public string ViewFilter { get; set; } = "";
            public T GetCondition<T>() where T : ISequenceCondition => (T)Activator.CreateInstance(typeof(T))!;
            public T GetContainer<T>() where T : ISequenceContainer =>
                (T)(Container.FirstOrDefault(x => x.GetType() == typeof(T))?.Clone() ?? Activator.CreateInstance(typeof(T))!);
            public T GetItem<T>() where T : ISequenceItem =>
                (T)(Items.FirstOrDefault(x => x.GetType() == typeof(T))?.Clone() ?? Activator.CreateInstance(typeof(T))!);
            public T GetTrigger<T>() where T : ISequenceTrigger => (T)Activator.CreateInstance(typeof(T))!;
        }

        private static JObject V3Expr(string expression) => new JObject {
            ["$type"] = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus", ["Expression"] = expression, ["Type"] = "Any"
        };

        private static JObject EmptyV3Container(string id, string type) => new JObject {
            ["$id"] = id,
            ["$type"] = type,
            ["Strategy"] = new JObject { ["$type"] = "NINA.Sequencer.Container.ExecutionStrategy.SequentialStrategy, NINA.Sequencer" },
            ["Items"] = new JObject { ["$type"] = UpgraderPipelineIntegrationTests.ItemCollectionType, ["$values"] = new JArray() },
            ["Parent"] = JValue.CreateNull()
        };

        // As 2025-Q1_TEST_SEQUENCE-2.json writes a v3 Call.
        private static JObject V3Call(params string[] args) {
            var json = new JObject { ["$id"] = "68", ["$type"] = CallType };
            for (int n = 1; n <= 6; n++) json["Arg" + n + "Expr"] = V3Expr(n <= args.Length ? args[n - 1] : "");
            json["ResultExpr"] = V3Expr("callResult");
            json["TemplateName"] = "NOTIFY";
            json["Condition"] = EmptyV3Container("76", "NINA.Plugin.SequencerPlus.IfContainer, NINA.Plugin.SequencerPlus");
            json["Instructions"] = EmptyV3Container("80", "NINA.Plugin.SequencerPlus.TemplateContainer, NINA.Plugin.SequencerPlus");
            json["Parent"] = new JObject { ["$ref"] = "1" };
            json["ErrorBehavior"] = 0;
            json["Attempts"] = 1;
            return json;
        }

        private static JObject Stage1(string originalType, JObject json) {
            var upgrader = new SequencerPlusUpgrader { Name = "test", AssemblyName = "test" };
            var ctx = new SequenceUpgradeContext {
                Serializer = Newtonsoft.Json.JsonSerializer.CreateDefault(), RequestedType = typeof(ISequenceItem),
                Json = json, OriginalTypeString = originalType, Factory = null
            };
            return upgrader.Upgrade(ctx, SequenceUpgradeStage.BeforeCreate, null) as JObject;
        }

        private static ISequenceContainer LoadThroughNina(JObject item) {
            var factory = new PrototypeSequencerFactory();
            factory.Items.Add(new CallFunction((ISequenceMediator)null));
            factory.Container.Add(new CallFunction((ISequenceMediator)null));
            factory.Upgraders.Add(new SequencerPlusUpgrader { Name = "SequencerPlus", AssemblyName = "NINA.Plugin.SequencerPlus" });
            var rootJson = new JObject {
                ["$id"] = "1",
                ["$type"] = "NINA.Sequencer.Container.SequentialContainer, NINA.Sequencer",
                ["Strategy"] = new JObject { ["$type"] = "NINA.Sequencer.Container.ExecutionStrategy.SequentialStrategy, NINA.Sequencer" },
                ["Name"] = "root",
                ["Items"] = new JObject {
                    ["$id"] = "2",
                    ["$type"] = UpgraderPipelineIntegrationTests.ItemCollectionType,
                    ["$values"] = new JArray(item)
                }
            };
            return new SequenceJsonConverter(factory).Deserialize(rootJson.ToString());
        }

        [Test]
        public void Stage1_V3Call_BecomesCallFunctionWithLabelledArguments() {
            var result = Stage1(CallType, V3Call("42", "", "TIME + 1"));

            result.Should().NotBeNull();
            result!["$type"]!.ToString().Should().Be("NINA.Plugin.SequencerPlus.CallFunction, NINA.Plugin.SequencerPlus");
            var args = (JArray)result["Arguments"]!["$values"]!;
            args.Select(a => a["Label"]!.ToString()).Should().Equal("Arg1", "Arg3");
            args[0]!["Expression"]!["Definition"]!.ToString().Should().Be("42");
            args[1]!["Expression"]!["Definition"]!.ToString().Should().Be("NINA_Uptime + 1", "v3 symbols are upgraded");
            result["Result"]!.ToString().Should().Be("callResult");
            result["TemplateName"]!.ToString().Should().Be("NOTIFY");
            foreach (var key in new[] { "Arg1Expr", "Arg6Expr", "ResultExpr", "Condition", "Instructions" })
                result.ContainsKey(key).Should().BeFalse(key + " is v3-only");
        }

        [Test]
        public void V3Call_LoadsAsCallFunction() {
            var root = LoadThroughNina(V3Call("42", "'text'"));

            var call = root.Items.Should().ContainSingle().Which.Should().BeOfType<CallFunction>(
                "a v3 Call has no S+ v4 class: without a redirect it loads as an Unknown instruction").Subject;
            call.TemplateName.Should().Be("NOTIFY");
            call.Result.Should().Be("callResult");
            call.Arguments.Select(a => a.Label).Should().Equal("Arg1", "Arg2");
            call.Arguments.Select(a => a.Expression.Definition).Should().Equal("42", "'text'");
            call.Parent.Should().BeSameAs(root);
        }

        [Test]
        public void Stage1_V3Return_BecomesReturnFunction() {
            var result = Stage1(ReturnType, new JObject {
                ["$type"] = ReturnType,
                ["RExpr"] = V3Expr("Arg1 * TIME"),
                ["RelativePositionExpr"] = JValue.CreateNull()
            });

            result.Should().NotBeNull();
            result!["$type"]!.ToString().Should().Be("NINA.Plugin.SequencerPlus.ReturnFunction, NINA.Plugin.SequencerPlus");
            result["ReturnValueDefinition"]!.ToString().Should().Be("Arg1 * NINA_Uptime");
            result.ContainsKey("RExpr").Should().BeFalse();
            result.ContainsKey("RelativePositionExpr").Should().BeFalse();
        }

        [Test]
        public void V3Return_LoadsAsReturnFunction() {
            var root = LoadThroughNina(new JObject {
                ["$id"] = "5",
                ["$type"] = ReturnType,
                ["RExpr"] = V3Expr("Arg1 + 1"),
                ["RelativePositionExpr"] = JValue.CreateNull(),
                ["Parent"] = new JObject { ["$ref"] = "1" }
            });

            root.Items.Should().ContainSingle().Which.Should().BeOfType<ReturnFunction>()
                .Which.ReturnValueDefinition.Should().Be("Arg1 + 1");
        }
    }
}
