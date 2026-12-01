using FluentAssertions;
using FluentAssertions.Execution;
using Newtonsoft.Json.Linq;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Serialization;
using NINA.Sequencer.Trigger;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;

namespace NINA.Plugin.SequencerPlus.Tests {

    // VERIFICATION.md: "The biggest gap is a v3 upgrader suite built from the user's real files." Every fixture that
    // Sequencer+ 3.29 saved through NINA 3.2 (the v3 catalogue, with every Sequencer+ 3.29 type once, and the templates)
    // is loaded through NINA's converter with Sequencer+'s upgrader, every entity built as NINA builds it, with mocked
    // mediators. The Powerups-format fixtures hold another plugin's types; the conversion tests cover them.
    [TestFixture]
    public class V3FixtureUpgradeTests {

        private const string SequencerPlusType = "NINA.Plugin.SequencerPlus.";
        private const string NotAvailable = "NOT AVAILABLE";
        private const string Catalogue = "v3 catalogue (Sequencer+ 3.29).json";

        // The v3 types that have no v4 home, each with its reason. A file that holds one must load it as Unknown, so
        // the test fails when one gets a home and the list has to follow.
        private static readonly IReadOnlyDictionary<string, string> KnownGaps = new Dictionary<string, string> {
            ["NINA.Plugin.SequencerPlus.IfSwitch, NINA.Plugin.SequencerPlus"] =
                "v3 had deprecated it (\"If Switch/Weather (Deprecated; use If)\") and refused to run it; Carl, 30 Nov: leave it Unknown",
        };

        private static string FixturesDir => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Conversion");

        // The fixtures Sequencer+ 3.29 saved: their types name Sequencer+'s assembly.
        public static IEnumerable<string> V3Files() =>
            Directory.GetFiles(FixturesDir, "*.json", SearchOption.AllDirectories)
                .Where(f => File.ReadAllText(f).Contains("\"" + SequencerPlusType, StringComparison.Ordinal))
                .Select(f => Path.GetRelativePath(FixturesDir, f))
                .OrderBy(f => f, StringComparer.Ordinal);

        private static readonly FieldInfo AppInstance = typeof(Application).GetField("_appInstance", BindingFlags.Static | BindingFlags.NonPublic)!;
        private static readonly FieldInfo AppCreated = typeof(Application).GetField("_appCreatedInThisAppDomain", BindingFlags.Static | BindingFlags.NonPublic)!;

        private bool createdApplication;
        private IProfileService? savedProfileService;

        // DIY Meridian Flip, Autofocus and Interrupt Trigger read icons from Application.Current when they are built, and
        // NINA's notifications need its dispatcher, so this fixture provides a WPF Application as
        // EditorHistoryInterruptTriggerTests does and removes it again afterwards. Instructions inside an If ask
        // SequencerPlusPlugin.ProfileService for the site, which NINA sets when it loads the plugin.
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

        private static SequenceJsonConverter Converter() {
            var factory = new MockingSequencerFactory();
            factory.Upgraders.Add(new SequencerPlusUpgrader { Name = "SequencerPlus", AssemblyName = "NINA.Plugin.SequencerPlus" });
            SequencerPlusPlugin.ProfileService = factory.Service<IProfileService>();
            return new SequenceJsonConverter(factory);
        }

