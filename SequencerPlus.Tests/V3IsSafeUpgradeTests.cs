using FluentAssertions;
using Moq;
using Newtonsoft.Json.Linq;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NUnit.Framework;

using NinaExpression = NINA.Sequencer.Logic.Expression;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // v3's IsSafe was the monitor's IsSafe while it was connected and false otherwise; NINA publishes Safety_IsSafe
    // empty without a connected monitor.  A converted v3 IsSafe is written as (Safety_Connected && Safety_IsSafe), so
    // v3 expressions keep their meaning: without a monitor !IsSafe and IsSafe == 0 are true, and a state stored with
    // last_is_safe = IsSafe compares equal on the next pass.
    // ----------------------------------------------------------
    [TestFixture]
    public class V3IsSafeUpgradeTests {

        private const string IfConstant = "NINA.Plugin.SequencerPlus.IfConstant, NINA.Plugin.SequencerPlus";
        private const string ResetVariable = "NINA.Plugin.SequencerPlus.ResetVariable, NINA.Plugin.SequencerPlus";

        private static JObject Stage1(string type, JObject json) {
            var upgrader = new SequencerPlusUpgrader { Name = "test", AssemblyName = "test" };
            var context = new SequenceUpgradeContext {
                Serializer = Newtonsoft.Json.JsonSerializer.CreateDefault(), RequestedType = typeof(ISequenceItem),
                Json = json, OriginalTypeString = type, Factory = null
            };
            return (JObject)upgrader.Upgrade(context, SequenceUpgradeStage.BeforeCreate, null)!;
        }

        private static JObject V3Expr(string definition) => new JObject {
            ["$type"] = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
            ["Expression"] = definition,
            ["Type"] = "Any"
        };

        private static string ConvertedIf(string v3Definition) =>
            Stage1(IfConstant, new JObject { ["$type"] = IfConstant, ["IfExpr"] = V3Expr(v3Definition) })
                ["PredicateExpression"]!["Definition"]!.ToString();

        // Forms that v3 observatory sequences use.
        [TestCase("!IsSafe && ShutterStatus != ShutterClosed", "!(Safety_Connected && Safety_IsSafe) && Dome_ShutterStatus != Dome_ShutterClosed")]
        [TestCase("IsSafe && ShutterStatus != ShutterOpen", "(Safety_Connected && Safety_IsSafe) && Dome_ShutterStatus != Dome_ShutterOpen")]
        [TestCase("last_is_safe != IsSafe", "last_is_safe != (Safety_Connected && Safety_IsSafe)")]
        [TestCase("not IsSafe", "not (Safety_Connected && Safety_IsSafe)")]
        [TestCase("IsSafe == 0", "(Safety_Connected && Safety_IsSafe) == 0")]
        public void V3If_IsSafe_BecomesConnectedAndSafe(string v3, string converted) {
            ConvertedIf(v3).Should().Be(converted);
        }

        [Test]
        public void V3ResetVariable_StoringIsSafe_StoresConnectedAndSafe() {
            var json = new JObject { ["$type"] = ResetVariable, ["Expr"] = V3Expr("IsSafe"), ["Variable"] = "last_is_safe" };

            Stage1(ResetVariable, json)["Expr"]!["Definition"]!.ToString().Should().Be("(Safety_Connected && Safety_IsSafe)");
        }

        private delegate bool TryGetValueHandler(string key, out object? value);

        // The two symbols as NINA's symbol broker publishes them: both empty before the first device info,
        // Safety_IsSafe empty while the monitor is not connected.
        private static ISymbolBroker Broker(object? connected, object? isSafe) {
            var broker = new Mock<ISymbolBroker>();
            broker.Setup(b => b.TryGetValue(It.IsAny<string>(), out It.Ref<object>.IsAny))
                .Returns(new TryGetValueHandler((string key, out object? value) => {
                    value = key == "Safety_Connected" ? connected : key == "Safety_IsSafe" ? isSafe : null;
                    return key == "Safety_Connected" || key == "Safety_IsSafe";
                }));
            return broker.Object;
        }

        private static double Evaluate(string definition, ISymbolBroker broker) {
            var root = new SequenceRootContainer();
            var scope = new SequentialContainer();
            scope.AttachNewParent(root);
            using var expression = new NinaExpression(definition, scope) { SymbolBroker = broker };
            expression.Evaluate();
            expression.Error.Should().BeNull("{0} must evaluate", definition);
            return expression.Value;
        }

        private static readonly object?[][] MonitorStates = {
            new object?[] { null,  null,  0 },
            new object?[] { false, null,  0 },
            new object?[] { true,  true,  1 },
            new object?[] { true,  false, 0 },
        };

        [TestCaseSource(nameof(MonitorStates))]
        public void ConvertedV3Expressions_EvaluateAsInV3(object? connected, object? isSafe, int v3IsSafe) {
            var broker = Broker(connected, isSafe);

            Evaluate(ConvertedIf("IsSafe"), broker).Should().Be(v3IsSafe);
            Evaluate(ConvertedIf("!IsSafe"), broker).Should().Be(1 - v3IsSafe);
            Evaluate(ConvertedIf("IsSafe == 0"), broker).Should().Be(1 - v3IsSafe);
            Evaluate(ConvertedIf(v3IsSafe + " != IsSafe"), broker).Should().Be(0, "the state stored on the previous pass is unchanged");
        }
    }
}
