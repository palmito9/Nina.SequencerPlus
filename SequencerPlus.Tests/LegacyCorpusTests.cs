using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NINA.Plugin.SequencerPlus.Migration;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NUnit.Framework;
using System.IO;

namespace SequencerPlus.Tests;

[TestFixture]
public class LegacyCorpusTests {
    [Test]
    public void Corpus_RepresentsEveryMigrationFamily() {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "LegacyEntityCorpus.json");
        var corpus = JObject.Parse(File.ReadAllText(path));
        var removed = corpus["removed"]!.Select(x => ShortType(x["$type"]!.Value<string>()!));
        var retained = corpus["retained"]!.Select(x => ShortType(x["$type"]!.Value<string>()!));

        removed.Should().BeEquivalentTo(
            "CVContainer", "SetConstant", "SetVariable", "SetGlobalVariable", "ResetVariable",
            "ResetVariableToDate", "IfConstant", "LoopWhile", "WaitUntil", "WaitForTimeSpan",
            "DitherAfterExposures", "WaitUntilSafe", "ExternalScript", "CoolCamera",
            "MoveFocuserAbsolute", "MoveFocuserRelative", "MoveRotatorMechanical", "SetSwitchValue",
            "SlewDomeAzimuth", "SlewToAltAz", "SlewToRADec", "Center", "SwitchFilter", "TakeExposure",
            "TakeManyExposures", "SmartExposure", "TrainedFlatExposure", "TrainedDarkFlatExposure");
        retained.Should().BeEquivalentTo(
            "DIYTrigger", "IfThenElse", "WhenSwitch", "WhenUnsafe", "ConditionalTrigger", "OnceSafe", "SafeTrigger",
            "SmartSubframeExposure", "InitializeArray", "GetArray", "PutArray", "ForEachInArray", "Call",
            "Return", "RepeatUntilAllSucceed", "AssignVariables", "Log", "GSSend", "GNSSend", "AddImagePattern");
    }

    [Test]
    public void Corpus_EveryPayloadPassesBothUpgradeStagesAndNormalizesLegacyExpressionObjects() {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "LegacyEntityCorpus.json");
        var corpus = JObject.Parse(File.ReadAllText(path));
        var sut = new SequencerPlusUpgrader();

        foreach (var source in corpus["removed"]!.Concat(corpus["retained"]!)) {
            var json = (JObject)source.DeepClone();
            var current = new object();
            var context = new SequenceUpgradeContext {
                Serializer = JsonSerializer.CreateDefault(),
                RequestedType = typeof(ISequenceItem),
                Json = json,
                OriginalTypeString = json["$type"]!.Value<string>()!,
                Factory = Mock.Of<ISequencerFactory>()
            };

            var created = sut.Upgrade(context, SequenceUpgradeStage.Create, current);
            var populated = sut.Upgrade(context, SequenceUpgradeStage.AfterPopulate, created);

            populated.Should().BeSameAs(created);
            json.Descendants().OfType<JProperty>()
                .Should().NotContain(property => property.Name == "Expression");
        }
    }

    private static string ShortType(string assemblyQualifiedName) {
        return assemblyQualifiedName.Split(',')[0].Split('.').Last();
    }
}