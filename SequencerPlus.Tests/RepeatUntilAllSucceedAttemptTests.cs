using FluentAssertions;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Sequencer.Logic;
using NUnit.Framework;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using System.Collections.Concurrent;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Repeat Until All Succeed counted every failed pass twice (2n-1 attempts for n passes) and, while
    // waiting between passes, named the first instruction of the set instead of the one that failed.
    [TestFixture]
    public class RepeatUntilAllSucceedAttemptTests {

        private sealed class CapturingSink : ILogEventSink {
            public readonly ConcurrentQueue<string> Messages = new();
            public void Emit(LogEvent logEvent) => Messages.Enqueue(logEvent.RenderMessage());
        }

        private sealed class RecordingProgress : IProgress<ApplicationStatus> {
            public readonly ConcurrentQueue<string> Statuses = new();
            public void Report(ApplicationStatus value) {
                if (value?.Status != null) Statuses.Enqueue(value.Status);
            }
        }

        private ILogger previousLogger = null!;
        private CapturingSink sink = null!;

        [SetUp]
        public void SetUp() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
            NINA.Core.Utility.Logger.SetLogLevel(LogLevelEnum.INFO);
            previousLogger = Serilog.Log.Logger;
            sink = new CapturingSink();
            Serilog.Log.Logger = new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(sink).CreateLogger();
        }

        [TearDown]
        public void TearDown() {
            Serilog.Log.Logger = previousLogger;
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        private static RepeatUntilAllSucceed Create(string wait, params CountingInstruction[] steps) {
            var ruas = new RepeatUntilAllSucceed();
            ruas.WaitExpression.Definition = wait;
            foreach (var step in steps) ruas.Instructions.Add(step);
            return ruas;
        }

        [Test]
        public async Task TwoFailedPasses_LogThreeAttempts() {
            var first = new CountingInstruction { Name = "Step A" };
            var second = new CountingInstruction { Name = "Step B" };
            second.OnExecute = n => { if (n <= 2) throw new InvalidOperationException("fails twice"); };
            var ruas = Create("0", first, second);

            await ruas.Execute(null!, CancellationToken.None);

            second.ExecuteCount.Should().Be(3);
            sink.Messages.Should().Contain(m => m.Contains("RetryUntilAllSucceed finished after 3 attempts."),
                "two failed passes and a successful one are three attempts");
        }

        [Test]
        public async Task FailedPass_WaitNamesTheInstructionThatFailed() {
            var first = new CountingInstruction { Name = "Step A" };
            var second = new CountingInstruction { Name = "Step B" };
            second.OnExecute = n => { if (n == 1) throw new InvalidOperationException("fails once"); };
            var ruas = Create("1", first, second);
            var progress = new RecordingProgress();

            await ruas.Execute(progress, CancellationToken.None);

            progress.Statuses.Should().Contain(s => s.StartsWith("Step B instruction failed; waiting to repeat"));
            progress.Statuses.Should().NotContain(s => s.StartsWith("Step A instruction failed"));
            sink.Messages.Should().NotContain(m => m.Contains("Step A: didn't finish"));
        }
    }
}
