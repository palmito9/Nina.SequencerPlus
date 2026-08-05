using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NINA.Plugin.SequencerPlus.Migration;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Camera;
using NINA.Sequencer.SequenceItem.Dome;
using NINA.Sequencer.SequenceItem.Expressions;
using NINA.Sequencer.SequenceItem.FilterWheel;
using NINA.Sequencer.SequenceItem.FlatDevice;
using NINA.Sequencer.SequenceItem.Focuser;
using NINA.Sequencer.SequenceItem.Imaging;
using NINA.Sequencer.SequenceItem.Platesolving;
using NINA.Sequencer.SequenceItem.Switch;
using NINA.Sequencer.SequenceItem.Telescope;
using NINA.Sequencer.SequenceItem.Utility;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Trigger.Guider;
using NUnit.Framework;
using System.ComponentModel.Composition;

namespace SequencerPlus.Tests;

[TestFixture]
public class SequencerPlusUpgraderTests {
    private static readonly TestCaseData[] RemovedEntityMappings = [
        Container<SequentialContainer>("CVContainer"),
        Item<Variable>("SetConstant"),
        Item<Variable>("SetVariable"),
        Item<GlobalVariable>("SetGlobalVariable"),
        Item<ResetVariable>("ResetVariable"),
        Item<ResetVariableToDate>("ResetVariableToDate"),
        Container<ConditionalContainer>("IfConstant"),
        Condition<LoopWhile>("LoopWhile"),
        Item<WaitUntil>("WaitUntil"),
        Item<WaitForTimeSpan>("WaitForTimeSpan"),
        Trigger<DitherAfterExposures>("DitherAfterExposures"),
        Item<NINA.Sequencer.SequenceItem.SafetyMonitor.WaitUntilSafe>("WaitUntilSafe"),
        Item<ExternalScript>("ExternalScript"),
        Item<CoolCamera>("CoolCamera"),
        Item<MoveFocuserAbsolute>("MoveFocuserAbsolute"),
        Item<MoveFocuserRelative>("MoveFocuserRelative"),
        Item<NINA.Sequencer.SequenceItem.Rotator.MoveRotatorMechanical>("MoveRotatorMechanical"),
        Item<SetSwitchValue>("SetSwitchValue"),
        Item<SlewDomeAzimuth>("SlewDomeAzimuth"),
        Item<SlewScopeToAltAz>("SlewToAltAz"),
        Item<SlewScopeToRaDec>("SlewToRADec"),
        Item<Center>("Center"),
        Item<SwitchFilter>("SwitchFilter"),
        Item<TakeExposure>("TakeExposure"),
        Item<TakeManyExposures>("TakeManyExposures"),
        Item<SmartExposure>("SmartExposure"),
        Item<TrainedFlatExposure>("TrainedFlatExposure"),
        Item<TrainedDarkFlatExposure>("TrainedDarkFlatExposure")
    ];

    [Test]
    public void Create_ReplacesLegacyContainerAndRewritesExpressionTokens() {
        var replacement = new SequentialContainer();
        var factory = new Mock<ISequencerFactory>();
        factory.Setup(x => x.GetContainer<SequentialContainer>()).Returns(replacement);
        var json = JObject.Parse("""
            {
              "$type": "NINA.Plugin.SequencerPlus.CVContainer, NINA.Plugin.SequencerPlus",
              "Name": "Custom name",
              "Predicate": "TIME + EXITCODE",
              "Items": []
            }
            """);
        var context = CreateContext(json, factory.Object);
        var sut = new SequencerPlusUpgrader();

        var result = sut.Upgrade(context, SequenceUpgradeStage.Create, null);

        result.Should().BeSameAs(replacement);
        json["Predicate"]!.Value<string>().Should().Be("NINA_Uptime + NINA_LastExternalScriptExitCode");
        sut.Stages.Should().HaveFlag(SequenceUpgradeStage.Create)
            .And.HaveFlag(SequenceUpgradeStage.AfterPopulate);
        typeof(SequencerPlusUpgrader).GetCustomAttributes(typeof(ExportAttribute), false)
            .Should().ContainSingle();
    }

