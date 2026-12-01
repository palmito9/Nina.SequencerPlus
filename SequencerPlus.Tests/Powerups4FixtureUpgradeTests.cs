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

        // DIY Meridian Flip, Autofocus and Interrupt Trigger read icons from Application.Current when they are built, as in
        // V3FixtureUpgradeTests.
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
                Errors = log.Errors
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

        private static IEnumerable<string> Markers(JContainer node) =>
            node.Descendants().OfType<JValue>().Where(v => v.Type == JTokenType.String && ((string)v!).StartsWith("pu4", StringComparison.Ordinal))
                .Select(v => (string)v!).Distinct();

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
    }
}
