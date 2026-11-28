using FluentAssertions;
using NINA.Core.Enum;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NUnit.Framework;
using System.Diagnostics;

namespace NINA.Plugin.SequencerPlus.Tests {

    // A Relaxed Loop around Loop for Time Span never expired: NINA sends the block lifecycle only to the
    // container's own conditions, so the time span inside the Relaxed Loop never started its clock.
    [TestFixture]
    public class RelaxedLoopTests {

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
        public async Task LoopForTimeSpan_EndsTheLoopWhenTheTimeIsUp() {
            var loop = LoopFor(TimeSpan.FromSeconds(1), guardIterations: 30, stepMilliseconds: 100);

            var watch = Stopwatch.StartNew();
            await loop.Container.Run(null!, CancellationToken.None);
            watch.Stop();

            loop.Step.ExecuteCount.Should().BeLessThan(20, "the loop must end after about one second, not at the 30-iteration guard");
            watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2.5));
        }

        [Test]
        public async Task LoopForTimeSpan_DoesNotCutOffTheRunningInstruction() {
            var loop = LoopFor(TimeSpan.FromSeconds(1), guardIterations: 3, stepMilliseconds: 1500);

            await loop.Container.Run(null!, CancellationToken.None);

            loop.Step.ExecuteCount.Should().Be(1, "the time is up after the first pass");
            loop.Step.Status.Should().Be(SequenceEntityStatus.FINISHED, "a Relaxed Loop lets the running instruction finish");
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
