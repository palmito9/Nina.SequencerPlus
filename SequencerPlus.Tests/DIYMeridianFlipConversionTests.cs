using FluentAssertions;
using FluentAssertions.Execution;
using Newtonsoft.Json.Linq;
using NINA.Core.Locale;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem.Expressions;
using NINA.Sequencer.SequenceItem.Utility;
using NINA.Sequencer.Serialization;
using NINA.Sequencer.Trigger.MeridianFlip;
using NUnit.Framework;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Sequencer+ 4 has no DIY Meridian Flip. When a sequence or a template opens, each one becomes NINA's Programmable
    // Meridian Flip: its instructions up to Flip Scope run before the flip, the ones after it after the flip; Wait to Pass
    // Meridian and Flip Scope are left out, as NINA's trigger waits and flips by itself.
    [TestFixture]
    public class DIYMeridianFlipConversionTests {

        private const string IfContainerType = "NINA.Plugin.SequencerPlus.IfContainer, NINA.Plugin.SequencerPlus";
        private const string SequentialType = "NINA.Sequencer.Container.SequentialContainer, NINA.Sequencer";
        private const string Strategy = "NINA.Sequencer.Container.ExecutionStrategy.SequentialStrategy, NINA.Sequencer";
        private const string AnnotationType = "NINA.Sequencer.SequenceItem.Utility.Annotation, NINA.Sequencer";
        private const string WaitType = "NINA.Plugin.SequencerPlus.PassMeridian, NINA.Plugin.SequencerPlus";
        private const string FlipType = "NINA.Plugin.SequencerPlus.DoFlip, NINA.Plugin.SequencerPlus";
        private const string ConditionList = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.Conditions.ISequenceCondition, NINA.Sequencer]], System.ObjectModel";
        private const string ItemList = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.SequenceItem.ISequenceItem, NINA.Sequencer]], System.ObjectModel";
        private const string TriggerList = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.Trigger.ISequenceTrigger, NINA.Sequencer]], System.ObjectModel";

        private string folder = "";
        private readonly List<string> toasts = new List<string>();
        private Action<string> savedWarning = null!;

        [SetUp]
        public void SetUp() {
            folder = Path.Combine(Path.GetTempPath(), "SequencerPlus.Tests", "DiyMeridianFlip-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            savedWarning = MeridianFlipConversion.ShowWarning;
            MeridianFlipConversion.ShowWarning = toasts.Add;
            MeridianFlipConversion.ResetForTests();
            toasts.Clear();
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        [TearDown]
        public void TearDown() {
            MeridianFlipConversion.ShowWarning = savedWarning;
            MeridianFlipConversion.ResetForTests();
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        private static JObject List(string id, string type, params JToken[] values) =>
            new JObject { ["$id"] = id, ["$type"] = type, ["$values"] = new JArray(values) };

        private static JObject Ref(string id) => new JObject { ["$ref"] = id };

        private static JObject Note(string id, string parentId, string text) => new JObject {
            ["$id"] = id,
            ["$type"] = AnnotationType,
            ["Text"] = text,
            ["Parent"] = Ref(parentId),
            ["ErrorBehavior"] = 0,
            ["Attempts"] = 1
        };

        private static JObject Step(string id, string parentId, string type) => new JObject {
            ["$id"] = id,
            ["$type"] = type,
            ["FlipStatus"] = "Waiting...",
            ["Parent"] = Ref(parentId),
            ["ErrorBehavior"] = 0,
            ["Attempts"] = 1
        };

        private static Func<string, JObject> N(string id, string text) => p => Note(id, p, text);
        private static Func<string, JObject> W(string id) => p => Step(id, p, WaitType);
        private static Func<string, JObject> F(string id) => p => Step(id, p, FlipType);

        // DIY Meridian Flip as Sequencer+ 3 and 4 save it: its instructions in an If container (id "<id>-r"); Sequencer+ 4
        // saves IsExpanded too.
        private static JObject DiyMeridianFlip(string id, string parentId, bool? isExpanded, params Func<string, JObject>[] items) {
            string list = id + "-r";
            var trigger = new JObject { ["$id"] = id, ["$type"] = MeridianFlipConversion.DIYMeridianFlipType };
            trigger["TriggerRunner"] = new JObject {
                ["$id"] = list,
                ["$type"] = IfContainerType,
                ["Strategy"] = new JObject { ["$type"] = Strategy },
                ["Name"] = JValue.CreateNull(),
                ["Conditions"] = List(id + "-c", ConditionList),
                ["IsExpanded"] = true,
                ["Items"] = List(id + "-l", ItemList, items.Select(make => (JToken)make(list)).ToArray()),
                ["Triggers"] = List(id + "-t", TriggerList),
                ["Parent"] = JValue.CreateNull(),
                ["ErrorBehavior"] = 0,
                ["Attempts"] = 1
            };
            trigger["FlipStatus"] = "Waiting for a NINA sequence to start...";
            if (isExpanded != null) trigger["IsExpanded"] = isExpanded.Value;
            trigger["MinutesAfterMeridian"] = 5.0;
            trigger["PauseTimeBeforeMeridian"] = 0.0;
            trigger["MaxMinutesAfterMeridian"] = 15.0;
            trigger["Parent"] = Ref(parentId);
            return trigger;
        }

        // The default list of a new DIY Meridian Flip, with notes for its NINA instructions.
        private static JObject DefaultLayout(string parentId) => DiyMeridianFlip("m", parentId, null,
            N("n1", "stop guiding"), W("w"), F("f"), N("n2", "settle 10 s"), N("n3", "autofocus"), N("n4", "center"), N("n5", "start guiding"), N("n6", "settle 5 s"));

        private string WriteSequence(string fileName, Func<string, JObject[]> triggers) {
            var root = new SequenceRootContainer { Name = "Sequence" };
            root.Add(new SequentialContainer { Name = "Outer" });
            JObject json = JObject.Parse(new SequenceJsonConverter(new MockingSequencerFactory()).Serialize(root));
            JObject outer = json.Descendants().OfType<JObject>().Single(o => o["Name"]?.Type == JTokenType.String && (string)o["Name"]! == "Outer");
            var values = (JArray)outer["Triggers"]!["$values"]!;
            foreach (JObject trigger in triggers((string)outer["$id"]!)) values.Add(trigger);
            return WriteFile(Path.Combine(folder, fileName), json.ToString());
        }

        private static string WriteFile(string path, string json) {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, json);
            return path;
        }

        private static (SequentialContainer outer, ISequenceContainer root, IReadOnlyList<string> errors, IReadOnlyList<string> infos) Open(string path) {
            var factory = new MockingSequencerFactory();
            factory.Items.Add(new Variable());
            factory.Upgraders.Add(new SequencerPlusUpgrader { Name = "SequencerPlus", AssemblyName = "NINA.Plugin.SequencerPlus" });
            using var log = new CapturedLog();
            var root = new SequenceJsonConverter(factory).DeserializeFromFile(path);
            return (root.Items.OfType<SequentialContainer>().Single(c => c.Name == "Outer"), root, log.Errors, log.Infos);
        }

        private static IEnumerable<string> Texts(ISequenceContainer container) => container.Items.OfType<Annotation>().Select(a => a.Text);

        [Test]
        public void DefaultList_BeforeFlipStopsGuiding_AfterFlipTheRest() {
            string path = WriteSequence("Night.json", outer => new[] { DefaultLayout(outer) });

            var (outer, _, errors, infos) = Open(path);

            using (new AssertionScope()) {
                errors.Should().BeEmpty();
                var trigger = outer.Triggers.Should().ContainSingle().Which.Should().BeOfType<ProgrammableMeridianFlipTrigger>().Subject;
                Texts(trigger.BeforeFlipActions).Should().Equal("stop guiding");
                Texts(trigger.AfterFlipActions).Should().Equal("settle 10 s", "autofocus", "center", "start guiding", "settle 5 s");
                trigger.BeforeFlipActions.Items.Should().HaveCount(1, "Wait to Pass Meridian is left out");
                trigger.AfterFlipActions.Items.Should().HaveCount(5, "Flip Scope is left out, and NINA adds no Autofocus or Center to a loaded trigger");
                trigger.BeforeFlipActions.Name.Should().Be(Loc.Instance["Lbl_SequenceTrigger_ProgrammableMeridianFlipTrigger_BeforeFlipActions_Description"]);
                trigger.AfterFlipActions.Name.Should().Be(Loc.Instance["Lbl_SequenceTrigger_ProgrammableMeridianFlipTrigger_AfterFlipActions_Description"]);
                trigger.Parent.Should().BeSameAs(outer);
                infos.Should().Contain(i => i.Contains("MinutesAfterMeridian 5") && i.Contains("gives way to the profile's"));
                toasts.Should().ContainSingle().Which.Should().Be("In \"Night\", DIY Meridian Flip is now NINA's Programmable Meridian Flip. It uses the profile's "
                    + "meridian flip timing, stops tracking before its Before Flip Actions, always flips, and its instructions see only global variables.");
            }
        }

        [Test]
        public void InstructionsBetweenWaitAndFlip_StillRunBeforeTheFlip() {
            string path = WriteSequence("Night.json", outer => new[] {
                DiyMeridianFlip("m", outer, null, N("n1", "a"), W("w"), N("n2", "between"), F("f"), N("n3", "b"))
            });

            var (outer, _, errors, _) = Open(path);

            errors.Should().BeEmpty();
            var trigger = outer.Triggers.Should().ContainSingle().Which.Should().BeOfType<ProgrammableMeridianFlipTrigger>().Subject;
            Texts(trigger.BeforeFlipActions).Should().Equal("a", "between");
            Texts(trigger.AfterFlipActions).Should().Equal("b");
        }

        [Test]
        public void WithoutFlipScope_InstructionsAfterTheWaitRunAfterTheFlip() {
            string path = WriteSequence("Night.json", outer => new[] {
                DiyMeridianFlip("m", outer, null, N("n1", "a"), W("w"), N("n2", "b"))
            });

            var (outer, _, errors, _) = Open(path);

            errors.Should().BeEmpty();
            var trigger = outer.Triggers.Should().ContainSingle().Which.Should().BeOfType<ProgrammableMeridianFlipTrigger>().Subject;
            Texts(trigger.BeforeFlipActions).Should().Equal("a");
            Texts(trigger.AfterFlipActions).Should().Equal("b");
        }

        [Test]
        public void WithoutWaitOrFlip_EverythingRunsBeforeTheFlip() {
            string path = WriteSequence("Night.json", outer => new[] {
                DiyMeridianFlip("m", outer, null, N("n1", "a"), N("n2", "b"))
            });

            var (outer, _, errors, _) = Open(path);

            errors.Should().BeEmpty();
            var trigger = outer.Triggers.Should().ContainSingle().Which.Should().BeOfType<ProgrammableMeridianFlipTrigger>().Subject;
            Texts(trigger.BeforeFlipActions).Should().Equal("a", "b");
            trigger.AfterFlipActions.Items.Should().BeEmpty();
        }

        [Test]
        public void SecondWaitOrFlip_IsLeftOutToo() {
            string path = WriteSequence("Night.json", outer => new[] {
                DiyMeridianFlip("m", outer, null, W("w1"), F("f1"), N("n1", "a"), W("w2"), F("f2"), N("n2", "b"))
            });

            var (outer, _, errors, _) = Open(path);

            errors.Should().BeEmpty();
            var trigger = outer.Triggers.Should().ContainSingle().Which.Should().BeOfType<ProgrammableMeridianFlipTrigger>().Subject;
            trigger.BeforeFlipActions.Items.Should().BeEmpty();
            Texts(trigger.AfterFlipActions).Should().Equal("a", "b");
            trigger.AfterFlipActions.Items.Should().HaveCount(2);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SequencerPlus4OpenOrClosedState_IsKept(bool isExpanded) {
            string path = WriteSequence("Night.json", outer => new[] { DiyMeridianFlip("m", outer, isExpanded, N("n1", "a")) });

            var (outer, _, _, _) = Open(path);

            outer.Triggers.Should().ContainSingle().Which.Should().BeOfType<ProgrammableMeridianFlipTrigger>().Which.IsExpanded.Should().Be(isExpanded);
        }

        [Test]
        public void ConvertedSequence_SavedAndOpenedAgain_StaysAProgrammableMeridianFlip() {
            string path = WriteSequence("Night.json", outer => new[] { DefaultLayout(outer) });
            var (_, root, _, _) = Open(path);
            string again = WriteFile(Path.Combine(folder, "Night saved.json"), new SequenceJsonConverter(new MockingSequencerFactory()).Serialize(root));

            var (outer, _, errors, _) = Open(again);

            using (new AssertionScope()) {
                var trigger = outer.Triggers.Should().ContainSingle().Which.Should().BeOfType<ProgrammableMeridianFlipTrigger>().Subject;
                Texts(trigger.BeforeFlipActions).Should().Equal("stop guiding");
                Texts(trigger.AfterFlipActions).Should().Equal("settle 10 s", "autofocus", "center", "start guiding", "settle 5 s");
                // NINA 3.3.0.1070 saves the runtime parent of the trigger's lists and logs it as unknown when the file opens
                // again; a Programmable Meridian Flip made in NINA does the same.
                errors.Should().OnlyContain(e => e.Contains("Encountered unknown sequence container: NINA.Sequencer.Utility.TriggerRunnerRootContextContainer"));
                toasts.Should().ContainSingle("only the first open converts");
            }
        }

        [Test]
        public void ConvertedJson_HasProgrammableMeridianFlipsShape() {
            var trigger = DiyMeridianFlip("m", "o", true, N("n1", "a"), W("w"), F("f"), N("n2", "b"));

            JObject result = MeridianFlipConversion.Convert(trigger, Path.Combine(folder, "Night.json"));

            using (new AssertionScope()) {
                result.Should().BeSameAs(trigger);
                result.Properties().Select(p => p.Name).Should().Equal("$id", "$type", "BeforeFlipActions", "AfterFlipActions", "IsExpanded", "Parent");
                ((string?)result["$type"]).Should().Be("NINA.Sequencer.Trigger.MeridianFlip.ProgrammableMeridianFlipTrigger, NINA.Sequencer");
                ((string?)result["BeforeFlipActions"]?["$id"]).Should().Be("m-r", "the instructions' own references to their list still resolve");
                ((string?)result["BeforeFlipActions"]?["$type"]).Should().Be(SequentialType);
                string afterId = (string)result["AfterFlipActions"]!["$id"]!;
                ((JArray)result["AfterFlipActions"]!["Items"]!["$values"]!).Select(i => (string?)i["Parent"]?["$ref"]).Should().Equal(afterId);
                result.Descendants().OfType<JObject>().Select(o => (string?)o["$type"]).Should().NotContain(new[] { WaitType, FlipType });
                result.Descendants().OfType<JProperty>().Select(p => p.Name).Should().NotContain(new[] { "TriggerRunner", "FlipStatus", "MinutesAfterMeridian" });
            }
        }

        [Test]
        public void Template_WarnsOncePerSession_SequenceEachTimeItOpens() {
            string template = Path.Combine(folder, "Flip.template.json");
            string sequence = Path.Combine(folder, "Night.json");

            MeridianFlipConversion.Convert(DiyMeridianFlip("m", "o", null), template);
            MeridianFlipConversion.Convert(DiyMeridianFlip("m", "o", null), template);
            MeridianFlipConversion.Convert(DiyMeridianFlip("m", "o", null), sequence);
            MeridianFlipConversion.Convert(DiyMeridianFlip("m", "o", null), sequence);

            toasts.Should().HaveCount(3);
            toasts[0].Should().StartWith("In template \"Flip\", DIY Meridian Flip is now NINA's Programmable Meridian Flip");
            toasts[1].Should().StartWith("In \"Night\", DIY Meridian Flip");
        }
    }
}
