using FluentAssertions;
using NINA.Plugin.SequencerPlus;
using NINA.Sequencer.Logic;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using Moq;
using NUnit.Framework;

namespace SequencerPlus.Tests;

[TestFixture]
public class ExpandableMessageTests {
    [TestCase("result={1 + 2}", "result=3")]
    [TestCase("plain text", "plain text")]
    [TestCase("string={'ready'}", "string=ready")]
    public void GroundStationMessage_UsesCoreExpandableString(string input, string expected) {
        var sut = Attach(new GSSend());
        sut.ProcessedScript(input).Should().Be(expected);
    }

    [TestCase("result={1 + 2}", "result=3")]
    [TestCase("plain text", "plain text")]
    [TestCase("string={'ready'}", "string=ready")]
    public void GnsMessage_UsesCoreExpandableString(string input, string expected) {
        var sut = Attach(new GNSSend());
        sut.ProcessedScript(input).Should().Be(expected);
    }

    [Test]
    public void InvalidExpression_IsReportedConsistently() {
        var log = Attach(new Log { Script = "bad={1 +}" });

        log.ProcessedScript.Should().Be("bad=Error");
        log.Validate().Should().BeFalse();
        log.Issues.Should().ContainSingle();
    }

    private static T Attach<T>(T item) where T : class, ISequenceItem {
        item.SymbolBroker = Mock.Of<ISymbolBroker>();
        new SequentialContainer().Add(item);
        return item;
    }
}