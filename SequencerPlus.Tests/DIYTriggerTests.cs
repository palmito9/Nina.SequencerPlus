using FluentAssertions;
using Moq;
using NINA.Core.Enum;
using NINA.Plugin.SequencerPlus;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NUnit.Framework;

namespace SequencerPlus.Tests;

[TestFixture]
public class DIYTriggerTests {
    [TestCase(false)]
    [TestCase(true)]
    public void ShouldTrigger_ForwardsBothEvaluationPhases(bool after) {
        var source = new Mock<ISequenceTrigger>();
        source.SetupGet(x => x.Status).Returns(SequenceEntityStatus.CREATED);
        source.Setup(x => x.ShouldTrigger(It.IsAny<ISequenceItem>(), It.IsAny<ISequenceItem>())).Returns(true);
        source.Setup(x => x.ShouldTriggerAfter(It.IsAny<ISequenceItem>(), It.IsAny<ISequenceItem>())).Returns(true);
        var sut = CreateWithSource(source.Object);

        var result = after
            ? sut.ShouldTriggerAfter(Mock.Of<ISequenceItem>(), Mock.Of<ISequenceItem>())
            : sut.ShouldTrigger(Mock.Of<ISequenceItem>(), Mock.Of<ISequenceItem>());

        result.Should().BeTrue();
        if (after) {
            source.Verify(x => x.ShouldTriggerAfter(It.IsAny<ISequenceItem>(), It.IsAny<ISequenceItem>()), Times.Once);
            source.Verify(x => x.ShouldTrigger(It.IsAny<ISequenceItem>(), It.IsAny<ISequenceItem>()), Times.Never);
        } else {
            source.Verify(x => x.ShouldTrigger(It.IsAny<ISequenceItem>(), It.IsAny<ISequenceItem>()), Times.Once);
            source.Verify(x => x.ShouldTriggerAfter(It.IsAny<ISequenceItem>(), It.IsAny<ISequenceItem>()), Times.Never);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ShouldTrigger_DoesNotForwardDisabledSource(bool after) {
        var source = new Mock<ISequenceTrigger>();
        source.SetupGet(x => x.Status).Returns(SequenceEntityStatus.DISABLED);
        var sut = CreateWithSource(source.Object);

        var result = after
            ? sut.ShouldTriggerAfter(Mock.Of<ISequenceItem>(), Mock.Of<ISequenceItem>())
            : sut.ShouldTrigger(Mock.Of<ISequenceItem>(), Mock.Of<ISequenceItem>());

        result.Should().BeFalse();
        source.Verify(x => x.ShouldTrigger(It.IsAny<ISequenceItem>(), It.IsAny<ISequenceItem>()), Times.Never);
        source.Verify(x => x.ShouldTriggerAfter(It.IsAny<ISequenceItem>(), It.IsAny<ISequenceItem>()), Times.Never);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ShouldTrigger_DoesNotForwardWhileRunnerIsInFlight(bool after) {
        var source = new Mock<ISequenceTrigger>();
        source.SetupGet(x => x.Status).Returns(SequenceEntityStatus.CREATED);
        var sut = CreateWithSource(source.Object);
        sut.InFlight = true;

        var result = after
            ? sut.ShouldTriggerAfter(Mock.Of<ISequenceItem>(), Mock.Of<ISequenceItem>())
            : sut.ShouldTrigger(Mock.Of<ISequenceItem>(), Mock.Of<ISequenceItem>());

        result.Should().BeFalse();
        source.Verify(x => x.ShouldTrigger(It.IsAny<ISequenceItem>(), It.IsAny<ISequenceItem>()), Times.Never);
        source.Verify(x => x.ShouldTriggerAfter(It.IsAny<ISequenceItem>(), It.IsAny<ISequenceItem>()), Times.Never);
    }

    private static DIYTrigger CreateWithSource(ISequenceTrigger source) {
        var sut = new DIYTrigger();
        sut.TriggerRunner.Triggers.Add(source);
        return sut;
    }
}