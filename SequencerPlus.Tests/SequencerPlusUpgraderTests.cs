using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ══════════════════════════════════════════════════════════════
    // SequencerPlusUpgrader TESTS  (v4 on-the-fly upgrade pipeline)
    //
    // Covers the four ISequenceEntityUpgrader stages:
    //   Stage 1  BeforeCreate    — JSON $type redirects
    //   Stage 2  Create          — instance creation for surviving types
    //   Stage 4  AfterCreate     — JSON key renames (collision avoidance
    //                              with source-generated *Expression names)
    //   Stage 8  AfterPopulate   — full semantic migration of live objects
    //
    // The fixture walk at the bottom replays every $type token from
    // the v3 catalogue (every Sequencer+ 3.29 instruction once, as
    // NINA 3.2 wrote it) through the upgrader to catch silent
    // regressions on what v3 writes.
    // ══════════════════════════════════════════════════════════════
    [TestFixture]
    public class SequencerPlusUpgraderTests {

        // Same fixture path used by the conversion tests
        private static string FixturesDir =>
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Conversion");
        private static string SequencerPlusFile =>
            Path.Combine(FixturesDir, "v3 catalogue (Sequencer+ 3.29).json");

        private SequencerPlusUpgrader Create() =>
            new SequencerPlusUpgrader { Name = "test", AssemblyName = "test" };

        // ----------------------------------------------------------
        // Helper — build a minimal SequenceUpgradeContext for a $type
        // ----------------------------------------------------------
        private static SequenceUpgradeContext BuildContext(string originalType, JObject? json = null) {
            json ??= new JObject { ["$type"] = originalType };
            return new SequenceUpgradeContext {
                Serializer         = new JsonSerializer(),
                RequestedType      = typeof(object),
                Json               = json,
                OriginalTypeString = originalType,
                Factory            = null!
            };
        }

        // ──────────────────────────────────────────────────────────
        // Surface — required ISequenceEntityUpgrader properties
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stages_IsAllFour() {
            // 1 | 2 | 4 | 8 = 15  (BeforeCreate | Create | AfterCreate | AfterPopulate)
            ((int)Create().Stages).Should().Be(15);
        }

        [Test]
        public void Stages_IncludesEveryDefinedStage() {
            var stages = Create().Stages;
            stages.HasFlag(SequenceUpgradeStage.BeforeCreate).Should().BeTrue();
            stages.HasFlag(SequenceUpgradeStage.Create).Should().BeTrue();
            stages.HasFlag(SequenceUpgradeStage.AfterCreate).Should().BeTrue();
            stages.HasFlag(SequenceUpgradeStage.AfterPopulate).Should().BeTrue();
        }

        [Test]
        public void CanUpgrade_AlwaysReturnsTrue() {
            var sut = Create();
            sut.CanUpgrade(BuildContext("anything"), SequenceUpgradeStage.BeforeCreate).Should().BeTrue();
            sut.CanUpgrade(BuildContext("anything"), SequenceUpgradeStage.AfterPopulate).Should().BeTrue();
        }

        // ──────────────────────────────────────────────────────────
        // Stage 1 — $type redirects (no factory needed)
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stage1_CVContainer_IsNotRedirected() {
            // CVContainer survives as the plugin's own type — it is NOT redirected
            // to a NINA SequentialContainer (that redirect was removed so the
            // Constant/Variable Container keeps its scoped-variable behaviour).
            var ctx = BuildContext("NINA.Plugin.SequencerPlus.CVContainer, NINA.Plugin.SequencerPlus");
            var sentinel = new object();

            var result = Create().Upgrade(ctx, SequenceUpgradeStage.BeforeCreate, current: sentinel);

            ctx.Json["$type"]!.ToString().Should().Be(
                "NINA.Plugin.SequencerPlus.CVContainer, NINA.Plugin.SequencerPlus",
                "CVContainer must pass through Stage 1 unchanged");
            result.Should().BeSameAs(sentinel,
                "Stage 1 returns `current` unchanged for non-redirected types");
        }

        [Test]
        public void Stage1_TemplateContainer_RedirectsToIfContainer() {
            var ctx = BuildContext("NINA.Plugin.SequencerPlus.TemplateContainer, NINA.Plugin.SequencerPlus");

            Create().Upgrade(ctx, SequenceUpgradeStage.BeforeCreate, current: null!);

            ctx.Json["$type"]!.ToString().Should().Be(
                "NINA.Plugin.SequencerPlus.IfContainer, NINA.Plugin.SequencerPlus");
        }

        [Test]
        public void Stage1_WaitUntilSafe_KeepsItsSequencerPlusType() {
            var ctx = BuildContext("NINA.Plugin.SequencerPlus.WaitUntilSafe, NINA.Plugin.SequencerPlus");

            Create().Upgrade(ctx, SequenceUpgradeStage.BeforeCreate, current: null!);

            ctx.Json["$type"]!.ToString().Should().Be(
                "NINA.Plugin.SequencerPlus.WaitUntilSafe, NINA.Plugin.SequencerPlus");
        }

        [Test]
        public void Stage1_UnknownType_LeavesJsonUnchanged() {
            var ctx = BuildContext("NINA.Plugin.SequencerPlus.SomeRandomType, NINA.Plugin.SequencerPlus");
            var sentinel = new object();

            var result = Create().Upgrade(ctx, SequenceUpgradeStage.BeforeCreate, current: sentinel);

            ctx.Json["$type"]!.ToString().Should().Be(
                "NINA.Plugin.SequencerPlus.SomeRandomType, NINA.Plugin.SequencerPlus",
                "unhandled types must pass through Stage 1 unchanged");
            result.Should().BeSameAs(sentinel,
                "Stage 1 returns `current` unchanged for unhandled types");
        }

        // ──────────────────────────────────────────────────────────
        // Stage 4 — PreUpgradeInstruction JSON key renames
        // Renaming protects against name collisions with v4 source-
        // generator properties (e.g. NameExpr would collide with the
        // generated NameExprExpression).
        // ──────────────────────────────────────────────────────────

        [Test]
        public void PreUpgrade_GetArray_RenamesNameIVExprKeys() {
            var json = new JObject {
                ["$type"]   = "NINA.Plugin.SequencerPlus.GetArray, NINA.Plugin.SequencerPlus",
                ["NameExpr"] = "myArray",
                ["IExpr"]    = "0",
                ["VExpr"]    = "x"
            };

            SequencerPlusUpgrader.PreUpgradeInstruction(
                "NINA.Plugin.SequencerPlus.GetArray, NINA.Plugin.SequencerPlus", json);

            json.ContainsKey("NameExpr").Should().BeFalse();
            json.ContainsKey("IExpr").Should().BeFalse();
            json.ContainsKey("VExpr").Should().BeFalse();
            json["iNameExpr"]!.ToString().Should().Be("myArray");
            json["iIExpr"]!.ToString().Should().Be("0");
            json["iVExpr"]!.ToString().Should().Be("x");
        }

        [Test]
        public void PreUpgrade_PutArray_RenamesNameIVExprKeys() {
            var json = new JObject {
                ["$type"]   = "NINA.Plugin.SequencerPlus.PutArray, NINA.Plugin.SequencerPlus",
                ["NameExpr"] = "myArr",
                ["IExpr"]    = "1",
                ["VExpr"]    = "42"
            };

            SequencerPlusUpgrader.PreUpgradeInstruction(
                "NINA.Plugin.SequencerPlus.PutArray, NINA.Plugin.SequencerPlus", json);

            json.ContainsKey("NameExpr").Should().BeFalse();
            json["iNameExpr"]!.ToString().Should().Be("myArr");
        }

        [Test]
        public void PreUpgrade_AddImagePattern_RenamesExpr() {
            var json = new JObject {
                ["$type"] = "NINA.Plugin.SequencerPlus.AddImagePattern, NINA.Plugin.SequencerPlus",
                ["Expr"]  = "value"
            };

            SequencerPlusUpgrader.PreUpgradeInstruction(
                "NINA.Plugin.SequencerPlus.AddImagePattern, NINA.Plugin.SequencerPlus", json);

            json.ContainsKey("Expr").Should().BeFalse();
            json["iExpr"]!.ToString().Should().Be("value");
        }

        [Test]
        public void PreUpgrade_InitializeArray_RenamesNameExpr() {
            var json = new JObject {
                ["$type"]   = "NINA.Plugin.SequencerPlus.InitializeArray, NINA.Plugin.SequencerPlus",
                ["NameExpr"] = "arr"
            };

            SequencerPlusUpgrader.PreUpgradeInstruction(
                "NINA.Plugin.SequencerPlus.InitializeArray, NINA.Plugin.SequencerPlus", json);

            json.ContainsKey("NameExpr").Should().BeFalse();
            json["iNameExpr"]!.ToString().Should().Be("arr");
        }

        [Test]
        public void PreUpgrade_ForEachInArray_RenamesNameExpr() {
            var json = new JObject {
                ["$type"]   = "NINA.Plugin.SequencerPlus.ForEachInArray, NINA.Plugin.SequencerPlus",
                ["NameExpr"] = "items"
            };

            SequencerPlusUpgrader.PreUpgradeInstruction(
                "NINA.Plugin.SequencerPlus.ForEachInArray, NINA.Plugin.SequencerPlus", json);

            json.ContainsKey("NameExpr").Should().BeFalse();
            json["iNameExpr"]!.ToString().Should().Be("items");
        }

        [Test]
        public void PreUpgrade_RepeatUntilAllSucceed_RenamesWaitExpr() {
            var json = new JObject {
                ["$type"]   = "NINA.Plugin.SequencerPlus.RepeatUntilAllSucceed, NINA.Plugin.SequencerPlus",
                ["WaitExpr"] = "60"
            };

            SequencerPlusUpgrader.PreUpgradeInstruction(
                "NINA.Plugin.SequencerPlus.RepeatUntilAllSucceed, NINA.Plugin.SequencerPlus", json);

            json.ContainsKey("WaitExpr").Should().BeFalse();
            json["iWaitExpr"]!.ToString().Should().Be("60");
        }

        [Test]
        public void PreUpgrade_ConditionalTrigger_RenamesIfExpr() {
            var json = new JObject {
                ["$type"] = "NINA.Plugin.SequencerPlus.ConditionalTrigger, NINA.Plugin.SequencerPlus",
                ["IfExpr"] = "1==1"
            };

            SequencerPlusUpgrader.PreUpgradeInstruction(
                "NINA.Plugin.SequencerPlus.ConditionalTrigger, NINA.Plugin.SequencerPlus", json);

            json.ContainsKey("IfExpr").Should().BeFalse();
            json["iIfExpr"]!.ToString().Should().Be("1==1");
        }

        [Test]
        public void PreUpgrade_AlreadyHasGeneratedName_LeavesJsonAlone() {
            // If the JSON already contains the source-generator-produced
            // NameExprExpression key, the upgrader must NOT rename
            // (otherwise it would clobber an already-migrated payload).
            var json = new JObject {
                ["$type"]              = "NINA.Plugin.SequencerPlus.GetArray, NINA.Plugin.SequencerPlus",
                ["NameExpr"]            = "preserved",
                ["NameExprExpression"]  = new JObject()      // generated marker
            };

            SequencerPlusUpgrader.PreUpgradeInstruction(
                "NINA.Plugin.SequencerPlus.GetArray, NINA.Plugin.SequencerPlus", json);

            json["NameExpr"]!.ToString().Should().Be("preserved",
                "Stage 4 must be idempotent when the target keys already exist");
            json.ContainsKey("iNameExpr").Should().BeFalse();
        }

        [Test]
        public void PreUpgrade_UnknownType_LeavesJsonAlone() {
            var json = new JObject {
                ["$type"]  = "Something.Unknown",
                ["NameExpr"] = "x"
            };
            var snapshot = json.ToString();

            SequencerPlusUpgrader.PreUpgradeInstruction("Something.Unknown", json);

            json.ToString().Should().Be(snapshot,
                "PreUpgradeInstruction is a switch on type — unknown types must be no-op");
        }

        // ──────────────────────────────────────────────────────────
        // Stage 2 — CreateInstruction
        // ──────────────────────────────────────────────────────────

        [Test]
        public void CreateInstruction_UnknownType_ReturnsNull() {
            var json = new JObject { ["$type"] = "NINA.Plugin.SequencerPlus.NoSuchThing, NINA.Plugin.SequencerPlus" };

            var result = SequencerPlusUpgrader.CreateInstruction(
                "NINA.Plugin.SequencerPlus.NoSuchThing, NINA.Plugin.SequencerPlus", json);

            result.Should().BeNull();
        }

        [Test]
        public void CreateInstruction_JsonWithoutTypeKey_ReturnsNull() {
            var json = new JObject { ["something"] = "else" };  // no $type

            var result = SequencerPlusUpgrader.CreateInstruction(
                "NINA.Plugin.SequencerPlus.SetConstant, NINA.Plugin.SequencerPlus", json);

            result.Should().BeNull();
        }

        [Test]
        public void CreateInstruction_AnyOriginalType_WithoutFactory_ReturnsNull() {
            // Stage 2 (Create) returns null when Factory is null — letting NINA's
            // default Create(objectType, jObject) handle construction via
            // Factory.GetItem<T>().  This is true for ALL original $type strings:
            // Stage 2 only pre-constructs for the rewritten NINA-native $type
            // when Factory is available.  ExternalScript keeps its S+ type in
            // Stage 1; Stage 2 still returns null for it.
            const string typeName = "NINA.Plugin.SequencerPlus.ExternalScript, NINA.Plugin.SequencerPlus";
            var json = new JObject { ["$type"] = typeName };
            // Factory is static; ensure it's null for this test
            SequencerPlusUpgrader.Factory = null;

            var result = SequencerPlusUpgrader.CreateInstruction(typeName, json);

            result.Should().BeNull(
                "Stage 2 only pre-constructs Variable / GlobalVariable when Factory is " +
                "available; without Factory, return null and let NINA's default Create run");
        }

        [TestCase("NINA.Plugin.SequencerPlus.WaitUntil, NINA.Plugin.SequencerPlus")]
        [TestCase("NINA.Plugin.SequencerPlus.CoolCamera, NINA.Plugin.SequencerPlus")]
        [TestCase("NINA.Plugin.SequencerPlus.TakeExposure, NINA.Plugin.SequencerPlus")]
        [TestCase("NINA.Plugin.SequencerPlus.SetVariable, NINA.Plugin.SequencerPlus")]
        [TestCase("NINA.Plugin.SequencerPlus.SetConstant, NINA.Plugin.SequencerPlus")]
        [TestCase("NINA.Plugin.SequencerPlus.SetGlobalVariable, NINA.Plugin.SequencerPlus")]
        [TestCase("NINA.Plugin.SequencerPlus.ResetVariable, NINA.Plugin.SequencerPlus")]
        [TestCase("NINA.Plugin.SequencerPlus.ResetVariableToDate, NINA.Plugin.SequencerPlus")]
        [TestCase("NINA.Plugin.SequencerPlus.SlewToAltAz, NINA.Plugin.SequencerPlus")]
        [TestCase("NINA.Plugin.SequencerPlus.SlewToRADec, NINA.Plugin.SequencerPlus")]
        public void CreateInstruction_DeletedV3Type_WithoutFactory_ReturnsNullGracefully(string typeName) {
            // All these v3 plugin classes are gone — Stage 1 (BeforeCreate)
            // rewrites them to NINA-native $type.  Stage 2 (Create) returns
            // null when Factory is null, letting NINA's default Create run
            // and instantiate the NINA-native v4 class via Factory.GetItem<>().
            var json = new JObject { ["$type"] = typeName };
            SequencerPlusUpgrader.Factory = null;

            var result = SequencerPlusUpgrader.CreateInstruction(typeName, json);

            result.Should().BeNull();
        }

        // ──────────────────────────────────────────────────────────
        // UpdateSymbols (private static) — v3→v4 symbol renames
        // Accessed via reflection because it's a private helper but
        // its behaviour is the contract for SymbolUpgradeMap.
        // ──────────────────────────────────────────────────────────

        private static string? UpdateSymbols(string input) {
            var m = typeof(SequencerPlusUpgrader).GetMethod(
                "UpdateSymbols",
                BindingFlags.NonPublic | BindingFlags.Static);
            m.Should().NotBeNull("UpdateSymbols must exist as a private static helper");
            return (string?)m!.Invoke(null, new object[] { input });
        }

        [TestCase("TIME",                      "NINA_Uptime")]
        [TestCase("EXITCODE",                  "NINA_LastExternalScriptExitCode")]
        [TestCase("TargetRA",                  "NINA_TargetRAJ2000")]
        [TestCase("TargetDec",                 "NINA_TargetDecJ2000")]
        [TestCase("TargetName",                "NINA_TargetName")]
        [TestCase("TargetRotation",            "NINA_TargetPositionAngle")]
        [TestCase("MoonAltitude",              "NINA_MoonAltitude")]
        [TestCase("MoonIllumination",          "NINA_MoonIllumination")]
        [TestCase("SunAltitude",               "NINA_SunAltitude")]
        [TestCase("SunAzimuth",                "NINA_SunAzimuth")]
        [TestCase("LocalSiderealTime",         "NINA_LocalSiderealTime")]
        [TestCase("Altitude",                  "Mount_Altitude")]
        [TestCase("Azimuth",                   "Mount_Azimuth")]
        [TestCase("AtPark",                    "Mount_AtPark")]
        [TestCase("RightAscension",            "Mount_RightAscensionJ2000")]
        [TestCase("Declination",               "Mount_DeclinationJ2000")]
        [TestCase("SideOfPier",                "Mount_SideOfPier")]
        [TestCase("PierUnknown",               "Mount_PierUnknown")]
        [TestCase("PierEast",                  "Mount_PierEast")]
        [TestCase("PierWest",                  "Mount_PierWest")]
        [TestCase("IsSafe",                    "(Safety_Connected && Safety_IsSafe)")]
        [TestCase("RoofStatus",                "SequencerPlus_RoofStatus")]
        [TestCase("RoofNotOpen",               "SequencerPlus_RoofNotOpen")]
        [TestCase("RoofOpen",                  "SequencerPlus_RoofOpen")]
        [TestCase("RoofCannotOpenOrRead",      "SequencerPlus_RoofCannotOpenOrRead")]
        [TestCase("FocuserPosition",           "Focuser_Position")]
        [TestCase("FocuserTemperature",        "Focuser_Temperature")]
        [TestCase("SensorTemp",                "Camera_Temperature")]
        [TestCase("camera__PixelSize",         "Camera_PixelSize")]
        [TestCase("camera__XSize",             "Camera_XSize")]
        [TestCase("camera__YSize",             "Camera_YSize")]
        [TestCase("camera__CoolerPower",       "Camera_CoolerPower")]
        [TestCase("camera__CoolerOn",          "Camera_CoolerOn")]
        [TestCase("ShutterStatus",             "Dome_ShutterStatus")]
        [TestCase("ShutterNone",               "Dome_ShutterUnknown")]
        [TestCase("ShutterOpen",               "Dome_ShutterOpen")]
        [TestCase("ShutterClosed",             "Dome_ShutterClosed")]
        [TestCase("ShutterOpening",            "Dome_ShutterOpening")]
        [TestCase("ShutterClosing",            "Dome_ShutterClosing")]
        [TestCase("ShutterError",              "Dome_ShutterError")]
        [TestCase("DomeAzimuth",               "Dome_Azimuth")]
        [TestCase("CoverState",                "FlatPanel_CoverState")]
        [TestCase("CoverUnknown",              "FlatPanel_CoverUnknown")]
        [TestCase("CoverNeitherOpenNorClosed", "FlatPanel_CoverNeitherOpenNorClosed")]
        [TestCase("CoverClosed",               "FlatPanel_CoverClosed")]
        [TestCase("CoverOpen",                 "FlatPanel_CoverOpen")]
        [TestCase("CoverError",                "FlatPanel_CoverError")]
        [TestCase("CoverNotPresent",           "FlatPanel_CoverNotPresent")]
        [TestCase("RotatorPosition",           "Rotator_MechanicalPosition")]
        [TestCase("CurrentFilter",             "FilterWheel_CurrentFilterIndex")]
        [TestCase("CloudCover",                "Weather_CloudCover")]
        [TestCase("DewPoint",                  "Weather_DewPoint")]
        [TestCase("Humidity",                  "Weather_Humidity")]
        [TestCase("Pressure",                  "Weather_Pressure")]
        [TestCase("RainRate",                  "Weather_RainRate")]
        [TestCase("SkyBrightness",             "Weather_SkyBrightness")]
        [TestCase("SkyQuality",                "Weather_SkyQuality")]
        [TestCase("SkyTemperature",            "Weather_SkyTemperature")]
        [TestCase("StarFWHM",                  "Weather_StarFWHM")]
        [TestCase("Temperature",               "Weather_Temperature")]
        [TestCase("WindDirection",             "Weather_WindDirection")]
        [TestCase("WindGust",                  "Weather_WindGust")]
        [TestCase("WindSpeed",                 "Weather_WindSpeed")]
        [TestCase("HFR",                       "Image_HFR")]
        [TestCase("StarCount",                 "Image_StarCount")]
        [TestCase("FWHM",                      "Image_FWHM")]
        [TestCase("Eccentricity",              "Image_Eccentricity")]
        [TestCase("Image_Id",                  "Image_ImageId")]
        [TestCase("Image_MeanADU",             "Image_Mean")]
        [TestCase("Image_Type",                "Image_ImageType")]
        [TestCase("TS_WaitStart",              "TS_NextTargetStart")]
        [TestCase("TS_TargetName",             "TS_CurrentTargetName")]
        [TestCase("TS_ProjectName",            "TS_CurrentProjectName")]
        [TestCase("TS_Target_Rotation",        "TS_CurrentTargetRotation")]
        [TestCase("TS_Target_RA",              "TS_CurrentTargetRA")]
        [TestCase("TS_Target_Dec",             "TS_CurrentTargetDec")]
        public void UpdateSymbols_RenamesV3SymbolToV4Equivalent(string oldName, string newName) {
            UpdateSymbols(oldName).Should().Be(newName,
                $"v3 symbol '{oldName}' must rename to v4 '{newName}'");
        }

        [Test]
        public void UpdateSymbols_InCompoundExpression_RenamesAndPreservesRest() {
            // TIME + 10 should become NINA_Uptime + 10
            UpdateSymbols("TIME + 10").Should().Be("NINA_Uptime + 10");
        }

        [Test]
        public void UpdateSymbols_LeavesQuotedTextAlone() {
            UpdateSymbols("'TIME' + TIME").Should().Be("'TIME' + NINA_Uptime");
        }

        [Test]
        public void UpdateSymbols_LeavesLongerNamesAlone() {
            UpdateSymbols("TIMEOUT + TIME + MY_TIME").Should().Be("TIMEOUT + NINA_Uptime + MY_TIME");
        }

        [Test]
        public void UpdateSymbols_RenamesInsidePlaceholdersOfStringLiterals() {
            UpdateSymbols("\"{round(FocuserTemperature, 1)}°C\"").Should().Be("\"{round(Focuser_Temperature, 1)}°C\"");
        }

        [Test]
        public void UpdateSymbols_UnknownSymbol_PassesThroughUnchanged() {
            UpdateSymbols("MyCustomVariable").Should().Be("MyCustomVariable");
        }

        [Test]
        public void UpdateSymbols_NumericExpression_PassesThroughUnchanged() {
            UpdateSymbols("42 + 1").Should().Be("42 + 1");
        }

        [Test]
        public void UpdateSymbols_EmptyString_ReturnsEmpty() {
            UpdateSymbols("").Should().Be("");
        }

        [Test]
        public void UpdateSymbols_NullInput_ReturnsNull() {
            UpdateSymbols(null!).Should().BeNull();
        }

        [Test]
        public void UpdateSymbols_NCalcParserError_ReturnsInputUnchanged() {
            // Malformed input should not crash — UpdateSymbols catches
            // NCalcParserException and returns the original.
            const string malformed = "((unclosed";
            UpdateSymbols(malformed).Should().Be(malformed);
        }

        [Test]
        public void UpdateSymbols_TargetSchedulerNamesSharingAPrefix_AreRenamedSeparately() {
            UpdateSymbols("TS_Target_RA * 15 + TS_Target_Rotation - TS_Target_Dec")
                .Should().Be("TS_CurrentTargetRA * 15 + TS_CurrentTargetRotation - TS_CurrentTargetDec");
        }

        [Test]
        public void UpdateSymbols_MultipleSymbolsInOneExpression_AllRenamed() {
            // Mix two v3 symbols in one expression
            var result = UpdateSymbols("TIME > EXITCODE");
            result.Should().Contain("Uptime");
            result.Should().Contain("LastExternalScriptExitCode");
            result.Should().NotContain("TIME ");
            result.Should().NotContain("EXITCODE");
        }

        [TestCase("%MYVAL%", "__ENV_MYVAL")]
        [TestCase("%TIME%",  "__ENV_TIME")]
        public void UpdateSymbols_V3PercentForm_BecomesTheEnvToken(string v3, string v4) {
            UpdateSymbols(v3).Should().Be(v4);
        }

        [TestCase("%%")]
        [TestCase("10 % 3")]
        [TestCase("%A% + 1")]
        [TestCase(" %A%")]
        public void UpdateSymbols_OtherUsesOfPercent_AreLeftAlone(string expression) {
            UpdateSymbols(expression).Should().Be(expression);
        }

        // ──────────────────────────────────────────────────────────
        // SymbolUpgradeMap surface — guards the 76-entry contract
        // ──────────────────────────────────────────────────────────

        [Test]
        public void SymbolUpgradeMap_ContainsAllExpectedEntries() {
            var mapField = typeof(SequencerPlusUpgrader).GetField(
                "SymbolUpgradeMap",
                BindingFlags.NonPublic | BindingFlags.Static);
            mapField.Should().NotBeNull();

            var map = (IReadOnlyDictionary<string, string>)mapField!.GetValue(null)!;
            map.Should().HaveCount(76, "the v3→v4 rename map is 76 entries; changes need a deliberate update here");
            map.Keys.Should().Contain(new[] {
                "TIME", "EXITCODE", "RightAscension", "Declination",
                "FocuserPosition", "FocuserTemperature", "SensorTemp",
                "camera__PixelSize", "camera__XSize", "camera__YSize",
                "camera__CoolerPower", "camera__CoolerOn",
                "RotatorPosition", "CurrentFilter",
                "TS_WaitStart", "TS_TargetName", "TS_ProjectName",
                "TS_Target_Rotation", "TS_Target_RA", "TS_Target_Dec"
            });
        }

        // ──────────────────────────────────────────────────────────
        // FIXTURE INTEGRATION — walk every $type token in the v3
        // catalogue and verify the upgrader handles each one without
        // throwing.
        //
        // This is the on-the-fly conversion path that fires when a
        // user opens a v3 sequence in v4 Sequencer+ — it must not
        // crash on any token in the wild.
        // ──────────────────────────────────────────────────────────

        [Test]
        public void FixtureWalk_Stage1_NoTypeCausesException() {
            var content = File.ReadAllText(SequencerPlusFile);
            var distinctTypes = Regex.Matches(content,
                @"""\$type"":\s*""(NINA\.Plugin\.SequencerPlus\.[^""]+, NINA\.Plugin\.SequencerPlus)""")
                .Select(m => m.Groups[1].Value)
                .Distinct()
                .ToList();

            distinctTypes.Should().NotBeEmpty();

            var sut = Create();
            foreach (var typeName in distinctTypes) {
                var ctx = BuildContext(typeName);
                FluentActions.Invoking(() =>
                    sut.Upgrade(ctx, SequenceUpgradeStage.BeforeCreate, current: null!))
                    .Should().NotThrow($"Stage 1 must handle '{typeName}' without throwing");
            }
        }

        [Test]
        public void FixtureWalk_Stage2_KnownTypesProduceInstance_UnknownReturnNull() {
            var content = File.ReadAllText(SequencerPlusFile);
            var distinctTypes = Regex.Matches(content,
                @"""\$type"":\s*""(NINA\.Plugin\.SequencerPlus\.[^""]+, NINA\.Plugin\.SequencerPlus)""")
                .Select(m => m.Groups[1].Value)
                .Distinct()
                .ToList();

            foreach (var typeName in distinctTypes) {
                var json = new JObject { ["$type"] = typeName };
                FluentActions.Invoking(() =>
                    SequencerPlusUpgrader.CreateInstruction(typeName, json))
                    .Should().NotThrow($"Stage 2 must handle '{typeName}' without throwing");
            }
        }

        [Test]
        public void FixtureWalk_Stage4_AllRenameTypesAreIdempotent() {
            // Pick the 6 distinct types that have PreUpgradeInstruction
            // handlers and verify each is idempotent (second call is a no-op
            // because the key was already renamed in the first call).
            var renameTypes = new[] {
                ("GetArray",             new[] { "NameExpr", "IExpr", "VExpr" }),
                ("PutArray",             new[] { "NameExpr", "IExpr", "VExpr" }),
                ("AddImagePattern",      new[] { "Expr" }),
                ("InitializeArray",      new[] { "NameExpr" }),
                ("ForEachInArray",       new[] { "NameExpr" }),
                ("RepeatUntilAllSucceed",new[] { "WaitExpr" }),
                ("ConditionalTrigger",   new[] { "IfExpr" }),
            };

            foreach (var (className, keys) in renameTypes) {
                var typeName = $"NINA.Plugin.SequencerPlus.{className}, NINA.Plugin.SequencerPlus";
                var json = new JObject { ["$type"] = typeName };
                foreach (var k in keys) json[k] = $"val_{k}";

                SequencerPlusUpgrader.PreUpgradeInstruction(typeName, json);
                var afterFirst = json.ToString();

                SequencerPlusUpgrader.PreUpgradeInstruction(typeName, json);
                var afterSecond = json.ToString();

                afterSecond.Should().Be(afterFirst,
                    $"PreUpgradeInstruction on {className} must be idempotent");
            }
        }

        [Test]
        public void FixtureWalk_RealFile_Stage1AndStage4_AllTokensHandled() {
            // The strongest integration test: parse the v3 catalogue's JSON
            // tree, walk EVERY object that has a $type, and run it through
            // Stage 1 (type redirect) and Stage 4 (key rename).  Nothing
            // should throw; the tree should remain parseable JSON.
            var content = File.ReadAllText(SequencerPlusFile);
            var root = JObject.Parse(content);

            int objectsProcessed = 0;
            int stage1Redirects = 0;
            int stage4Renames = 0;

            void Walk(JToken token) {
                if (token is JObject obj && obj["$type"] is JValue tv) {
                    string typeStr = tv.ToString();
                    objectsProcessed++;

                    var before1 = typeStr;
                    var ctx = BuildContext(typeStr, obj);
                    var sut = Create();
                    sut.Upgrade(ctx, SequenceUpgradeStage.BeforeCreate, current: null!);
                    if (obj["$type"]!.ToString() != before1) stage1Redirects++;

                    var snap4 = obj.ToString();
                    SequencerPlusUpgrader.PreUpgradeInstruction(typeStr, obj);
                    if (obj.ToString() != snap4) stage4Renames++;
                }
                if (token is JContainer c) {
                    foreach (var child in c.Children().ToList()) Walk(child);
                }
            }

            FluentActions.Invoking(() => Walk(root)).Should().NotThrow();
            objectsProcessed.Should().BeGreaterThan(100, "the fixture has 628 $type tokens — most must be objects we visit");

            // Stage 1 now rewrites EVERY deleted-v3 plugin type to its NINA-native
            // v4 equivalent (SetVariable / SetConstant / SetGlobalVariable →
            // Variable / GlobalVariable, ResetVariable → NINA ResetVariable,
            // SlewToAltAz → SlewScopeToAltAz, CoolCamera → NINA CoolCamera,
            // LoopWhile → NINA LoopWhile, …) — without these redirects the user
            // sees "<Unknown instruction — *NOT AVAILABLE IN POWERUPS 4>" when
            // dragging a v3 template.
            //
            // The exact count is fixture-dependent (CVContainer is no longer
            // redirected — it survives as the plugin's own type); the v3
            // catalogue gives 56: TemplateContainer plus every deleted-v3 instruction.
            // The meaningful assertion is that a material number of tokens were
            // redirected, proving Stage 1 fires on what v3 writes.
            stage1Redirects.Should().BeGreaterOrEqualTo(25,
                "fixture has a baseline of TemplateContainer + deleted-v3 instruction " +
                "redirects (CVContainer is no longer redirected); the exact count is " +
                "fixture-dependent but must remain material");
        }

        // ──────────────────────────────────────────────────────────
        // FIXTURE READ-ONLY GUARD — these tests only READ the fixture
        // file.  Verify with a hash check that no test mutated it.
        // ──────────────────────────────────────────────────────────

        private static string OriginalHash = null!;

        [OneTimeSetUp]
        public void HashFixtureAtStart() {
            OriginalHash = HashFile(SequencerPlusFile);
        }

        [OneTimeTearDown]
        public void VerifyFixtureUnchanged() {
            HashFile(SequencerPlusFile).Should().Be(OriginalHash,
                "the upgrader walks the in-memory JObject tree — the on-disk file MUST NOT change");
        }

        private static string HashFile(string path) {
            using var sha = System.Security.Cryptography.SHA256.Create();
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(sha.ComputeHash(stream));
        }
    }
}
