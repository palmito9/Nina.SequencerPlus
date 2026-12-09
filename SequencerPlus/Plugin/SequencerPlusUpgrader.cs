using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Expressions;
using NINA.Sequencer.Trigger;

using NinaExpression       = NINA.Sequencer.Logic.Expression;

// Stage 2 (Create) pre-constructs these to initialize OriginalExpr before Populate
// runs the OriginalDefinition setter (which NREs on a null OriginalExpr).
using NinaVariable         = NINA.Sequencer.SequenceItem.Expressions.Variable;
using NinaGlobalVariable   = NINA.Sequencer.SequenceItem.Expressions.GlobalVariable;

namespace NINA.Plugin.SequencerPlus {

    [ExportMetadata("Name", "SequencerPlus Upgrader")]
    [Export(typeof(ISequenceEntityUpgrader))]
    public class SequencerPlusUpgrader : ISequenceEntityUpgrader {

        private static readonly IReadOnlyDictionary<string, string> SymbolUpgradeMap =
            new Dictionary<string, string>(StringComparer.Ordinal) {
                { "TIME",                      "NINA_Uptime" },
                { "EXITCODE",                  "NINA_LastExternalScriptExitCode" },
                { "TargetRA",                  "NINA_TargetRAJ2000" },
                { "TargetDec",                 "NINA_TargetDecJ2000" },
                { "TargetName",                "NINA_TargetName" },
                { "TargetRotation",            "NINA_TargetPositionAngle" },
                { "MoonAltitude",              "NINA_MoonAltitude" },
                { "MoonIllumination",          "NINA_MoonIllumination" },
                { "SunAltitude",               "NINA_SunAltitude" },
                { "SunAzimuth",                "NINA_SunAzimuth" },
                { "LocalSiderealTime",         "NINA_LocalSiderealTime" },
                { "Altitude",                  "Mount_Altitude" },
                { "Azimuth",                   "Mount_Azimuth" },
                { "AtPark",                    "Mount_AtPark" },
                { "RightAscension",            "Mount_RightAscensionJ2000" },
                { "Declination",               "Mount_DeclinationJ2000" },
                { "SideOfPier",                "Mount_SideOfPier" },
                { "PierUnknown",               "Mount_PierUnknown" },
                { "PierEast",                  "Mount_PierEast" },
                { "PierWest",                  "Mount_PierWest" },
                // v3's IsSafe was false without a connected monitor, where NINA's Safety_IsSafe is empty.
                { "IsSafe",                    "(Safety_Connected && Safety_IsSafe)" },
                { "FocuserPosition",           "Focuser_Position" },
                { "FocuserTemperature",        "Focuser_Temperature" },
                { "SensorTemp",                "Camera_Temperature" },
                { "camera__PixelSize",         "Camera_PixelSize" },
                { "camera__XSize",             "Camera_XSize" },
                { "camera__YSize",             "Camera_YSize" },
                { "camera__CoolerPower",       "Camera_CoolerPower" },
                { "camera__CoolerOn",          "Camera_CoolerOn" },
                { "ShutterStatus",             "Dome_ShutterStatus" },
                { "ShutterNone",               "Dome_ShutterUnknown" },
                { "ShutterOpen",               "Dome_ShutterOpen" },
                { "ShutterClosed",             "Dome_ShutterClosed" },
                { "ShutterOpening",            "Dome_ShutterOpening" },
                { "ShutterClosing",            "Dome_ShutterClosing" },
                { "ShutterError",              "Dome_ShutterError" },
                { "DomeAzimuth",               "Dome_Azimuth" },
                { "CoverState",                "FlatPanel_CoverState" },
                { "CoverUnknown",              "FlatPanel_CoverUnknown" },
                { "CoverNeitherOpenNorClosed", "FlatPanel_CoverNeitherOpenNorClosed" },
                { "CoverClosed",               "FlatPanel_CoverClosed" },
                { "CoverOpen",                 "FlatPanel_CoverOpen" },
                { "CoverError",                "FlatPanel_CoverError" },
                { "CoverNotPresent",           "FlatPanel_CoverNotPresent" },
                { "RotatorPosition",           "Rotator_MechanicalPosition" },
                { "CurrentFilter",             "FilterWheel_CurrentFilterIndex" },
                { "CloudCover",                "Weather_CloudCover" },
                { "DewPoint",                  "Weather_DewPoint" },
                { "Humidity",                  "Weather_Humidity" },
                { "Pressure",                  "Weather_Pressure" },
                { "RainRate",                  "Weather_RainRate" },
                { "SkyBrightness",             "Weather_SkyBrightness" },
                { "SkyQuality",                "Weather_SkyQuality" },
                { "SkyTemperature",            "Weather_SkyTemperature" },
                { "StarFWHM",                  "Weather_StarFWHM" },
                { "Temperature",               "Weather_Temperature" },
                { "WindDirection",             "Weather_WindDirection" },
                { "WindGust",                  "Weather_WindGust" },
                { "WindSpeed",                 "Weather_WindSpeed" },
                { "HFR",                       "Image_HFR" },
                { "StarCount",                 "Image_StarCount" },
                { "FWHM",                      "Image_FWHM" },
                { "Eccentricity",              "Image_Eccentricity" },
                { "Image_Id",                  "Image_ImageId" },
                { "Image_MeanADU",             "Image_Mean" },
                { "Image_Type",                "Image_ImageType" },
                { "TS_WaitStart",              "TS_NextTargetStart" },
                { "TS_TargetName",             "TS_CurrentTargetName" },
                { "TS_ProjectName",            "TS_CurrentProjectName" },
                { "TS_Target_Rotation",        "TS_CurrentTargetRotation" },
                { "TS_Target_RA",              "TS_CurrentTargetRA" },
                { "TS_Target_Dec",             "TS_CurrentTargetDec" },
            };

        // Sequencer+ 3 named a filter Filter_ + its name without the characters other than letters, digits, '.' and '_'
        // (My IR Filter: Filter_MyIRFilter); NINA 3.3 publishes Filter_ + SymbolBroker.SanitizeIdentifier(name), which
        // puts '_' for each such character and before a leading digit (Filter_My_IR_Filter).  The names come from the
        // active profile's filter list when a file opens, as Sequencer+ 3 took them from it.
        internal static Func<IEnumerable<string>> FilterNames = ActiveProfileFilterNames;

        // Sequencer+ 3's roof names keep their names, under which Sequencer+ 4 publishes them. Sequencer Powerups publishes
        // them too, so while it is installed they take the SequencerPlus_ prefix, and the warning on the names both plugins
        // define says so.
        private static readonly IReadOnlyDictionary<string, string> PowerupsRoofRenames =
            new Dictionary<string, string>(StringComparer.Ordinal) {
                { "RoofStatus",           "SequencerPlus_RoofStatus" },
                { "RoofNotOpen",          "SequencerPlus_RoofNotOpen" },
                { "RoofOpen",             "SequencerPlus_RoofOpen" },
                { "RoofCannotOpenOrRead", "SequencerPlus_RoofCannotOpenOrRead" },
            };

        private const string RoofPrefix = "SequencerPlus_Roof";

        private sealed class SymbolAliases {
            public bool Powerups;
            public string[] Names;
            public IReadOnlyDictionary<string, string> Map;
        }

        private static SymbolAliases symbolAliases;

        private static IEnumerable<string> ActiveProfileFilterNames() {
            try {
                return SequencerPlusPlugin.ProfileService?.ActiveProfile?.FilterWheelSettings?.FilterWheelFilters?
                    .Where(filter => filter != null).Select(filter => filter.Name).ToList() ?? Enumerable.Empty<string>();
            } catch (Exception ex) {
                Logger.Warning($"Upgrader: the profile's filter names could not be read, Filter_ names stay as they are: {ex.Message}");
                return Enumerable.Empty<string>();
            }
        }

        // Sequencer+ 3's Filter_ name of each filter, where NINA 3.3's differs.  Sequencer+ 3 kept the first of two filters
        // with the same name; a name with a dot could not be read in its expressions.  A name that NINA 3.3 publishes for a
        // filter of the profile stays, as an expression written for NINA 3.3 may use it.
        internal static IReadOnlyDictionary<string, string> FilterSymbolRenames(IEnumerable<string> filterNames) {
            List<string> names = (filterNames ?? Enumerable.Empty<string>()).Where(name => name != null).ToList();
            var published = new HashSet<string>(names.Select(SymbolBroker.SanitizeIdentifier), StringComparer.OrdinalIgnoreCase);
            var renames = new Dictionary<string, string>(StringComparer.Ordinal);
            var taken = new HashSet<string>(StringComparer.Ordinal);
            foreach (string name in names) {
                string v3Name = V3SymbolName(name);
                if (v3Name.Length == 0 || v3Name.Contains('.') || !taken.Add(v3Name) || published.Contains(v3Name)) continue;
                renames["Filter_" + v3Name] = "Filter_" + SymbolBroker.SanitizeIdentifier(name);
            }
            return renames;
        }

