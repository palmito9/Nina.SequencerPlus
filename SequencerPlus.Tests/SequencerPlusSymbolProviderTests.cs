using FluentAssertions;
using Moq;
using NINA.Astrometry;
using NINA.Plugin.Interfaces;
using NINA.Plugin.SequencerPlus.Runtime;
using NINA.Sequencer.Logic;
using NUnit.Framework;
using System.IO;

namespace SequencerPlus.Tests;

[TestFixture]
public class SequencerPlusSymbolProviderTests {
    [Test]
    public void Constructor_RegistersAllAndOnlySequencerPlusSpecificLegacyFunctions() {
        var functions = CreateAndCaptureFunctions();

        functions.Select(function => function.Key).Should().BeEquivalentTo([
            "Altitude", "DateTime", "CtoF", "MStoMPH", "KPHtoMPH", "Length", "SumOfValues", "AverageOfValues"
        ]);
        functions.Single(function => function.Key == "Altitude").IsVolatile.Should().BeTrue();
        functions.Where(function => function.Key != "Altitude").Should().OnlyContain(function => !function.IsVolatile);
    }

    [TestCase("CtoF", -40d, -40d)]
    [TestCase("CtoF", 0d, 32d)]
    [TestCase("MStoMPH", -1d, -2.237d)]
    [TestCase("MStoMPH", 1d, 2.237d)]
    [TestCase("KPHtoMPH", -1d, -0.621d)]
    [TestCase("KPHtoMPH", 1d, 0.621d)]
    public void ConversionFunctions_PreserveLegacyNumericBehavior(string key, double input, double expected) {
        var function = CreateAndCaptureFunctions().Single(value => value.Key == key);

        var result = function.Implementation(Arguments(input));

        Convert.ToDouble(result).Should().BeApproximately(expected, 0.0000001d);
    }

    [Test]
    public void ArrayFunctions_HandleMissingEmptyAndMultipleValues() {
        var functions = CreateAndCaptureFunctions().ToDictionary(function => function.Key);
        var arrayName = $"test_{Guid.NewGuid():N}";
        var missingName = $"missing_{Guid.NewGuid():N}";

        functions["Length"].Implementation(Arguments(missingName)).Should().Be(-1);
        functions["SumOfValues"].Implementation(Arguments(missingName)).Should().Be(-1);
        functions["AverageOfValues"].Implementation(Arguments(missingName)).Should().Be(-1);

        SequenceArrayStore.Shared.Initialize(arrayName);
        functions["Length"].Implementation(Arguments(arrayName)).Should().Be(0);
        Convert.ToDouble(functions["SumOfValues"].Implementation(Arguments(arrayName))).Should().Be(0);
        Convert.ToDouble(functions["AverageOfValues"].Implementation(Arguments(arrayName))).Should().Be(double.NaN);

        SequenceArrayStore.Shared.Put(arrayName, 0, 2d);
        SequenceArrayStore.Shared.Put(arrayName, 1, 4d);
        functions["Length"].Implementation(Arguments(arrayName)).Should().Be(2);
        Convert.ToDouble(functions["SumOfValues"].Implementation(Arguments(arrayName))).Should().Be(6d);
        Convert.ToDouble(functions["AverageOfValues"].Implementation(Arguments(arrayName))).Should().Be(3d);
    }

    [Test]
    public void RefreshRoofStatus_PublishesOpenAndClosedTransitions() {
        var broker = new Mock<ISymbolBroker>();
        var provider = new Mock<ISymbolProvider>();
        broker.Setup(x => x.RegisterSymbolProvider("SequencerPlus")).Returns(provider.Object);
        using var sut = new SequencerPlusSymbolProvider(broker.Object, Mock.Of<IMessageBroker>());
        var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"roof-{Guid.NewGuid():N}.txt");

