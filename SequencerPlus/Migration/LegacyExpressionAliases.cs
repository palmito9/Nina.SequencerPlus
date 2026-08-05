using System;
using System.Collections.Generic;
using System.Text;

namespace NINA.Plugin.SequencerPlus.Migration {
    public static class LegacyExpressionAliases {
        private static readonly IReadOnlyDictionary<string, string> Aliases =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                ["TIME"] = "NINA_Uptime",
                ["EXITCODE"] = "NINA_LastExternalScriptExitCode",
                ["TargetRA"] = "NINA_TargetRA",
                ["TargetDec"] = "NINA_TargetDec",
                ["TargetName"] = "NINA_TargetName",
                ["TargetRotation"] = "NINA_TargetRotation",
                ["TargetValid"] = "NINA_TargetValid",
                ["Altitude"] = "Mount_Altitude",
                ["Azimuth"] = "Mount_Azimuth",
                ["AtPark"] = "Mount_AtPark",
                ["RightAscension"] = "Mount_RightAscensionJ2000",
                ["Declination"] = "Mount_DeclinationJ2000",
                ["SideOfPier"] = "Mount_SideOfPier",
                ["IsSafe"] = "Safety_IsSafe",
                ["FocuserPosition"] = "Focuser_Position",
                ["FocuserTemperature"] = "Focuser_Temperature",
                ["SensorTemp"] = "Camera_Temperature",
                ["ShutterStatus"] = "Dome_ShutterStatus",
                ["DomeAzimuth"] = "Dome_Azimuth",
                ["CoverState"] = "FlatPanel_CoverState",
                ["RotatorPosition"] = "Rotator_MechanicalPosition",
                ["Image_Id"] = "Image_ImageId",
                ["Image_MeanADU"] = "Image_Mean",
                ["Image_Type"] = "Image_ImageType"
            };

        public static string Rewrite(string source) {
            if (string.IsNullOrEmpty(source)) {
                return source;
            }

            var result = new StringBuilder(source.Length);
            for (var index = 0; index < source.Length;) {
                var current = source[index];
                if (current is '\'' or '"') {
                    index = AppendQuoted(source, index, result);
                    continue;
                }
                if (char.IsLetter(current) || current == '_') {
                    var start = index++;
                    while (index < source.Length && (char.IsLetterOrDigit(source[index]) || source[index] == '_')) {
                        index++;
                    }
                    var token = source.Substring(start, index - start);
                    result.Append(Aliases.TryGetValue(token, out var replacement) ? replacement : token);
                    continue;
                }
                result.Append(current);
                index++;
            }
            return result.ToString();
        }

        private static int AppendQuoted(string source, int index, StringBuilder result) {
            var quote = source[index];
            result.Append(quote);
            index++;
            while (index < source.Length) {
                var current = source[index];
                result.Append(current);
                index++;
                if (current == '\\' && index < source.Length) {
                    result.Append(source[index]);
                    index++;
                } else if (current == quote) {
                    if (index < source.Length && source[index] == quote) {
                        result.Append(source[index]);
                        index++;
                    } else {
                        break;
                    }
                }
            }
            return index;
        }
    }
}