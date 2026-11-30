using FluentAssertions;
using Newtonsoft.Json.Linq;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NUnit.Framework;
using System.Reflection;

namespace NINA.Plugin.SequencerPlus.Tests {

    [TestFixture]
    public class LegacyExpressionAliasesTests {

        private static readonly IReadOnlyDictionary<string, string> Map =
            (IReadOnlyDictionary<string, string>)typeof(SequencerPlusUpgrader)
                .GetField("SymbolUpgradeMap", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

        private static string Rewrite(string source) => LegacyExpressionAliases.Rewrite(source, Map);

        [TestCase("TIME + EXITCODE", "NINA_Uptime + NINA_LastExternalScriptExitCode")]
        [TestCase("TargetRA + TargetDec", "NINA_TargetRAJ2000 + NINA_TargetDecJ2000")]
        [TestCase("Altitude + Image_HFR", "Mount_Altitude + Image_HFR")]
        [TestCase("Filter_L + RightAscension", "Filter_L + Mount_RightAscensionJ2000")]
        public void Rewrite_ReplacesCompleteLegacyTokens(string source, string expected) {
            Rewrite(source).Should().Be(expected);
        }

        [TestCase("RUNTIME + MYEXITCODE", "RUNTIME + MYEXITCODE")]
        [TestCase("'TIME EXITCODE TargetRA' + TIME", "'TIME EXITCODE TargetRA' + NINA_Uptime")]
        [TestCase("Image_HFR_Extended + Image_HFR", "Image_HFR_Extended + Image_HFR")]
        public void Rewrite_DoesNotReplaceSubstringsOrQuotedText(string source, string expected) {
            Rewrite(source).Should().Be(expected);
        }

        [TestCase(null)]
        [TestCase("")]
        public void Rewrite_PreservesNullAndEmptyInputs(string? source) {
            Rewrite(source!).Should().Be(source);
        }

        [TestCase("'TIME\\'s' + TIME", "'TIME\\'s' + NINA_Uptime")]
        [TestCase("'TIME''EXITCODE' + EXITCODE", "'TIME''EXITCODE' + NINA_LastExternalScriptExitCode")]
        [TestCase("'unterminated TIME", "'unterminated TIME")]
        [TestCase("123 + TIME", "123 + NINA_Uptime")]
        public void Rewrite_HandlesEscapedDoubledAndUnterminatedQuotedContent(string source, string expected) {
            Rewrite(source).Should().Be(expected);
        }

        [TestCase("IsSafe + FocuserPosition", "(Safety_Connected && Safety_IsSafe) + Focuser_Position")]
        [TestCase("SensorTemp + ShutterStatus", "Camera_Temperature + Dome_ShutterStatus")]
        [TestCase("DomeAzimuth + CoverState", "Dome_Azimuth + FlatPanel_CoverState")]
        [TestCase("RotatorPosition + Image_Id", "Rotator_MechanicalPosition + Image_ImageId")]
        [TestCase("Image_MeanADU + Image_Type", "Image_Mean + Image_ImageType")]
        public void Rewrite_CoversDistinctLegacyDeviceFilterAndImageAliases(string source, string expected) {
            Rewrite(source).Should().Be(expected);
        }

        [TestCase("round(Temperature, 1)", "round(Weather_Temperature, 1)")]
        [TestCase("Altitude(1) + Altitude", "Altitude(1) + Mount_Altitude")]
        [TestCase("HFR (2) + HFR", "HFR (2) + Image_HFR")]
        public void Rewrite_LeavesFunctionNamesAlone(string source, string expected) {
            Rewrite(source).Should().Be(expected);
        }

        [TestCase("Weather.Temperature + Temperature", "Weather.Temperature + Weather_Temperature")]
        [TestCase("SequencerPlus.RoofStatus == RoofOpen", "SequencerPlus.RoofStatus == SequencerPlus_RoofOpen")]
        public void Rewrite_LeavesQualifiedNamesAlone(string source, string expected) {
            Rewrite(source).Should().Be(expected);
        }

        [TestCase("temperature + TEMPERATURE + Temperature", "temperature + TEMPERATURE + Weather_Temperature")]
        [TestCase("time + Time + TIME", "time + Time + NINA_Uptime")]
        public void Rewrite_MatchesNamesCaseSensitively_AsV3(string source, string expected) {
            Rewrite(source).Should().Be(expected);
        }

        [TestCase("\"{round(FocuserTemperature, 1)}°C\"", "\"{round(Focuser_Temperature, 1)}°C\"")]
        [TestCase("'{TIME} after TIME'", "'{NINA_Uptime} after TIME'")]
        [TestCase("if(has_temperature, if(has_dewpoint, \"{round(Temperature, 1)}°C 🔺{round(Temperature-DewPoint,1 )}°C\", \"{round(Temperature, 1)}°C\"), na_label)",
                  "if(has_temperature, if(has_dewpoint, \"{round(Weather_Temperature, 1)}°C 🔺{round(Weather_Temperature-Weather_DewPoint,1 )}°C\", \"{round(Weather_Temperature, 1)}°C\"), na_label)")]
        [TestCase("\"{if(IsSafe, 'safe', 'unsafe')}\"", "\"{if((Safety_Connected && Safety_IsSafe), 'safe', 'unsafe')}\"")]
        public void Rewrite_RenamesInsidePlaceholdersInStringLiterals(string source, string expected) {
            Rewrite(source).Should().Be(expected);
        }

        [TestCase("'{TIME\\'s}' + TIME", "'{TIME\\'s}' + NINA_Uptime")]
        [TestCase("'{TIME' + '}' + TIME", "'{TIME' + '}' + NINA_Uptime")]
        [TestCase("'{TIME' + TIME", "'{TIME' + NINA_Uptime")]
        public void Rewrite_LeavesPlaceholdersItCannotDelimitAsWritten(string source, string expected) {
            Rewrite(source).Should().Be(expected);
        }

        [Test]
        public void FocusPositionTemplate_SetVariable_RenamesThePlaceholderInsideTheString() {
            const string resetVariable = "NINA.Plugin.SequencerPlus.ResetVariable, NINA.Plugin.SequencerPlus";
            var upgrader = new SequencerPlusUpgrader { Name = "test", AssemblyName = "test" };
            var json = new JObject {
                ["$type"] = resetVariable,
                ["Expr"] = new JObject {
                    ["$type"] = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "\"{round(FocuserTemperature, 1)}°C\"",
                    ["Type"] = "Any"
                },
                ["Variable"] = "focuser_temperature",
                ["CValueExpr"] = null
            };
            var context = new SequenceUpgradeContext {
                Serializer = Newtonsoft.Json.JsonSerializer.CreateDefault(), RequestedType = typeof(ISequenceItem),
                Json = json, OriginalTypeString = resetVariable, Factory = null
            };

            var result = (JObject)upgrader.Upgrade(context, SequenceUpgradeStage.BeforeCreate, null);

            result["Expr"]!["Definition"]!.ToString().Should().Be("\"{round(Focuser_Temperature, 1)}°C\"");
        }
    }
}