        // Sequencer+ 3's RemoveSpecialCharacters.
        private static string V3SymbolName(string name) =>
            new string(name.Where(c => (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || c == '.' || c == '_').ToArray());

        // SymbolUpgradeMap with the filter renames of the active profile, made again when its filter names change.
        private static IReadOnlyDictionary<string, string> CurrentSymbolAliases() {
            string[] names = (FilterNames?.Invoke() ?? Enumerable.Empty<string>()).ToArray();
            bool powerups = PowerupsOverlap.PowerupsInstalled();
            SymbolAliases known = symbolAliases;
            if (known != null && known.Powerups == powerups && known.Names.SequenceEqual(names, StringComparer.Ordinal)) return known.Map;

            IReadOnlyDictionary<string, string> map = SymbolUpgradeMap;
            IReadOnlyDictionary<string, string> renames = FilterSymbolRenames(names);
            if (renames.Count > 0 || powerups) {
                var merged = new Dictionary<string, string>(SymbolUpgradeMap, StringComparer.Ordinal);
                foreach (KeyValuePair<string, string> rename in renames) merged[rename.Key] = rename.Value;
                if (powerups) {
                    foreach (KeyValuePair<string, string> rename in PowerupsRoofRenames) merged[rename.Key] = rename.Value;
                }
                map = merged;
                if (renames.Count > 0) {
                    Logger.Info("Upgrader: Sequencer+ 3 filter names become NINA 3.3's: " + string.Join(", ", renames.Select(r => r.Key + " -> " + r.Value)));
                }
            }
            symbolAliases = new SymbolAliases { Powerups = powerups, Names = names, Map = map };
            return map;
        }

        public required string Name { get; set; }
        public required string AssemblyName { get; set; }
        public SequenceUpgradeStage Stages => (SequenceUpgradeStage)15;
        public static ISequencerFactory Factory { get; set; }

        public bool CanUpgrade(SequenceUpgradeContext context, SequenceUpgradeStage stage) => true;

        // ──────────────────────────────────────────────────────────────────
        // Stage 1: BeforeCreate.  This is the canonical NINA ISequenceEntityUpgrader
        // pattern (see NINA.Test/Sequencer/Serialization/JsonCreationConverterTest
        // .cs `TrackingUpgrader`): rewrite the v3 JObject in-place to a v4-shaped
        // JObject — change `$type` to the NINA-native v4 type, rename property
        // keys, reshape nested v3 `Expr` objects to v4 `Expression` objects.
        //
        // NINA's JsonCreationConverter then runs its default Create with the
        // rewritten `$type`, calls Factory.GetItem<T>() to instantiate the v4
        // class, then Populate() writes the v4-shaped properties.  Nothing in
        // Stage 8 (AfterPopulate) is required for these redirected types — the
        // namespace early-out in UpgradeInstruction skips them.
        //
        // The Variable family (Variable / GlobalVariable) is the ONE exception:
        // NINA's parameterless ctor leaves OriginalExpr=null and Populate's
        // OriginalDefinition setter then NREs.  Stage 2 (Create) handles that
        // by pre-constructing with InitOriginalExpr.
        // ──────────────────────────────────────────────────────────────────
        public static JObject Stage1TypeRedirect(string originalType, JObject json) {
            if (originalType == null || json == null) return null;
            switch (originalType) {
                // ─── Containers ───────────────────────────────────────────
                case "NINA.Plugin.SequencerPlus.TemplateContainer, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Plugin.SequencerPlus.IfContainer, NINA.Plugin.SequencerPlus";
                    return json;

                // ─── Variable family (SetVariable / SetConstant / SetGlobalVariable)
                // → NINA.Sequencer.SequenceItem.Expressions.Variable / GlobalVariable
                // v3 shape was (Variable: string, OValueExpr: string) or older
                // (Identifier: string, OriginalDefinition: string).  Stage 2 will
                // also pre-construct so Populate's OriginalDefinition setter works.
                case "NINA.Plugin.SequencerPlus.SetVariable, NINA.Plugin.SequencerPlus":
                case "NINA.Plugin.SequencerPlus.SetConstant, NINA.Plugin.SequencerPlus":
                case "NINA.Plugin.SequencerPlus.OldSetVariable, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.Expressions.Variable, NINA.Sequencer";
                    RewriteVariableShape(json);
                    return json;
                case "NINA.Plugin.SequencerPlus.SetGlobalVariable, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.Expressions.GlobalVariable, NINA.Sequencer";
                    RewriteVariableShape(json);
                    return json;

                // ─── ResetVariable / ResetVariableToDate ──────────────────
                case "NINA.Plugin.SequencerPlus.ResetVariable, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.Expressions.ResetVariable, NINA.Sequencer";
                    ReshapeV3Expr(json, "Expr");
                    json.Remove("CValueExpr");
                    return json;
                case "NINA.Plugin.SequencerPlus.ResetVariableToDate, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.Expressions.ResetVariableToDate, NINA.Sequencer";
                    ReshapeV3Expr(json, "Expr");
                    json.Remove("CValueExpr");
                    return json;

                // ─── Telescope ────────────────────────────────────────────
                case "NINA.Plugin.SequencerPlus.SlewToAltAz, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.Telescope.SlewScopeToAltAz, NINA.Sequencer";
                    ReshapeV3Expr(json, "AltExpr", "AltExpression");
                    ReshapeV3Expr(json, "AzExpr",  "AzExpression");
                    return json;
                case "NINA.Plugin.SequencerPlus.SlewToRADec, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.Telescope.SlewScopeToRaDec, NINA.Sequencer";
                    ReshapeV3Expr(json, "RAExpr",  "RaExpression");
                    ReshapeV3Expr(json, "DecExpr", "DecExpression");
                    return json;
                case "NINA.Plugin.SequencerPlus.Center, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.Platesolving.Center, NINA.Sequencer";
                    ReshapeV3Expr(json, "RAExpr",  "RaExpression");
                    ReshapeV3Expr(json, "DecExpr", "DecExpression");
                    return json;

                // ─── Focuser / Rotator / Dome / Switch ────────────────────
                case "NINA.Plugin.SequencerPlus.MoveFocuserAbsolute, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.Focuser.MoveFocuserAbsolute, NINA.Sequencer";
                    ReshapeV3Expr(json, "PExpr", "PositionExpression");
                    return json;
                case "NINA.Plugin.SequencerPlus.MoveFocuserRelative, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.Focuser.MoveFocuserRelative, NINA.Sequencer";
                    ReshapeV3Expr(json, "PExpr", "RelativePositionExpression");
                    return json;
                case "NINA.Plugin.SequencerPlus.MoveRotatorMechanical, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.Rotator.MoveRotatorMechanical, NINA.Sequencer";
                    ReshapeV3Expr(json, "RExpr", "MechanicalPositionExpression");
                    return json;
                case "NINA.Plugin.SequencerPlus.SlewDomeAzimuth, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.Dome.SlewDomeAzimuth, NINA.Sequencer";
                    ReshapeV3Expr(json, "AzExpr", "AzimuthDegreesExpression");
                    return json;
                case "NINA.Plugin.SequencerPlus.SetSwitchValue, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.Switch.SetSwitchValue, NINA.Sequencer";
                    ReshapeV3Expr(json, "ValueExpr", "ValueExpression");
                    return json;

                // ─── Filter wheel ─────────────────────────────────────────
                // Sequencer+ 4 has no Switch Filter +: without this redirect a v3 Switch Filter + loads as
                // an Unknown instruction.
                case "NINA.Plugin.SequencerPlus.SwitchFilter, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.FilterWheel.SwitchFilter, NINA.Sequencer";
                    RewriteSwitchFilterShape(json);
                    return json;

                // ─── Camera ───────────────────────────────────────────────
                case "NINA.Plugin.SequencerPlus.CoolCamera, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.Camera.CoolCamera, NINA.Sequencer";
                    ReshapeV3Expr(json, "TempExpr", "TemperatureExpression");
                    ReshapeV3Expr(json, "DurExpr",  "DurationExpression");
                    return json;

                // ─── Utility ──────────────────────────────────────────────
                case "NINA.Plugin.SequencerPlus.WaitForTimeSpan, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.Utility.WaitForTimeSpan, NINA.Sequencer";
                    ReshapeV3Expr(json, "WaitExpr", "TimeExpression");
                    return json;
                case "NINA.Plugin.SequencerPlus.WaitUntil, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.Utility.WaitUntil, NINA.Sequencer";
                    UseV3PredicateText(json, "PredicateExpr");
                    ReshapeV3Expr(json, "PredicateExpr", "PredicateExpression");
                    return json;
                case "NINA.Plugin.SequencerPlus.Log, NINA.Plugin.SequencerPlus":
                    // v3 Log → NINA Annotation.  v3 had Script (string), v4 Annotation has Text.
                    json["$type"] = "NINA.Sequencer.SequenceItem.Utility.Annotation, NINA.Sequencer";
                    if (json.ContainsKey("Script") && !json.ContainsKey("Text")) {
                        json["Text"] = json["Script"];
                        json.Remove("Script");
                    }
                    // As for External Script +: upgrade the symbols in the {expression} placeholders.
                    UpgradePlaceholders(json, "Text");
                    return json;

                // ─── Conditions ───────────────────────────────────────────
                case "NINA.Plugin.SequencerPlus.LoopWhile, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.Conditions.LoopWhile, NINA.Sequencer";
                    UseV3PredicateText(json, "PredicateExpr");
                    ReshapeV3Expr(json, "PredicateExpr", "PredicateExpression");
                    return json;

                // ─── Triggers ─────────────────────────────────────────────
                case "NINA.Plugin.SequencerPlus.DitherAfterExposures, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.Trigger.Guider.DitherAfterExposures, NINA.Sequencer";
                    ReshapeV3Expr(json, "AfterExpr", "AfterExposuresExpression");
                    return json;

                // ─── Imaging — simple ─────────────────────────────────────
                case "NINA.Plugin.SequencerPlus.TakeExposure, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.Imaging.TakeExposure, NINA.Sequencer";
                    ReshapeV3Expr(json, "EExpr", "ExposureTimeExpression");
                    ReshapeV3Expr(json, "GExpr", "GainExpression");
                    ReshapeV3Expr(json, "OExpr", "OffsetExpression");
                    return json;

                // ─── Imaging — containers ─────────────────────────────────
                // Only the outer $type is redirected.  NINA's recursive
                // deserialization processes inner Items independently, so
                // each inner v3 item goes through its own Stage 1 redirect.
                // The container's own v3 settings are carried over first (see CarryV3SmartExposureSettings).
                case "NINA.Plugin.SequencerPlus.TakeManyExposures, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.Imaging.TakeManyExposures, NINA.Sequencer";
                    ReshapeV3Expr(json, "IterExpr", "IterationsExpression");
                    return json;
                case "NINA.Plugin.SequencerPlus.SmartExposure, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.Imaging.SmartExposure, NINA.Sequencer";
                    CarryV3SmartExposureSettings(json);
                    return json;
                case "NINA.Plugin.SequencerPlus.SmartSubframeExposure, NINA.Plugin.SequencerPlus":
                    return RewriteV3SmartSubframeExposure(json);
                case "NINA.Plugin.SequencerPlus.TrainedFlatExposure, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.FlatDevice.TrainedFlatExposure, NINA.Sequencer";
                    CarryV3TrainedFlatSettings(json);
                    return json;
                case "NINA.Plugin.SequencerPlus.TrainedDarkFlatExposure, NINA.Plugin.SequencerPlus":
                    json["$type"] = "NINA.Sequencer.SequenceItem.FlatDevice.TrainedDarkFlatExposure, NINA.Sequencer";
                    CarryV3TrainedFlatSettings(json);
                    return json;

                // ─── Removed plugin types — redirect to surviving equivalents ─────
                case "NINA.Plugin.SequencerPlus.RelaxedLoop, NINA.Plugin.SequencerPlus":
                    // Old RelaxedLoop (category "Sequencer+ (Sequence)") → LoopTrigger
                    // (same display name, same JSON shape: TriggerRunner [JsonProperty]).
                    json["$type"] = "NINA.Plugin.SequencerPlus.LoopTrigger, NINA.Plugin.SequencerPlus";
                    return json;
                case "NINA.Plugin.SequencerPlus.ExternalScript, NINA.Plugin.SequencerPlus": {
                    // Plugin "External Script +" stays an S+ External Script +; upgrade
                    // symbol names in any {expression} placeholders of its Script.
                    UpgradePlaceholders(json, "Script");
                    return json;
                }
                case "NINA.Plugin.SequencerPlus.IfConstant, NINA.Plugin.SequencerPlus": {
                    // Plugin "If" (IfConstant : IfCommand : SequenceItem) →
                    // NINA ConditionalContainer (SequenceContainer).
                    json["$type"] = "NINA.Sequencer.Container.ConditionalContainer, NINA.Sequencer";
                    UseV3PredicateText(json, "IfExpr");
                    // v3 format carries IfExpr; v4 already has PredicateExpression in NINA shape.
                    if (json["IfExpr"] is JObject ifExpr && json["PredicateExpression"] == null) {
                        string def = ifExpr["Expression"]?.ToString();
                        if (!string.IsNullOrEmpty(def)) {
                            json["PredicateExpression"] = new JObject {
                                ["$type"]      = "NINA.Sequencer.Logic.Expression, NINA.Sequencer",
                                ["Definition"] = UpdateSymbols(def)
                            };
                        }
                    }
                    json.Remove("IfExpr");
                    // Remove Predicate scalar: null/string in v3, double in v4.  ConditionalContainer
                    // also generates [JsonProperty] partial double Predicate, so Populate re-fills it.
                    json.Remove("Predicate");
                    // IfCommand serializes Items as [JsonProperty] at top level (delegates to
                    // Instructions.Items), so v4 JSON already has top-level Items.  For old v3
                    // sequences that may lack the top-level Items key, extract from Instructions.
                    // Use DeepClone() to avoid Newtonsoft parent-management conflicts.
                    if (json["Items"] == null && json["Instructions"] is JObject instrObj && instrObj["Items"] is JObject instrItems) {
                        JObject items = (JObject)instrItems.DeepClone();
                        // The items' "Parent": {"$ref"} names the removed Instructions container, which would
                        // resolve to null: point them at this container, as RewriteIfThenElse does.
                        if (json["$id"] != null && items["$values"] is JArray values) {
                            foreach (JToken token in values) {
                                if (token is JObject item && item["Parent"] != null)
                                    item["Parent"] = new JObject { ["$ref"] = json["$id"].ToString() };
                            }
                        }
                        json["Items"] = items;
                    }
                    json.Remove("Instructions");
                    return json;
                }
                case "NINA.Plugin.SequencerPlus.IfThenElse, NINA.Plugin.SequencerPlus":
                    return RewritePowerups4IfThenElse(json) ?? RewriteIfThenElse(json);

                // ─── Sequencer Powerups 4 shapes ──────────────────────────
                case "NINA.Plugin.SequencerPlus.OnceSafe, NINA.Plugin.SequencerPlus":
                case "NINA.Plugin.SequencerPlus.IfFailed, NINA.Plugin.SequencerPlus":
                case "NINA.Plugin.SequencerPlus.IfTimeout, NINA.Plugin.SequencerPlus":
                case "NINA.Plugin.SequencerPlus.RepeatUntilAllSucceed, NINA.Plugin.SequencerPlus":
                    return RewritePowerups4Container(TypeName(originalType), json);
                case "NINA.Plugin.SequencerPlus.GNSSend, NINA.Plugin.SequencerPlus":
                case "NINA.Plugin.SequencerPlus.GSSend, NINA.Plugin.SequencerPlus":
                    return RewritePowerups4Container(TypeName(originalType), json) ?? UpgradeSentMessage(TypeName(originalType), json);
                case "NINA.Plugin.SequencerPlus.DIYTrigger, NINA.Plugin.SequencerPlus":
                case "NINA.Plugin.SequencerPlus.InterruptTrigger, NINA.Plugin.SequencerPlus":
                    return RewritePowerups4TriggerInstructions(TypeName(originalType), json);
                case MeridianFlipConversion.DIYMeridianFlipType:
                    return MeridianFlipConversion.Convert(json, null);

                // ─── Functions ────────────────────────────────────────────
                case "NINA.Plugin.SequencerPlus.Call, NINA.Plugin.SequencerPlus":
                    return RewriteV3Call(json);
                case "NINA.Plugin.SequencerPlus.Return, NINA.Plugin.SequencerPlus": {
                    json["$type"] = "NINA.Plugin.SequencerPlus.ReturnFunction, NINA.Plugin.SequencerPlus";
                    string returned = V3ExprDefinition(json["RExpr"]);
                    if (!string.IsNullOrEmpty(returned)) json["ReturnValueDefinition"] = UpdateSymbols(returned);
                    json.Remove("RExpr");
                    json.Remove("RelativePositionExpr");
                    return json;
                }
            }
            return null;
        }

        // ──────────────────────────────────────────────────────────────────
        // v3 Call (Arg1Expr..Arg6Expr, ResultExpr, TemplateName) → v4 Call Function.  v3 passed each non-empty
        // argument to the template as a variable named Arg1..Arg6, and Return set the variable that ResultExpr
        // names; Call Function passes labelled arguments and returns into Result.
        // ──────────────────────────────────────────────────────────────────
        public static JObject RewriteV3Call(JObject json) {
            json["$type"] = "NINA.Plugin.SequencerPlus.CallFunction, NINA.Plugin.SequencerPlus";
            var arguments = new JArray();
            for (int n = 1; n <= 6; n++) {
                string definition = V3ExprDefinition(json["Arg" + n + "Expr"]);
                if (!string.IsNullOrEmpty(definition)) {
                    arguments.Add(new JObject {
                        ["$type"]      = "NINA.Plugin.SequencerPlus.ExpressionArg, NINA.Plugin.SequencerPlus",
                        ["Expression"] = NinaExpressionJson(definition),
                        ["Label"]      = "Arg" + n
                    });
                }
                json.Remove("Arg" + n + "Expr");
            }
            json["Arguments"] = new JObject {
                ["$type"]   = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Plugin.SequencerPlus.ExpressionArg, NINA.Plugin.SequencerPlus]], System.ObjectModel",
                ["$values"] = arguments
            };
            json["Result"] = V3ExprDefinition(json["ResultExpr"]) ?? string.Empty;
            json.Remove("ResultExpr");
            // v3's IfCommand containers: the empty Condition and the Instructions that held the running template.
            json.Remove("Condition");
            json.Remove("Instructions");
            if (json["Strategy"] == null) {
                json["Strategy"] = new JObject { ["$type"] = "NINA.Sequencer.Container.ExecutionStrategy.SequentialStrategy, NINA.Sequencer" };
            }
            return json;
        }

