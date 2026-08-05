using FluentAssertions;
using Moq;
using NINA.Core.Enum;
using NINA.Equipment.Equipment.MySafetyMonitor;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Plugin.SequencerPlus;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NUnit.Framework;

namespace SequencerPlus.Tests;

[TestFixture]
public class RetainedTriggerTests {
    [TestCase("1", false, true)]
    [TestCase("1", true, true)]
    [TestCase("0", false, false)]
    [TestCase("0", true, false)]
    [TestCase("invalid +", false, false)]
    [TestCase("invalid +", true, false)]
    public void ConditionalTrigger_GatesBothPhases(string predicate, bool after, bool expected) {
        var nested = ActiveTrigger();
        var sut = new ConditionalTrigger();
        sut.PredicateExpression.Definition = predicate;
        sut.TriggerRunner.Triggers.Add(nested.Object);

        Evaluate(sut, after).Should().Be(expected);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ConditionalTrigger_DoesNotRunDisabledNestedTrigger(bool after) {
        var nested = ActiveTrigger(SequenceEntityStatus.DISABLED);
        var sut = new ConditionalTrigger();
        sut.PredicateExpression.Definition = "1";
        sut.TriggerRunner.Triggers.Add(nested.Object);

        Evaluate(sut, after).Should().BeFalse();
    }

    [TestCase(true, false, true)]
    [TestCase(true, true, true)]
    [TestCase(false, false, false)]
    [TestCase(false, true, false)]
    public void SafeTrigger_GatesBothPhasesOnSafety(bool safe, bool after, bool expected) {
        var safety = new Mock<ISafetyMonitorMediator>();
        safety.Setup(x => x.GetInfo()).Returns(new SafetyMonitorInfo { Connected = true, IsSafe = safe });
        var sut = new SafeTrigger(safety.Object);
        sut.TriggerRunner.Triggers.Add(ActiveTrigger().Object);

        Evaluate(sut, after).Should().Be(expected);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SafeTrigger_DoesNotRunDisabledNestedTrigger(bool after) {
        var safety = new Mock<ISafetyMonitorMediator>();
        safety.Setup(x => x.GetInfo()).Returns(new SafetyMonitorInfo { Connected = true, IsSafe = true });
        var sut = new SafeTrigger(safety.Object);
        sut.TriggerRunner.Triggers.Add(ActiveTrigger(SequenceEntityStatus.DISABLED).Object);

        Evaluate(sut, after).Should().BeFalse();
    }

    private static Mock<ISequenceTrigger> ActiveTrigger(SequenceEntityStatus status = SequenceEntityStatus.CREATED) {
        var trigger = new Mock<ISequenceTrigger>();
        trigger.SetupGet(x => x.Status).Returns(status);
        trigger.Setup(x => x.ShouldTrigger(It.IsAny<ISequenceItem>(), It.IsAny<ISequenceItem>())).Returns(true);
        trigger.Setup(x => x.ShouldTriggerAfter(It.IsAny<ISequenceItem>(), It.IsAny<ISequenceItem>())).Returns(true);
        return trigger;
    }

    private static bool Evaluate(ISequenceTrigger trigger, bool after) => after
        ? trigger.ShouldTriggerAfter(Mock.Of<ISequenceItem>(), Mock.Of<ISequenceItem>())
        : trigger.ShouldTrigger(Mock.Of<ISequenceItem>(), Mock.Of<ISequenceItem>());
}