    [TestCaseSource(nameof(RemovedEntityMappings))]
    public void Create_ReplacesEveryRemovedEntity(string legacyType, Type expectedType, Action<Mock<ISequencerFactory>, object> setup) {
        var replacement = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(expectedType);
        var factory = new Mock<ISequencerFactory>();
        setup(factory, replacement);
        var json = JObject.Parse($$"""
            {
              "$type": "NINA.Plugin.SequencerPlus.{{legacyType}}, NINA.Plugin.SequencerPlus",
              "Name": "Migrated entity"
            }
            """);
        var sut = new SequencerPlusUpgrader();

        var result = sut.Upgrade(CreateContext(json, factory.Object), SequenceUpgradeStage.Create, null!);

        result.Should().BeSameAs(replacement);
    }

    [Test]
    public void Create_DoesNotReplaceRetainedDIYTrigger() {
        var current = new NINA.Plugin.SequencerPlus.DIYTrigger();
        var json = JObject.Parse("""
            {
              "$type": "NINA.Plugin.SequencerPlus.DIYTrigger, NINA.Plugin.SequencerPlus"
            }
            """);
        var sut = new SequencerPlusUpgrader();

        var result = sut.Upgrade(CreateContext(json, Mock.Of<ISequencerFactory>()), SequenceUpgradeStage.Create, current);

        result.Should().BeSameAs(current);
    }

    [Test]
    public void AfterPopulate_PreservesPopulatedReplacement() {
        var populated = new SequentialContainer { Name = "Preserved name" };
        var json = JObject.Parse("""
            {
              "$type": "NINA.Plugin.SequencerPlus.CVContainer, NINA.Plugin.SequencerPlus"
            }
            """);
        var sut = new SequencerPlusUpgrader();

        var result = sut.Upgrade(CreateContext(json, Mock.Of<ISequencerFactory>()), SequenceUpgradeStage.AfterPopulate, populated);

        result.Should().BeSameAs(populated);
        ((SequentialContainer)result).Name.Should().Be("Preserved name");
    }

    [Test]
    public void Create_WithNoFactoryOrRecognizedTypePreservesCurrentEntity() {
        var current = new object();
        var missingTypeJson = new JObject { ["Message"] = "TIME" };
        var missingTypeContext = new SequenceUpgradeContext {
            Serializer = JsonSerializer.CreateDefault(),
            RequestedType = typeof(ISequenceItem),
            Json = missingTypeJson,
            OriginalTypeString = null!,
            Factory = null!
        };
        var unknownJson = JObject.Parse("""
            { "$type": "NINA.Plugin.SequencerPlus.RetainedThing, NINA.Plugin.SequencerPlus" }
            """);
        var sut = new SequencerPlusUpgrader();

        sut.Upgrade(missingTypeContext, SequenceUpgradeStage.Create, current).Should().BeSameAs(current);
        sut.Upgrade(CreateContext(unknownJson, Mock.Of<ISequencerFactory>()), SequenceUpgradeStage.Create, current).Should().BeSameAs(current);
        missingTypeJson["Message"]!.Value<string>().Should().Be("NINA_Uptime");
    }

