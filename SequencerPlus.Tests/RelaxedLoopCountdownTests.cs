using FluentAssertions;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NUnit.Framework;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Live countdown, as in 3.29.0.13: the watchdog of a Loop for Time Span inside a Relaxed Loop runs, so its Remaining
    // text counts down. It cannot interrupt: its parent is the Relaxed Loop's runner, which never runs.
    [TestFixture]
    public class RelaxedLoopCountdownTests {

        private sealed record Loop(SequentialContainer Container, CountingInstruction Step, TimeSpanCondition TimeSpan);

        // The container sits in a root container, so the time span's watchdog would interrupt if it could.
        private static Loop LoopFor(TimeSpan span, int guardIterations, int stepMilliseconds) {
            var container = new SequentialContainer();
            var step = new CountingInstruction();
            step.OnExecute = _ => Thread.Sleep(stepMilliseconds);
            container.Add(step);

            var relaxed = new LoopTrigger();
            var timeSpan = new TimeSpanCondition { Hours = span.Hours, Minutes = span.Minutes, Seconds = span.Seconds };
            relaxed.TriggerRunner.Conditions.Add(timeSpan);
            timeSpan.AttachNewParent(relaxed.TriggerRunner);
            container.Add(relaxed);

            container.Add(new LoopCondition { Iterations = guardIterations });

            var root = new SequenceRootContainer();
            root.Add(container);
            return new Loop(container, step, timeSpan);
        }

        [Test]
        public async Task LoopForTimeSpan_RemainingTimeCountsDownWhileRunning_AndStopsAfterwards() {
            var loop = LoopFor(TimeSpan.FromSeconds(5), guardIterations: 1, stepMilliseconds: 1500);
            int ticks = 0;
            loop.TimeSpan.PropertyChanged += (_, e) => {
                if (e.PropertyName == nameof(TimeSpanCondition.RemainingTime)) Interlocked.Increment(ref ticks);
            };

            await loop.Container.Run(null!, CancellationToken.None);
            int ticksWhileRunning = Volatile.Read(ref ticks);
            await Task.Delay(1500);

            ticksWhileRunning.Should().BeGreaterThan(0, "the Remaining text must count down while the loop runs");
            Volatile.Read(ref ticks).Should().Be(ticksWhileRunning, "the countdown stops when the block ends");
        }
    }
}
