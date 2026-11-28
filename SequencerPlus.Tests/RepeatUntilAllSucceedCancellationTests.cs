using FluentAssertions;
using NINA.Sequencer.Logic;
using NUnit.Framework;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // Repeat Until All Succeed must end when the sequence is stopped, also when it retries
    // without waiting (Wait <= 0), where no wait between passes ever looks at the token.
    // ----------------------------------------------------------
    [TestFixture]
    public class RepeatUntilAllSucceedCancellationTests {

        [SetUp]
        public void SetUp() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        [TearDown]
        public void TearDown() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        private static RepeatUntilAllSucceed Create(string wait, CountingInstruction child) {
            var ruas = new RepeatUntilAllSucceed();
            ruas.WaitExpression.Definition = wait;
            ruas.Instructions.Add(child);
            return ruas;
        }

        // Once Stop has been retried this often, the instruction takes itself out of the loop, so a
        // Repeat Until All Succeed that ignores Stop ends (and fails the test) instead of spinning on.
        private const int RetriesAfterStop = 1000;

        private static void LeaveLoopAfterManyRetries(RepeatUntilAllSucceed ruas, CountingInstruction child, int n, int atStop) {
            if (n - atStop > RetriesAfterStop) ruas.Instructions.Items.Remove(child);
        }

        private static async Task<int> StopOnceRetried(CountingInstruction child, CancellationTokenSource cts) {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (Volatile.Read(ref child.ExecuteCount) < 3 && DateTime.UtcNow < deadline) await Task.Delay(10);
            int atStop = Volatile.Read(ref child.ExecuteCount);
            cts.Cancel();
            return atStop;
        }

        [Test]
        public async Task WaitZero_FailingInstruction_StopEndsTheRetries() {
            var child = new CountingInstruction();
            var ruas = Create("0", child);
            int atStop = int.MaxValue;
            child.OnExecute = n => {
                LeaveLoopAfterManyRetries(ruas, child, n, Volatile.Read(ref atStop));
                throw new InvalidOperationException("fails every time");
            };
            using var cts = new CancellationTokenSource();

            var run = Task.Run(() => ruas.Execute(null!, cts.Token));
            Volatile.Write(ref atStop, await StopOnceRetried(child, cts));

            var winner = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(10)));
            winner.Should().BeSameAs(run, "Stop must end Repeat Until All Succeed");
            await FluentActions.Awaiting(() => run).Should().ThrowAsync<OperationCanceledException>(
                "a stopped Repeat Until All Succeed is cancelled, not finished");
            child.ExecuteCount.Should().BeLessThan(atStop + 100, "the retries end with Stop");
        }

        [Test]
        public async Task WaitZero_InstructionStoppedWhileRunning_IsNotRestarted() {
            var child = new CountingInstruction();
            var ruas = Create("0", child);
            int atStop = int.MaxValue;
            using var cts = new CancellationTokenSource();
            child.OnExecute = n => {
                LeaveLoopAfterManyRetries(ruas, child, n, Volatile.Read(ref atStop));
                if (n == 1) {
                    Volatile.Write(ref atStop, 1);
                    cts.Cancel();
                }
            };

            var run = Task.Run(() => ruas.Execute(null!, cts.Token));

            var winner = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(10)));
            winner.Should().BeSameAs(run, "Stop must end Repeat Until All Succeed");
            await FluentActions.Awaiting(() => run).Should().ThrowAsync<OperationCanceledException>();
            child.ExecuteCount.Should().Be(1, "the stopped instruction must not be run again");
        }

        [Test]
        public async Task WaitPositive_StopDuringTheWait_EndsTheRetries() {
            var child = new CountingInstruction();
            var ruas = Create("60", child);
            child.OnExecute = _ => throw new InvalidOperationException("fails every time");
            using var cts = new CancellationTokenSource();

            var run = Task.Run(() => ruas.Execute(null!, cts.Token));
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (Volatile.Read(ref child.ExecuteCount) < 1 && DateTime.UtcNow < deadline) await Task.Delay(10);
            await Task.Delay(100);
            cts.Cancel();

            var winner = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(10)));
            winner.Should().BeSameAs(run, "Stop must end the wait between passes");
            await FluentActions.Awaiting(() => run).Should().ThrowAsync<OperationCanceledException>();
            child.ExecuteCount.Should().Be(1);
        }
    }
}