    [Test]
    public void Create_RewritesStringVariableConditionalAndNestedArrayPayloads() {
        var setConstant = JObject.Parse("""
            {
              "$type": "NINA.Plugin.SequencerPlus.SetConstant, NINA.Plugin.SequencerPlus",
              "CValueExpr": "TIME",
              "Nested": [{ "Script": "EXITCODE" }, { "Pattern": "TargetRA" }]
            }
            """);
        var setVariable = JObject.Parse("""
            {
              "$type": "NINA.Plugin.SequencerPlus.SetVariable, NINA.Plugin.SequencerPlus",
              "Definition": "TargetDec"
            }
            """);
        var conditional = JObject.Parse("""
            {
              "$type": "NINA.Plugin.SequencerPlus.ConditionalTrigger, NINA.Plugin.SequencerPlus",
              "Predicate": "TIME > 0"
            }
            """);
        var sut = new SequencerPlusUpgrader();

        sut.Upgrade(CreateContext(setConstant, Mock.Of<ISequencerFactory>()), SequenceUpgradeStage.Create, new object());
        sut.Upgrade(CreateContext(setVariable, Mock.Of<ISequencerFactory>()), SequenceUpgradeStage.Create, new object());
        sut.Upgrade(CreateContext(conditional, Mock.Of<ISequencerFactory>()), SequenceUpgradeStage.Create, new object());

        setConstant["OriginalDefinition"]!.Value<string>().Should().Be("NINA_Uptime");
        setConstant.SelectToken("Nested[0].Script")!.Value<string>().Should().Be("NINA_LastExternalScriptExitCode");
        setConstant.SelectToken("Nested[1].Pattern")!.Value<string>().Should().Be("NINA_TargetRA");
        setVariable["OriginalDefinition"]!.Value<string>().Should().Be("NINA_TargetDec");
        conditional["PredicateDefinition"]!.Value<string>().Should().Be("NINA_Uptime > 0");
    }

    [TestCase("IfThenElse", "IfExpr", "PredicateDefinition")]
    [TestCase("ConditionalTrigger", "IfExpr", "PredicateDefinition")]
    [TestCase("WhenSwitch", "IfExpr", "PredicateDefinition")]
    [TestCase("InitializeArray", "NameExpr", "ArrayNameDefinition")]
    [TestCase("ForEachInArray", "NameExpr", "ArrayNameDefinition")]
    [TestCase("GetArray", "NameExpr", "ArrayNameDefinition")]
    [TestCase("GetArray", "IExpr", "IndexDefinition")]
    [TestCase("GetArray", "VExpr", "ResultVariableDefinition")]
    [TestCase("PutArray", "NameExpr", "ArrayNameDefinition")]
    [TestCase("PutArray", "IExpr", "IndexDefinition")]
    [TestCase("PutArray", "VExpr", "ValueDefinition")]
    [TestCase("Call", "Arg1Expr", "Argument1Definition")]
    [TestCase("Call", "Arg2Expr", "Argument2Definition")]
    [TestCase("Call", "Arg3Expr", "Argument3Definition")]
    [TestCase("Call", "Arg4Expr", "Argument4Definition")]
    [TestCase("Call", "Arg5Expr", "Argument5Definition")]
    [TestCase("Call", "Arg6Expr", "Argument6Definition")]
    [TestCase("Call", "ResultExpr", "ResultVariableDefinition")]
    [TestCase("Return", "RExpr", "ResultDefinition")]
    [TestCase("RepeatUntilAllSucceed", "WaitExpr", "WaitSecondsDefinition")]
    [TestCase("AddImagePattern", "Expr", "ValueDefinition")]
    public void Create_RewritesRetainedEntityExpressionsToGeneratedDefinitions(
        string type,
        string sourceProperty,
        string targetProperty) {
        var json = new JObject {
            ["$type"] = $"NINA.Plugin.SequencerPlus.{type}, NINA.Plugin.SequencerPlus",
            [sourceProperty] = new JObject { ["Expression"] = "TIME + 1" }
        };
        var sut = new SequencerPlusUpgrader();

        sut.Upgrade(CreateContext(json, Mock.Of<ISequencerFactory>()), SequenceUpgradeStage.Create, new object());

        json[sourceProperty].Should().BeNull();
        json[targetProperty]!.Value<string>().Should().Be("NINA_Uptime + 1");
    }

