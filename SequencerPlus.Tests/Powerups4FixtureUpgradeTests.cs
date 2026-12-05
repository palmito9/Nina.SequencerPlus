using FluentAssertions;
using FluentAssertions.Execution;
using Newtonsoft.Json.Linq;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Logic;
using NINA.Sequencer.Serialization;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;

namespace NINA.Plugin.SequencerPlus.Tests {

    // A Sequencer Powerups 4 file converted by the Options page ("Powerups ⟹ Sequencer+") must load with its content where
    // Sequencer+ 4 keeps it.  The fixture was saved by NINA's serializer from Powerups 4.0.0.128's own classes: one of each
    // of its 38 sequence entities, each in a Sequential Instruction Set named "PU4 <type>", with a marker in every saved
    // setting ("pu4_<property>"), an Annotation in every list it saves ("pu4child <type>.<list>") and, on containers, a
    // Loop condition and an Autofocus After Exposures trigger with marked expressions ("pu4cond_<type>", "pu4trig_<type>");
    // and three variants, "PU4 <type> (...)": If-Then-Else branches with conditions and triggers of their own, a Once Safe
    // holding instructions only, and a DIY Trigger wrapping a trigger dropped in with Powerups 4's own command.  Each test
    // converts it as the Options page does, loads it through NINA's converter with Sequencer+'s upgrader, saves it again as
    // NINA does and looks where each marker is.
    [TestFixture]
    public class Powerups4FixtureUpgradeTests {

        private const string Fixture = "Powerups 4 catalogue (Powerups 4.0.0.128).json";
        private const string Annotation = "NINA.Sequencer.SequenceItem.Utility.Annotation, NINA.Sequencer";

        private static readonly FieldInfo AppInstance = typeof(Application).GetField("_appInstance", BindingFlags.Static | BindingFlags.NonPublic)!;
        private static readonly FieldInfo AppCreated = typeof(Application).GetField("_appCreatedInThisAppDomain", BindingFlags.Static | BindingFlags.NonPublic)!;

        private bool createdApplication;
        private IProfileService? savedProfileService;

