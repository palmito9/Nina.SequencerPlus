using FluentAssertions;
using Moq;
using Newtonsoft.Json.Linq;
using NINA.Core.Model;
using NINA.Equipment.Equipment.MyFilterWheel;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Serialization;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Utility.DateTimeProvider;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using NinaSwitchFilter = NINA.Sequencer.SequenceItem.FilterWheel.SwitchFilter;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // v3 "Switch Filter +" -> NINA's native Switch Filter.
    // The S+ SwitchFilter shell is not exported, and NINA's factory only creates
    // exported instructions, so a v3 Switch Filter + must be redirected before
    // Create; otherwise it loads as an Unknown instruction and its filter is lost.
    // ----------------------------------------------------------
    [TestFixture]
    public class SwitchFilterUpgradeTests {

        private const string V3SwitchFilterType = "NINA.Plugin.SequencerPlus.SwitchFilter, NINA.Plugin.SequencerPlus";
        private const string NinaSwitchFilterType = "NINA.Sequencer.SequenceItem.FilterWheel.SwitchFilter, NINA.Sequencer";

        // Creates instructions the way NINA's SequencerFactory does: only from the registered
        // (exported) prototypes.  Containers have parameterless constructors.
        private sealed class ExportedItemsSequencerFactory : ISequencerFactory {
            public IList<ISequenceCondition> Conditions { get; } = new List<ISequenceCondition>();
            public IList<ISequenceContainer> Container  { get; } = new List<ISequenceContainer>();
            public IList<ISequenceItem>      Items      { get; } = new List<ISequenceItem>();
            public IList<ISequenceTrigger>   Triggers   { get; } = new List<ISequenceTrigger>();
            public IList<IDateTimeProvider>  DateTimeProviders { get; } = new List<IDateTimeProvider>();
            public IList<ISequenceEntityUpgrader> Upgraders { get; } = new List<ISequenceEntityUpgrader>();
            public ICollectionView ItemsView        { get; } = null!;
            public ICollectionView InstructionsView { get; } = null!;
            public ICollectionView ConditionsView   { get; } = null!;
            public ICollectionView TriggersView     { get; } = null!;
            public string ViewFilter { get; set; } = "";

            public T GetCondition<T>() where T : ISequenceCondition =>
                (T)(Conditions.FirstOrDefault(x => x.GetType() == typeof(T))?.Clone() ?? default(T)!);

            public T GetContainer<T>() where T : ISequenceContainer =>
                (T)Activator.CreateInstance(typeof(T))!;

            public T GetItem<T>() where T : ISequenceItem =>
                (T)(Items.FirstOrDefault(x => x.GetType() == typeof(T))?.Clone() ?? default(T)!);

            public T GetTrigger<T>() where T : ISequenceTrigger =>
                (T)(Triggers.FirstOrDefault(x => x.GetType() == typeof(T))?.Clone() ?? default(T)!);
        }

        private static ExportedItemsSequencerFactory CreateFactory() {
            var profile = new Mock<IProfileService> { DefaultValue = DefaultValue.Mock };
            var filterWheel = new Mock<IFilterWheelMediator>();
            filterWheel.Setup(m => m.GetInfo()).Returns(new FilterWheelInfo());
            var factory = new ExportedItemsSequencerFactory();
            factory.Items.Add(new NinaSwitchFilter(profile.Object, filterWheel.Object));
            factory.Upgraders.Add(new SequencerPlusUpgrader { Name = "SequencerPlus", AssemblyName = "NINA.Plugin.SequencerPlus" });
            return factory;
        }

        // A v3 Switch Filter + exactly as v3 wrote it (SEQUENCER+ DEMO Expr 1.json): only FilterExpr is serialized.
        private static JObject V3SwitchFilterJson(JToken filterExpr) {
            return new JObject {
                ["$id"] = "3",
                ["$type"] = V3SwitchFilterType,
                ["FilterExpr"] = filterExpr,
                ["Parent"] = new JObject { ["$ref"] = "1" },
                ["ErrorBehavior"] = 0,
                ["Attempts"] = 2
            };
        }

        private static ISequenceContainer LoadThroughNina(JObject item) {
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
            return new SequenceJsonConverter(CreateFactory()).Deserialize(rootJson.ToString());
        }

        private static JObject Stage1(JObject json) {
            var upgrader = new SequencerPlusUpgrader { Name = "test", AssemblyName = "test" };
            var ctx = new SequenceUpgradeContext {
                Serializer         = Newtonsoft.Json.JsonSerializer.CreateDefault(),
                RequestedType      = typeof(ISequenceItem),
                Json               = json,
                OriginalTypeString = V3SwitchFilterType,
                Factory            = null
            };
            return upgrader.Upgrade(ctx, SequenceUpgradeStage.BeforeCreate, null) as JObject;
        }

        [Test]
        public void V3SwitchFilterPlus_LoadsAsNinaSwitchFilter_WithItsFilter() {
            var root = LoadThroughNina(V3SwitchFilterJson("Ha"));

            var item = root.Items.Should().ContainSingle().Subject;
            var switchFilter = item.Should().BeOfType<NinaSwitchFilter>(
                "the S+ shell cannot be created by NINA's factory, so the v3 instruction must arrive as NINA's Switch Filter").Subject;
            switchFilter.ComboBoxText.Should().Be("Ha");
            switchFilter.Parent.Should().BeSameAs(root);
            switchFilter.Attempts.Should().Be(2);
        }

        [Test]
        public void V3SwitchFilterPlus_Current_LoadsAsNinaCurrentFilter() {
            var root = LoadThroughNina(V3SwitchFilterJson("(Current)"));

            var switchFilter = root.Items.Should().ContainSingle().Which.Should().BeOfType<NinaSwitchFilter>().Subject;
            switchFilter.ComboBoxText.Should().Be(NullFilter.Instance.Name,
                "v3 always wrote the English \"(Current)\"; NINA recognizes only its own, localized, name");
        }

        [Test]
        public void Stage1_V3SwitchFilterPlus_RedirectsAndMovesFilterExprToComboBoxText() {
            var result = Stage1(V3SwitchFilterJson("OIII"));

            result.Should().NotBeNull();
            result!["$type"]!.ToString().Should().Be(NinaSwitchFilterType);
            result["ComboBoxText"]!.ToString().Should().Be("OIII");
            result.ContainsKey("FilterExpr").Should().BeFalse();
            result["Attempts"]!.Value<int>().Should().Be(2);
        }

        [Test]
        public void Stage1_V3SwitchFilterPlus_EmptyOrNullFilterExpr_MeansCurrent() {
            Stage1(V3SwitchFilterJson(""))!["ComboBoxText"]!.ToString().Should().Be(NullFilter.Instance.Name,
                "v3 treated an empty FilterExpr as \"(Current)\"");
            Stage1(V3SwitchFilterJson(JValue.CreateNull()))!["ComboBoxText"]!.ToString().Should().Be(NullFilter.Instance.Name);
        }

        [Test]
        public void Stage1_V3SwitchFilterPlus_UpgradesV3SymbolsInAnExpression() {
            var result = Stage1(V3SwitchFilterJson("CurrentFilter + 1"));

            result!["ComboBoxText"]!.ToString().Should().Be("FilterWheel_CurrentFilterIndex + 1");
        }

        [Test]
        public void Stage1_V3SwitchFilterPlus_DropsShellOnlyKeys() {
            var json = V3SwitchFilterJson("Ha");
            json["Filter"] = -1;
            json["FInfo"] = new JObject { ["$type"] = "NINA.Core.Model.Equipment.FilterInfo, NINA.Core" };

            var result = Stage1(json);

            result!.ContainsKey("Filter").Should().BeFalse("NINA's Filter is a FilterInfo; an integer would fail Populate");
            result.ContainsKey("FInfo").Should().BeFalse();
        }
    }
}
