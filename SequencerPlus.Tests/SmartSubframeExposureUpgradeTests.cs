using FluentAssertions;
using Newtonsoft.Json.Linq;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // v3 Smart Subframe Exposure + (to-do 22) had no upgrade path and loaded as an Unknown instruction.  Without a
    // region it becomes NINA's Smart Exposure, as Smart Exposure + does.  With a ROI % or pixel dimensions it becomes
    // an instruction set with its Switch Filter, NINA's Take Subframe Exposure, the loop count and the dither.
    // ----------------------------------------------------------
    [TestFixture]
    public class SmartSubframeExposureUpgradeTests {

        private const string Sp = "NINA.Plugin.SequencerPlus.";
        private const string ExprType = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus";
        private const string OriginalType = "NINA.Plugin.SequencerPlus.SmartSubframeExposure, NINA.Plugin.SequencerPlus";

        private static JObject Stage1(JObject json) {
            var upgrader = new SequencerPlusUpgrader { Name = "test", AssemblyName = "test" };
            var ctx = new SequenceUpgradeContext {
                Serializer         = Newtonsoft.Json.JsonSerializer.CreateDefault(),
                RequestedType      = typeof(ISequenceItem),
                Json               = json,
                OriginalTypeString = OriginalType,
                Factory            = null
            };
            return (JObject)upgrader.Upgrade(ctx, SequenceUpgradeStage.BeforeCreate, null)!;
        }

        private static JObject V3Expr(string expression) =>
            new JObject { ["$type"] = ExprType, ["Expression"] = expression, ["Type"] = "Integer" };

        private static JObject Values(params JToken[] items) => new JObject { ["$values"] = new JArray(items) };

        // As v3 writes it (the v3 catalogue fixture), with a filter, a dither interval and the given region.
        private static JObject V3SmartSubframeExposure(string option, string roi = "", string x = "", string y = "", string w = "", string h = "") => new JObject {
            ["$type"] = OriginalType,
            ["IterExpr"] = V3Expr("5"),
            ["DExpr"] = V3Expr("2"),
            ["FExpr"] = V3Expr("Ha"),
            ["RExpr"] = V3Expr(roi),
            ["XExpr"] = V3Expr(x),
            ["YExpr"] = V3Expr(y),
            ["WExpr"] = V3Expr(w),
            ["HExpr"] = V3Expr(h),
            ["IterationsExpr"] = JValue.CreateNull(),
            ["FilterExpr"] = "Ha",
            ["ROIOption"] = option,
            ["IsDimensions"] = option == "Dimensions",
            ["IsROI"] = option == "ROI",
            ["DitherExpr"] = JValue.CreateNull(),
            ["Name"] = "Smart Subframe Exposure +",
            ["Conditions"] = Values(new JObject {
                ["$type"] = "NINA.Sequencer.Conditions.LoopCondition, NINA.Sequencer", ["CompletedIterations"] = 0, ["Iterations"] = 5
            }),
            ["Items"] = Values(
                new JObject { ["$type"] = Sp + "SwitchFilter, NINA.Plugin.SequencerPlus", ["FilterExpr"] = "(Current)" },
                new JObject {
                    ["$type"] = Sp + "TakeExposure, NINA.Plugin.SequencerPlus",
                    ["EExpr"] = new JObject { ["$type"] = ExprType, ["Expression"] = "120", ["Type"] = "Any" },
                    ["GExpr"] = V3Expr("100"),
                    ["OExpr"] = V3Expr("30"),
                    ["ExposureTimeExpr"] = JValue.CreateNull(),
                    ["GainExpr"] = JValue.CreateNull(),
                    ["OffsetExpr"] = JValue.CreateNull(),
                    ["Binning"] = new JObject { ["$type"] = "NINA.Core.Model.Equipment.BinningMode, NINA.Core", ["X"] = 2, ["Y"] = 2 },
                    ["ImageType"] = "LIGHT",
                    ["ExposureCount"] = 0,
                    ["ROI"] = 100.0
                }),
            ["Triggers"] = Values(new JObject { ["$type"] = Sp + "DitherAfterExposures, NINA.Plugin.SequencerPlus", ["AfterExpr"] = V3Expr("0") })
        };

        private static JObject Item(JObject result, int index) => (JObject)result["Items"]!["$values"]![index]!;

        private static string Definition(JObject owner, string key) => owner[key]!["Definition"]!.ToString();

        [TestCase("None")]
        [TestCase("")]
        public void WithoutARegion_BecomesNinasSmartExposure(string option) {
            var result = Stage1(V3SmartSubframeExposure(option));

            result["$type"]!.ToString().Should().Be("NINA.Sequencer.SequenceItem.Imaging.SmartExposure, NINA.Sequencer");
            Definition(result, "IterationsExpression").Should().Be("5");
            Item(result, 0)["FilterExpr"]!.ToString().Should().Be("Ha", "v3 switched to the container's filter");
            result["Triggers"]!["$values"]![0]!["AfterExpr"]!.ToString().Should().Be("2", "v3 dithered after DExpr exposures");
            Item(result, 1)["$type"]!.ToString().Should().Be(Sp + "TakeExposure, NINA.Plugin.SequencerPlus", "its own Stage 1 makes it NINA's Take Exposure");
        }

        [Test]
        public void WithARoiPercentage_BecomesAnInstructionSetWithTakeSubframeExposure() {
            var result = Stage1(V3SmartSubframeExposure("ROI", roi: "50"));

            result["$type"]!.ToString().Should().Be("NINA.Sequencer.Container.SequentialContainer, NINA.Sequencer");
            result["Name"]!.ToString().Should().Be("Smart Subframe Exposure +");
            result.ContainsKey("IterationsExpression").Should().BeFalse("an instruction set has no count of its own");
            var loop = (JObject)result["Conditions"]!["$values"]![0]!;
            Definition(loop, "IterationsExpression").Should().Be("5");
            loop.ContainsKey("Iterations").Should().BeFalse("the saved scalar would overwrite the expression");
            Item(result, 0)["FilterExpr"]!.ToString().Should().Be("Ha");
            result["Triggers"]!["$values"]![0]!["AfterExpr"]!.ToString().Should().Be("2");

            var exposure = Item(result, 1);
            exposure["$type"]!.ToString().Should().Be("NINA.Sequencer.SequenceItem.Imaging.TakeSubframeExposure, NINA.Sequencer");
            exposure["ROIOption"]!.Value<int>().Should().Be(0, "SubframeType.ROI");
            Definition(exposure, "ROIPctExpression").Should().Be("50");
            Definition(exposure, "ExposureTimeExpression").Should().Be("120");
            Definition(exposure, "GainExpression").Should().Be("100");
            Definition(exposure, "OffsetExpression").Should().Be("30");
            exposure["Binning"]!["X"]!.Value<int>().Should().Be(2);
            exposure["ImageType"]!.ToString().Should().Be("LIGHT");
            exposure.ContainsKey("ROI").Should().BeFalse("v3 kept a percentage there, NINA reads a fraction");
            exposure.ContainsKey("EExpr").Should().BeFalse();
        }

        [Test]
        public void WithPixelDimensions_CarriesTheRectangle() {
            var result = Stage1(V3SmartSubframeExposure("Dimensions", x: "100", y: "200", w: "1024", h: "768"));

            var exposure = Item(result, 1);
            exposure["ROIOption"]!.Value<int>().Should().Be(1, "SubframeType.DIMENSIONS");
            Definition(exposure, "LeftExpression").Should().Be("100");
            Definition(exposure, "TopExpression").Should().Be("200");
            Definition(exposure, "WidthExpression").Should().Be("1024");
            Definition(exposure, "HeightExpression").Should().Be("768");
            exposure.ContainsKey("ROIPctExpression").Should().BeFalse();
        }

        // v3 took a full frame for ROI without a percentage (100); NINA's Take Subframe Exposure defaults to 100 too.
        [Test]
        public void WithRoiButNoPercentage_KeepsNinasDefault() {
            var result = Stage1(V3SmartSubframeExposure("ROI"));

            var exposure = Item(result, 1);
            exposure.ContainsKey("ROIPctExpression").Should().BeFalse();
            exposure.ContainsKey("ROI").Should().BeFalse();
        }

        [Test]
        public void RegionExpressions_GetNinasSymbolNames() {
            var result = Stage1(V3SmartSubframeExposure("Dimensions", x: "camera__XSize / 4", y: "0", w: "camera__XSize / 2", h: "camera__YSize"));

            var exposure = Item(result, 1);
            Definition(exposure, "LeftExpression").Should().Be("Camera_XSize / 4");
            Definition(exposure, "WidthExpression").Should().Be("Camera_XSize / 2");
            Definition(exposure, "HeightExpression").Should().Be("Camera_YSize");
        }

        // The instance NINA 3.2 wrote with Sequencer+ 3.29 (ROIOption None) in the generated v3 catalogue.
        [Test]
        public void TheV3CatalogueInstance_BecomesNinasSmartExposure() {
            string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Conversion", "v3 catalogue (Sequencer+ 3.29).json");
            var saved = JObject.Parse(File.ReadAllText(path)).DescendantsAndSelf().OfType<JObject>()
                .Single(o => (string?)o["$type"] == OriginalType);

            var result = Stage1((JObject)saved.DeepClone());

            result["$type"]!.ToString().Should().Be("NINA.Sequencer.SequenceItem.Imaging.SmartExposure, NINA.Sequencer");
            Definition(result, "IterationsExpression").Should().Be("5");
        }
    }
}