        // ──────────────────────────────────────────────────────────────────
        // v3 "If/Then/Else" (IfCommand: IfExpr + Instructions + ElseInstructions)
        // → v4 IfThenElse (ConditionalContainer: PredicateExpression + Items + ElseInstructions).
        // JSON already in the v4 shape has neither IfExpr nor Instructions and is left untouched.
        //
        // v3 items reference their container through "Parent": {"$ref"}.  The Then items'
        // container (Instructions) is removed here, so their refs are pointed at the
        // IfThenElse itself; v3 attached ElseInstructions to the grandparent, so it is
        // re-pointed too.  Collections serialise as { "$id", "$values": [...] }.
        // ──────────────────────────────────────────────────────────────────
        public static JObject RewriteIfThenElse(JObject json) {
            if (json["IfExpr"] == null && json["Instructions"] == null) return null;

            UseV3PredicateText(json, "IfExpr");
            string def = (json["IfExpr"] as JObject)?["Expression"]?.ToString();
            if (!string.IsNullOrEmpty(def) && json["PredicateExpression"] == null) {
                json["PredicateExpression"] = new JObject {
                    ["$type"]      = "NINA.Sequencer.Logic.Expression, NINA.Sequencer",
                    ["Definition"] = UpdateSymbols(def)
                };
            }
            json.Remove("IfExpr");
            json.Remove("Predicate");
            json.Remove("Condition");

            JObject selfRef = json["$id"] != null ? new JObject { ["$ref"] = json["$id"].ToString() } : null;

            if (json["Items"] == null && json["Instructions"] is JObject instrObj && instrObj["Items"] is JObject instrItems) {
                JObject items = (JObject)instrItems.DeepClone();
                if (selfRef != null && items["$values"] is JArray values) {
                    foreach (JToken token in values) {
                        if (token is JObject item && item["Parent"] != null) item["Parent"] = selfRef.DeepClone();
                    }
                }
                json["Items"] = items;
            }
            json.Remove("Instructions");

            if (json["ElseInstructions"] is JObject elseObj) {
                elseObj["$type"] = "NINA.Plugin.SequencerPlus.ElseContainer, NINA.Plugin.SequencerPlus";
                if (selfRef != null && elseObj["Parent"] != null) elseObj["Parent"] = selfRef.DeepClone();
            }
            return json;
        }

        // ──────────────────────────────────────────────────────────────────
        // Sequencer Powerups 4 files, after the Options page's "Powerups ⟹ Sequencer+" renamed their types.  Powerups 4
        // saves some instructions in shapes that neither Sequencer+ 3 nor 4 has; the rewrites below give them the shapes
        // Sequencer+ 4 saves.  Each is recognized by a Powerups 4 feature that no Sequencer+ file has.  Powerups 4's
        // expressions are NINA 3.3 expressions already, so their symbols are kept as they are.
        // ──────────────────────────────────────────────────────────────────
        private const string IfContainerType = "NINA.Plugin.SequencerPlus.IfContainer, NINA.Plugin.SequencerPlus";
        private const string SequentialContainerType = "NINA.Sequencer.Container.SequentialContainer, NINA.Sequencer";
        private const string Powerups4BranchType = "NINA.Plugin.SequencerPlus.IfThenElseBranchContainer, NINA.Plugin.SequencerPlus";

        private static JArray Values(JToken collection) => (collection as JObject)?["$values"] as JArray;

        private static List<JToken> Entries(JToken collection) => Values(collection)?.ToList() ?? new List<JToken>();

        private static JObject Collection(string elementType, IEnumerable<JToken> entries) => new JObject {
            ["$type"]   = "System.Collections.ObjectModel.ObservableCollection`1[[" + elementType + "]], System.ObjectModel",
            ["$values"] = new JArray(entries.Select(e => e.DeepClone()))
        };

        // Points each entry's Parent at the container that holds it now.
        private static void Reparent(JToken collection, string containerId) {
            if (containerId == null || Values(collection) is not JArray values) return;
            foreach (JObject entry in values.OfType<JObject>()) entry["Parent"] = new JObject { ["$ref"] = containerId };
        }

        // A container as NINA saves one; its conditions, items and triggers are pointed at it.
        private static JObject SavedContainer(string type, string id, JToken name, JToken parent, bool isExpanded,
                IEnumerable<JToken> conditions, IEnumerable<JToken> items, IEnumerable<JToken> triggers) {
            var container = new JObject();
            if (id != null) container["$id"] = id;
            container["$type"]      = type;
            container["Strategy"]   = new JObject { ["$type"] = "NINA.Sequencer.Container.ExecutionStrategy.SequentialStrategy, NINA.Sequencer" };
            container["Name"]       = name?.DeepClone() ?? JValue.CreateNull();
            container["Conditions"] = Collection("NINA.Sequencer.Conditions.ISequenceCondition, NINA.Sequencer", conditions);
            container["IsExpanded"] = isExpanded;
            container["Items"]      = Collection("NINA.Sequencer.SequenceItem.ISequenceItem, NINA.Sequencer", items);
            container["Triggers"]   = Collection("NINA.Sequencer.Trigger.ISequenceTrigger, NINA.Sequencer", triggers);
            container["Parent"]     = parent?.DeepClone() ?? JValue.CreateNull();
            container["ErrorBehavior"] = 0;
            container["Attempts"]   = 1;
            Reparent(container["Conditions"], id);
            Reparent(container["Items"], id);
            Reparent(container["Triggers"], id);
            return container;
        }

        // "NINA.Plugin.SequencerPlus.OnceSafe, NINA.Plugin.SequencerPlus" → "OnceSafe"
        private static string TypeName(string assemblyQualifiedType) {
            string fullName = assemblyQualifiedType.Split(',')[0];
            return fullName.Substring(fullName.LastIndexOf('.') + 1);
        }

        private static bool IsPowerups4Branch(JToken token) =>
            token is JObject o && o["$type"]?.ToString() == Powerups4BranchType;

        // Powerups 4 writes the branch kind as a number (Then 0, Else 1); its name is accepted too.
        private static bool IsElseBranch(JObject branch) {
            JToken kind = branch["BranchKind"];
            return kind != null && (kind.Type == JTokenType.Integer ? (int)kind == 1 : string.Equals(kind.ToString(), "Else", StringComparison.OrdinalIgnoreCase));
        }