    [TestCase("WhenSwitch", "Predicate", "PredicateDefinition")]
    [TestCase("InitializeArray", "Identifier", "ArrayNameDefinition")]
    [TestCase("GetArray", "Identifier", "ArrayNameDefinition")]
    [TestCase("PutArray", "Identifier", "ArrayNameDefinition")]
    [TestCase("ForEachInArray", "Array", "ArrayNameDefinition")]
    [TestCase("Return", "RelativePositionExpr", "ResultDefinition")]
    public void Create_RewritesOldestRetainedStringPropertiesToGeneratedDefinitions(
        string type,
        string sourceProperty,
        string targetProperty) {
        var json = new JObject {
            ["$type"] = $"NINA.Plugin.SequencerPlus.{type}, NINA.Plugin.SequencerPlus",
            [sourceProperty] = "TIME + 1"
        };
        var sut = new SequencerPlusUpgrader();

        sut.Upgrade(CreateContext(json, Mock.Of<ISequencerFactory>()), SequenceUpgradeStage.Create, new object());

        json[sourceProperty].Should().BeNull();
        json[targetProperty]!.Value<string>().Should().Be("NINA_Uptime + 1");
    }

    [Test]
    public void Create_PromotesIfChildrenAndHandlesLegacyExpressionObjectVariants() {
        var conditional = JObject.Parse("""
            {
              "$type": "NINA.Plugin.SequencerPlus.IfConstant, NINA.Plugin.SequencerPlus",
              "Predicate": "1",
              "Instructions": { "Items": [{ "Name": "first" }, { "Name": "second" }] }
            }
            """);
        var reset = JObject.Parse("""
            {
              "$type": "NINA.Plugin.SequencerPlus.ResetVariable, NINA.Plugin.SequencerPlus",
              "ValueExpr": { "Expression": "EXITCODE" }
            }
            """);
        var sut = new SequencerPlusUpgrader();

        sut.Upgrade(CreateContext(conditional, Mock.Of<ISequencerFactory>()), SequenceUpgradeStage.Create, new object());
        sut.Upgrade(CreateContext(reset, Mock.Of<ISequencerFactory>()), SequenceUpgradeStage.Create, new object());

        conditional["Instructions"].Should().BeNull();
        conditional["Items"]!.Children().Select(item => item["Name"]!.Value<string>()).Should().Equal("first", "second");
        reset.SelectToken("Expr.Definition")!.Value<string>().Should().Be("NINA_LastExternalScriptExitCode");
    }

    [Test]
    public void Create_ToleratesMissingAndWrongShapedLegacyProperties() {
        var payloads = new[] {
            JObject.Parse("""{ "$type": "NINA.Plugin.SequencerPlus.ResetVariable, NINA.Plugin.SequencerPlus", "ValueExpr": {} }"""),
            JObject.Parse("""{ "$type": "NINA.Plugin.SequencerPlus.ConditionalTrigger, NINA.Plugin.SequencerPlus", "Predicate": {} }"""),
            JObject.Parse("""{ "$type": "NINA.Plugin.SequencerPlus.IfConstant, NINA.Plugin.SequencerPlus", "Instructions": [] }"""),
            JObject.Parse("""{ "$type": "NINA.Plugin.SequencerPlus.WaitForTimeSpan, NINA.Plugin.SequencerPlus", "WaitExpr": {} }"""),
            JObject.Parse("""{ "$type": "NINA.Plugin.SequencerPlus.SetVariable, NINA.Plugin.SequencerPlus", "Definition": 12 }"""),
            JObject.Parse("""{ "$type": "NINA.Plugin.SequencerPlus.ResetVariableToDate, NINA.Plugin.SequencerPlus" }""")
        };
        var sut = new SequencerPlusUpgrader();

        foreach (var payload in payloads) {
            var action = () => sut.Upgrade(CreateContext(payload, Mock.Of<ISequencerFactory>()), SequenceUpgradeStage.Create, new object());
            action.Should().NotThrow();
        }
    }

