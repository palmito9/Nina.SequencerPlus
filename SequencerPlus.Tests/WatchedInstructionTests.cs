using FluentAssertions;
using NINA.Core.Enum;
using NINA.Core.Utility;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NUnit.Framework;
using System.Diagnostics;

namespace NINA.Plugin.SequencerPlus.Tests {

    internal static class WatchedInstruction {

        public static void Watch(IfCommand command, ISequenceItem watched) {
            command.Condition.Items.Clear();
            command.Condition.Items.Add(watched);
            watched.AttachNewParent(command.Condition);
        }

        public static (SequentialContainer set, CountingInstruction step) Set() {
            var set = new SequentialContainer();
            var step = new CountingInstruction();
            set.Add(step);
            return (set, step);
        }
    }

    // Cloudy Nights #24: If Timed Out watching an instruction set worked only the first time, because a reset
    // of the If command left the watched set's steps FINISHED.
    [TestFixture]
    public class WatchedInstructionResetTests {

        [Test]
        public async Task IfTimedOut_ParentResetAll_RunsTheWatchedSetAgain() {
            var (set, step) = WatchedInstruction.Set();
            var sut = new IfTimeout();
            WatchedInstruction.Watch(sut, set);
            var parent = new SequentialContainer();
            parent.Add(sut);

            await sut.Execute(null!, CancellationToken.None);
            step.ExecuteCount.Should().Be(1);

            parent.ResetAll();
            await sut.Execute(null!, CancellationToken.None);

            step.ExecuteCount.Should().Be(2, "resetting the If Timed Out must reset the steps of its watched instruction set");
        }

        [Test]
        public async Task IfTimedOut_ResetProgress_RunsTheWatchedSetAgain() {
            var (set, step) = WatchedInstruction.Set();
            var sut = new IfTimeout();
            WatchedInstruction.Watch(sut, set);

            await sut.Execute(null!, CancellationToken.None);
            sut.ResetProgress();
            await sut.Execute(null!, CancellationToken.None);

            step.ExecuteCount.Should().Be(2);
        }

        [Test]
        public async Task IfFails_ResetProgress_RunsTheWatchedSetAgain() {
            var (set, step) = WatchedInstruction.Set();
            var sut = new IfFailed();
            WatchedInstruction.Watch(sut, set);

            await sut.Execute(null!, CancellationToken.None);
            sut.ResetProgress();
            await sut.Execute(null!, CancellationToken.None);

            step.ExecuteCount.Should().Be(2, "Repeat Until All Succeed resets its body with ResetProgress");
        }

        [Test]
        public async Task IfFails_ParentResetAll_RunsTheWatchedSetAgain() {
            var (set, step) = WatchedInstruction.Set();
            var sut = new IfFailed();
            WatchedInstruction.Watch(sut, set);
            var parent = new SequentialContainer();
            parent.Add(sut);

            await sut.Execute(null!, CancellationToken.None);
            parent.ResetAll();
            await sut.Execute(null!, CancellationToken.None);

            step.ExecuteCount.Should().Be(2);
        }

        [Test]
        public async Task IfTimedOut_WatchedSingleInstruction_RunsAgainAfterReset() {
            var step = new CountingInstruction();
            var sut = new IfTimeout();
            WatchedInstruction.Watch(sut, step);
            var parent = new SequentialContainer();
            parent.Add(sut);

            await sut.Execute(null!, CancellationToken.None);
            parent.ResetAll();
            await sut.Execute(null!, CancellationToken.None);

            step.ExecuteCount.Should().Be(2);
        }
    }

    // VERIFICATION #15: the watchdog was started before StartTime, TimedOut and the token sources were set,
    // so its first check could judge a run against a stale start time and cancel the watched step.
    // The race is timing-dependent: before the fix this test fails only when a run hits the window.
    [TestFixture]
    public class IfTimeoutStartTests {

        [TearDown]
        public void TearDown() {
            Logger.SetLogLevel(LogLevelEnum.INFO);
        }

        [Test]
        public async Task Run_NeverAbortsTheWatchedInstructionAtStart() {
            Logger.SetLogLevel(LogLevelEnum.WARNING);

            int runs = 0;
            int aborted = 0;
            var budget = Stopwatch.StartNew();
            while (runs < 5000 && budget.Elapsed < TimeSpan.FromSeconds(10)) {
                var step = new CountingInstruction();
                var sut = new IfTimeout { Time = 10 };
                WatchedInstruction.Watch(sut, step);
                await sut.Execute(null!, CancellationToken.None);
                runs++;
                if (step.Status != SequenceEntityStatus.FINISHED) aborted++;
            }

            TestContext.Progress.WriteLine($"If Timed Out start race: {aborted} of {runs} runs aborted the watched instruction");
            aborted.Should().Be(0, "a run must never be judged against a stale start time");
        }
    }
}
