using FluentAssertions;
using NINA.Core.Enum;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Disabling a Relaxed Loop's condition ended its instruction set before the first instruction: NINA's RunCheck
    // answers "stop" for a disabled condition. NINA ignores a disabled condition on a set, and the Relaxed Loop now
    // does the same: the set's other enabled conditions decide, and a set left without one runs once.
    [TestFixture]
    public class RelaxedLoopDisabledConditionTests {

        private static LoopTrigger RelaxedLoop(ISequenceCondition inner, bool disabled) {
            var relaxed = new LoopTrigger();
            relaxed.TriggerRunner.Conditions.Add(inner);
            inner.AttachNewParent(relaxed.TriggerRunner);
            if (disabled) {
                inner.Status = SequenceEntityStatus.DISABLED;
            }
            return relaxed;
        }

        private static (SequentialContainer Container, CountingInstruction Step) Set(params ISequenceCondition[] conditions) {
            var container = new SequentialContainer();
            var step = new CountingInstruction();
            container.Add(step);
            foreach (var condition in conditions) {
                container.Add(condition);
            }
            var root = new SequenceRootContainer();
            root.Add(container);
            return (container, step);
        }

        // Bounded, so that a set that never stops fails the assertion instead of hanging the run.
        private static async Task RunBounded(SequentialContainer container) {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try {
                await container.Run(null!, cts.Token);
            } catch (OperationCanceledException) {
            }
        }

        [Test]
        public async Task DisabledCondition_AloneOnTheSet_RunsTheSetOnce() {
            var (container, step) = Set(RelaxedLoop(new TimeSpanCondition { Hours = 1 }, disabled: true));

            await RunBounded(container);

            step.ExecuteCount.Should().Be(1, "NINA runs a set whose only condition is disabled once");
        }

        [Test]
        public async Task DisabledCondition_LetsTheSetsOtherConditionDecide() {
            var (container, step) = Set(RelaxedLoop(new TimeSpanCondition { Hours = 1 }, disabled: true), new LoopCondition { Iterations = 3 });

            await RunBounded(container);

            step.ExecuteCount.Should().Be(3);
        }

        [Test]
        public async Task TwoRelaxedLoopsWithDisabledConditions_RunTheSetOnce() {
            var (container, step) = Set(
                RelaxedLoop(new TimeSpanCondition { Hours = 1 }, disabled: true),
                RelaxedLoop(new TimeSpanCondition { Hours = 1 }, disabled: true));

            await RunBounded(container);

            step.ExecuteCount.Should().Be(1, "neither Relaxed Loop counts as an enabled condition for the other");
        }

        [Test]
        public void DisabledCondition_IssuesAreNotReported() {
            var relaxed = RelaxedLoop(new LoopCondition { Iterations = 2 }, disabled: true);

            relaxed.Validate().Should().BeTrue();
            relaxed.Issues.Should().BeEmpty();
        }

        [Test]
        public void EnabledLoopForIterations_IsStillRefused() {
            var relaxed = RelaxedLoop(new LoopCondition { Iterations = 2 }, disabled: false);

            relaxed.Validate().Should().BeFalse();
            relaxed.Issues.Should().Contain("Relaxed Loop cannot be used with Loop for Iterations");
        }
    }
}
