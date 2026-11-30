using FluentAssertions;
using Newtonsoft.Json.Linq;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NUnit.Framework;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // v3 Log -> NINA Annotation: the {expression} placeholders in the text get the v4 symbol
    // names, as for External Script +.
    // ----------------------------------------------------------
    [TestFixture]
    public class LogUpgradeTests {

        private const string LogType = "NINA.Plugin.SequencerPlus.Log, NINA.Plugin.SequencerPlus";

        private static JObject Stage1(JObject json) {
            var upgrader = new SequencerPlusUpgrader { Name = "test", AssemblyName = "test" };
            var ctx = new SequenceUpgradeContext {
                Serializer = Newtonsoft.Json.JsonSerializer.CreateDefault(), RequestedType = typeof(ISequenceItem),
                Json = json, OriginalTypeString = LogType, Factory = null
            };
            return (JObject)upgrader.Upgrade(ctx, SequenceUpgradeStage.BeforeCreate, null);
        }

        [Test]
        public void Log_PlaceholderSymbols_AreUpgraded() {
            var result = Stage1(new JObject {
                ["$type"] = LogType,
                ["Script"] = "Sensor {round(SensorTemp, 1)} C after {TIME} s, focuser {FocuserPosition}"
            });

            result["$type"]!.ToString().Should().Be("NINA.Sequencer.SequenceItem.Utility.Annotation, NINA.Sequencer");
            result["Text"]!.ToString().Should().Be("Sensor {round(Camera_Temperature, 1)} C after {NINA_Uptime} s, focuser {Focuser_Position}");
            result.ContainsKey("Script").Should().BeFalse();
        }

        [Test]
        public void Log_TextOutsidePlaceholders_IsUnchanged() {
            var result = Stage1(new JObject { ["$type"] = LogType, ["Script"] = "TIME to check SensorTemp" });

            result["Text"]!.ToString().Should().Be("TIME to check SensorTemp", "only {expressions} are evaluated");
        }
    }
}
