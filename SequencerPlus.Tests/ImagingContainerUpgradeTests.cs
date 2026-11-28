using FluentAssertions;
using Newtonsoft.Json.Linq;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NUnit.Framework;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // v3 Smart Exposure + / Take Many Exposures + / Trained (Dark) Flat Exposure + kept their
    // count, dither interval and filter in their own expressions (IterExpr, DExpr, FilterExpr)
    // and pushed the values into their children when evaluated.  Stage 1 must carry them over.
    // ----------------------------------------------------------
    [TestFixture]
    public class ImagingContainerUpgradeTests {

        private const string Sp = "NINA.Plugin.SequencerPlus.";
        private const string ExprType = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus";

        private static JObject Stage1(string v3Class, JObject json) {
            var upgrader = new SequencerPlusUpgrader { Name = "test", AssemblyName = "test" };
            var ctx = new SequenceUpgradeContext {
                Serializer         = Newtonsoft.Json.JsonSerializer.CreateDefault(),
                RequestedType      = typeof(ISequenceItem),
                Json               = json,
                OriginalTypeString = Sp + v3Class + ", NINA.Plugin.SequencerPlus",
                Factory            = null
            };
            return upgrader.Upgrade(ctx, SequenceUpgradeStage.BeforeCreate, null) as JObject;
        }

        private static JObject V3Expr(string expression) =>
            new JObject { ["$type"] = ExprType, ["Expression"] = expression, ["Type"] = "Integer" };

        private static JObject Values(params JToken[] items) => new JObject { ["$values"] = new JArray(items) };

        private static JObject V3SwitchFilter(string filter) =>
            new JObject { ["$type"] = Sp + "SwitchFilter, NINA.Plugin.SequencerPlus", ["FilterExpr"] = filter };

        // As in 2024-Q1_Sequence-SNR 156.2+05.7_NGC4435.json: the count is a symbol, the trigger is NINA's.
        private static JObject V3SmartExposure(string iterations, string dither, string filter, JObject trigger) {
            return new JObject {
                ["$type"] = Sp + "SmartExposure, NINA.Plugin.SequencerPlus",
                ["IterExpr"] = V3Expr(iterations),
                ["DExpr"] = V3Expr(dither),
                ["FExpr"] = V3Expr(filter),
                ["IterationsExpr"] = JValue.CreateNull(),
                ["FilterExpr"] = filter,
                ["DitherExpr"] = JValue.CreateNull(),
                ["Conditions"] = Values(new JObject { ["$type"] = "NINA.Sequencer.Conditions.LoopCondition, NINA.Sequencer", ["Iterations"] = 3 }),
                ["Items"] = Values(V3SwitchFilter("(Current)"), new JObject { ["$type"] = Sp + "TakeExposure, NINA.Plugin.SequencerPlus" }),
                ["Triggers"] = Values(trigger)
            };
        }

        private static JObject NinaDither(int afterExposures) => new JObject {
            ["$type"] = "NINA.Sequencer.Trigger.Guider.DitherAfterExposures, NINA.Sequencer",
            ["AfterExposures"] = afterExposures
        };

        [Test]
        public void SmartExposure_IterationCountExpression_IsKept() {
            var result = Stage1("SmartExposure", V3SmartExposure("bbDitherEvery", "0", "Ha", NinaDither(0)));

            result["IterationsExpression"]!["Definition"]!.ToString().Should().Be("bbDitherEvery",
                "the saved LoopCondition only holds the count the expression had when the file was saved");
            result.ContainsKey("IterExpr").Should().BeFalse();
        }

        [Test]
        public void SmartExposure_DitherInterval_ReplacesTheStaleValueOfNinasTrigger() {
            var result = Stage1("SmartExposure", V3SmartExposure("10", "0", "Ha", NinaDither(5)));

            var trigger = (JObject)result["Triggers"]!["$values"]![0]!;
            trigger["AfterExposuresExpression"]!["Definition"]!.ToString().Should().Be("0", "v3 dithered after DExpr exposures");
            trigger.ContainsKey("AfterExposures").Should().BeFalse("the saved scalar would overwrite the expression");
        }

        [Test]
        public void SmartExposure_DitherInterval_GoesIntoTheV3Trigger() {
            var v3Trigger = new JObject { ["$type"] = Sp + "DitherAfterExposures, NINA.Plugin.SequencerPlus", ["AfterExpr"] = V3Expr("") };

            var result = Stage1("SmartExposure", V3SmartExposure("10", "5", "Ha", v3Trigger));

            result["Triggers"]!["$values"]![0]!["AfterExpr"]!.ToString().Should().Be("5",
                "the trigger's own Stage 1 turns AfterExpr into its expression");
        }

        [Test]
        public void SmartExposure_Filter_GoesIntoItsSwitchFilter() {
            var result = Stage1("SmartExposure", V3SmartExposure("10", "0", "OIII", NinaDither(0)));

            result["Items"]!["$values"]![0]!["FilterExpr"]!.ToString().Should().Be("OIII", "v3 switched to the container's filter");
        }

        [Test]
        public void TakeManyExposures_IterationCountExpression_IsKept() {
            var json = new JObject {
                ["$type"] = Sp + "TakeManyExposures, NINA.Plugin.SequencerPlus",
                ["IterExpr"] = V3Expr("TestExposures"),
                ["IterationsExpr"] = JValue.CreateNull()
            };

            var result = Stage1("TakeManyExposures", json);

            result["IterationsExpression"]!["Definition"]!.ToString().Should().Be("TestExposures");
        }

        // As in one iteration of darks.template.json: the container says "lum", its Switch Filter "(Current)".
        [Test]
        public void TrainedDarkFlatExposure_FilterAndCount_GoIntoItsChildren() {
            var loop = new JObject { ["$type"] = "NINA.Sequencer.Conditions.LoopCondition, NINA.Sequencer", ["Iterations"] = 1, ["CompletedIterations"] = 0 };
            var json = new JObject {
                ["$type"] = Sp + "TrainedDarkFlatExposure, NINA.Plugin.SequencerPlus",
                ["IterExpr"] = V3Expr("darkFlatCount"),
                ["FilterExpr"] = "lum",
                ["Items"] = Values(
                    new JObject { ["$type"] = "NINA.Sequencer.SequenceItem.FlatDevice.CloseCover, NINA.Sequencer" },
                    new JObject { ["$type"] = "NINA.Sequencer.SequenceItem.FlatDevice.ToggleLight, NINA.Sequencer" },
                    V3SwitchFilter("(Current)"),
                    new JObject { ["$type"] = "NINA.Sequencer.SequenceItem.FlatDevice.SetBrightness, NINA.Sequencer" },
                    new JObject { ["$type"] = "NINA.Sequencer.Container.SequentialContainer, NINA.Sequencer", ["Conditions"] = Values(loop) })
            };

            var result = Stage1("TrainedDarkFlatExposure", json);

            var items = (JArray)result["Items"]!["$values"]!;
            items[2]!["FilterExpr"]!.ToString().Should().Be("lum");
            var resultLoop = (JObject)items[4]!["Conditions"]!["$values"]![0]!;
            resultLoop["IterationsExpression"]!["Definition"]!.ToString().Should().Be("darkFlatCount");
            resultLoop.ContainsKey("Iterations").Should().BeFalse("the saved scalar would overwrite the expression");
        }

        [Test]
        public void SmartExposure_WithoutV3Settings_IsOnlyRetyped() {
            var json = new JObject { ["$type"] = Sp + "SmartExposure, NINA.Plugin.SequencerPlus", ["Items"] = new JArray() };

            var result = Stage1("SmartExposure", json);

            result["$type"]!.ToString().Should().Be("NINA.Sequencer.SequenceItem.Imaging.SmartExposure, NINA.Sequencer");
            result.ContainsKey("IterationsExpression").Should().BeFalse();
        }
    }
}
