using FluentAssertions;
using FluentAssertions.Execution;
using Newtonsoft.Json.Linq;
using NINA.Core.Locale;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Expressions;
using NINA.Sequencer.SequenceItem.Utility;
using NINA.Sequencer.Serialization;
using NINA.Sequencer.Trigger.SafetyMonitor;
using NUnit.Framework;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Sequencer+ 4 keeps When Becomes Unsafe where the sequence uses SAFE, which NINA's Trigger On Unsafe ignores: the
    // sequence or a template it references defines or sets SAFE. Anywhere else it becomes Trigger On Unsafe when a sequence
    // or a template opens, its instructions split at their first Wait Until Safe.
    [TestFixture]
    public class WhenUnsafeConversionTests {

        private const string TriggerOnUnsafeType = "NINA.Sequencer.Trigger.SafetyMonitor.TriggerOnUnsafe, NINA.Sequencer";
        private const string IfContainerType = "NINA.Plugin.SequencerPlus.IfContainer, NINA.Plugin.SequencerPlus";
        private const string SequentialType = "NINA.Sequencer.Container.SequentialContainer, NINA.Sequencer";
        private const string RootType = "NINA.Sequencer.Container.SequenceRootContainer, NINA.Sequencer";
        private const string Strategy = "NINA.Sequencer.Container.ExecutionStrategy.SequentialStrategy, NINA.Sequencer";
        private const string AnnotationType = "NINA.Sequencer.SequenceItem.Utility.Annotation, NINA.Sequencer";
        private const string NinaWaitUntilSafeType = "NINA.Sequencer.SequenceItem.SafetyMonitor.WaitUntilSafe, NINA.Sequencer";
        private const string PlusWaitUntilSafeType = "NINA.Plugin.SequencerPlus.WaitUntilSafe, NINA.Plugin.SequencerPlus";
        private const string LinkedType = "NINA.Sequencer.Container.LinkedTemplateContainer, NINA.Sequencer";
        private const string ConditionList = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.Conditions.ISequenceCondition, NINA.Sequencer]], System.ObjectModel";
        private const string ItemList = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.SequenceItem.ISequenceItem, NINA.Sequencer]], System.ObjectModel";
        private const string TriggerList = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.Trigger.ISequenceTrigger, NINA.Sequencer]], System.ObjectModel";

        private string folder = "";
        private string userRoot = "";
        private string defaultRoot = "";
        private readonly List<string> toasts = new List<string>();
        private Func<string> savedUserFolder = null!;
        private Func<string> savedDefaultFolder = null!;
        private Action<string> savedTemplateWarning = null!;
        private Action<string> savedWarning = null!;

        [SetUp]
        public void SetUp() {
            folder = Path.Combine(Path.GetTempPath(), "SequencerPlus.Tests", "WhenUnsafe-" + Guid.NewGuid().ToString("N"));
            userRoot = Path.Combine(folder, "Templates");
            defaultRoot = Path.Combine(folder, "Examples");
            Directory.CreateDirectory(userRoot);
            Directory.CreateDirectory(defaultRoot);
            savedUserFolder = TemplateReferenceConversion.UserTemplatesFolder;
            savedDefaultFolder = TemplateReferenceConversion.DefaultTemplatesFolder;
            savedTemplateWarning = TemplateReferenceConversion.ShowWarning;
            savedWarning = WhenUnsafeConversion.ShowWarning;
            TemplateReferenceConversion.UserTemplatesFolder = () => userRoot;
            TemplateReferenceConversion.DefaultTemplatesFolder = () => defaultRoot;
            TemplateReferenceConversion.ShowWarning = _ => { };
            WhenUnsafeConversion.ShowWarning = toasts.Add;
            TemplateReferenceConversion.ResetForTests();
            WhenUnsafeConversion.ResetForTests();
            toasts.Clear();
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        [TearDown]
        public void TearDown() {
            TemplateReferenceConversion.UserTemplatesFolder = savedUserFolder;
            TemplateReferenceConversion.DefaultTemplatesFolder = savedDefaultFolder;
            TemplateReferenceConversion.ShowWarning = savedTemplateWarning;
            WhenUnsafeConversion.ShowWarning = savedWarning;
            TemplateReferenceConversion.ResetForTests();
            WhenUnsafeConversion.ResetForTests();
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

        private static JObject Item(string id, string parentId, string type) => new JObject {
            ["$id"] = id,
            ["$type"] = type,
            ["Parent"] = Ref(parentId),
            ["ErrorBehavior"] = 0,
            ["Attempts"] = 1
        };

        // When Becomes Unsafe as Sequencer+ 3 and 4 save it: its instructions in an If container (id "<id>-i");
        // Sequencer+ 4 saves IsExpanded too.
        private static JObject When(string id, string parentId, bool interrupt, bool? isExpanded, params Func<string, JObject>[] items) {
            string list = id + "-i";
            var when = new JObject { ["$id"] = id, ["$type"] = WhenUnsafeConversion.WhenUnsafeType };
            when["Instructions"] = new JObject {
                ["$id"] = list,
                ["$type"] = IfContainerType,
                ["Strategy"] = new JObject { ["$type"] = Strategy },
                ["Name"] = "When Becomes Unsafe",
                ["Conditions"] = List(id + "-c", ConditionList),
                ["IsExpanded"] = true,
                ["Items"] = List(id + "-l", ItemList, items.Select(make => (JToken)make(list)).ToArray()),
                ["Triggers"] = List(id + "-t", TriggerList),
                ["Parent"] = Ref(parentId),
                ["ErrorBehavior"] = 0,
                ["Attempts"] = 1
            };
            if (isExpanded != null) when["IsExpanded"] = isExpanded.Value;
            when["Interrupt"] = interrupt;
            when["Parent"] = Ref(parentId);
            when["TriggerRunner"] = new JObject {
                ["$id"] = id + "-r",
                ["$type"] = SequentialType,
                ["Strategy"] = new JObject { ["$type"] = Strategy },
                ["Name"] = JValue.CreateNull(),
                ["Conditions"] = List(id + "-rc", ConditionList),
                ["IsExpanded"] = true,
                ["Items"] = List(id + "-rl", ItemList),
                ["Triggers"] = List(id + "-rt", TriggerList),
                ["Parent"] = JValue.CreateNull(),
                ["ErrorBehavior"] = 0,
                ["Attempts"] = 1
            };
            return when;
        }

        private static JObject SimpleWhen() => When("w", "o", true, null, p => Note("n1", p, "park"));

        // A sequence file whose instruction set "Outer" holds the items and the triggers made for it (given Outer's id).
        private string WriteSequence(string fileName, Func<string, JObject[]> triggers, params ISequenceItem[] items) {
            var root = new SequenceRootContainer { Name = "Sequence" };
            var outer = new SequentialContainer { Name = "Outer" };
            foreach (ISequenceItem item in items) {
                outer.Items.Add(item);
                item.AttachNewParent(outer);
            }
            root.Add(outer);
            JObject json = JObject.Parse(new SequenceJsonConverter(new MockingSequencerFactory()).Serialize(root));
            JObject outerJson = json.Descendants().OfType<JObject>().Single(o => o["Name"]?.Type == JTokenType.String && (string)o["Name"]! == "Outer");
            var values = (JArray)outerJson["Triggers"]!["$values"]!;
            foreach (JObject trigger in triggers((string)outerJson["$id"]!)) values.Add(trigger);
            return WriteFile(Path.Combine(folder, fileName), json.ToString());
        }

        private static string WriteFile(string path, string json) {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, json);
            return path;
        }

        // A file for the SAFE check only: an instruction set holding the given objects.
        private static string Holding(params JObject[] objects) => new JObject {
            ["$id"] = "1",
            ["$type"] = SequentialType,
            ["Strategy"] = new JObject { ["$type"] = Strategy },
            ["Name"] = "Holder",
            ["Conditions"] = List("2", ConditionList),
            ["IsExpanded"] = true,
            ["Items"] = List("3", ItemList, objects),
            ["Triggers"] = List("4", TriggerList),
            ["Parent"] = JValue.CreateNull(),
            ["ErrorBehavior"] = 0,
            ["Attempts"] = 1
        }.ToString();

        private static JObject V3DefineGlobalVariable(string name) => new JObject {
            ["$id"] = "10",
            ["$type"] = "NINA.Plugin.SequencerPlus.SetGlobalVariable, NINA.Plugin.SequencerPlus",
            ["OriginalDefinition"] = "true",
            ["Variable"] = JValue.CreateNull(),
            ["OValueExpr"] = JValue.CreateNull(),
            ["Identifier"] = name,
            ["Definition"] = "0",
            ["Parent"] = Ref("1")
        };

        private static JObject SetVariable(string name, string value) => new JObject {
            ["$id"] = "11",
            ["$type"] = "NINA.Sequencer.SequenceItem.Expressions.ResetVariable, NINA.Sequencer",
            ["Expr"] = new JObject { ["$type"] = "NINA.Sequencer.Logic.Expression, NINA.Sequencer", ["Definition"] = value },
            ["Variable"] = name,
            ["Parent"] = Ref("1")
        };

        private static JObject ReferenceTo(string template) => new JObject {
            ["$id"] = "12",
            ["$type"] = TemplateReferenceConversion.ReferenceType,
            ["TemplateName"] = template,
            ["Parent"] = Ref("1")
        };

        private static JObject LinkedTo(int sourceKind, string relativePath) => new JObject {
            ["$id"] = "13",
            ["$type"] = LinkedType,
            ["TemplateReference"] = new JObject { ["SourceKind"] = sourceKind, ["RelativePath"] = relativePath, ["DisplayName"] = "linked" },
            ["Parent"] = Ref("1")
        };

        private static (SequentialContainer outer, ISequenceContainer root, IReadOnlyList<string> errors) Open(string path) {
            var factory = new MockingSequencerFactory();
            factory.Items.Add(new Variable());
            factory.Upgraders.Add(new SequencerPlusUpgrader { Name = "SequencerPlus", AssemblyName = "NINA.Plugin.SequencerPlus" });
            using var log = new CapturedLog();
            var root = new SequenceJsonConverter(factory).DeserializeFromFile(path);
            return (root.Items.OfType<SequentialContainer>().Single(c => c.Name == "Outer"), root, log.Errors);
        }

        private static IEnumerable<string> Texts(ISequenceContainer container) => container.Items.OfType<Annotation>().Select(a => a.Text);

        // ── Through NINA's loader ─────────────────────────────────

        [Test]
        public void SequenceWithoutSafe_BecomesTriggerOnUnsafe_SplitAtItsWaitUntilSafe() {
            string path = WriteSequence("Night.json", outer => new[] {
                When("w", outer, true, null, p => Note("n1", p, "park"), p => Note("n2", p, "close"), p => Item("ws", p, NinaWaitUntilSafeType),
                    p => Note("n3", p, "open"), p => Note("n4", p, "resume"))
            });

            var (outer, _, errors) = Open(path);

            using (new AssertionScope()) {
                errors.Should().BeEmpty();
                var trigger = outer.Triggers.Should().ContainSingle().Which.Should().BeOfType<TriggerOnUnsafe>().Subject;
                Texts(trigger.BeforeWaitForSafe).Should().Equal("park", "close");
                Texts(trigger.AfterWaitForSafe).Should().Equal("open", "resume");
                trigger.BeforeWaitForSafe.Items.Should().OnlyContain(i => ReferenceEquals(i.Parent, trigger.BeforeWaitForSafe));
                trigger.AfterWaitForSafe.Items.Should().OnlyContain(i => ReferenceEquals(i.Parent, trigger.AfterWaitForSafe));
                trigger.BeforeWaitForSafe.Name.Should().Be(Loc.Instance["Lbl_SequenceTrigger_TriggerOnUnsafe_BeforeWaitingUntilSafe_Description"]);
                trigger.AfterWaitForSafe.Name.Should().Be(Loc.Instance["Lbl_SequenceTrigger_TriggerOnUnsafe_AfterWaitingUntilSafe_Description"]);
                trigger.Parent.Should().BeSameAs(outer);
                toasts.Should().ContainSingle().Which.Should().Be("In \"Night\", When Becomes Unsafe is now NINA's Trigger On Unsafe, as SAFE is not used. "
                    + "It always interrupts, runs its instructions once and then waits until safe, and its instructions see only global variables.");
            }
        }

        [Test]
        public void SequencerPlusWaitUntilSafe_SplitsTheListToo() {
            string path = WriteSequence("Night.json", outer => new[] {
                When("w", outer, true, null, p => Note("n1", p, "park"), p => Item("ws", p, PlusWaitUntilSafeType), p => Note("n2", p, "open"))
            });

            var (outer, _, errors) = Open(path);

            errors.Should().BeEmpty();
            var trigger = outer.Triggers.Should().ContainSingle().Which.Should().BeOfType<TriggerOnUnsafe>().Subject;
            Texts(trigger.BeforeWaitForSafe).Should().Equal("park");
            Texts(trigger.AfterWaitForSafe).Should().Equal("open");
        }

        [Test]
        public void ListWithoutAWaitUntilSafe_RunsWholeBeforeWaitingUntilSafe() {
            string path = WriteSequence("Night.json", outer => new[] {
                When("w", outer, true, null, p => Note("n1", p, "park"), p => Note("n2", p, "close"))
            });

            var (outer, _, errors) = Open(path);

            errors.Should().BeEmpty();
            var trigger = outer.Triggers.Should().ContainSingle().Which.Should().BeOfType<TriggerOnUnsafe>().Subject;
            Texts(trigger.BeforeWaitForSafe).Should().Equal("park", "close");
            trigger.AfterWaitForSafe.Items.Should().BeEmpty();
        }

        [Test]
        public void OnlyTheFirstWaitUntilSafeSplitsTheList() {
            string path = WriteSequence("Night.json", outer => new[] {
                When("w", outer, true, null, p => Note("n1", p, "park"), p => Item("ws1", p, NinaWaitUntilSafeType), p => Note("n2", p, "open"),
                    p => Item("ws2", p, PlusWaitUntilSafeType))
            });

            var (outer, _, errors) = Open(path);

            errors.Should().BeEmpty();
            var trigger = outer.Triggers.Should().ContainSingle().Which.Should().BeOfType<TriggerOnUnsafe>().Subject;
            Texts(trigger.BeforeWaitForSafe).Should().Equal("park");
            trigger.AfterWaitForSafe.Items.Select(i => i.GetType()).Should().Equal(typeof(Annotation), typeof(NINA.Plugin.SequencerPlus.WaitUntilSafe));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SequencerPlus4OpenOrClosedState_IsKept(bool isExpanded) {
            string path = WriteSequence("Night.json", outer => new[] { When("w", outer, true, isExpanded, p => Note("n1", p, "park")) });

            var (outer, _, _) = Open(path);

            outer.Triggers.Should().ContainSingle().Which.Should().BeOfType<TriggerOnUnsafe>().Which.IsExpanded.Should().Be(isExpanded);
        }

        [Test]
        public void WithoutInterrupt_IsConvertedToo_AndLogged() {
            string path = WriteFile(Path.Combine(folder, "Night.json"), Holding());
            using var log = new CapturedLog();

            WhenUnsafeConversion.Convert(When("w", "o", false, null, p => Note("n1", p, "park")), path).Should().NotBeNull();

            log.Infos.Should().Contain(i => i.Contains("it did not interrupt, Trigger On Unsafe always does"));
        }

        [Test]
        public void SequenceDefiningSafe_KeepsWhenBecomesUnsafe() {
            string path = WriteSequence("Night.json", outer => new[] { When("w", outer, true, null, p => Note("n1", p, "park")) },
                new Variable("SAFE", "1", null));

            var (outer, _, errors) = Open(path);

            errors.Should().BeEmpty();
            outer.Triggers.Should().ContainSingle().Which.Should().BeOfType<WhenUnsafe>();
            toasts.Should().BeEmpty();
        }

        [Test]
        public void ConvertedSequence_SavedAndOpenedAgain_StaysTriggerOnUnsafe() {
            string path = WriteSequence("Night.json", outer => new[] {
                When("w", outer, true, false, p => Note("n1", p, "park"), p => Item("ws", p, NinaWaitUntilSafeType), p => Note("n2", p, "open"))
            });
            var (_, root, _) = Open(path);
            string again = WriteFile(Path.Combine(folder, "Night saved.json"), new SequenceJsonConverter(new MockingSequencerFactory()).Serialize(root));

            var (outer, _, errors) = Open(again);

            using (new AssertionScope()) {
                var trigger = outer.Triggers.Should().ContainSingle().Which.Should().BeOfType<TriggerOnUnsafe>().Subject;
                Texts(trigger.BeforeWaitForSafe).Should().Equal("park");
                Texts(trigger.AfterWaitForSafe).Should().Equal("open");
                trigger.IsExpanded.Should().BeFalse();
                // NINA 3.3.0.1070 saves the runtime parent of Trigger On Unsafe's instruction lists and logs it as unknown
                // when the file opens again; a Trigger On Unsafe made in NINA does the same.
                errors.Should().OnlyContain(e => e.Contains("Encountered unknown sequence container: NINA.Sequencer.Utility.TriggerRunnerRootContextContainer"));
                toasts.Should().ContainSingle("only the first open converts");
            }
        }

        // ── The converted JSON ────────────────────────────────────

        [Test]
        public void ConvertedJson_HasTriggerOnUnsafesShape() {
            string path = WriteFile(Path.Combine(folder, "Night.json"), Holding());
            var when = When("w", "o", true, true, p => Note("n1", p, "park"), p => Item("ws", p, NinaWaitUntilSafeType), p => Note("n2", p, "open"));

            JObject result = WhenUnsafeConversion.Convert(when, path);

            using (new AssertionScope()) {
                result.Should().BeSameAs(when);
                result.Properties().Select(p => p.Name).Should().Equal("$id", "$type", "BeforeWaitForSafe", "AfterWaitForSafe", "IsExpanded", "Parent");
                ((string?)result["$id"]).Should().Be("w");
                ((string?)result["$type"]).Should().Be(TriggerOnUnsafeType);
                ((string?)result["Parent"]?["$ref"]).Should().Be("o");
                ((string?)result["BeforeWaitForSafe"]?["$id"]).Should().Be("w-i", "the instructions' own references to their list still resolve");
                ((string?)result["BeforeWaitForSafe"]?["$type"]).Should().Be(SequentialType);
                result["BeforeWaitForSafe"]?["Parent"]?.Type.Should().Be(JTokenType.Null);
                string afterId = (string)result["AfterWaitForSafe"]!["$id"]!;
                ((JArray)result["AfterWaitForSafe"]!["Items"]!["$values"]!).Select(i => (string?)i["Parent"]?["$ref"]).Should().Equal(afterId);
                result.Descendants().OfType<JProperty>().Select(p => p.Name).Should().NotContain(new[] { "Instructions", "Interrupt" });
            }
        }

        // ── Saved after it fired (issue #8) ───────────────────────
        // Once Sequencer+ 3's When Becomes Unsafe has fired, its runner is its instruction list: a file saved after
        // that holds the list in full in one place and a reference to it in the other.

        private static JObject FiredWhen(bool listInRunner) {
            JObject when = When("w", "o", true, null, p => Note("n1", p, "park"), p => Item("ws", p, NinaWaitUntilSafeType), p => Note("n2", p, "open"));
            if (!listInRunner) {
                when["TriggerRunner"] = Ref("w-i");
                return when;
            }
            JObject list = (JObject)when["Instructions"]!;
            var fired = new JObject { ["$id"] = "w", ["$type"] = WhenUnsafeConversion.WhenUnsafeType, ["TriggerRunner"] = list.DeepClone() };
            fired["Instructions"] = Ref("w-i");
            fired["Interrupt"] = true;
            fired["Parent"] = Ref("o");
            return fired;
        }

        [TestCase(false, TestName = "FiredBeforeSaving_RunnerRefersToTheList_IsLeftOut")]
        [TestCase(true, TestName = "FiredBeforeSaving_ListInTheRunner_BecomesBeforeWaitingUntilSafe")]
        public void FiredBeforeSaving_ConvertedWithoutRunner(bool listInRunner) {
            string path = WriteFile(Path.Combine(folder, "Night.json"), Holding());

            JObject result = WhenUnsafeConversion.Convert(FiredWhen(listInRunner), path)!;

            using (new AssertionScope()) {
                result.Properties().Select(p => p.Name).Should().NotContain("TriggerRunner");
                JObject before = (JObject)result["BeforeWaitForSafe"]!;
                ((string?)before["$id"]).Should().Be("w-i");
                ((JArray)before["Items"]!["$values"]!).Select(i => (string?)i["Text"]).Should().Equal("park");
                ((JArray)result["AfterWaitForSafe"]!["Items"]!["$values"]!).Select(i => (string?)i["Text"]).Should().Equal("open");
                result.Descendants().OfType<JObject>().Where(o => (string?)o["$ref"] == "w-i")
                    .Should().OnlyContain(o => o.Ancestors().Contains(before), "nothing outside the Before list refers to it");
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FiredBeforeSaving_OpensWithARunnerOfItsOwn(bool listInRunner) {
            string path = WriteSequence("Night.json", outer => {
                JObject when = FiredWhen(listInRunner);
                when["Parent"] = Ref(outer);
                ((JObject)(when["Instructions"]!["$ref"] == null ? when["Instructions"]! : when["TriggerRunner"]!))["Parent"] = Ref(outer);
                return new[] { when };
            });

            var (outer, _, errors) = Open(path);

            using (new AssertionScope()) {
                errors.Should().BeEmpty();
                var trigger = outer.Triggers.Should().ContainSingle().Which.Should().BeOfType<TriggerOnUnsafe>().Subject;
                Texts(trigger.BeforeWaitForSafe).Should().Equal("park");
                Texts(trigger.AfterWaitForSafe).Should().Equal("open");
                trigger.TriggerRunner.Should().NotBeSameAs(trigger.BeforeWaitForSafe).And.NotBeSameAs(trigger.AfterWaitForSafe);
            }
        }

        // ── Where SAFE is used ────────────────────────────────────

        [Test]
        public void SequenceDefiningSafe_AsSequencerPlus3Did_KeepsIt() {
            string path = WriteFile(Path.Combine(folder, "Night.json"), Holding(V3DefineGlobalVariable("SAFE")));

            WhenUnsafeConversion.Convert(SimpleWhen(), path).Should().BeNull();
            toasts.Should().BeEmpty();
        }

        [Test]
        public void SequenceSettingSafe_KeepsIt() {
            string path = WriteFile(Path.Combine(folder, "Night.json"), Holding(SetVariable("SAFE", "0")));

            WhenUnsafeConversion.Convert(SimpleWhen(), path).Should().BeNull();
        }

        [Test]
        public void SafeDefinedInATemplateByReference_KeepsIt() {
            WriteFile(Path.Combine(userRoot, "Status", "Status variables.template.json"), Holding(V3DefineGlobalVariable("SAFE")));
            string path = WriteFile(Path.Combine(folder, "Night.json"), Holding(ReferenceTo("Status variables")));

            WhenUnsafeConversion.Convert(SimpleWhen(), path).Should().BeNull();
        }

        [Test]
        public void SafeSetInATemplateOfATemplate_KeepsIt() {
            WriteFile(Path.Combine(userRoot, "Inner.template.json"), Holding(SetVariable("SAFE", "1")));
            WriteFile(Path.Combine(userRoot, "Outer.template.json"), Holding(ReferenceTo("Inner")));
            string path = WriteFile(Path.Combine(folder, "Night.json"), Holding(ReferenceTo("Outer")));

            WhenUnsafeConversion.Convert(SimpleWhen(), path).Should().BeNull();
        }

        [TestCase("NINA.Plugin.SequencerPlus.CallFunction, NINA.Plugin.SequencerPlus")]
        [TestCase("NINA.Plugin.SequencerPlus.Call, NINA.Plugin.SequencerPlus")]
        public void SafeSetInAFunctionTemplate_KeepsIt(string callType) {
            WriteFile(Path.Combine(userRoot, "Functions", "Check weather.template.json"), Holding(SetVariable("SAFE", "1")));
            var call = new JObject { ["$id"] = "14", ["$type"] = callType, ["TemplateName"] = "Check weather", ["Parent"] = Ref("1") };
            string path = WriteFile(Path.Combine(folder, "Night.json"), Holding(call));

            WhenUnsafeConversion.Convert(SimpleWhen(), path).Should().BeNull();
        }

        [TestCase(1, "user")]
        [TestCase(0, "default")]
        public void SafeDefinedInALinkedTemplate_KeepsIt(int sourceKind, string root) {
            WriteFile(Path.Combine(root == "user" ? userRoot : defaultRoot, "Vars", "Status.template.json"), Holding(V3DefineGlobalVariable("SAFE")));
            string path = WriteFile(Path.Combine(folder, "Night.json"), Holding(LinkedTo(sourceKind, "Vars/Status.template.json")));

            WhenUnsafeConversion.Convert(SimpleWhen(), path).Should().BeNull();
        }

        [Test]
        public void SafeAsAGlobalVariableOfTheProfile_StillConverts() {
            // The safety check never reads a Profile Global Variable, as Sequencer+ 3's never read the options page's Global
            // Constants: one named SAFE does not keep When Becomes Unsafe. A plugin made without its constructor holds it.
            string path = WriteFile(Path.Combine(folder, "Night.json"), Holding());
            var plugin = (SequencerPlusPlugin)RuntimeHelpers.GetUninitializedObject(typeof(SequencerPlusPlugin));
            typeof(SequencerPlusPlugin).GetField("<ProfileGlobalVariables>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(plugin, new ObservableCollection<ProfileVariable> { new ProfileVariable { Name = "SAFE", Value = "1" } });
            PropertyInfo current = typeof(SequencerPlusPlugin).GetProperty(nameof(SequencerPlusPlugin.Plugin))!;
            object? saved = current.GetValue(null);
            current.SetValue(null, plugin);
            try {
                plugin.ProfileGlobalVariableExists("SAFE").Should().BeTrue();

                WhenUnsafeConversion.Convert(SimpleWhen(), path).Should().NotBeNull();
            } finally {
                current.SetValue(null, saved);
            }
        }

        [TestCase(null)]
        [TestCase("missing")]
        public void WithoutTheFileItWasOpenedFrom_KeepsIt(string? file) {
            WhenUnsafeConversion.Convert(SimpleWhen(), file == null ? null! : Path.Combine(folder, file + ".json")).Should().BeNull();
        }

        [Test]
        public void SafeOnlyRead_OrOtherVariables_StillConverts() {
            string path = WriteFile(Path.Combine(folder, "Night.json"), Holding(SetVariable("wasSafe", "SAFE"), V3DefineGlobalVariable("safe"), SetVariable("SAFE2", "1")));

            WhenUnsafeConversion.Convert(SimpleWhen(), path).Should().NotBeNull();
        }

        [Test]
        public void TemplateWithoutSafe_IsConverted_AndWarnsOncePerSession() {
            string path = WriteFile(Path.Combine(userRoot, "Shutdown.template.json"), Holding());

            WhenUnsafeConversion.Convert(SimpleWhen(), path).Should().NotBeNull();
            WhenUnsafeConversion.Convert(SimpleWhen(), path).Should().NotBeNull();

            toasts.Should().ContainSingle().Which.Should().StartWith("In template \"Shutdown\", When Becomes Unsafe is now NINA's Trigger On Unsafe");
        }

        [Test]
        public void SequenceWithoutSafe_WarnsEachTimeItOpens() {
            string path = WriteFile(Path.Combine(folder, "Night.json"), Holding());

            WhenUnsafeConversion.Convert(SimpleWhen(), path);
            WhenUnsafeConversion.Convert(SimpleWhen(), path);

            toasts.Should().HaveCount(2);
        }

        [Test]
        public void FileChangedToSetSafe_IsReadAgain() {
            string path = WriteFile(Path.Combine(folder, "Night.json"), Holding());
            WhenUnsafeConversion.Convert(SimpleWhen(), path).Should().NotBeNull();

            WriteFile(path, Holding(SetVariable("SAFE", "1"), Note("n9", "1", "the file is longer now")));

            WhenUnsafeConversion.Convert(SimpleWhen(), path).Should().BeNull();
        }
    }
}
