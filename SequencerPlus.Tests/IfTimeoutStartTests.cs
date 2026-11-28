using FluentAssertions;
using NINA.Core.Enum;
using NINA.Core.Utility;
using NUnit.Framework;
using System.Diagnostics;

namespace NINA.Plugin.SequencerPlus.Tests {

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