        private static bool HasOwnConditionsOrTriggers(JObject container) =>
            Entries(container["Conditions"]).Count > 0 || Entries(container["Triggers"]).Count > 0;

        // ──────────────────────────────────────────────────────────────────
        // Powerups 4 "If-Then-Else": a container whose Items are its Then and Else branches (IfThenElseBranchContainer,
        // BranchKind 0 and 1), with the condition's text in Predicate.  Sequencer+ 4's IfThenElse holds the Then
        // instructions in Items and the Else instructions in ElseInstructions, and saves Predicate as the condition's
        // number.  The Else branch becomes the ElseContainer (its own conditions and triggers stay on it); the Then
        // branch's instructions move up into Items, or, when that branch has conditions or triggers of its own, the
        // branch stays in Items as a Sequential Instruction Set that keeps them.
        // ──────────────────────────────────────────────────────────────────
        public static JObject RewritePowerups4IfThenElse(JObject json) {
            JArray values = Values(json["Items"]);
            if (values == null || !values.Any(IsPowerups4Branch)) return null;
            string selfId = json["$id"]?.ToString();

            JObject elseBranch = values.OfType<JObject>().FirstOrDefault(b => IsPowerups4Branch(b) && IsElseBranch(b));
            var thenItems = new List<JToken>();
            foreach (JToken entry in values) {
                if (ReferenceEquals(entry, elseBranch)) continue;
                if (entry is JObject branch && IsPowerups4Branch(branch)) {
                    if (HasOwnConditionsOrTriggers(branch)) {
                        branch["$type"] = SequentialContainerType;
                        branch.Remove("BranchKind");
                        thenItems.Add(branch);
                    } else {
                        thenItems.AddRange(Entries(branch["Items"]));
                    }
                } else {
                    thenItems.Add(entry);
                }
            }
            json["Items"] = Collection("NINA.Sequencer.SequenceItem.ISequenceItem, NINA.Sequencer", thenItems);
            Reparent(json["Items"], selfId);

            if (elseBranch != null) {
                var elseContainer = (JObject)elseBranch.DeepClone();
                elseContainer["$type"] = "NINA.Plugin.SequencerPlus.ElseContainer, NINA.Plugin.SequencerPlus";
                elseContainer.Remove("BranchKind");
                if (selfId != null) elseContainer["Parent"] = new JObject { ["$ref"] = selfId };
                json.Remove("ElseInstructions");
                json.Property("$type")?.AddAfterSelf(new JProperty("ElseInstructions", elseContainer));
            }

            // Powerups 4's Predicate is the condition's text, which PredicateExpression holds too.
            json.Remove("Predicate");
            json.Remove("Instructions");
            json.Remove("ShowConditionsAndTriggers");
            json.Remove("ShowThenBranchConditionsAndTriggers");
            json.Remove("ShowElseBranchConditionsAndTriggers");
            return json;
        }

        // ──────────────────────────────────────────────────────────────────
        // Powerups 4 saves Once Safe, If Fails, If Timed Out, Repeat Until All Succeed, Send via GNS and Send via Ground
        // Station as containers (Strategy, Conditions, Items, Triggers).  Sequencer+ 4's are instructions that hold their
        // instructions in an If container (Instructions) and the instruction they watch or send in another (Condition):
        //   • Items become Instructions' items; when the container has conditions or triggers of its own, they go with
        //     those items into a Sequential Instruction Set inside Instructions, where they keep acting on them;
        //   • Once Safe's Instructions get the Loop (1) and Safety Monitor conditions Sequencer+ 4 gives a new Once Safe;
        //   • If Fails and If Timed Out: the watched instruction (CheckInstruction) goes into Condition;
        //   • Send via GNS and Send via Ground Station: Powerups 4 keeps the instruction to send in Items (Send via GNS
        //     also saves a Condition of its own, which follows them), Sequencer+ 4 in Condition; their own conditions and
        //     triggers stay on Instructions;
        //   • Repeat Until All Succeed's wait and If Timed Out's Time carry the same names in both.
        // ──────────────────────────────────────────────────────────────────
        public static JObject RewritePowerups4Container(string typeName, JObject json) {
            if (json["Strategy"] == null || json["Items"] is not JObject || json["Instructions"] is JObject) return null;
            string selfId = json["$id"]?.ToString();
            string instructionsId = selfId == null ? null : selfId + ".Instructions";
            string conditionId = selfId == null ? null : selfId + ".Condition";
            JToken parent = json["Parent"];
            bool isExpanded = json["IsExpanded"]?.Type == JTokenType.Boolean ? (bool)json["IsExpanded"] : true;
            List<JToken> items = Entries(json["Items"]);
            List<JToken> conditions = Entries(json["Conditions"]);
            List<JToken> triggers = Entries(json["Triggers"]);

            bool sends = typeName == "GSSend" || typeName == "GNSSend";
            var watched = new List<JToken>();
            var instructionItems = new List<JToken>();
            var instructionConditions = new List<JToken>();
            var instructionTriggers = new List<JToken>();
            if (sends) {
                watched.AddRange(items);
                if (json["Condition"] is JObject ownCondition) watched.AddRange(Entries(ownCondition["Items"]));
                instructionConditions.AddRange(conditions);
                instructionTriggers.AddRange(triggers);
            } else {
                if (json["CheckInstruction"] is JObject checkInstruction) watched.Add(checkInstruction);
                if (conditions.Count > 0 || triggers.Count > 0) {
                    instructionItems.Add(SavedContainer(SequentialContainerType, selfId == null ? null : selfId + ".Set", json["Name"],
                        null, isExpanded, conditions, items, triggers));
                } else {
                    instructionItems.AddRange(items);
                }
            }
            if (typeName == "OnceSafe") {
                instructionConditions.InsertRange(0, new JToken[] {
                    new JObject {
                        ["$type"]                = "NINA.Sequencer.Conditions.LoopCondition, NINA.Sequencer",
                        ["CompletedIterations"]  = 0,
                        ["IterationsExpression"] = new JObject { ["$type"] = "NINA.Sequencer.Logic.Expression, NINA.Sequencer", ["Definition"] = "1" },
                        ["Iterations"]           = 1,
                        ["IterationsDefinition"] = "1"
                    },
                    new JObject { ["$type"] = "NINA.Sequencer.Conditions.SafetyMonitorCondition, NINA.Sequencer" }
                });
            }

            bool hasCondition = sends || typeName == "IfFailed" || typeName == "IfTimeout";
            JObject condition = hasCondition
                ? SavedContainer(IfContainerType, conditionId, null, parent, true, new JToken[0], watched, new JToken[0])
                : null;
            JObject instructions = SavedContainer(IfContainerType, instructionsId, null, parent, isExpanded,
                instructionConditions, instructionItems, instructionTriggers);

            if (typeName == "IfTimeout" && json["TimeDefinition"]?.ToString() is string timeDefinition && timeDefinition.Length > 0
                    && timeDefinition.Trim() != json["Time"]?.ToString()) {
                Logger.Warning($"Powerups 4 If Timed Out: Sequencer+ 4 takes the time in seconds as a number; the expression '{timeDefinition}' is not kept, the time stays {json["Time"]}");
            }

            // Rebuilt in the order Sequencer+ 4 saves: the instruction's own values, Condition, Instructions, Parent, ...
            var dropped = new HashSet<string>(StringComparer.Ordinal) {
                "$id", "$type", "Condition", "Instructions", "Parent", "Strategy", "Name", "Conditions", "IsExpanded", "Items",
                "Triggers", "ShowConditionsAndTriggers", "CheckInstruction", "TimeExpression", "TimeDefinition", "iWaitExpr"
            };
            var first = new List<JProperty>();
            var rest = new List<JProperty>();
            foreach (JProperty property in json.Properties().ToList()) {
                if (dropped.Contains(property.Name)) continue;
                if (property.Name == "Time" || property.Name == "WaitExpression") first.Add(new JProperty(property.Name, property.Value.DeepClone()));
                else rest.Add(new JProperty(property.Name, property.Value.DeepClone()));
            }
            JToken id = json["$id"]?.DeepClone();
            JToken type = json["$type"].DeepClone();
            JToken parentRef = parent?.DeepClone() ?? JValue.CreateNull();
            json.RemoveAll();
            if (id != null) json.Add("$id", id);
            json.Add("$type", type);
            foreach (JProperty property in first) json.Add(property);
            json.Add("Condition", (JToken)condition ?? JValue.CreateNull());
            json.Add("Instructions", instructions);
            json.Add("Parent", parentRef);
            foreach (JProperty property in rest) json.Add(property);
            return json;
        }

        // ──────────────────────────────────────────────────────────────────
        // Send via Ground Station and Send via GNS expand the {expression} placeholders of the message held by the
        // instruction they send: Ground Station's Message (Payload where it has none), GNS's Text.  That instruction belongs
        // to the other plugin, so NINA never passes it to this upgrader: its placeholders are upgraded here, from the
        // instruction's own JSON, as External Script +'s are.  A Powerups 4 message is a NINA 3.3 message already.
        // ──────────────────────────────────────────────────────────────────
        public static JObject UpgradeSentMessage(string typeName, JObject json) {
            foreach (JObject sent in Entries((json["Condition"] as JObject)?["Items"]).OfType<JObject>()) {
                UpgradePlaceholders(sent, typeName == "GNSSend" ? "Text" : sent["Message"] != null ? "Message" : "Payload");
            }
            return json;
        }

        // ──────────────────────────────────────────────────────────────────
        // Powerups 4's DIY Trigger, DIY Meridian Flip Trigger and Interrupt Trigger keep their instructions in
        // Instructions (an If container).  Sequencer+ 4's keep them in TriggerRunner (Interrupt Trigger: in Runner), and
        // DIY Trigger keeps the trigger it wraps there too, which Powerups 4 keeps in Runner.  The Instructions container
        // moves to that place; what the place held (NINA's TriggerRunner, empty in Powerups 4 files) follows its entries.
        // ──────────────────────────────────────────────────────────────────
        public static JObject RewritePowerups4TriggerInstructions(string typeName, JObject json) {
            if (json["Instructions"] is not JObject instructions) return null;
            var moved = (JObject)instructions.DeepClone();
            string id = moved["$id"]?.ToString();
            string place = typeName == "InterruptTrigger" ? "Runner" : "TriggerRunner";

            var conditions = Entries(moved["Conditions"]);
            var items = Entries(moved["Items"]);
            var triggers = Entries(moved["Triggers"]);
            if (typeName == "DIYTrigger" && json["Runner"] is JObject runner) {
                triggers.InsertRange(0, Entries(runner["Triggers"]));
                conditions.AddRange(Entries(runner["Conditions"]));
                items.AddRange(Entries(runner["Items"]));
            }
            if (json[place] is JObject previous) {
                conditions.AddRange(Entries(previous["Conditions"]));
                items.AddRange(Entries(previous["Items"]));
                triggers.AddRange(Entries(previous["Triggers"]));
            }
            moved["Conditions"] = Collection("NINA.Sequencer.Conditions.ISequenceCondition, NINA.Sequencer", conditions);
            moved["Items"] = Collection("NINA.Sequencer.SequenceItem.ISequenceItem, NINA.Sequencer", items);
            moved["Triggers"] = Collection("NINA.Sequencer.Trigger.ISequenceTrigger, NINA.Sequencer", triggers);
            Reparent(moved["Conditions"], id);
            Reparent(moved["Items"], id);
            Reparent(moved["Triggers"], id);
            // Sequencer+ 4's DIY Trigger runs a Sequential Instruction Set; the other two an If container, as Powerups 4's.
            if (typeName == "DIYTrigger") moved["$type"] = SequentialContainerType;

            if (typeName == "DIYTrigger") json.Remove("Runner");
            if (json.Property(place) is JProperty existing) {
                existing.Value = moved;
                json.Remove("Instructions");
            } else {
                json.Property("Instructions").Replace(new JProperty(place, moved));
            }
            return json;
        }