        // Autofocus and Interrupt Trigger read icons from Application.Current when they are built, as in V3FixtureUpgradeTests.
        [OneTimeSetUp]
        public void ProvideApplicationAndProfile() {
            var thread = new Thread(() => {
                if (Application.Current == null) {
                    AppCreated.SetValue(null, false);
                    _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    createdApplication = true;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            savedProfileService = SequencerPlusPlugin.ProfileService;
        }

        [OneTimeTearDown]
        public void RestoreApplicationAndProfile() {
            SequencerPlusPlugin.ProfileService = savedProfileService!;
            if (!createdApplication) return;
            AppInstance.SetValue(null, null);
            AppCreated.SetValue(null, false);
        }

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

        private sealed class Loaded {
            public required JObject Converted { get; init; }
            public required JObject Saved { get; init; }
            public required IReadOnlyList<string> Errors { get; init; }
            public required IReadOnlyList<string> Warnings { get; init; }
        }

        // The catalogue with only the given instruction sets in its target area (all of them when none is given), so that a
        // test depends on no other type's mapping.
        private static Loaded Load(params string[] holders) {
            string powerups = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Conversion", Fixture));
            if (holders.Length > 0) {
                var catalogue = JObject.Parse(powerups);
                JArray sets = Values(Values(catalogue, "Items").OfType<JObject>()
                    .Single(area => ((string?)area["$type"])?.StartsWith("NINA.Sequencer.Container.TargetAreaContainer,", StringComparison.Ordinal) == true), "Items");
                foreach (JToken set in sets.Where(s => !holders.Contains((string?)s["Name"])).ToList()) set.Remove();
                sets.Should().HaveCount(holders.Length, "the catalogue holds each of " + string.Join(", ", holders));
                powerups = catalogue.ToString();
            }
            string converted = SequenceConversion.Convert(powerups, SequenceConversion.Direction.ToSequencerPlus);
            var factory = new MockingSequencerFactory();
            factory.Upgraders.Add(new SequencerPlusUpgrader { Name = "SequencerPlus", AssemblyName = "NINA.Plugin.SequencerPlus" });
            SequencerPlusPlugin.ProfileService = factory.Service<IProfileService>();
            var converter = new SequenceJsonConverter(factory);
            using var log = new CapturedLog();
            var root = converter.Deserialize(converted);
            return new Loaded {
                Converted = JObject.Parse(converted),
                Saved = JObject.Parse(converter.Serialize(root)),
                Errors = log.Errors,
                Warnings = log.Warnings
            };
        }

        // The entity a "PU4 ..." instruction set holds: its first instruction, condition or trigger.
        private static JObject Entity(JObject root, string holder) {
            JObject set = root.Descendants().OfType<JObject>()
                .Single(o => o["Name"]?.Type == JTokenType.String && (string)o["Name"]! == holder);
            foreach (string list in new[] { "Items", "Conditions", "Triggers" }) {
                if (set[list]?["$values"] is JArray values && values.Count > 0) return (JObject)values[0];
            }
            throw new AssertionException("no entity in " + holder);
        }

        // An array's name is kept in braces (Powerups 4 evaluated it): {pu4_NameExprDefinition} holds that marker.
        private static IEnumerable<string> Markers(JContainer node) =>
            node.Descendants().OfType<JValue>().Where(v => v.Type == JTokenType.String).Select(v => Unbraced((string)v!))
                .Where(text => text.StartsWith("pu4", StringComparison.Ordinal)).Distinct();

        private static string Unbraced(string text) =>
            text.Length > 2 && text[0] == '{' && text[text.Length - 1] == '}' ? text.Substring(1, text.Length - 2) : text;

        private static JArray Values(JToken? node, string list) => node?[list]?["$values"] as JArray ?? new JArray();

        private static IEnumerable<string> Texts(JToken? node, string list) =>
            Values(node, list).OfType<JObject>().Where(o => (string?)o["$type"] == Annotation).Select(o => (string)o["Text"]!);

        private static string? Definition(JToken? expression) => (string?)expression?["Definition"];

        private static string ShortType(JToken? entity) => Regex.Match((string?)entity?["$type"] ?? "", @"\.(\w+),").Groups[1].Value;

        [Test]
        public void IfThenElseKeepsItsConditionAndBothBranches() {
            var loaded = Load("PU4 IfThenElse");
            var saved = Entity(loaded.Saved, "PU4 IfThenElse");

            using (new AssertionScope()) {
                ShortType(saved).Should().Be("IfThenElse");
                Definition(saved["PredicateExpression"]).Should().Be("pu4_PredicateDefinition");
                Texts(saved, "Items").Should().Equal(new[] { "pu4child IfThenElse.Items[0]" }, "the Then branch's instructions are the If-Then-Else's own");
                Texts(saved["ElseInstructions"], "Items").Should().Equal(new[] { "pu4child IfThenElse.Items[1]" });
                Markers(Entity(loaded.Converted, "PU4 IfThenElse")).Should().BeSubsetOf(Markers(saved));
                loaded.Errors.Should().BeEmpty();
            }
        }

        [Test]
        public void IfThenElseBranchesKeepTheirOwnConditionsAndTriggers() {
            var loaded = Load("PU4 IfThenElse (branch conditions and triggers)");
            var saved = Entity(loaded.Saved, "PU4 IfThenElse (branch conditions and triggers)");
            var then = Values(saved, "Items").OfType<JObject>().Single();

            using (new AssertionScope()) {
                ShortType(saved).Should().Be("IfThenElse");
                ShortType(then).Should().Be("SequentialContainer", "the Then branch keeps its conditions and triggers on a Sequential Instruction Set");
                Texts(then, "Items").Should().Equal("pu4child IfThenElse+.Items[0]");
                Definition(Values(then, "Conditions").Single()["IterationsExpression"]).Should().Be("pu4cond_IfThenElse_Branch0");
                Definition(Values(then, "Triggers").Single()["AfterExposuresExpression"]).Should().Be("pu4trig_IfThenElse_Branch0");
                Texts(saved["ElseInstructions"], "Items").Should().Equal("pu4child IfThenElse+.Items[1]");
                Definition(Values(saved["ElseInstructions"], "Conditions").Single()["IterationsExpression"]).Should().Be("pu4cond_IfThenElse_Branch1");
                Definition(Values(saved["ElseInstructions"], "Triggers").Single()["AfterExposuresExpression"]).Should().Be("pu4trig_IfThenElse_Branch1");
                loaded.Errors.Should().BeEmpty();
            }
        }

        [Test]
        public void OnceSafeHoldingInstructionsOnlyKeepsThemBesideItsSafetyConditions() {
            var loaded = Load("PU4 OnceSafe (instructions only)");
            var saved = Entity(loaded.Saved, "PU4 OnceSafe (instructions only)");

            using (new AssertionScope()) {
                ShortType(saved).Should().Be("OnceSafe");
                Texts(saved["Instructions"], "Items").Should().Equal("pu4child OnceSafe+.Items[0]", "pu4child OnceSafe+.Items[1]");
                Values(saved["Instructions"], "Conditions").Select(ShortType).Should().Equal("LoopCondition", "SafetyMonitorCondition");
                Definition(Values(saved["Instructions"], "Conditions")[0]["IterationsExpression"]).Should().Be("1");
                loaded.Errors.Should().BeEmpty();
            }
        }

        [TestCase("OnceSafe")]
        [TestCase("IfFailed")]
        [TestCase("IfTimeout")]
        [TestCase("RepeatUntilAllSucceed")]
        public void ContainerShapedInstructionKeepsItsInstructionsWithTheirConditionsAndTriggers(string type) {
            var loaded = Load("PU4 " + type);
            var saved = Entity(loaded.Saved, "PU4 " + type);
            var set = Values(saved["Instructions"], "Items").OfType<JObject>().Single();

            using (new AssertionScope()) {
                ShortType(saved).Should().Be(type);
                Values(saved["Instructions"], "Conditions").Select(ShortType)
                    .Should().Equal(type == "OnceSafe" ? new[] { "LoopCondition", "SafetyMonitorCondition" } : new string[0]);
                ShortType(set).Should().Be("SequentialContainer", "the container's own conditions and triggers keep acting on its instructions");
                Texts(set, "Items").Should().Equal($"pu4child {type}.Items");
                Definition(Values(set, "Triggers").Single()["AfterExposuresExpression"]).Should().Be($"pu4trig_{type}");
                Markers(Entity(loaded.Converted, "PU4 " + type)).Except(new[] { "pu4_TimeDefinition" }).Should().BeSubsetOf(Markers(saved));
                loaded.Errors.Should().BeEmpty();
            }
        }

        [TestCase("IfFailed")]
        [TestCase("IfTimeout")]
        public void IfFailsAndIfTimedOutWatchTheInstructionPowerups4Watched(string type) {
            Texts(Entity(Load("PU4 " + type).Saved, "PU4 " + type)["Condition"], "Items").Should().Equal($"pu4child {type}.CheckInstruction");
        }

        [Test]
        public void IfTimedOutKeepsItsTimeAndLogsTheExpressionItCannotKeep() {
            var loaded = Load("PU4 IfTimeout");

            using (new AssertionScope()) {
                ((int?)Entity(loaded.Saved, "PU4 IfTimeout")["Time"]).Should().Be(7);
                loaded.Warnings.Should().ContainMatch("*If Timed Out*'pu4_TimeDefinition'*");
            }
        }

        [Test]
        public void RepeatUntilAllSucceedKeepsItsWait() {
            Definition(Entity(Load("PU4 RepeatUntilAllSucceed").Saved, "PU4 RepeatUntilAllSucceed")["WaitExpression"]).Should().Be("pu4_WaitDefinition");
        }

        [TestCase("GSSend")]
        [TestCase("GNSSend")]
        public void SendInstructionSendsTheInstructionPowerups4Held(string type) {
            var loaded = Load("PU4 " + type);
            var saved = Entity(loaded.Saved, "PU4 " + type);

            using (new AssertionScope()) {
                ShortType(saved).Should().Be(type);
                Texts(saved["Condition"], "Items").First().Should().Be($"pu4child {type}.Items", "Sequencer+ 4 sends the first instruction of Condition");
                Markers(Entity(loaded.Converted, "PU4 " + type)).Should().BeSubsetOf(Markers(saved));
                loaded.Errors.Should().BeEmpty();
            }
        }

        [Test]
        public void DIYTriggerKeepsItsInstructionsAndTheTriggerItWraps() {
            var loaded = Load("PU4 DIYTrigger", "PU4 DIYTrigger (wrapped trigger)");
            var saved = Entity(loaded.Saved, "PU4 DIYTrigger (wrapped trigger)");

            using (new AssertionScope()) {
                ShortType(saved).Should().Be("DIYTrigger");
                Texts(saved["TriggerRunner"], "Items").Should().Equal("pu4child DIYTrigger+.Instructions");
                Definition(Values(saved["TriggerRunner"], "Triggers").Single()["AfterExposuresExpression"]).Should().Be("pu4trig_DIYTrigger_Wrapped");
                Markers(Entity(loaded.Converted, "PU4 DIYTrigger")).Should().BeSubsetOf(Markers(Entity(loaded.Saved, "PU4 DIYTrigger")));
                loaded.Errors.Should().BeEmpty();
            }
        }

        // Sequencer+ 4 has no DIY Meridian Flip: it becomes NINA's Programmable Meridian Flip. The steps before Wait to Pass
        // Meridian run before the flip, the ones after Flip Scope after it; those two steps, the trigger's own timing and its
        // status text are left out.
        [Test]
        public void DIYMeridianFlipTriggerBecomesNinasProgrammableMeridianFlip() {
            var loaded = Load("PU4 DIYMeridianFlipTrigger");
            var converted = Entity(loaded.Converted, "PU4 DIYMeridianFlipTrigger");
            var saved = Entity(loaded.Saved, "PU4 DIYMeridianFlipTrigger");

            using (new AssertionScope()) {
                Values(converted["Instructions"], "Items").Select(ShortType).Should().Equal(
                    new[] { "StopGuiding", "PassMeridian", "DoFlip", "WaitForTimeSpan", "RunAutofocus", "Center", "StartGuiding", "WaitForTimeSpan", "Annotation" },
                    "Powerups 4's eight flip steps and the marker");
                ShortType(saved).Should().Be("ProgrammableMeridianFlipTrigger");
                Values(saved["BeforeFlipActions"], "Items").Select(ShortType).Should().Equal("StopGuiding");
                Values(saved["AfterFlipActions"], "Items").Select(ShortType).Should().Equal(
                    "WaitForTimeSpan", "RunAutofocus", "Center", "StartGuiding", "WaitForTimeSpan", "Annotation", "Annotation");
                Texts(saved["AfterFlipActions"], "Items").Should().Equal("pu4child DIYMeridianFlipTrigger.Instructions", "pu4child DIYMeridianFlipTrigger.TriggerRunner");
                Markers(converted).Except(new[] { "pu4_FlipStatus" }).Should().BeSubsetOf(Markers(saved));
                loaded.Errors.Should().BeEmpty();
            }
        }

        [Test]
        public void InterruptTriggerKeepsItsInstructions() {
            var loaded = Load("PU4 InterruptTrigger");
            var converted = Entity(loaded.Converted, "PU4 InterruptTrigger");
            var saved = Entity(loaded.Saved, "PU4 InterruptTrigger");

            using (new AssertionScope()) {
                Values(saved["Runner"], "Items").Select(ShortType).Should().Equal(Values(converted["Instructions"], "Items").Select(ShortType));
                Texts(saved["Runner"], "Items").Should().Equal("pu4child InterruptTrigger.Instructions");
                Markers(converted).Should().BeSubsetOf(Markers(saved));
                loaded.Errors.Should().BeEmpty();
            }
        }

        [Test]
        public void GetArrayKeepsItsArrayIndexAndResultVariable() {
            var saved = Entity(Load("PU4 GetArray").Saved, "PU4 GetArray");

            using (new AssertionScope()) {
                // Powerups 4 evaluated the name: unquoted, it is a symbol holding the name.
                ((string?)saved["Identifier"]).Should().Be("{pu4_NameExprDefinition}");
                Definition(saved["IndexExpression"]).Should().Be("pu4_IExprDefinition");
                ((string?)saved["ResultVariable"]).Should().Be("pu4_VExprDefinition");
            }
        }

        [Test]
        public void PutArrayKeepsItsArrayIndexAndValue() {
            var saved = Entity(Load("PU4 PutArray").Saved, "PU4 PutArray");

            using (new AssertionScope()) {
                ((string?)saved["Identifier"]).Should().Be("{pu4_NameExprDefinition}");
                Definition(saved["IndexExpression"]).Should().Be("pu4_IExprDefinition");
                Definition(saved["ValueExpression"]).Should().Be("pu4_VExprDefinition");
            }
        }

        [TestCase("InitializeArray")]
        [TestCase("ForEachInArray")]
        public void ArrayInstructionKeepsItsArrayName(string type) {
            ((string?)Entity(Load("PU4 " + type).Saved, "PU4 " + type)["Identifier"]).Should().Be("{pu4_NameExprDefinition}");
        }

        // Sequencer+ 4 has no Template by Reference; a NINA Linked Template saves no conditions or triggers. This one,
        // with a Loop and an Autofocus After Exposures of its own, becomes an instruction set holding them around a
        // Linked Template to its template (here not found: the test profile names no templates folder).
        [Test]
        public void TemplateByReferenceBecomesAnInstructionSetWithItsConditionAndTriggerAroundALinkedTemplate() {
            var loaded = Load("PU4 TemplateByReference");
            var saved = Entity(loaded.Saved, "PU4 TemplateByReference");

            using (new AssertionScope()) {
                ShortType(saved).Should().Be("SequentialContainer");
                ((int?)saved["Attempts"]).Should().Be(7);
                Values(saved, "Conditions").Select(ShortType).Should().Equal("LoopCondition");
                Definition(Values(saved, "Conditions").Single()["IterationsExpression"]).Should().Be("pu4cond_TemplateByReference");
                Values(saved, "Triggers").Select(ShortType).Should().Equal("AutofocusAfterExposures");
                Definition(Values(saved, "Triggers").Single()["AfterExposuresExpression"]).Should().Be("pu4trig_TemplateByReference");
                var linked = Values(saved, "Items").Should().ContainSingle().Subject;
                ShortType(linked).Should().Be("LinkedTemplateContainer");
                ((string?)linked["TemplateReference"]?["RelativePath"]).Should().Be("pu4_TemplateName.template.json");
                ((string?)linked["TemplateReference"]?["DisplayName"]).Should().Be("pu4_TemplateName");
                loaded.Errors.Should().BeEmpty();
            }
        }

        // Every holder: its entity loads as Sequencer+ 4's and keeps every marker, apart from Set Profile Variable, which
        // Sequencer+ 4 does not have, If Timed Out's time expression, which it takes as a number only, and the status text of
        // DIY Meridian Flip, which becomes NINA's Programmable Meridian Flip.
        [Test]
        public void EveryPowerups4TypeLoadsAsSequencerPlus4sWithItsMarkers() {
            var loaded = Load();
            var holders = loaded.Converted.Descendants().OfType<JObject>()
                .Select(o => o["Name"]?.Type == JTokenType.String ? (string)o["Name"]! : null)
                .OfType<string>().Where(name => name.StartsWith("PU4 ", StringComparison.Ordinal)).ToList();

            holders.Should().HaveCount(41, "the catalogue holds Powerups 4.0.0.128's 38 sequence entities and 3 variants");
            using (new AssertionScope()) {
                foreach (string holder in holders) {
                    var saved = Entity(loaded.Saved, holder);
                    if (holder == "PU4 SetProfileVariable") {
                        ShortType(saved).Should().Be("UnknownSequenceItem", "Sequencer+ 4 has no Set Profile Variable");
                        continue;
                    }
                    ShortType(saved).Should().NotStartWith("Unknown", holder);
                    var dropped = holder == "PU4 DIYMeridianFlipTrigger" ? new[] { "pu4_TimeDefinition", "pu4_FlipStatus" } : new[] { "pu4_TimeDefinition" };
                    Markers(Entity(loaded.Converted, holder)).Except(dropped).Should().BeSubsetOf(Markers(saved), holder);
                }
                loaded.Errors.Should().BeEmpty();
            }
        }
    }
}
