using FluentAssertions;
using NINA.Plugin.SequencerPlus;
using NUnit.Framework;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NINA.Plugin.SequencerPlus.Migration;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem.Utility;
using System.IO;
using System.Threading;

namespace SequencerPlus.Tests;

[TestFixture]
public class SequenceConversionTests {
    [Test]
    public void Convert_PreservesEntityNameAcrossBothDirections() {
        const string powerups = "WhenPlugin.When.WhenSwitch, WhenPlugin";
        const string sequencerPlus = "NINA.Plugin.SequencerPlus.WhenSwitch, NINA.Plugin.SequencerPlus";

        SequenceConversion.Convert(powerups, SequenceConversion.Direction.ToSequencerPlus)
            .Should().Be(sequencerPlus);
        SequenceConversion.Convert(sequencerPlus, SequenceConversion.Direction.ToPowerups)
            .Should().Be(powerups);
        SequenceConversion.Convert("unchanged", SequenceConversion.Direction.ToSequencerPlus)
            .Should().Be("unchanged");
        SequenceConversion.Convert("unchanged", SequenceConversion.Direction.ToPowerups)
            .Should().Be("unchanged");
    }

    [Test]
    public void PowerupsEntity_CanConvertThenUpgradeToCoreEntity() {
        var json = JObject.Parse("""
            {
              "$type": "WhenPlugin.When.WaitUntil, WhenPlugin",
              "Predicate": "TIME > 60"
            }
            """);
        var converted = SequenceConversion.Convert(json.ToString(), SequenceConversion.Direction.ToSequencerPlus);
        json = JObject.Parse(converted);
        var replacement = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(WaitUntil));
        var factory = new Mock<ISequencerFactory>();
        factory.Setup(x => x.GetItem<WaitUntil>()).Returns((WaitUntil)replacement);
        var context = new SequenceUpgradeContext {
            Serializer = JsonSerializer.CreateDefault(),
            RequestedType = typeof(NINA.Sequencer.SequenceItem.ISequenceItem),
            Json = json,
            OriginalTypeString = json["$type"]!.Value<string>()!,
            Factory = factory.Object
        };

        var result = new SequencerPlusUpgrader().Upgrade(context, SequenceUpgradeStage.Create, null!);

        result.Should().BeSameAs(replacement);
        json["PredicateDefinition"]!.Value<string>().Should().Be("NINA_Uptime > 60");
    }

    [Test]
    public async Task ConvertFile_ReportsConvertedSkippedAndErrors() {
        var directory = CreateTemporaryDirectory();
        try {
            var convertedFile = Path.Combine(directory, "converted.json");
            var skippedFile = Path.Combine(directory, "skipped.json");
            await File.WriteAllTextAsync(convertedFile, "WhenPlugin.When.WhenSwitch, WhenPlugin");
            await File.WriteAllTextAsync(skippedFile, "unchanged");

            var converted = await SequenceConversion.ConvertFileAsync(convertedFile, SequenceConversion.Direction.ToSequencerPlus);
            var skipped = await SequenceConversion.ConvertFileAsync(skippedFile, SequenceConversion.Direction.ToSequencerPlus);
            var error = await SequenceConversion.ConvertFileAsync(Path.Combine(directory, "missing.json"), SequenceConversion.Direction.ToSequencerPlus);

            converted.Converted.Should().Be(1);
            skipped.Skipped.Should().Be(1);
            error.Errors.Should().Be(1);
            error.ErrorList.Should().ContainSingle(message => message.Contains("missing.json"));
        } finally {
            Directory.Delete(directory, true);
        }
    }

    [TestCase(false, 1)]
    [TestCase(true, 2)]
    public async Task ConvertFolder_RespectsRecursion(bool recursive, int expectedConverted) {
        var directory = CreateTemporaryDirectory();
        try {
            var nested = Directory.CreateDirectory(Path.Combine(directory, "nested")).FullName;
            await File.WriteAllTextAsync(Path.Combine(directory, "top.json"), "WhenPlugin.When.WhenSwitch, WhenPlugin");
            await File.WriteAllTextAsync(Path.Combine(nested, "nested.json"), "WhenPlugin.When.WhenSwitch, WhenPlugin");

            var result = await SequenceConversion.ConvertFolderAsync(directory, recursive, SequenceConversion.Direction.ToSequencerPlus);

            result.Converted.Should().Be(expectedConverted);
        } finally {
            Directory.Delete(directory, true);
        }
    }

    [Test]
    public async Task ConvertFiles_HonorsCancellationBeforeMutation() {
        var directory = CreateTemporaryDirectory();
        try {
            var file = Path.Combine(directory, "sequence.json");
            const string original = "WhenPlugin.When.WhenSwitch, WhenPlugin";
            await File.WriteAllTextAsync(file, original);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            var action = () => SequenceConversion.ConvertFilesAsync(
                [file], SequenceConversion.Direction.ToSequencerPlus, ct: cancellation.Token);

            await action.Should().ThrowAsync<OperationCanceledException>();
            (await File.ReadAllTextAsync(file)).Should().Be(original);
        } finally {
            Directory.Delete(directory, true);
        }
    }

    private static string CreateTemporaryDirectory() {
        var path = Path.Combine(Path.GetTempPath(), "SequencerPlus.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}