    [TestCase("DitherAfterExposures", "AfterExpr", "AfterExposuresDefinition", "0")]
    [TestCase("DitherAfterExposures", "AfterExpr", "AfterExposuresDefinition", "32")]
    [TestCase("CoolCamera", "TempExpr", "TemperatureDefinition", "-40")]
    [TestCase("CoolCamera", "DurExpr", "DurationDefinition", "120")]
    [TestCase("MoveFocuserAbsolute", "PExpr", "PositionDefinition", "0")]
    [TestCase("MoveFocuserRelative", "PExpr", "RelativePositionDefinition", "-500")]
    [TestCase("MoveFocuserRelative", "PExpr", "RelativePositionDefinition", "500")]
    [TestCase("MoveRotatorMechanical", "RExpr", "MechanicalPositionDefinition", "359.99")]
    [TestCase("SetSwitchValue", "ValueExpr", "ValueDefinition", "Switch_Custom")]
    [TestCase("SlewDomeAzimuth", "AzExpr", "AzimuthDegreesDefinition", "0")]
    [TestCase("SlewDomeAzimuth", "AzExpr", "AzimuthDegreesDefinition", "359.99")]
    [TestCase("SlewToAltAz", "AltExpr", "AltDefinition", "-90")]
    [TestCase("SlewToAltAz", "AltExpr", "AltDefinition", "90")]
    [TestCase("SlewToAltAz", "AzExpr", "AzDefinition", "0")]
    [TestCase("SlewToAltAz", "AzExpr", "AzDefinition", "360")]
    [TestCase("SlewToRADec", "RAExpr", "RaDefinition", "0")]
    [TestCase("SlewToRADec", "RAExpr", "RaDefinition", "24")]
    [TestCase("SlewToRADec", "DecExpr", "DecDefinition", "-90")]
    [TestCase("SlewToRADec", "DecExpr", "DecDefinition", "90")]
    [TestCase("Center", "RAExpr", "RaDefinition", "TargetRA")]
    [TestCase("Center", "DecExpr", "DecDefinition", "TargetDec")]
    [TestCase("SwitchFilter", "FExpr", "XfilterDefinition", "Filter_L")]
    [TestCase("TakeExposure", "EExpr", "ExposureTimeDefinition", "0")]
    [TestCase("TakeExposure", "EExpr", "ExposureTimeDefinition", "3600")]
    [TestCase("TakeExposure", "GExpr", "GainDefinition", "100")]
    [TestCase("TakeExposure", "OExpr", "OffsetDefinition", "10")]
    [TestCase("TakeManyExposures", "IterExpr", "IterationsDefinition", "1")]
    [TestCase("SmartExposure", "IterExpr", "IterationsDefinition", "999")]
    public void Create_RewritesLegacyExpressionProperty(
        string type,
        string sourceProperty,
        string targetProperty,
        string definition) {
        var json = new JObject {
            ["$type"] = $"NINA.Plugin.SequencerPlus.{type}, NINA.Plugin.SequencerPlus",
            [sourceProperty] = new JObject { ["Expression"] = definition }
        };
        var sut = new SequencerPlusUpgrader();

        sut.Upgrade(CreateContext(json, Mock.Of<ISequencerFactory>()), SequenceUpgradeStage.Create, new object());

        json[sourceProperty].Should().BeNull();
        json[targetProperty]!.Value<string>().Should().Be(LegacyExpressionAliases.Rewrite(definition));
    }

    [Test]
    public void Create_NormalizesRetainedExpressionObjectsWithoutChangingQuotedTokens() {
        var json = JObject.Parse("""
            {
              "$type": "NINA.Plugin.SequencerPlus.SmartSubframeExposure, NINA.Plugin.SequencerPlus",
              "IterExpr": { "Expression": "TIME + 1" },
              "FExpr": { "Expression": "'TargetRA'" }
            }
            """);
        var sut = new SequencerPlusUpgrader();

        sut.Upgrade(CreateContext(json, Mock.Of<ISequencerFactory>()), SequenceUpgradeStage.Create, new object());

        json.SelectToken("IterExpr.Expression").Should().BeNull();
        json.SelectToken("IterExpr.Definition")!.Value<string>().Should().Be("NINA_Uptime + 1");
        json.SelectToken("FExpr.Definition")!.Value<string>().Should().Be("'TargetRA'");
    }