        // ──────────────────────────────────────────────────────────────────
        // Powerups 4 saves an array instruction's name, index and value as NINA expressions (NameExprExpression,
        // IExprExpression, VExprExpression, each with its Definition, repeated in NameExpr, IExpr, VExpr and
        // NameExprDefinition, ...).  Sequencer+ 4 keeps the name as a plain Identifier (a quoted name loses its quotes, any
        // other expression goes in braces, as from v3), the index and Put Array's value as its own expressions
        // (IndexExpression, ValueExpression), and Get Array's result variable as ResultVariable.
        // ──────────────────────────────────────────────────────────────────
        private static bool RewritePowerups4Array(string originalType, JObject json) {
            if (json["NameExprExpression"] is not JObject nameExpression || nameExpression["Definition"] == null) return false;
            string name = nameExpression["Definition"]?.ToString();
            string index = (json["IExprExpression"] as JObject)?["Definition"]?.ToString();
            string value = (json["VExprExpression"] as JObject)?["Definition"]?.ToString();
            bool getArray = originalType == "NINA.Plugin.SequencerPlus.GetArray, NINA.Plugin.SequencerPlus";
            bool putArray = originalType == "NINA.Plugin.SequencerPlus.PutArray, NINA.Plugin.SequencerPlus";

            if (!string.IsNullOrEmpty(name)) SetBeforeParent(json, "Identifier", V3ArrayName(name));
            if ((getArray || putArray) && !string.IsNullOrEmpty(index)) {
                SetBeforeParent(json, "IndexExpression", new JObject { ["$type"] = "NINA.Sequencer.Logic.Expression, NINA.Sequencer", ["Definition"] = index });
                SetBeforeParent(json, "IndexDefinition", index);
            }
            if (putArray && !string.IsNullOrEmpty(value)) {
                SetBeforeParent(json, "ValueExpression", new JObject { ["$type"] = "NINA.Sequencer.Logic.Expression, NINA.Sequencer", ["Definition"] = value });
                SetBeforeParent(json, "ValueDefinition", value);
            }
            if (getArray && !string.IsNullOrEmpty(value)) SetBeforeParent(json, "ResultVariable", value);
            foreach (string key in new[] { "NameExpr", "IExpr", "VExpr", "NameExprExpression", "IExprExpression", "VExprExpression",
                                           "NameExprDefinition", "IExprDefinition", "VExprDefinition" }) {
                json.Remove(key);
            }
            return true;
        }

        // Sets a value where NINA writes it: an existing key keeps its place, a new one goes before Parent.
        private static void SetBeforeParent(JObject json, string key, JToken value) {
            if (json.Property(key) is JProperty existing) { existing.Value = value; return; }
            if (json.Property("Parent") is JProperty parent) parent.AddBeforeSelf(new JProperty(key, value));
            else json.Add(key, value);
        }

        // ──────────────────────────────────────────────────────────────────
        // v3 Switch Filter + serialized only FilterExpr: a filter name, an expression giving the filter
        // position, or "(Current)", which v3 also assumed for an empty value.  NINA's Switch Filter takes
        // the same text in ComboBoxText, but knows the current filter only by its localized name.
        // ──────────────────────────────────────────────────────────────────
        public static void RewriteSwitchFilterShape(JObject json) {
            JToken token = json["FilterExpr"];
            string filterExpr = token != null && token.Type == JTokenType.String ? token.ToString() : null;
            json["ComboBoxText"] = string.IsNullOrEmpty(filterExpr) || filterExpr == "(Current)"
                ? NINA.Core.Model.NullFilter.Instance.Name
                : UpdateSymbols(filterExpr);
            json.Remove("FilterExpr");
            // Placeholders of the v4 shell.  NINA's Filter is a FilterInfo: an integer would fail Populate.
            json.Remove("Filter");
            json.Remove("FInfo");
        }

        // ──────────────────────────────────────────────────────────────────
        // v3 Smart Exposure + / Take Many Exposures + / Trained (Dark) Flat Exposure + kept their count,
        // dither interval and filter in their own expressions (IterExpr, DExpr, FilterExpr) and pushed the
        // values into their children when evaluated, so the children's saved values can be stale.  Carry the
        // container's settings into the NINA container's expression, or into the child before the child's
        // own Stage 1 redirect runs.
        // ──────────────────────────────────────────────────────────────────
        public static void CarryV3SmartExposureSettings(JObject json) {
            ReshapeV3Expr(json, "IterExpr", "IterationsExpression");
            string dither = V3ExprDefinition(json["DExpr"]);
            if (!string.IsNullOrEmpty(dither) && ItemAt(json, "Triggers", 0) is JObject trigger) {
                string triggerType = trigger["$type"]?.ToString() ?? string.Empty;
                if (triggerType.StartsWith("NINA.Plugin.SequencerPlus.DitherAfterExposures,", StringComparison.Ordinal)) {
                    trigger["AfterExpr"] = dither;
                } else if (triggerType.StartsWith("NINA.Sequencer.Trigger.Guider.DitherAfterExposures,", StringComparison.Ordinal)) {
                    trigger["AfterExposuresExpression"] = NinaExpressionJson(dither);
                    trigger.Remove("AfterExposures");
                }
            }
            CarryV3Filter(json, 0);
        }

        // ──────────────────────────────────────────────────────────────────
        // v3 Smart Subframe Exposure + is Smart Exposure + whose Take Exposure + took the subframe set on the
        // container: none, a centred ROI % (RExpr) or pixel dimensions (XExpr, YExpr, WExpr, HExpr).  Without a
        // region it took full frames, so it becomes NINA's Smart Exposure.  With one it becomes an instruction set
        // with the same Switch Filter, NINA's Take Subframe Exposure (which computes the region as v3 did), the
        // loop count and the dither: NINA's Smart Exposure can only hold a Take Exposure.
        // ──────────────────────────────────────────────────────────────────
        public static JObject RewriteV3SmartSubframeExposure(JObject json) {
            string option = json["ROIOption"]?.ToString();
            bool dimensions = option == "Dimensions";
            if (option != "ROI" && !dimensions) {
                json["$type"] = "NINA.Sequencer.SequenceItem.Imaging.SmartExposure, NINA.Sequencer";
                CarryV3SmartExposureSettings(json);
                return json;
            }

            json["$type"] = "NINA.Sequencer.Container.SequentialContainer, NINA.Sequencer";
            string iterations = V3ExprDefinition(json["IterExpr"]);
            CarryV3SmartExposureSettings(json);
            json.Remove("IterationsExpression");
            if (!string.IsNullOrEmpty(iterations) && ItemAt(json, "Conditions", 0) is JObject loop
                    && (loop["$type"]?.ToString() ?? string.Empty).StartsWith("NINA.Sequencer.Conditions.LoopCondition,", StringComparison.Ordinal)) {
                loop["IterationsExpression"] = NinaExpressionJson(iterations);
                loop.Remove("Iterations");
            }
            if (ItemAt(json, "Items", 1) is JObject exposure
                    && exposure["$type"]?.ToString() == "NINA.Plugin.SequencerPlus.TakeExposure, NINA.Plugin.SequencerPlus") {
                exposure["$type"] = "NINA.Sequencer.SequenceItem.Imaging.TakeSubframeExposure, NINA.Sequencer";
                ReshapeV3Expr(exposure, "EExpr", "ExposureTimeExpression");
                ReshapeV3Expr(exposure, "GExpr", "GainExpression");
                ReshapeV3Expr(exposure, "OExpr", "OffsetExpression");
                // v3 kept a percentage in ROI; NINA reads ROI as a fraction.  The region comes from the container.
                exposure.Remove("ROI");
                exposure["ROIOption"] = dimensions ? 1 : 0;
                CarryV3Region(json, "RExpr", exposure, "ROIPctExpression");
                CarryV3Region(json, "XExpr", exposure, "LeftExpression");
                CarryV3Region(json, "YExpr", exposure, "TopExpression");
                CarryV3Region(json, "WExpr", exposure, "WidthExpression");
                CarryV3Region(json, "HExpr", exposure, "HeightExpression");
            }
            return json;
        }

        private static void CarryV3Region(JObject container, string v3Key, JObject exposure, string v4Key) {
            string definition = V3ExprDefinition(container[v3Key]);
            if (string.IsNullOrEmpty(definition)) return;
            exposure[v4Key] = NinaExpressionJson(definition);
            RemoveKeyIgnoreCase(exposure, v4Key.Substring(0, v4Key.Length - "Expression".Length));
        }

        public static void CarryV3TrainedFlatSettings(JObject json) {
            CarryV3Filter(json, 2);
            string iterations = V3ExprDefinition(json["IterExpr"]);
            if (!string.IsNullOrEmpty(iterations) && ItemAt(json, "Items", 4) is JObject exposures
                    && ItemAt(exposures, "Conditions", 0) is JObject loop
                    && (loop["$type"]?.ToString() ?? string.Empty).StartsWith("NINA.Sequencer.Conditions.LoopCondition,", StringComparison.Ordinal)) {
                loop["IterationsExpression"] = NinaExpressionJson(iterations);
                loop.Remove("Iterations");
            }
        }

        // v3 ran the container's Switch Filter with the container's FilterExpr.
        private static void CarryV3Filter(JObject json, int index) {
            JToken filter = json["FilterExpr"];
            if (filter == null || filter.Type != JTokenType.String || filter.ToString().Length == 0) return;
            if (ItemAt(json, "Items", index) is JObject switchFilter
                    && switchFilter["$type"]?.ToString() == "NINA.Plugin.SequencerPlus.SwitchFilter, NINA.Plugin.SequencerPlus") {
                switchFilter["FilterExpr"] = filter.ToString();
            }
        }

        private static JToken ItemAt(JObject json, string collection, int index) =>
            (json[collection] as JObject)?["$values"] is JArray values && values.Count > index ? values[index] : null;

        private static string V3ExprDefinition(JToken token) =>
            token == null ? null
            : token.Type == JTokenType.Object ? token["Expression"]?.ToString()
            : token.Type == JTokenType.String ? token.ToString()
            : null;

        private static JObject NinaExpressionJson(string definition) => new JObject {
            ["$type"]      = "NINA.Sequencer.Logic.Expression, NINA.Sequencer",
            ["Definition"] = UpdateSymbols(definition)
        };

        // Upgrades the v3 symbols inside the {expression} placeholders of a text: External Script +'s Script, Log's Text.
        private static void UpgradePlaceholders(JObject json, string key) {
            if (json[key] is JValue text && text.Type == JTokenType.String && text.ToString().Length > 0)
                json[key] = Regex.Replace(text.ToString(), "\\{([^}]+)\\}", m => "{" + UpdateSymbols(m.Groups[1].Value) + "}");
        }

