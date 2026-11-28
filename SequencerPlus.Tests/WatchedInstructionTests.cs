using FluentAssertions;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NUnit.Framework;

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
}