    [TestCase(0, 0, 0)]
    [TestCase(23, 59, 59)]
    public void Create_PreservesDateBoundariesAndEntityMetadata(int hour, int minute, int second) {
        var json = JObject.Parse($$"""
            {
              "$type": "NINA.Plugin.SequencerPlus.ResetVariableToDate, NINA.Plugin.SequencerPlus",
              "Name": "Custom time reset",
              "Status": "DISABLED",
              "Attempts": 7,
              "ErrorBehavior": "AbortOnError",
              "Hour": {{hour}},
              "Minute": {{minute}},
              "Second": {{second}}
            }
            """);
        var sut = new SequencerPlusUpgrader();

        sut.Upgrade(CreateContext(json, Mock.Of<ISequencerFactory>()), SequenceUpgradeStage.Create, new object());

        json["Name"]!.Value<string>().Should().Be("Custom time reset");
        json["Status"]!.Value<string>().Should().Be("DISABLED");
        json["Attempts"]!.Value<int>().Should().Be(7);
        json["ErrorBehavior"]!.Value<string>().Should().Be("AbortOnError");
        json["Hours"]!.Value<int>().Should().Be(hour);
        json["Minutes"]!.Value<int>().Should().Be(minute);
        json["Seconds"]!.Value<int>().Should().Be(second);
    }

    private static TestCaseData Item<TResult>(string legacyType)
        where TResult : class, ISequenceItem {
        return new TestCaseData(legacyType, typeof(TResult), (Action<Mock<ISequencerFactory>, object>)((factory, replacement) =>
            factory.Setup(x => x.GetItem<TResult>()).Returns((TResult)replacement)))
            .SetName($"Upgrade_{legacyType}_To_{typeof(TResult).Name}");
    }

    private static TestCaseData Container<TResult>(string legacyType)
        where TResult : class, ISequenceContainer {
        return new TestCaseData(legacyType, typeof(TResult), (Action<Mock<ISequencerFactory>, object>)((factory, replacement) =>
            factory.Setup(x => x.GetContainer<TResult>()).Returns((TResult)replacement)))
            .SetName($"Upgrade_{legacyType}_To_{typeof(TResult).Name}");
    }

    private static TestCaseData Condition<TResult>(string legacyType)
        where TResult : class, ISequenceCondition {
        return new TestCaseData(legacyType, typeof(TResult), (Action<Mock<ISequencerFactory>, object>)((factory, replacement) =>
            factory.Setup(x => x.GetCondition<TResult>()).Returns((TResult)replacement)))
            .SetName($"Upgrade_{legacyType}_To_{typeof(TResult).Name}");
    }

    private static TestCaseData Trigger<TResult>(string legacyType)
        where TResult : class, ISequenceTrigger {
        return new TestCaseData(legacyType, typeof(TResult), (Action<Mock<ISequencerFactory>, object>)((factory, replacement) =>
            factory.Setup(x => x.GetTrigger<TResult>()).Returns((TResult)replacement)))
            .SetName($"Upgrade_{legacyType}_To_{typeof(TResult).Name}");
    }

    private static SequenceUpgradeContext CreateContext(JObject json, ISequencerFactory factory) {
        return new SequenceUpgradeContext {
            Serializer = JsonSerializer.CreateDefault(),
            RequestedType = typeof(NINA.Sequencer.SequenceItem.ISequenceItem),
            Json = json,
            OriginalTypeString = json["$type"]!.Value<string>()!,
            Factory = factory
        };
    }
}