        // ──────────────────────────────────────────────────────────────────
        // Reshape a v3 `Expr` JSON object {Expression, Type} into a v4 NINA
        // `Expression` JSON object {Definition}.  Renames the property key
        // if v4Key differs from v3Key.  Runs UpdateSymbols on the definition.
        //
        // Also strips the v3 *scalar proxy* key that collides with the v4
        // [IsExpression]-generated [JsonProperty] scalar.  NINA's source
        // generator emits, for `[IsExpression] partial double Predicate`, a
        // serialized non-nullable `double Predicate`.  v3 serialized that
        // proxy as `"Predicate": null` (write-only) — and Newtonsoft throws
        // JsonSerializationException → InvalidCastException trying to assign
        // null to a double, which aborts the entire template load.  The
        // authoritative value now lives in `<v4key>` (Expression.Definition),
        // so the scalar must be removed.
        // ──────────────────────────────────────────────────────────────────
        public static void ReshapeV3Expr(JObject parent, string v3Key, string v4Key = null) {
            v4Key = v4Key ?? v3Key;

            // Capture (and remove) the v3 source FIRST — otherwise when the v3 key
            // equals the derived scalar (e.g. v3Key "E" → v4Key "EExpression" →
            // scalar "E") the scalar-strip below would delete our own input.
            JToken token = parent[v3Key];
            if (token != null) parent.Remove(v3Key);

            // Strip the colliding scalar (v4Key minus the "Expression" suffix),
            // e.g. "PredicateExpression" → "Predicate", "TimeExpression" → "Time".
            // NINA's [IsExpression] generator emits that scalar as a [JsonProperty]
            // non-nullable double; v3's `"Predicate": null` would throw on Populate.
            if (v4Key.EndsWith("Expression", StringComparison.Ordinal)) {
                RemoveKeyIgnoreCase(parent, v4Key.Substring(0, v4Key.Length - "Expression".Length));
            }

            if (token == null) return;

            string definition = null;
            if (token.Type == JTokenType.Object) {
                definition = token["Expression"]?.ToString();
            } else if (token.Type == JTokenType.String) {
                definition = token.ToString();
            }
            if (string.IsNullOrEmpty(definition)) return;

            string upgraded = UpdateSymbols(definition);
            parent[v4Key] = new JObject {
                ["$type"]      = "NINA.Sequencer.Logic.Expression, NINA.Sequencer",
                ["Definition"] = upgraded
            };
        }

