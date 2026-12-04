using FluentAssertions;
using Moq;
using Newtonsoft.Json.Linq;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Expressions;
using NINA.Sequencer.SequenceItem.Utility;
using NINA.Sequencer.Serialization;
using NUnit.Framework;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Sequencer+ 4 has no Template by Reference. When a sequence or a template opens, each reference becomes a NINA
    // Linked Template to the same template file, or a copy of the template where a linked template cannot do what the
    // reference did: a Constant/Variable Container on top (a linked template keeps its variables to itself) or a target
    // container. Templates are found in the folders and named as v3 named them.
    [TestFixture]
    public class TemplateReferenceConversionTests {

        private const string LinkedType = "NINA.Sequencer.Container.LinkedTemplateContainer, NINA.Sequencer";
        private const string SequentialType = "NINA.Sequencer.Container.SequentialContainer, NINA.Sequencer";
        private const string CVType = "NINA.Plugin.SequencerPlus.CVContainer, NINA.Plugin.SequencerPlus";
        private const string AnnotationType = "NINA.Sequencer.SequenceItem.Utility.Annotation, NINA.Sequencer";
        private const string TargetType = "NINA.Sequencer.Container.DeepSkyObjectContainer, NINA.Sequencer";
        private const string Strategy = "NINA.Sequencer.Container.ExecutionStrategy.SequentialStrategy, NINA.Sequencer";
        private const string ConditionList = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.Conditions.ISequenceCondition, NINA.Sequencer]], System.ObjectModel";
        private const string ItemList = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.SequenceItem.ISequenceItem, NINA.Sequencer]], System.ObjectModel";
        private const string TriggerList = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.Trigger.ISequenceTrigger, NINA.Sequencer]], System.ObjectModel";
        private const string Placeholder = "reference to ";

        private string folder = "";
        private string userRoot = "";
        private string defaultRoot = "";
        private readonly List<string> toasts = new List<string>();
        private Func<string> savedUserFolder = null!;
        private Func<string> savedDefaultFolder = null!;
        private Action<string> savedShowWarning = null!;

        [SetUp]
        public void SetUp() {
            folder = Path.Combine(Path.GetTempPath(), "SequencerPlus.Tests", "TemplateByReference-" + Guid.NewGuid().ToString("N"));
            userRoot = Path.Combine(folder, "Templates");
            defaultRoot = Path.Combine(folder, "Examples");
            Directory.CreateDirectory(userRoot);
            Directory.CreateDirectory(defaultRoot);
            savedUserFolder = TemplateReferenceConversion.UserTemplatesFolder;
            savedDefaultFolder = TemplateReferenceConversion.DefaultTemplatesFolder;
            savedShowWarning = TemplateReferenceConversion.ShowWarning;
            TemplateReferenceConversion.UserTemplatesFolder = () => userRoot;
            TemplateReferenceConversion.DefaultTemplatesFolder = () => defaultRoot;
            TemplateReferenceConversion.ShowWarning = toasts.Add;
            TemplateReferenceConversion.ResetForTests();
            toasts.Clear();
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        [TearDown]
        public void TearDown() {
            TemplateReferenceConversion.UserTemplatesFolder = savedUserFolder;
            TemplateReferenceConversion.DefaultTemplatesFolder = savedDefaultFolder;
            TemplateReferenceConversion.ShowWarning = savedShowWarning;
            TemplateReferenceConversion.ResetForTests();
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        private static string Serialize(ISequenceContainer container) =>
            new SequenceJsonConverter(new MockingSequencerFactory()).Serialize(container);

        private static JObject List(string id, string type, params JToken[] values) =>
            new JObject { ["$id"] = id, ["$type"] = type, ["$values"] = new JArray(values) };

        private static JObject Ref(string id) => new JObject { ["$ref"] = id };

        // A Template by Reference as Sequencer+ 3 saved it: an instruction whose content, built from the template, is
        // saved as an empty instruction set.
        private static JObject V3Reference(string name, string id, string parentId) => new JObject {
            ["$id"] = id,
            ["$type"] = TemplateReferenceConversion.ReferenceType,
            ["TemplateName"] = name,
            ["Condition"] = JValue.CreateNull(),
            ["Instructions"] = new JObject {
                ["$id"] = id + "-i",
                ["$type"] = "NINA.Plugin.SequencerPlus.TemplateContainer, NINA.Plugin.SequencerPlus",
                ["Strategy"] = new JObject { ["$type"] = Strategy },
                ["Name"] = JValue.CreateNull(),
                ["Conditions"] = List(id + "-c", ConditionList),
                ["IsExpanded"] = true,
                ["Items"] = List(id + "-l", ItemList),
                ["Triggers"] = List(id + "-t", TriggerList),
                ["Parent"] = JValue.CreateNull(),
                ["ErrorBehavior"] = 0,
                ["Attempts"] = 1
            },
            ["Parent"] = Ref(parentId),
            ["ErrorBehavior"] = 0,
            ["Attempts"] = 1
        };

        // A Template by Reference saved as an instruction set (Powerups 4 files converted on the Options page, Sequencer+ 4
        // development builds), with conditions and triggers of its own.
        private static JObject ContainerReference(string name, string id, string parentId, JObject[] conditions, JObject[] triggers) => new JObject {
            ["$id"] = id,
            ["$type"] = TemplateReferenceConversion.ReferenceType,
            ["TemplateName"] = name,
            ["Strategy"] = new JObject { ["$type"] = Strategy },
            ["Name"] = "Template by Reference",
            ["Conditions"] = List(id + "-c", ConditionList, conditions),
            ["IsExpanded"] = false,
            ["Items"] = List(id + "-l", ItemList),
            ["Triggers"] = List(id + "-t", TriggerList, triggers),
            ["Parent"] = Ref(parentId),
            ["ErrorBehavior"] = 0,
            ["Attempts"] = 7
        };

        private static JObject Loop(string id, string parentId) => new JObject {
            ["$id"] = id,
            ["$type"] = "NINA.Sequencer.Conditions.LoopCondition, NINA.Sequencer",
            ["CompletedIterations"] = 0,
            ["Parent"] = Ref(parentId),
            ["Iterations"] = 3
        };

        private static JObject AutofocusAfterExposures(string id, string parentId) => new JObject {
            ["$id"] = id,
            ["$type"] = "NINA.Sequencer.Trigger.Autofocus.AutofocusAfterExposures, NINA.Sequencer",
            ["Parent"] = Ref(parentId),
            ["AfterExposures"] = 5
        };

        private static SequentialContainer Holding(string name, params ISequenceItem[] items) {
            var set = new SequentialContainer { Name = name };
            foreach (ISequenceItem item in items) set.Add(item);
            return set;
        }

        private static Annotation Note(string text) => new Annotation { Text = text };

        // Stands for a Template by Reference to the named template until the container is saved (WithReferences).
        private static Annotation ReferenceTo(string name) => Note(Placeholder + name);

        private static CVContainer ConstantVariable(string variable, params ISequenceItem[] more) {
            var container = new CVContainer(new Mock<ISequenceMediator>().Object) { Name = "Constant/Variable Container" };
            container.Items.Add(new Variable(variable, "5", container));
            foreach (ISequenceItem item in more) {
                container.Items.Add(item);
                item.AttachNewParent(container);
            }
            return container;
        }

        // NINA's JSON of the container, with each ReferenceTo placeholder replaced by a v3 Template by Reference.
        private static JObject WithReferences(ISequenceContainer container) {
            JObject json = JObject.Parse(Serialize(container));
            foreach (JObject note in json.Descendants().OfType<JObject>()
                    .Where(o => (string?)o["$type"] == AnnotationType && ((string?)o["Text"])?.StartsWith(Placeholder, StringComparison.Ordinal) == true).ToList()) {
                note.Replace(V3Reference(((string)note["Text"]!).Substring(Placeholder.Length), (string)note["$id"]!, (string)note["Parent"]!["$ref"]!));
            }
            return json;
        }

        // A template file as NINA's template list saves it.
        private static string SaveTemplate(string root, string relativePath, ISequenceContainer container) =>
            SaveTemplate(root, relativePath, WithReferences(container).ToString());

        private static string SaveTemplate(string root, string relativePath, string json) {
            string path = Path.Combine(root, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, json);
            return path;
        }

        private static string TargetTemplate(string name) => new JObject {
            ["$id"] = "1",
            ["$type"] = TargetType,
            ["Strategy"] = new JObject { ["$type"] = Strategy },
            ["Name"] = name,
            ["Conditions"] = List("2", ConditionList),
            ["IsExpanded"] = true,
            ["Items"] = List("3", ItemList),
            ["Triggers"] = List("4", TriggerList),
            ["Parent"] = JValue.CreateNull(),
            ["ErrorBehavior"] = 0,
            ["Attempts"] = 1
        }.ToString();

        private static JObject Convert(JObject reference, string? sourcePath) => TemplateReferenceConversion.Convert(reference, sourcePath!);

        private static JArray Values(JToken? node, string list) => node?[list]?["$values"] as JArray ?? new JArray();

        // ── Linked templates ──────────────────────────────────────

        [Test]
        public void ReferenceToAPlainTemplate_BecomesALinkedTemplateToItsFile() {
            SaveTemplate(userRoot, Path.Combine("Deep Sky", "Plain.template.json"), Holding("ignored", Note("content")));
            var reference = V3Reference("Plain", "10", "3");
            reference["ErrorBehavior"] = 2;
            reference["Attempts"] = 3;

            var result = Convert(reference, "C:/Sequences/Night.json");

            result.Should().BeSameAs(reference);
            result.Properties().Select(p => p.Name).Take(2).Should().Equal("$id", "$type");
            ((string?)result["$id"]).Should().Be("10");
            ((string?)result["$type"]).Should().Be(LinkedType);
            ((int?)result["TemplateReference"]?["SourceKind"]).Should().Be((int)TemplateReferenceSourceKind.User);
            ((string?)result["TemplateReference"]?["RelativePath"]).Should().Be("Deep Sky/Plain.template.json");
            ((string?)result["TemplateReference"]?["DisplayName"]).Should().Be("Plain");
            ((string?)result["Name"]).Should().Contain("Plain");
            ((string?)result["Parent"]?["$ref"]).Should().Be("3");
            ((int?)result["ErrorBehavior"]).Should().Be(2);
            ((int?)result["Attempts"]).Should().Be(3);
            result.Property("TemplateName").Should().BeNull();
            result.Property("Instructions").Should().BeNull();
            toasts.Should().BeEmpty();
        }

        [Test]
        public void ReferenceToOneOfNinasExamples_IsLinkedAsADefaultTemplate_ByItsFile() {
            SaveTemplate(defaultRoot, "Example file.template.json", Holding("Example", Note("content")));

            var result = Convert(V3Reference("Example", "10", "3"), null);

            ((string?)result["$type"]).Should().Be(LinkedType);
            ((int?)result["TemplateReference"]?["SourceKind"]).Should().Be((int)TemplateReferenceSourceKind.Default);
            ((string?)result["TemplateReference"]?["RelativePath"]).Should().Be("Example file.template.json");
            ((string?)result["TemplateReference"]?["DisplayName"]).Should().Be("Example");
        }

        // v3 looked in NINA's examples first (TemplateControllerLite.Templates lists them first).
        [Test]
        public void ExampleAndUserTemplateOfTheSameName_TheExampleIsTaken_AsInV3() {
            SaveTemplate(defaultRoot, "Example file.template.json", Holding("Shared", Note("example")));
            SaveTemplate(userRoot, "Shared.template.json", ConstantVariable("v"));

            var result = Convert(V3Reference("Shared", "10", "3"), null);

            ((string?)result["$type"]).Should().Be(LinkedType);
            ((int?)result["TemplateReference"]?["SourceKind"]).Should().Be((int)TemplateReferenceSourceKind.Default);
        }

        [Test]
        public void ReferenceToAMissingTemplate_BecomesALinkedTemplateNinaShowsAsMissing() {
            using var log = new CapturedLog();

            var result = Convert(V3Reference("Gone", "10", "3"), null);

            ((string?)result["$type"]).Should().Be(LinkedType);
            ((int?)result["TemplateReference"]?["SourceKind"]).Should().Be((int)TemplateReferenceSourceKind.User);
            ((string?)result["TemplateReference"]?["RelativePath"]).Should().Be("Gone.template.json");
            ((string?)result["TemplateReference"]?["DisplayName"]).Should().Be("Gone");
            log.Warnings.Should().Contain(w => w.Contains("'Gone' was not found"));
        }

        [Test]
        public void ReferenceWithoutATemplate_BecomesALinkedTemplateWithoutOne() {
            var reference = V3Reference("", "10", "3");
            reference["TemplateName"] = JValue.CreateNull();

            var result = Convert(reference, null);

            ((string?)result["$type"]).Should().Be(LinkedType);
            ((string?)result["TemplateReference"]?["RelativePath"]).Should().BeEmpty();
        }

        // A linked template saves no conditions or triggers: an instruction set holds the reference's own and the
        // linked template, and repeats and reacts as the reference did.
        [Test]
        public void ReferenceWithItsOwnConditionsAndTriggers_BecomesAnInstructionSetAroundTheLinkedTemplate() {
            SaveTemplate(userRoot, "Plain.template.json", Holding("ignored", Note("content")));
            var reference = ContainerReference("Plain", "20", "3", new[] { Loop("21", "20") }, new[] { AutofocusAfterExposures("22", "20") });

            var result = Convert(reference, null);

            result.Properties().Select(p => p.Name).Take(2).Should().Equal("$id", "$type");
            ((string?)result["$id"]).Should().Be("20");
            ((string?)result["$type"]).Should().Be(SequentialType);
            ((string?)result["Parent"]?["$ref"]).Should().Be("3");
            ((int?)result["Attempts"]).Should().Be(7);
            ((bool?)result["IsExpanded"]).Should().BeTrue();
            Values(result, "Conditions").Select(c => (string?)c["$id"]).Should().Equal("21");
            Values(result, "Triggers").Select(t => (string?)t["$id"]).Should().Equal("22");
            var linked = Values(result, "Items").Should().ContainSingle().Subject;
            ((string?)linked["$type"]).Should().Be(LinkedType);
            ((string?)linked["$id"]).Should().StartWith("20-sp");
            ((string?)linked["Parent"]?["$ref"]).Should().Be("20");
            ((int?)linked["Attempts"]).Should().Be(1);
            ((string?)linked["TemplateReference"]?["RelativePath"]).Should().Be("Plain.template.json");
        }

        // ── Copies ────────────────────────────────────────────────

        [Test]
        public void ReferenceToAConstantVariableTemplate_BecomesACopyOfIt() {
            SaveTemplate(userRoot, "CV.template.json", ConstantVariable("tbrVar"));

            var result = Convert(V3Reference("CV", "10", "3"), "C:/Sequences/Night.json");

            result.Properties().Select(p => p.Name).Take(2).Should().Equal("$id", "$type");
            ((string?)result["$type"]).Should().Be(CVType);
            ((string?)result["$id"]).Should().Be("10");
            ((string?)result["Name"]).Should().Be("CV", "NINA names a user template after its file");
            ((string?)result["Parent"]?["$ref"]).Should().Be("3");
            result.Descendants().OfType<JObject>().Should().Contain(o => (string?)o["Identifier"] == "tbrVar");
            var ids = result.DescendantsAndSelf().OfType<JObject>().Select(o => (string?)o["$id"]).OfType<string>().ToList();
            ids.Should().OnlyHaveUniqueItems();
            ids.Skip(1).Should().OnlyContain(id => id.Contains("-sp"), "the template's ids are taken in the sequence");
            var references = result.Descendants().OfType<JObject>().Select(o => (string?)o["$ref"]).OfType<string>().ToList();
            references.Should().Contain("10");
            references.Should().OnlyContain(r => r == "3" || ids.Contains(r));
            toasts.Should().Equal("In \"Night\", the Template by Reference to \"CV\" is now a copy of the template: as a NINA linked template, "
                + "its Constant/Variable Container would keep its variables to itself. Once saved, changes to the template no longer reach it.");
        }

        [Test]
        public void ReferenceToATargetTemplate_BecomesACopyOfIt() {
            SaveTemplate(userRoot, "Andromeda.template.json", TargetTemplate("M 31"));

            var result = Convert(V3Reference("Andromeda", "10", "3"), null);

            ((string?)result["$type"]).Should().Be(TargetType);
            ((string?)result["$id"]).Should().Be("10");
            ((string?)result["Name"]).Should().Be("Andromeda");
            toasts.Should().Equal("The Template by Reference to \"Andromeda\" is now a copy of the template, because NINA has no linked target templates. "
                + "Once saved, changes to the template no longer reach it.");
        }

        [Test]
        public void CopiedReference_KeepsItsOwnErrorHandling() {
            SaveTemplate(userRoot, "CV.template.json", ConstantVariable("v"));
            var reference = V3Reference("CV", "10", "3");
            reference["ErrorBehavior"] = 1;
            reference["Attempts"] = 4;

            var result = Convert(reference, null);

            ((int?)result["ErrorBehavior"]).Should().Be(1);
            ((int?)result["Attempts"]).Should().Be(4);
        }

        [Test]
        public void CopiedReferenceWithItsOwnConditionsAndTriggers_TheCopyTakesThemOn() {
            SaveTemplate(userRoot, "CV.template.json", ConstantVariable("v"));
            var reference = ContainerReference("CV", "20", "3", new[] { Loop("21", "20") }, new[] { AutofocusAfterExposures("22", "20") });

            var result = Convert(reference, null);

            ((string?)result["$type"]).Should().Be(CVType);
            ((string?)result["$id"]).Should().Be("20");
            ((int?)result["Attempts"]).Should().Be(7);
            Values(result, "Conditions").Select(c => (string?)c["$id"]).Should().Equal("21");
            Values(result, "Triggers").Select(t => (string?)t["$id"]).Should().Equal("22");
            Values(result, "Conditions").Select(c => (string?)c["Parent"]?["$ref"]).Should().Equal("20");
        }

        // A template file is read again whenever NINA reloads its templates; a sequence warns on each open, as each
        // open copies the template as it is then.
        [Test]
        public void CopyToast_IsShownOncePerTemplateFile_AndOnEachOpenOfASequence() {
            SaveTemplate(userRoot, "CV.template.json", ConstantVariable("v"));
            string holder = SaveTemplate(userRoot, "Holder.template.json", Holding("Holder", ReferenceTo("CV"), ReferenceTo("CV")));

            Convert(V3Reference("CV", "10", "3"), holder);
            Convert(V3Reference("CV", "11", "3"), holder);
            toasts.Should().ContainSingle().Which.Should().StartWith("In template \"Holder\", the Template by Reference to \"CV\"");

            Convert(V3Reference("CV", "10", "3"), "C:/Sequences/Night.json");
            Convert(V3Reference("CV", "10", "3"), "C:/Sequences/Night.json");
            toasts.Should().HaveCount(3);
        }

        // ── Templates that contain each other ─────────────────────

        [Test]
        public void TemplateReferringToItself_LeavesTheReferenceOutWithANote() {
            string self = SaveTemplate(userRoot, "Self.template.json", Holding("Self", ReferenceTo("Self")));

            var result = Convert(V3Reference("Self", "10", "3"), self);

            ((string?)result["$type"]).Should().Be(AnnotationType);
            ((string?)result["$id"]).Should().Be("10");
            ((string?)result["Parent"]?["$ref"]).Should().Be("3");
            ((string?)result["Text"]).Should().Be("Template by Reference to \"Self\" left out: its templates would contain each other without end.");
        }

        [Test]
        public void TemplatesReferringToEachOther_LeaveTheClosingReferenceOut() {
            string a = SaveTemplate(userRoot, "A.template.json", Holding("A", ReferenceTo("B")));
            SaveTemplate(userRoot, "B.template.json", Holding("B", ReferenceTo("A")));

            ((string?)Convert(V3Reference("B", "10", "3"), a)["$type"]).Should().Be(AnnotationType);
        }

        [Test]
        public void TemplateReferringToATemplateWithReferences_IsNoCycle() {
            string a = SaveTemplate(userRoot, "A.template.json", Holding("A", ReferenceTo("B")));
            SaveTemplate(userRoot, "B.template.json", Holding("B", ReferenceTo("C"), ReferenceTo("C")));
            SaveTemplate(userRoot, "C.template.json", Holding("C", Note("content")));

            ((string?)Convert(V3Reference("B", "10", "3"), a)["$type"]).Should().Be(LinkedType);
        }

        // A reference inside a copy is converted when NINA reaches it; it knows the templates copied around it.
        [Test]
        public void ReferenceInsideACopy_KnowsTheTemplatesAroundIt() {
            SaveTemplate(userRoot, "Loop.template.json", ConstantVariable("v", ReferenceTo("Loop")));

            var copy = Convert(V3Reference("Loop", "10", "3"), "C:/Sequences/Night.json");
            var nested = copy.Descendants().OfType<JObject>().Single(o => (string?)o["$type"] == TemplateReferenceConversion.ReferenceType);
            var result = Convert(nested, "C:/Sequences/Night.json");

            ((string?)result["$type"]).Should().Be(AnnotationType);
            result.Descendants().OfType<JProperty>().Should().NotContain(p => p.Name == "SequencerPlusTemplateChain");
        }

        // ── Through NINA's loader ─────────────────────────────────

        // NINA's JSON of a sequence whose instruction set "Outer" holds the given items, loaded as NINA loads a file,
        // with Sequencer+'s upgrader.
        private static (ISequenceContainer root, SequentialContainer outer, IReadOnlyList<string> errors) Load(string? sourcePath, params ISequenceItem[] items) {
            var sequence = new SequenceRootContainer { Name = "Sequence" };
            sequence.Add(Holding("Outer", items));
            return Load(WithReferences(sequence).ToString(), sourcePath);
        }

        private static (ISequenceContainer root, SequentialContainer outer, IReadOnlyList<string> errors) Load(string json, string? sourcePath) {
            var factory = new MockingSequencerFactory();
            factory.Items.Add(new Variable());
            factory.Upgraders.Add(new SequencerPlusUpgrader { Name = "SequencerPlus", AssemblyName = "NINA.Plugin.SequencerPlus" });
            using var log = new CapturedLog();
            var root = new SequenceJsonConverter(factory).Deserialize(json, sourcePath!);
            var outer = root.Items.OfType<SequentialContainer>().FirstOrDefault(c => c.Name == "Outer");
            return (root, outer!, log.Errors);
        }

        private static string Save(ISequenceContainer root) => new SequenceJsonConverter(new MockingSequencerFactory()).Serialize(root);

        [Test]
        public void SequenceOpened_ConstantVariableCopy_EntersItsVariablesIntoTheInstructionSetAroundIt() {
            SaveTemplate(userRoot, "CV.template.json", ConstantVariable("tbrVar"));

            var (root, outer, errors) = Load(Path.Combine(folder, "Night.json"), Note("before"), ReferenceTo("CV"), Note("after"));

            errors.Should().BeEmpty();
            outer.Items.Select(i => i.GetType().Name).Should().Equal("Annotation", "CVContainer", "Annotation");
            var copy = (CVContainer)outer.Items[1];
            copy.Name.Should().Be("CV");
            copy.Parent.Should().BeSameAs(outer);
            UserSymbol.FindSymbol("tbrVar", outer).Should().NotBeNull("a sibling of the copy sees its variables, as with v3's reference");
            toasts.Should().ContainSingle().Which.Should().StartWith("In \"Night\", the Template by Reference to \"CV\"");
            Save(root).Should().NotContain("TemplateByReference");
        }

        [Test]
        public void SequenceOpened_ReferenceToAPlainTemplate_IsANinaLinkedTemplate() {
            SaveTemplate(userRoot, "Plain.template.json", Holding("ignored", Note("content")));

            var (root, outer, errors) = Load(null, ReferenceTo("Plain"));

            errors.Should().BeEmpty();
            var linked = outer.Items.Should().ContainSingle().Which.Should().BeOfType<LinkedTemplateContainer>().Subject;
            linked.TemplateReference.SourceKind.Should().Be(TemplateReferenceSourceKind.User);
            linked.TemplateReference.RelativePath.Should().Be("Plain.template.json");
            linked.Parent.Should().BeSameAs(outer);
            Save(root).Should().NotContain("TemplateByReference");
            toasts.Should().BeEmpty();
        }

        [Test]
        public void SequenceOpened_ReferenceInsideACopy_IsConvertedToo() {
            SaveTemplate(userRoot, "Plain.template.json", Holding("ignored", Note("content")));
            SaveTemplate(userRoot, "CV.template.json", ConstantVariable("v", ReferenceTo("Plain")));

            var (root, outer, errors) = Load(null, ReferenceTo("CV"));

            errors.Should().BeEmpty();
            var copy = outer.Items.Should().ContainSingle().Which.Should().BeOfType<CVContainer>().Subject;
            copy.Items.OfType<LinkedTemplateContainer>().Should().ContainSingle().Which.TemplateReference.RelativePath.Should().Be("Plain.template.json");
            string saved = Save(root);
            saved.Should().NotContain("TemplateByReference");
            saved.Should().NotContain("SequencerPlusTemplateChain");
        }

        [Test]
        public void TemplateOpened_ReferenceToItself_IsANote() {
            string self = SaveTemplate(userRoot, "Self.template.json", Holding("Self", Note("first"), ReferenceTo("Self")));

            var factory = new MockingSequencerFactory();
            factory.Upgraders.Add(new SequencerPlusUpgrader { Name = "SequencerPlus", AssemblyName = "NINA.Plugin.SequencerPlus" });
            using var log = new CapturedLog();
            var template = new SequenceJsonConverter(factory).DeserializeFromFile(self);

            log.Errors.Should().BeEmpty();
            template.Items.Should().HaveCount(2);
            template.Items[1].Should().BeOfType<Annotation>().Which.Text.Should().Contain("left out");
        }
    }
}
