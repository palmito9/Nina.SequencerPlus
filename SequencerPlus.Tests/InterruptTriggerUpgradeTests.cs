using FluentAssertions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NINA.Sequencer;
using System.Runtime.CompilerServices;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Patch 08: Stage 8 read an Instructions property that Interrupt Trigger does not have (it serializes only Runner), so
    // every load threw a NullReferenceException, which the upgrader caught and logged as an error. The trigger is built
    // without its constructor, which needs a WPF Application for an icon; Stage 8 only reads its properties.
    [TestFixture]
    public class InterruptTriggerUpgradeTests {

        private const string InterruptTriggerType = "NINA.Plugin.SequencerPlus.InterruptTrigger, NINA.Plugin.SequencerPlus";

        [Test]
        public void Stage8_InterruptTrigger_LogsNoErrorAndKeepsItsRunner() {
            var trigger = (InterruptTrigger)RuntimeHelpers.GetUninitializedObject(typeof(InterruptTrigger));
            trigger.Runner = new IfContainer();
            var step = new CountingInstruction();
            trigger.Runner.Add(step);
            var context = new SequenceUpgradeContext {
                Serializer = new JsonSerializer(),
                RequestedType = typeof(object),
                Json = new JObject { ["$type"] = InterruptTriggerType },
                OriginalTypeString = InterruptTriggerType,
                Factory = new SequencerPlusUpgraderStage8Tests.FakeSequencerFactory()
            };

            object result;
            using (var log = new CapturedLog()) {
                result = new SequencerPlusUpgrader { Name = "test", AssemblyName = "test" }
                    .Upgrade(context, SequenceUpgradeStage.AfterPopulate, trigger);
                log.Errors.Should().BeEmpty();
            }

            result.Should().BeSameAs(trigger);
            trigger.Runner.Items.Should().ContainSingle().Which.Should().BeSameAs(step);
        }
    }
}