        // Removes a key from a JObject, matching case-insensitively (Newtonsoft
        // property binding is case-insensitive, so a v3 "RA" can still bind to a
        // v4 "Ra" and must be stripped).  No-op if absent.
        private static void RemoveKeyIgnoreCase(JObject obj, string name) {
            if (obj == null || string.IsNullOrEmpty(name)) return;
            if (obj.Remove(name)) return;
            JProperty match = null;
            foreach (JProperty prop in obj.Properties()) {
                if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase)) {
                    match = prop;
                    break;
                }
            }
            if (match != null) match.Remove();
        }

        // ──────────────────────────────────────────────────────────────────
        // Map any v3 Set{Variable,Constant,GlobalVariable} shape onto the v4
        // NINA Variable shape (Identifier: string, OriginalDefinition: string).
        //
        // v3 went through several serialization formats over time:
        //   • oldest:  Variable + OValueExpr  (+ CValueExpr/OValue/CValue proxies)
        //   • SetConstant: value in Definition
        //   • newest:  Identifier + OriginalDefinition (+ empty Definition)
        // Pick the identifier and the authored value from whichever keys exist,
        // then drop every v3-only proxy key.  NINA's Variable is
        // [JsonObject(OptIn)] so leftover unknown keys are ignored — but a few
        // (Variable, OValueExpr, Definition) are real [JsonProperty] members on
        // OTHER NINA types and could bind unexpectedly, so strip them.
        // ──────────────────────────────────────────────────────────────────
        public static void RewriteVariableShape(JObject json) {
            // Identifier — prefer an explicit Identifier, fall back to v3 Variable.
            if ((json["Identifier"] == null || json["Identifier"].Type != JTokenType.String
                    || json["Identifier"].ToString().Length == 0)
                    && json["Variable"] != null && json["Variable"].Type == JTokenType.String) {
                json["Identifier"] = json["Variable"];
            }
            // The oldest SetConstant shape names the constant in Constant.  The name goes before "Parent", as
            // NINA writes it: populated after the Parent it is lost on a real sequence load.
            if ((json["Identifier"] == null || json["Identifier"].Type != JTokenType.String
                    || json["Identifier"].ToString().Length == 0)
                    && json["Constant"] != null && json["Constant"].Type == JTokenType.String
                    && json["Constant"].ToString().Length > 0) {
                json.Remove("Identifier");
                var identifier = new JProperty("Identifier", json["Constant"].ToString());
                if (json.Property("Parent") is JProperty parent) parent.AddBeforeSelf(identifier);
                else json.Add(identifier);
            }

            // Authored value — priority: OriginalDefinition, then OValueExpr,
            // then a non-empty Definition (SetConstant).
            string def = null;
            if (json["OriginalDefinition"] != null && json["OriginalDefinition"].Type == JTokenType.String)
                def = json["OriginalDefinition"].ToString();
            else if (json["OValueExpr"] != null && json["OValueExpr"].Type == JTokenType.String)
                def = json["OValueExpr"].ToString();
            else if (json["Definition"] != null && json["Definition"].Type == JTokenType.String
                     && json["Definition"].ToString().Length > 0)
                def = json["Definition"].ToString();
            // The oldest SetConstant shape: the value in CValueExpr, its evaluated copy in CValue.
            else if (json["CValueExpr"] != null && json["CValueExpr"].Type == JTokenType.String
                     && json["CValueExpr"].ToString().Length > 0)
                def = json["CValueExpr"].ToString();
            else if (json["CValue"] != null && json["CValue"].Type == JTokenType.String
                     && json["CValue"].ToString().Length > 0)
                def = json["CValue"].ToString();
            if (def != null)
                json["OriginalDefinition"] = UpdateSymbols(def);

            // Drop every v3-only proxy key (Identifier + OriginalDefinition stay).
            json.Remove("Variable");
            json.Remove("OValueExpr");
            json.Remove("CValueExpr");
            json.Remove("OValue");
            json.Remove("CValue");
            json.Remove("Definition");
            json.Remove("Dummy");
            json.Remove("IsSetvariable");
            json.Remove("DuplicateName");
            if (json["Expr"] != null && json["Expr"].Type == JTokenType.Object) {
                // v3 Expr (NINA.Plugin.SequencerPlus.Expr) is shape-incompatible
                // with v4 NINA Expression — drop, let NINA's ctor re-create.
                json.Remove("Expr");
            }
        }

        public object Upgrade(SequenceUpgradeContext context, SequenceUpgradeStage stage, object current) {
            string text = context.OriginalTypeString ?? context.RequestedType.FullName;
            // Stage 2 needs Factory to pre-construct Variable / GlobalVariable;
            // wire it from the context regardless of which stage we end up in.
            if (context.Factory != null) Factory = context.Factory;
            switch ((int)stage) {
                case 1:
                    if (text == TemplateReferenceConversion.ReferenceType && context.Json != null) {
                        return TemplateReferenceConversion.Convert(context.Json, context.Serializer?.Context.Context as string);
                    }
                    if (text == WhenUnsafeConversion.WhenUnsafeType && context.Json != null) {
                        return WhenUnsafeConversion.Convert(context.Json, context.Serializer?.Context.Context as string) ?? current;
                    }
                    if (text == MeridianFlipConversion.DIYMeridianFlipType && context.Json != null) {
                        return MeridianFlipConversion.Convert(context.Json, context.Serializer?.Context.Context as string);
                    }
                    return Stage1TypeRedirect(text, context.Json) ?? current;

                case 2:
                    return CreateInstruction(text, context.Json);

                case 4:
                    if (text != null) PreUpgradeInstruction(text, context.Json);
                    return current;

                case 8:
                    return UpgradeInstruction(current, context);

                default:
                    return current;
            }
        }

        // ──────────────────────────────────────────────────────────────────
        // Stage 2: Create.  Almost always returns null — letting NINA's
        // default Create() invoke Factory.GetItem<T>() against the
        // Stage 1-rewritten $type.
        //
        // The Variable / GlobalVariable types are the one exception:
        // their parameterless [ImportingConstructor] (which Factory.GetItem
        // calls) leaves OriginalExpr null, and the [JsonProperty]
        // OriginalDefinition setter does `OriginalExpr.Definition = value`
        // with no null-guard.  Populate would therefore NRE the moment it
        // assigned OriginalDefinition.  We pre-construct via Factory and
        // initialize OriginalExpr explicitly so Populate succeeds.
        // ──────────────────────────────────────────────────────────────────
        public static object CreateInstruction(string originalType, JObject jObject) {
            if (Factory == null) return null;
            if (jObject == null || !jObject.TryGetValue("$type", out JToken typeTok)) return null;
            string rewrittenType = typeTok?.ToString();
            if (string.IsNullOrEmpty(rewrittenType)) return null;

            if (rewrittenType == "NINA.Sequencer.SequenceItem.Expressions.Variable, NINA.Sequencer") {
                NinaVariable v = Factory.GetItem<NinaVariable>();
                InitOriginalExpr(v, "", null);
                return v;
            }
            if (rewrittenType == "NINA.Sequencer.SequenceItem.Expressions.GlobalVariable, NINA.Sequencer") {
                NinaGlobalVariable gv = Factory.GetItem<NinaGlobalVariable>();
                InitOriginalExpr(gv, "", null);
                return gv;
            }
            return null;
        }

        public static void PreUpgradeInstruction(string originalType, JObject jObject) {
            switch (originalType) {
                case "NINA.Plugin.SequencerPlus.GetArray, NINA.Plugin.SequencerPlus":
                case "NINA.Plugin.SequencerPlus.PutArray, NINA.Plugin.SequencerPlus":
                    if (RewritePowerups4Array(originalType, jObject)) break;
                    if (jObject.ContainsKey("NameExpr") && !jObject.ContainsKey("NameExprExpression")) {
                        jObject.Add("iNameExpr", jObject["NameExpr"]); jObject.Remove("NameExpr");
                        jObject.Add("iIExpr",    jObject["IExpr"]);    jObject.Remove("IExpr");
                        jObject.Add("iVExpr",    jObject["VExpr"]);    jObject.Remove("VExpr");
                    }
                    break;
                case "NINA.Plugin.SequencerPlus.AddImagePattern, NINA.Plugin.SequencerPlus":
                    if (jObject.ContainsKey("Expr") && !jObject.ContainsKey("ExprExpression")) {
                        jObject.Add("iExpr", jObject["Expr"]); jObject.Remove("Expr");
                    }
                    break;
                case "NINA.Plugin.SequencerPlus.InitializeArray, NINA.Plugin.SequencerPlus":
                case "NINA.Plugin.SequencerPlus.ForEachInArray, NINA.Plugin.SequencerPlus":
                    if (RewritePowerups4Array(originalType, jObject)) break;
                    if (jObject.ContainsKey("NameExpr") && !jObject.ContainsKey("NameExprExpression")) {
                        jObject.Add("iNameExpr", jObject["NameExpr"]); jObject.Remove("NameExpr");
                    }
                    break;
                case "NINA.Plugin.SequencerPlus.RepeatUntilAllSucceed, NINA.Plugin.SequencerPlus":
                    if (jObject.ContainsKey("WaitExpr") && !jObject.ContainsKey("WaitExpression")) {
                        jObject.Add("iWaitExpr", jObject["WaitExpr"]); jObject.Remove("WaitExpr");
                    }
                    break;
                case "NINA.Plugin.SequencerPlus.ConditionalTrigger, NINA.Plugin.SequencerPlus":
                case "NINA.Plugin.SequencerPlus.WhenSwitch, NINA.Plugin.SequencerPlus": {
                    // A v3 file carries the predicate in IfExpr (or in a v3 Predicate scalar); a v4 file
                    // carries it in PredicateExpression / PredicateDefinition, which are authoritative
                    // and must survive every load.  Only v3 data is migrated by Stage 8.
                    bool v3Predicate = jObject.ContainsKey("IfExpr") || jObject.ContainsKey("iIfExpr")
                                       || IsV3PredicateScalar(jObject["Predicate"]);
                    // v3 had `IfExpr` as an Expr object — rename so it doesn't collide
                    // with the generator-emitted PredicateExpression on the v4 class.
                    if (jObject.ContainsKey("IfExpr") && !jObject.ContainsKey("iIfExpr")) {
                        jObject.Add("iIfExpr", jObject["IfExpr"]);
                        jObject.Remove("IfExpr");
                    }
                    // v3 had a `Predicate` JSON key:
                    //   - WhenSwitch: always `null` (write-only proxy)
                    //   - ConditionalTrigger: the actual expression string
                    // (IfConstant is redirected and IfThenElse reshaped entirely in Stage 1;
                    //  neither reaches this case.)
                    // The v4 generator emits `Predicate` as [JsonProperty] partial Double.
                    // Deserializing null or a string into Double throws JsonSerializationException.
                    // Capture the v3 value into `iPredicate` for Stage 8 then drop the key.
                    // A v4 `Predicate` is only the cached value of PredicateExpression: drop it uncaptured.
                    if (jObject.ContainsKey("Predicate")) {
                        if (v3Predicate && !jObject.ContainsKey("iPredicate"))
                            jObject.Add("iPredicate", jObject["Predicate"]);
                        jObject.Remove("Predicate");
                    }
                    // When v3 data is present, any PredicateExpression / PredicateDefinition beside it
                    // may have a v3 shape; drop them so the generator's freshly-initialized backing
                    // fields are used.  Stage 8 repopulates from iIfExpr / iPredicate.
                    if (v3Predicate) {
                        if (jObject.ContainsKey("PredicateExpression")) jObject.Remove("PredicateExpression");
                        if (jObject.ContainsKey("PredicateDefinition")) jObject.Remove("PredicateDefinition");
                    }
                    break;
                }
            }
        }

        // v3 wrote `Predicate` as null (WhenSwitch proxy) or as an expression string (Powerups 3.5 to 3.11: any text,
        // a bare number too); the v4 generator writes the evaluated double, as a number or as "NaN" / "Infinity" / "-Infinity".
        private static bool IsV3PredicateScalar(JToken token) {
            if (token == null) return false;
            if (token.Type == JTokenType.Null) return true;
            if (token.Type != JTokenType.String) return false;
            string text = token.ToString();
            return text != "NaN" && text != "Infinity" && text != "-Infinity";
        }

        // The expression in v3's or Powerups' Predicate text, or null.
        private static string V3PredicateText(JToken token) =>
            token != null && token.Type == JTokenType.String && IsV3PredicateScalar(token) && token.ToString().Length > 0
                ? token.ToString() : null;

        // Sequencer Powerups 3.5 to 3.11 saved the predicate of When, If, If/Then/Else and Loop While only as Predicate
        // text. v3's write-only Predicate setter put it into the item's Expr before the Expr itself was read, so an Expr
        // holding an Expression wins; a NINA PredicateExpression (Powerups 4) is kept.
        private static void UseV3PredicateText(JObject json, string exprKey) {
            string text = V3PredicateText(json["Predicate"]);
            if (text == null || json["PredicateExpression"] != null) return;
            if (json[exprKey] is JObject expr) {
                if (expr["Expression"] == null) expr["Expression"] = text;
            } else {
                json[exprKey] = new JObject { ["Expression"] = text };
            }
        }

        /// <summary>
        /// NINA's Variable / GlobalVariable parameterless constructor (which
        /// Factory.GetItem invokes) leaves OriginalExpr null.  Setting
        /// OriginalDefinition or OriginalExpr.Definition on such an instance
        /// NREs.  Stage 8 cases that migrate v3 Set*Variable / Set*Constant
        /// must call this helper to create a populated OriginalExpr first.
        /// </summary>
        private static void InitOriginalExpr(Variable v, string definition, ISequenceContainer parent) {
            if (v == null) return;
            v.OriginalExpr = new NinaExpression(definition ?? "", (ISequenceEntity)(object)parent, (UserSymbol)(object)v);
        }

        /// <summary>
        /// Reads a v3 Expr serialization directly from the original JSON.
        /// Used by migration cases where the target class has dropped the
        /// backward-compat <c>iXxxExpr</c> property (no reflection target).
        /// Returns the inner Expression string with symbols upgraded.
        /// </summary>
        private static string GetExprFromJson(JObject json, string key) {
            try {
                JToken tok = json[key];
                if (tok == null) return null;
                // v3 Expr was serialized as either { "Expression": "..." } or a bare string
                string raw = tok.Type == JTokenType.Object
                    ? tok["Expression"]?.ToString()
                    : tok.ToString();
                return UpdateSymbols(raw);
            } catch (Exception) {
                Logger.Error("Exception in GetExprFromJson, key=" + key);
                return null;
            }
        }

        // v3 (and Powerups 4) evaluated an array's NameExpr, so a single string literal ('dark_gain_array') named the
        // array by its text, and any other expression (a Variable holding the name, 'Data' + n) by its value.  v4's
        // Identifier is the plain name, in which ExpressionExpander expands {expression}.  NCalc also read a symbol
        // written {name} or [name], which loses its brackets inside the braces; braces that are left (arr_{n}, which v3
        // could not parse) keep the name as it is.
        private static string V3ArrayName(string definition) {
            string trimmed = definition.Trim();
            if (trimmed.Length >= 2 && (trimmed[0] == '\'' || trimmed[0] == '"')
                    && trimmed.IndexOf(trimmed[0], 1) == trimmed.Length - 1) {
                return trimmed.Substring(1, trimmed.Length - 2);
            }
            if (trimmed.Length == 0) return definition;
            string expression = BracketedSymbol.Replace(trimmed, m => m.Groups["name"].Success ? m.Groups["name"].Value : m.Value);
            return expression.IndexOf('{') >= 0 || expression.IndexOf('}') >= 0 ? definition : "{" + expression + "}";
        }

        // A quoted text (kept as it is) or a symbol in braces or square brackets that does not follow a name.
        private static readonly Regex BracketedSymbol = new Regex(
            @"'(?:[^'\\]|\\.)*'|""(?:[^""\\]|\\.)*""|(?<![\w\]}])(?:\{(?<name>[A-Za-z_]\w*)\}|\[(?<name>[A-Za-z_]\w*)\])", RegexOptions.Compiled);

        private static void PutExpr(Type t, ISequenceEntity item, string propertyName, string value) {
            PropertyInfo prop = t.GetProperty(propertyName);
            if (prop == null) return;
            NinaExpression expr = prop.GetValue(item) as NinaExpression;
            if (expr != null) expr.Definition = value;
        }

        private static string UpdateSymbols(string exprDef) {
            if (string.IsNullOrEmpty(exprDef)) return exprDef;
            if (exprDef.Length > 2 && exprDef.StartsWith('%') && exprDef.EndsWith('%')) {
                exprDef = EnvironmentSymbols.Prefix + exprDef.Substring(1, exprDef.Length - 2);
            }
            string upgraded = LegacyExpressionAliases.Rewrite(exprDef, CurrentSymbolAliases());
            if (upgraded != exprDef) {
                Logger.Debug($"Updated symbols in expression '{exprDef}' to '{upgraded}'");
                if (Occurrences(upgraded, RoofPrefix) > Occurrences(exprDef, RoofPrefix)) PowerupsOverlap.WarnSharedNamesOnce();
            }
            return upgraded;
        }

        private static int Occurrences(string text, string part) {
            int count = 0;
            for (int at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal)) count++;
            return count;
        }

        private static void UpdateIfContainer(ISequenceItem item) {
            object val = ((object)item).GetType().GetProperty("Instructions").GetValue(item, null);
            ISequenceContainer instructions = val as ISequenceContainer;
            if (instructions != null && instructions.Items.Count > 0) {
                SequenceContainer target = item as SequenceContainer;
                if (target == null) return;
                target.Items.Clear();
                for (int i = 0; i < instructions.Items.Count; i++) {
                    object cloned = ((ICloneable)instructions.Items[i]).Clone();
                    ISequenceItem clonedItem = cloned as ISequenceItem;
                    target.Items.Add(clonedItem);
                    ((IDroppable)clonedItem).AttachNewParent((ISequenceContainer)(object)target);
                }
                instructions.Items.Clear();
            }
            PropertyInfo condProp = ((object)item).GetType().GetProperty("Condition");
            if (condProp == null) return;
            // No S+ v4 class has CheckInstruction: If Fails / If Timed Out keep the instruction they watch in
            // Condition, so without that target there is nothing to move and Condition must not be emptied.
            if (((object)item).GetType().GetProperty("CheckInstruction") == null) return;
            object condVal = condProp.GetValue(item, null);
            ISequenceContainer condContainer = condVal as ISequenceContainer;
            if (condContainer != null && condContainer.Items.Count > 0) {
                object cloned = ((ICloneable)condContainer.Items[0]).Clone();
                ISequenceItem clonedItem = cloned as ISequenceItem;
                PropertyInfo checkProp = ((object)item).GetType().GetProperty("CheckInstruction");
                if (checkProp != null) checkProp.SetValue(item, clonedItem);
                ((IDroppable)clonedItem).AttachNewParent((ISequenceContainer)item);
                condContainer.Items.Clear();
            }
        }

        public static object UpgradeInstruction(object obj, SequenceUpgradeContext context) {
            JObject json = context.Json;
            Factory = context.Factory;
            try {
                ISequenceItem      item      = obj as ISequenceItem;
                ISequenceCondition condition = obj as ISequenceCondition;
                ISequenceTrigger   trigger   = obj as ISequenceTrigger;
                if (item == null && condition == null && trigger == null) return obj;

                Type type = condition != null ? ((object)condition).GetType()
                          : trigger   != null ? ((object)trigger).GetType()
                          : ((object)item).GetType();

                // If Stage 1 already redirected the v3 $type to a NINA-native v4
                // type, the runtime instance is now a NINA type (e.g. NINA.Sequencer.
                // SequenceItem.Expressions.ResetVariable).  Stage 8 has nothing more
                // to do — and forcing it through the v3-shape switch below crashes
                // (e.g. v4 NINA Expression has Definition, v3 Expr had Expression;
                // reflective access on the wrong property name throws NRE).
                if (type.Namespace != null
                        && !type.Namespace.StartsWith("NINA.Plugin.SequencerPlus", StringComparison.Ordinal)) {
                    return obj;
                }

                switch (type.Name) {
                    // NOTE: Stage 8 cases for the deleted-v3 types
                    //   DitherAfterExposures, CoolCamera, MoveRotatorMechanical, SetSwitchValue,
                    //   SlewToAltAz, SlewToRADec, Center, MoveFocuserAbsolute, MoveFocuserRelative,
                    //   SlewDomeAzimuth, WaitForTimeSpan, LoopWhile, WaitUntil, SmartExposure,
                    //   TrainedDarkFlatExposure, TrainedFlatExposure, TakeManyExposures, TakeExposure,
                    //   SetConstant, SetGlobalVariable, SetVariable, ResetVariable, ResetVariableToDate,
                    //   Log, RelaxedLoop, IfConstant, SwitchFilter
                    // are gone — Stage 1 (BeforeCreate) now rewrites those v3 JSON shapes to
                    // NINA-native v4 shape and NINA's standard Create + Populate produces the
                    // v4 instance directly.  The namespace early-out at the top of this method
                    // skips them here when Stage 8 runs.
                    case "AddImagePattern":
                        // v4: Expr is now [IsExpression] partial string → generated ExprExpression.
                        // Source class no longer has iExpr property; read v3 Expr directly from JSON.
                        if (json.ContainsKey("iExpr")) {
                            string exprDef = GetExprFromJson(json, "iExpr");
                            if (exprDef != null)
                                PutExpr(type, (ISequenceEntity)item, "ExprExpression", exprDef);
                        }
                        return obj;
                    case "RepeatUntilAllSucceed":
                        // v4: WaitExpr (v3 Expr) → Wait ([IsExpression] partial double).
                        // Source class no longer has iWaitExpr property; read v3 Expr directly from JSON.
                        if (json.ContainsKey("iWaitExpr")) {
                            string waitDef = GetExprFromJson(json, "iWaitExpr");
                            if (waitDef != null)
                                PutExpr(type, (ISequenceEntity)item, "WaitExpression", waitDef);
                        }
                        UpdateIfContainer(item);
                        return obj;
                    case "OnceSafe":
                        UpdateIfContainer(item);
                        return obj;
                    case "InitializeArray":
                    case "ForEachInArray":
                        // v4: NameExpr (v3 Expr) → Identifier (plain string with ExpressionExpander).
                        // Source class no longer has iNameExpr property; read v3 Expr directly from JSON.
                        if (json.ContainsKey("iNameExpr")) {
                            string nameDef = GetExprFromJson(json, "iNameExpr");
                            if (nameDef != null) {
                                var nameProp = type.GetProperty("Identifier");
                                nameProp?.SetValue(item, V3ArrayName(nameDef));
                            }
                        }
                        return obj;
                    case "PutArray": {
                        // v4: NameExpr (v3 Expr)  → Identifier (plain string with ExpressionExpander)
                        //     IExpr             → Index ([IsExpression] partial double)
                        //     VExpr             → Value ([IsExpression] partial double)
                        if (json.ContainsKey("iNameExpr")) {
                            string nameDef = GetExprFromJson(json, "iNameExpr");
                            if (nameDef != null) {
                                var nameProp = type.GetProperty("Identifier");
                                nameProp?.SetValue(item, V3ArrayName(nameDef));
                            }
                            string indexDef = GetExprFromJson(json, "iIExpr");
                            if (indexDef != null)
                                PutExpr(type, (ISequenceEntity)item, "IndexExpression", indexDef);
                            string valueDef = GetExprFromJson(json, "iVExpr");
                            if (valueDef != null)
                                PutExpr(type, (ISequenceEntity)item, "ValueExpression", valueDef);
                        }
                        return obj;
                    }
                    case "GetArray": {
                        // v4: NameExpr → Identifier (plain string)
                        //     IExpr    → Index ([IsExpression] partial double)
                        //     VExpr    → ResultVariable (plain string identifier)
                        if (json.ContainsKey("iNameExpr")) {
                            string nameDef = GetExprFromJson(json, "iNameExpr");
                            if (nameDef != null) {
                                var nameProp = type.GetProperty("Identifier");
                                nameProp?.SetValue(item, V3ArrayName(nameDef));
                            }
                            string indexDef = GetExprFromJson(json, "iIExpr");
                            if (indexDef != null)
                                PutExpr(type, (ISequenceEntity)item, "IndexExpression", indexDef);
                            string resultVarDef = GetExprFromJson(json, "iVExpr");
                            if (resultVarDef != null) {
                                var rvProp = type.GetProperty("ResultVariable");
                                rvProp?.SetValue(item, resultVarDef);
                            }
                        }
                        return obj;
                    }
                    case "ConditionalTrigger": {
                        // v4: iIfExpr (v3 Expr) → Predicate ([IsExpression] partial double).
                        // v3 ConditionalTrigger's authoritative expression was actually the
                        // `Predicate` string (captured by Stage 4 into iPredicate).  Try
                        // iPredicate first, then fall back to iIfExpr.Expression.
                        string predDef = null;
                        if (json["iPredicate"] != null && json["iPredicate"].Type == JTokenType.String) {
                            predDef = ((object)json["iPredicate"]).ToString();
                        }
                        if (string.IsNullOrEmpty(predDef)) {
                            predDef = GetExprFromJson(json, "iIfExpr");
                        }
                        if (!string.IsNullOrEmpty(predDef))
                            PutExpr(type, (ISequenceEntity)trigger, "PredicateExpression", predDef);
                        return obj;
                    }
                    case "WhenSwitch": {
                        // v4: IfExpr (v3 Expr) → Predicate ([IsExpression] partial double).
                        // Stage 4 renamed IfExpr → iIfExpr.
                        PropertyInfo predProp = ((object)trigger).GetType().GetProperty("PredicateExpression");
                        NinaExpression predExpr = predProp?.GetValue(trigger, null) as NinaExpression;
                        JToken src = json["iIfExpr"] ?? json["IfExpr"];
                        if (predExpr != null && src != null && src["Expression"] != null)
                            predExpr.Definition = UpdateSymbols(((object)src["Expression"]).ToString());
                        // Powerups 3.5 to 3.11 saved only Predicate text, captured as iPredicate; v3's write-only Predicate
                        // setter put it into IfExpr, so an IfExpr holding an Expression wins.
                        else if (predExpr != null && V3PredicateText(json["iPredicate"]) is string predicateText)
                            predExpr.Definition = UpdateSymbols(predicateText);
                        break;
                    }
                    case "GSSend":
                    case "GNSSend":
                        // v4 GSSend/GNSSend stores the GS instruction in Condition and
                        // Execute() reads Condition.Items[0].  No structural migration needed.
                        break;
                    case "IfTimeout":
                    case "IfFailed":
                        UpdateIfContainer(item);
                        break;
                    case "DIYTrigger": {
                        // DIYTrigger exposes TriggerRunner but no "Instructions" property,
                        // so GetProperty("Instructions") is null — guard both reflective reads.
                        // When there is no Instructions target the trigger already has its v4
                        // shape (TriggerRunner only) and needs no restructuring.
                        SequentialContainer runner = ((object)trigger).GetType().GetProperty("TriggerRunner")?.GetValue(trigger, null) as SequentialContainer;
                        SequentialContainer instructions = ((object)trigger).GetType().GetProperty("Instructions")?.GetValue(trigger, null) as SequentialContainer;
                        if (runner != null && instructions != null && ((SequenceContainer)(object)runner).Items.Count > 0) {
                            ((SequenceContainer)(object)instructions).Items.Clear();
                            for (int i = 0; i < ((SequenceContainer)(object)runner).Items.Count; i++) {
                                object cloned = ((ICloneable)((SequenceContainer)(object)runner).Items[i]).Clone();
                                ISequenceItem clonedItem = cloned as ISequenceItem;
                                ((SequenceContainer)(object)instructions).Add(clonedItem);
                                ((IDroppable)clonedItem).AttachNewParent((ISequenceContainer)(object)instructions);
                            }
                            ((SequenceContainer)(object)runner).Items.Clear();
                            if (((SequenceContainer)(object)runner).Triggers.Count > 0) {
                                object diyRunnerRaw = ((object)trigger).GetType().GetProperty("Runner")?.GetValue(trigger, null);
                                SequentialContainer diyRunner = diyRunnerRaw as SequentialContainer;
                                if (diyRunner != null) {
                                    ((SequenceContainer)(object)diyRunner).Triggers.Clear();
                                    ((SequenceContainer)(object)diyRunner).Add(((SequenceContainer)(object)runner).Triggers[0]);
                                    ((SequenceContainer)(object)runner).Triggers.Clear();
                                }
                            }
                        }
                        break;
                    }
                    case "InterruptTrigger": {
                        // InterruptTrigger serializes only Runner (v3 and v4); without an Instructions
                        // property there is nothing to restructure, as for DIYTrigger above.
                        object runnerVal = ((object)trigger).GetType().GetProperty("Runner")?.GetValue(trigger, null);
                        ISequenceContainer runner = runnerVal as ISequenceContainer;
                        object instrVal = ((object)trigger).GetType().GetProperty("Instructions")?.GetValue(trigger, null);
                        ISequenceContainer instructions = instrVal as ISequenceContainer;
                        if (runner != null && instructions != null && runner.Items.Count > 0) {
                            instructions.Items.Clear();
                            for (int j = 0; j < runner.Items.Count; j++) {
                                object cloned = ((ICloneable)runner.Items[j]).Clone();
                                ISequenceItem clonedItem = cloned as ISequenceItem;
                                instructions.Add(clonedItem);
                                ((IDroppable)clonedItem).AttachNewParent(instructions);
                            }
                            runner.Items.Clear();
                        }
                        break;
                    }
                    // Types that survive as-is — no structural migration needed
                    // (SafeTrigger reacts at once, which a Conditional Trigger with IsSafe does not: no replacement hint.)
                    case "SafeTrigger":
                    case "DefineFunction":
                    case "ReturnFunction":
                    case "WhenUnsafe":
                    case "CVContainer":
                    case "IfContainer":
                    case "IfThenElse":
                    case "ElseContainer":
                    case "FlipRotator":
                    case "RotateImage":
                    case "EndSequence":
                    case "ForEachList":
                    case "DoFlip":
                    case "SequentialContainer":
                    case "PassMeridian":
                    case "CallFunction":
                    case "ExternalScript":
                    case "WaitUntilSafe":
                    case "EndInstructionSet":
                    case "LogThis":
                    case "AutofocusTrigger":
                    case "WaitIndefinitely":
                    case "LoopTrigger":
                    case "Break":
                        break;

                    default:
                        if (item      != null) ((ISequenceEntity)item).Name      += " *NOT AVAILABLE IN SEQUENCER+ 4";
                        if (condition != null) ((ISequenceEntity)condition).Name  += " *NOT AVAILABLE IN SEQUENCER+ 4";
                        if (trigger   != null) ((ISequenceEntity)trigger).Name    += " *NOT AVAILABLE IN SEQUENCER+ 4";
                        break;
                }
                return obj;
            } catch (Exception ex) {
                Logger.Error(ex, "UpgradeInstruction");
                return obj;
            }
        }
    }
}