        try {
            File.WriteAllLines(path, ["closed", "ROOF OPEN"]);
            sut.RefreshRoofStatus(path, "roof open");
            File.WriteAllText(path, "closed");
            sut.RefreshRoofStatus(path, "roof open");

            provider.Verify(x => x.AddOrUpdateSymbol("RoofStatus", 1, It.IsAny<Symbol[]>()), Times.Once);
            provider.Verify(x => x.AddOrUpdateSymbol("RoofStatus", 0, It.IsAny<Symbol[]>()), Times.Once);
        } finally {
            File.Delete(path);
        }
    }

    [Test]
    public void RefreshRoofStatus_UsesLastValidValueForFourReadFailuresThenReportsError() {
        var broker = new Mock<ISymbolBroker>();
        var provider = new Mock<ISymbolProvider>();
        var statuses = new List<int>();
        broker.Setup(x => x.RegisterSymbolProvider("SequencerPlus")).Returns(provider.Object);
        provider.Setup(x => x.AddOrUpdateSymbol("RoofStatus", It.IsAny<object>(), It.IsAny<Symbol[]>()))
            .Callback<string, object, Symbol[]>((_, value, _) => statuses.Add(Convert.ToInt32(value)));
        using var sut = new SequencerPlusSymbolProvider(broker.Object, Mock.Of<IMessageBroker>());
        var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"roof-{Guid.NewGuid():N}.txt");

        File.WriteAllText(path, "open");
        sut.RefreshRoofStatus(path, "open");
        File.Delete(path);
        for (var attempt = 0; attempt < 5; attempt++) {
            sut.RefreshRoofStatus(path, "open");
        }

        statuses.Should().Equal(1, 1, 1, 1, 1, 2);
    }

    [Test]
    public void RefreshRoofStatus_RemovesSymbolWhenConfigurationIsDisabled() {
        var broker = new Mock<ISymbolBroker>();
        var provider = new Mock<ISymbolProvider>();
        broker.Setup(x => x.RegisterSymbolProvider("SequencerPlus")).Returns(provider.Object);
        using var sut = new SequencerPlusSymbolProvider(broker.Object, Mock.Of<IMessageBroker>());

        sut.UpdateRoofStatus(1);
        sut.RefreshRoofStatus(string.Empty, "open");

        provider.Verify(x => x.RemoveSymbol("RoofStatus"), Times.Once);
    }

    [Test]
    public void RefreshProfileConstants_RemovesStaleNamesAndPublishesNumericAndStringValues() {
        var broker = new Mock<ISymbolBroker>();
        var provider = new Mock<ISymbolProvider>();
        broker.Setup(x => x.RegisterSymbolProvider("SequencerPlus")).Returns(provider.Object);
        var sut = new SequencerPlusSymbolProvider(broker.Object, Mock.Of<IMessageBroker>());
        sut.RefreshProfileConstants([("OLD", "1")]);

        sut.RefreshProfileConstants([("COUNT", "42.5"), ("MODE", "ready")]);

        provider.Verify(x => x.RemoveSymbol("OLD"), Times.Once);
        provider.Verify(x => x.AddOrUpdateSymbol("COUNT", 42.5d), Times.Once);
        provider.Verify(x => x.AddOrUpdateSymbol("MODE", "ready"), Times.Once);
    }

    [Test]
    public async Task TargetSchedulerMessage_PublishesAllDistinctRuntimeValues() {
        var broker = new Mock<ISymbolBroker>();
        var provider = new Mock<ISymbolProvider>();
        var messages = new Mock<IMessageBroker>();
        ISubscriber? subscriber = null;
        broker.Setup(x => x.RegisterSymbolProvider("SequencerPlus")).Returns(provider.Object);
        messages.Setup(x => x.Subscribe(It.IsAny<string>(), It.IsAny<ISubscriber>()))
            .Callback<string, ISubscriber>((_, value) => subscriber = value);
        using var sut = new SequencerPlusSymbolProvider(broker.Object, messages.Object);
        var message = new Mock<IMessage>();
        message.SetupGet(x => x.Sender).Returns("Target Scheduler");
        message.SetupGet(x => x.Topic).Returns("TargetScheduler-NewTargetStart");
        message.SetupGet(x => x.Content).Returns("M31");
        message.SetupGet(x => x.CustomHeaders).Returns(new Dictionary<string, object> {
            ["ProjectName"] = "Andromeda",
            ["Rotation"] = 90d,
            ["Coordinates"] = new Coordinates(1.25, 30, Epoch.J2000, Coordinates.RAType.Hours)
        });

        await subscriber!.OnMessageReceived(message.Object);

        provider.Verify(x => x.AddOrUpdateSymbol("TS_TargetName", "M31"), Times.Once);
        provider.Verify(x => x.AddOrUpdateSymbol("TS_ProjectName", "Andromeda"), Times.Once);
        provider.Verify(x => x.AddOrUpdateSymbol("TS_Target_Rotation", 90d), Times.Once);
        provider.Verify(x => x.AddOrUpdateSymbol("TS_Target_RA", 1.25d), Times.Once);
        provider.Verify(x => x.AddOrUpdateSymbol("TS_Target_Dec", 30d), Times.Once);
    }

    [Test]
    public void Dispose_UnsubscribesAllTopicsSymmetrically() {
        var broker = new Mock<ISymbolBroker>();
        var provider = new Mock<ISymbolProvider>();
        var messages = new Mock<IMessageBroker>();
        broker.Setup(x => x.RegisterSymbolProvider("SequencerPlus")).Returns(provider.Object);
        var sut = new SequencerPlusSymbolProvider(broker.Object, messages.Object);

        sut.Dispose();
        sut.Dispose();

        messages.Verify(x => x.Unsubscribe("TargetScheduler-WaitStart", It.IsAny<ISubscriber>()), Times.Once);
        messages.Verify(x => x.Unsubscribe("TargetScheduler-TargetStart", It.IsAny<ISubscriber>()), Times.Once);
        messages.Verify(x => x.Unsubscribe("TargetScheduler-NewTargetStart", It.IsAny<ISubscriber>()), Times.Once);
    }

    [Test]
    public void Constructor_RejectsMissingBrokerDependencies() {
        ((Action)(() => new SequencerPlusSymbolProvider(null!, Mock.Of<IMessageBroker>())))
            .Should().Throw<ArgumentNullException>();

        var broker = new Mock<ISymbolBroker>();
        broker.Setup(x => x.RegisterSymbolProvider("SequencerPlus")).Returns(Mock.Of<ISymbolProvider>());
        ((Action)(() => new SequencerPlusSymbolProvider(broker.Object, null!)))
            .Should().Throw<ArgumentNullException>();
    }

    [Test]
    public void RefreshProfileConstants_HandlesNullBlankSanitizedAndNullValues() {
        var broker = new Mock<ISymbolBroker>();
        var provider = new Mock<ISymbolProvider>();
        broker.Setup(x => x.RegisterSymbolProvider("SequencerPlus")).Returns(provider.Object);
        using var sut = new SequencerPlusSymbolProvider(broker.Object, Mock.Of<IMessageBroker>());

        sut.RefreshProfileConstants(null!);
        sut.RefreshProfileConstants([(" ", "ignored"), ("1 bad-name", "3"), ("EMPTY", null!)]);

        provider.Verify(x => x.AddOrUpdateSymbol("_1_bad_name", 3d), Times.Once);
        provider.Verify(x => x.AddOrUpdateSymbol("EMPTY", string.Empty), Times.Once);
        provider.Verify(x => x.AddOrUpdateSymbol("_", It.IsAny<object>()), Times.Never);
    }

    [Test]
    public void RefreshRoofStatus_DisabledBeforePublicationDoesNotRemoveUnknownSymbol() {
        var broker = new Mock<ISymbolBroker>();
        var provider = new Mock<ISymbolProvider>();
        broker.Setup(x => x.RegisterSymbolProvider("SequencerPlus")).Returns(provider.Object);
        using var sut = new SequencerPlusSymbolProvider(broker.Object, Mock.Of<IMessageBroker>());

        sut.RefreshRoofStatus("path", string.Empty);

        provider.Verify(x => x.RemoveSymbol("RoofStatus"), Times.Never);
    }

    [Test]
    public async Task TargetSchedulerWaitMessages_SupportBothDateTypesAndRejectOtherContent() {
        var broker = new Mock<ISymbolBroker>();
        var provider = new Mock<ISymbolProvider>();
        broker.Setup(x => x.RegisterSymbolProvider("SequencerPlus")).Returns(provider.Object);
        using var sut = new SequencerPlusSymbolProvider(broker.Object, Mock.Of<IMessageBroker>());
        var offset = new DateTimeOffset(2026, 8, 5, 12, 0, 0, TimeSpan.Zero);

        await sut.OnMessageReceived(Message("Target Scheduler", "TargetScheduler-WaitStart", offset));
        await sut.OnMessageReceived(Message("Target Scheduler", "TargetScheduler-WaitStart", offset.UtcDateTime));
        Action invalid = () => sut.OnMessageReceived(Message("Target Scheduler", "TargetScheduler-WaitStart", "soon"));

        provider.Verify(x => x.AddOrUpdateSymbol("TS_WaitStart", offset.ToUnixTimeSeconds()), Times.Exactly(2));
        invalid.Should().Throw<ArgumentException>();
    }

    [Test]
    public async Task Messages_IgnoreNullWrongSenderAndUnknownTopicsAndAllowTargetsWithoutHeaders() {
        var broker = new Mock<ISymbolBroker>();
        var provider = new Mock<ISymbolProvider>();
        broker.Setup(x => x.RegisterSymbolProvider("SequencerPlus")).Returns(provider.Object);
        using var sut = new SequencerPlusSymbolProvider(broker.Object, Mock.Of<IMessageBroker>());

        await sut.OnMessageReceived(null!);
        await sut.OnMessageReceived(Message("Someone Else", "TargetScheduler-TargetStart", "ignored"));
        await sut.OnMessageReceived(Message("Target Scheduler", "unknown", "ignored"));
        await sut.OnMessageReceived(Message("Target Scheduler", "TargetScheduler-TargetStart", "M42"));

        provider.Verify(x => x.AddOrUpdateSymbol("TS_TargetName", "M42"), Times.Once);
        provider.Verify(x => x.AddOrUpdateSymbol("TS_ProjectName", It.IsAny<object>()), Times.Never);
        provider.Verify(x => x.AddOrUpdateSymbol("TS_Target_Rotation", It.IsAny<object>()), Times.Never);
        provider.Verify(x => x.AddOrUpdateSymbol("TS_Target_RA", It.IsAny<object>()), Times.Never);
    }

    private static IMessage Message(string sender, string topic, object content) {
        var message = new Mock<IMessage>();
        message.SetupGet(x => x.Sender).Returns(sender);
        message.SetupGet(x => x.Topic).Returns(topic);
        message.SetupGet(x => x.Content).Returns(content);
        return message.Object;
    }

    private static List<SymbolFunction> CreateAndCaptureFunctions() {
        var functions = new List<SymbolFunction>();
        var broker = new Mock<ISymbolBroker>();
        var provider = new Mock<ISymbolProvider>();
        broker.Setup(value => value.RegisterSymbolProvider("SequencerPlus")).Returns(provider.Object);
        provider.Setup(value => value.RegisterFunction(It.IsAny<SymbolFunction>()))
            .Callback<SymbolFunction>(functions.Add);
        using var sut = new SequencerPlusSymbolProvider(broker.Object, Mock.Of<IMessageBroker>());
        return functions;
    }

    private static ISymbolFunctionArguments Arguments(params object[] values) {
        var arguments = new Mock<ISymbolFunctionArguments>();
        arguments.SetupGet(value => value.Count).Returns(values.Length);
        arguments.Setup(value => value.Evaluate(It.IsAny<int>()))
            .Returns<int>(index => values[index]);
        return arguments.Object;
    }
}