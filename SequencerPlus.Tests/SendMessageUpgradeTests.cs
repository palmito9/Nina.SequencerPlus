using FluentAssertions;
using Newtonsoft.Json.Linq;
using NINA.Sequencer.SequenceItem.Utility;
using NINA.Sequencer.Serialization;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Send via Ground Station and Send via GNS expand the {expression} placeholders of the message held by the instruction
    // they send. That instruction belongs to the other plugin, so NINA never passes it to Sequencer+'s upgrader: Stage 1 of
    // the Sequencer+ instruction upgrades the placeholders in its JSON.
    [TestFixture]
    public class SendMessageUpgradeTests {

        private const string GSSendType = "NINA.Plugin.SequencerPlus.GSSend, NINA.Plugin.SequencerPlus";
        private const string GNSSendType = "NINA.Plugin.SequencerPlus.GNSSend, NINA.Plugin.SequencerPlus";
        private const string IfContainerType = "NINA.Plugin.SequencerPlus.IfContainer, NINA.Plugin.SequencerPlus";
        private const string Strategy = "NINA.Sequencer.Container.ExecutionStrategy.SequentialStrategy, NINA.Sequencer";
        private const string ConditionList = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.Conditions.ISequenceCondition, NINA.Sequencer]], System.ObjectModel";
        private const string TriggerList = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.Trigger.ISequenceTrigger, NINA.Sequencer]], System.ObjectModel";
        // Ground Station's instructions as they save their message.
        private const string TelegramType = "DaleGhent.NINA.GroundStation.SendToTelegram.SendToTelegram, DaleGhent.NINA.GroundStation";
        private const string MqttType = "DaleGhent.NINA.GroundStation.SendToMqtt.SendToMqtt, DaleGhent.NINA.GroundStation";
        // The v3 catalogue's stand-in for the GNS instruction: a NINA instruction with Text, as GNS's.
        private const string AnnotationType = "NINA.Sequencer.SequenceItem.Utility.Annotation, NINA.Sequencer";

        private Func<IEnumerable<string>> savedFilterNames = null!;

        [SetUp]
        public void SetUp() {
            savedFilterNames = SequencerPlusUpgrader.FilterNames;
            SequencerPlusUpgrader.FilterNames = () => new[] { "My IR Filter" };
        }

        [TearDown]
        public void TearDown() {
            SequencerPlusUpgrader.FilterNames = savedFilterNames;
        }

        private static JObject Container(string id, string parentRef, params JObject[] items) => new JObject {
            ["$id"] = id,
            ["$type"] = IfContainerType,
            ["Strategy"] = new JObject { ["$type"] = Strategy },
            ["Name"] = JValue.CreateNull(),
            ["Conditions"] = new JObject { ["$id"] = id + "c", ["$type"] = ConditionList, ["$values"] = new JArray() },
            ["IsExpanded"] = true,
            ["Items"] = new JObject { ["$id"] = id + "i", ["$type"] = UpgraderPipelineIntegrationTests.ItemCollectionType, ["$values"] = new JArray(items) },
            ["Triggers"] = new JObject { ["$id"] = id + "t", ["$type"] = TriggerList, ["$values"] = new JArray() },
            ["Parent"] = parentRef == null ? JValue.CreateNull() : new JObject { ["$ref"] = parentRef },
            ["ErrorBehavior"] = 0,
            ["Attempts"] = 1
        };

        private static JObject Sent(string type, string key, string message) => new JObject {
            ["$id"] = "21",
            ["$type"] = type,
            [key] = message,
            ["Parent"] = new JObject { ["$ref"] = "20" },
            ["ErrorBehavior"] = 0,
            ["Attempts"] = 1
        };

        // A Sequencer+ 3 Send via Ground Station or GNS as v3 saved it (the same shape as Sequencer+ 4's).
        private static JObject V3Sender(string type, JObject sent) => new JObject {
            ["$id"] = "10",
            ["$type"] = type,
            ["Condition"] = Container("20", null!, sent),
            ["Instructions"] = Container("30", null!),
            ["Parent"] = new JObject { ["$ref"] = "1" },
            ["ErrorBehavior"] = 0,
            ["Attempts"] = 1
        };

        private static JObject SentAfterStage1(string type, JObject sender) =>
            (JObject)SequencerPlusUpgrader.Stage1TypeRedirect(type, sender)!["Condition"]!["Items"]!["$values"]![0]!;

        [Test]
        public void GroundStationMessage_PlaceholdersTakeNinasNames() {
            var sender = V3Sender(GSSendType, Sent(TelegramType, "Message", "Target {TargetName} at {round(Altitude, 1)}° in {Filter_MyIRFilter}"));

            var sent = SentAfterStage1(GSSendType, sender);

            sent["Message"]!.ToString().Should().Be("Target {NINA_TargetName} at {round(Mount_Altitude, 1)}° in {Filter_My_IR_Filter}");
            sender["$type"]!.ToString().Should().Be(GSSendType, "Send via Ground Station stays a Sequencer+ instruction");
        }

        [Test]
        public void GroundStationPayload_PlaceholdersTakeNinasNames() {
            var sent = SentAfterStage1(GSSendType, V3Sender(GSSendType, Sent(MqttType, "Payload", "camera={SensorTemp};dew={DewPoint}")));

            sent["Payload"]!.ToString().Should().Be("camera={Camera_Temperature};dew={Weather_DewPoint}");
        }

        [Test]
        public void GnsText_PlaceholdersTakeNinasNames() {
            var sent = SentAfterStage1(GNSSendType, V3Sender(GNSSendType, Sent(AnnotationType, "Text", "TIME is {TIME}, safe {IsSafe}")));

            sent["Text"]!.ToString().Should().Be("TIME is {NINA_Uptime}, safe {(Safety_Connected && Safety_IsSafe)}",
                "only the placeholders are expressions");
        }

        [Test]
        public void MessageWithNinasNames_StaysAsItIs() {
            const string message = "{NINA_TargetName} {Mount_Altitude} {Filter_My_IR_Filter} {myVariable}";
            var sent = SentAfterStage1(GSSendType, V3Sender(GSSendType, Sent(TelegramType, "Message", message)));

            sent["Message"]!.ToString().Should().Be(message);
        }

        [Test]
        public void Powerups4Message_IsANina33MessageAlready() {
            // Powerups 4 keeps the instruction to send in Items; Stage 1 moves it into Condition as it is.
            var sender = new JObject {
                ["$id"] = "10",
                ["$type"] = GSSendType,
                ["Strategy"] = new JObject { ["$type"] = Strategy },
                ["Name"] = "Send via Ground Station",
                ["Conditions"] = new JObject { ["$id"] = "11", ["$type"] = ConditionList, ["$values"] = new JArray() },
                ["IsExpanded"] = true,
                ["Items"] = new JObject {
                    ["$id"] = "12", ["$type"] = UpgraderPipelineIntegrationTests.ItemCollectionType,
                    ["$values"] = new JArray(Sent(TelegramType, "Message", "{Altitude}"))
                },
                ["Triggers"] = new JObject { ["$id"] = "13", ["$type"] = TriggerList, ["$values"] = new JArray() },
                ["Parent"] = new JObject { ["$ref"] = "1" },
                ["ErrorBehavior"] = 0,
                ["Attempts"] = 1
            };

            var sent = SentAfterStage1(GSSendType, sender);

            sent["Message"]!.ToString().Should().Be("{Altitude}");
        }

        [Test]
        public void ThroughNinasLoader_TheSentInstructionGetsTheUpgradedText() {
            var factory = new MockingSequencerFactory();
            factory.Upgraders.Add(new SequencerPlusUpgrader { Name = "SequencerPlus", AssemblyName = "NINA.Plugin.SequencerPlus" });
            var root = new JObject {
                ["$id"] = "1",
                ["$type"] = "NINA.Sequencer.Container.SequentialContainer, NINA.Sequencer",
                ["Strategy"] = new JObject { ["$type"] = Strategy },
                ["Name"] = "root",
                ["Items"] = new JObject {
                    ["$id"] = "2", ["$type"] = UpgraderPipelineIntegrationTests.ItemCollectionType,
                    ["$values"] = new JArray(V3Sender(GNSSendType, Sent(AnnotationType, "Text", "Done with {TargetName}")))
                }
            };

            var loaded = new SequenceJsonConverter(factory).Deserialize(root.ToString());

            var gns = loaded.Items.Should().ContainSingle().Which.Should().BeOfType<GNSSend>().Subject;
            gns.Condition.Items.Should().ContainSingle().Which.Should().BeOfType<Annotation>()
                .Which.Text.Should().Be("Done with {NINA_TargetName}");
        }
    }
}