        // Every entity reachable from the root: items, conditions and triggers, and the containers and entities that
        // Sequencer+ items hold in properties (If Fails' Condition, a trigger's runner, ...).
        private static IEnumerable<ISequenceEntity> Entities(object? node, HashSet<object> seen) {
            if (node == null || !seen.Add(node)) yield break;
            if (node is ISequenceEntity entity) yield return entity;
            if (node is ISequenceContainer container) {
                foreach (var item in container.GetItemsSnapshot())
                    foreach (var e in Entities(item, seen)) yield return e;
            }
            if (node is IConditionable conditionable) {
                foreach (var condition in conditionable.GetConditionsSnapshot())
                    foreach (var e in Entities(condition, seen)) yield return e;
            }
            if (node is ITriggerable triggerable) {
                foreach (var trigger in triggerable.GetTriggersSnapshot())
                    foreach (var e in Entities(trigger, seen)) yield return e;
            }
            foreach (var property in node.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public)) {
                if (property.GetIndexParameters().Length > 0 || property.Name == "Parent" || property.Name == "PseudoParent"
                        || !typeof(ISequenceEntity).IsAssignableFrom(property.PropertyType)) continue;
                object? value;
                try { value = property.GetValue(node); } catch { continue; }
                foreach (var e in Entities(value, seen)) yield return e;
            }
        }

        private static string? NameOf(ISequenceEntity entity) => entity switch {
            ISequenceItem item => item.Name,
            ISequenceTrigger trigger => trigger.Name,
            ISequenceCondition condition => condition.Name,
            _ => null
        };

        // The type in the file of each entity that has a name of its own there.
        private static ILookup<string, string> TypesByName(string json) =>
            JObject.Parse(json).Descendants().OfType<JObject>()
                .Where(o => o["$type"]?.Type == JTokenType.String && o["Name"]?.Type == JTokenType.String)
                .ToLookup(o => (string)o["Name"]!, o => (string)o["$type"]!);

        // NINA names its Unknown placeholders (only the item one is public) after the type they stand for, and the file
        // overwrites that with the entity's own name when it has one; then the type is the one the file gives that name.
        private static string? UnknownType(ISequenceEntity entity, ILookup<string, string> typesByName) {
            if (!entity.GetType().Name.StartsWith("UnknownSequence", StringComparison.Ordinal)) return null;
            var name = NameOf(entity) ?? string.Empty;
            var types = typesByName[name].Distinct().ToList();
            return types.Count switch {
                0 => name,
                1 => types[0],
                _ => $"one of {string.Join(", ", types)} (named {name})"
            };
        }

        [Test]
        public void TheFixturesHoldTheV3Catalogue() {
            V3Files().Should().Contain(Catalogue).And.HaveCountGreaterThanOrEqualTo(4);
            Regex.Matches(File.ReadAllText(Path.Combine(FixturesDir, Catalogue)), "\"\\$type\"\\s*:\\s*\"(NINA\\.Plugin\\.SequencerPlus\\.[^\"]+)\"")
                .Select(match => match.Groups[1].Value).Distinct().Should()
                .HaveCountGreaterThanOrEqualTo(67, "the catalogue holds every Sequencer+ 3.29 instruction, container, condition and trigger");
        }

        [TestCaseSource(nameof(V3Files))]
        public void LoadsWithEverySequencerPlusItemConverted(string file) {
            var json = File.ReadAllText(Path.Combine(FixturesDir, file));
            ISequenceContainer root;
            IReadOnlyList<string> errors;
            using (var log = new CapturedLog()) {
                root = Converter().Deserialize(json);
                errors = log.Errors;
            }

            var typesByName = TypesByName(json);
            var entities = Entities(root, new HashSet<object>(ReferenceEqualityComparer.Instance)).ToList();
            var unknown = entities.Select(e => UnknownType(e, typesByName)).OfType<string>().Distinct().ToList();
            var gapsInFile = KnownGaps.Keys.Where(type => json.Contains("\"" + type + "\"", StringComparison.Ordinal)).ToList();

            using (new AssertionScope()) {
                unknown.Should().BeEquivalentTo(gapsInFile, "every v3 type has a v4 home, apart from the known gaps");
                entities.Select(NameOf).Where(n => n != null && n.Contains(NotAvailable, StringComparison.Ordinal))
                    .Should().BeEmpty("no item is marked as not available in Sequencer+ 4");
                errors.Should().BeEmpty("loading must log no error");
            }
        }
    }
}
