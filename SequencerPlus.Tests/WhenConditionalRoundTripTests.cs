using FluentAssertions;
using Newtonsoft.Json.Linq;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.Serialization;
using NINA.Sequencer.Trigger;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Patches 01 and 01b: the upgrader dropped every When and Conditional Trigger predicate it found in a v4 file, so a
    // saved sequence lost its conditions on every load (a When without one then fired before every instruction); and a
    // v4 Predicate key, the cached value, was taken as the expression when it read "Infinity". A v4 sequence is saved and
    // loaded through NINA's converter with Sequencer+'s upgrader, as NINA does with a file.
    [TestFixture]
    public class WhenConditionalRoundTripTests {

        private const string WhenPredicate = "RoundTripA > 1";
        private const string ConditionalPredicate = "RoundTripB == 2";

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

        private static SequentialContainer V4Sequence() {
            var root = new SequentialContainer { Name = "root" };
            var when = new MockingSequencerFactory().GetTrigger<WhenSwitch>();
            when.PredicateExpression.Definition = WhenPredicate;
            var conditional = new ConditionalTrigger();
            conditional.PredicateExpression.Definition = ConditionalPredicate;
            root.Add(when);
            root.Add(conditional);
            return root;
        }

        private static IList<ISequenceTrigger> Triggers(ISequenceContainer container) => ((ITriggerable)container).GetTriggersSnapshot().ToList();

        private static void ShouldKeepBothPredicates(ISequenceContainer loaded) {
            Triggers(loaded).OfType<WhenSwitch>().Should().ContainSingle()
                .Which.PredicateExpression.Definition.Should().Be(WhenPredicate);
            Triggers(loaded).OfType<ConditionalTrigger>().Should().ContainSingle()
                .Which.PredicateExpression.Definition.Should().Be(ConditionalPredicate);
        }

        [Test]
        public void V4Predicates_SurviveSaveAndLoad_Twice() {
            var converter = Converter();

            var loaded = converter.Deserialize(converter.Serialize(V4Sequence()));
            var loadedAgain = converter.Deserialize(converter.Serialize(loaded));

            ShouldKeepBothPredicates(loaded);
            ShouldKeepBothPredicates(loadedAgain);
        }

        [Test]
        public void V4CachedValueReadingInfinity_IsNotTakenAsTheExpression() {
            var converter = Converter();
            var json = JObject.Parse(converter.Serialize(V4Sequence()));
            var triggers = json.Descendants().OfType<JObject>()
                .Where(o => o["$type"]?.ToString() is string type && (type.Contains(".WhenSwitch,") || type.Contains(".ConditionalTrigger,")))
                .ToList();
            triggers.Should().HaveCount(2);
            foreach (var trigger in triggers) {
                trigger["Predicate"] = "Infinity";
            }

            var loaded = converter.Deserialize(json.ToString());

            ShouldKeepBothPredicates(loaded);
        }
    }
}
