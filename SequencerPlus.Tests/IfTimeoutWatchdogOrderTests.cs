using FluentAssertions;
using NINA.Core.Enum;
using NINA.Sequencer.Interfaces;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Patch 09: If Timed Out started its watchdog before it set StartTime, TimedOut and the token sources, and the
    // watchdog runs its first check at once, so a run could be judged against the previous run's start time. Here the
    // watchdog runs that first check the moment it is started, which checks the order on every run; IfTimeoutStartTests
    // stays as the stress test, which fails only when a run happens to hit the window.
    [TestFixture]
    public class IfTimeoutWatchdogOrderTests {

        private sealed class FirstCheckAtStart : IConditionWatchdog {
            private readonly Action beforeCheck;

            public FirstCheckAtStart(Func<Task> check, TimeSpan delay, Action beforeCheck) {
                WatchDogOperation = check;
                Delay = delay;
                this.beforeCheck = beforeCheck;
            }

            public TimeSpan Delay { get; set; }

            public Func<Task> WatchDogOperation { get; }

            public Task WatchdogTask => Task.CompletedTask;

            public Exception? FirstCheckError { get; private set; }

            public Task Start() {
                beforeCheck();
                try {
                    WatchDogOperation().GetAwaiter().GetResult();
                } catch (Exception ex) {
                    FirstCheckError = ex;
                }
                return Task.CompletedTask;
            }

            public void Cancel() {
            }
        }

        [Test]
        public async Task FirstCheck_JudgesThisRun_NotThePreviousOne() {
            var step = new CountingInstruction();
            var sut = new IfTimeout { Time = 10 };
            WatchedInstruction.Watch(sut, step);
            sut.StartTime = DateTime.Now - TimeSpan.FromHours(1);
            var seenStartTime = default(DateTime);
            FirstCheckAtStart? watchdog = null;
            sut.CreateWatchdog = (check, delay) => watchdog = new FirstCheckAtStart(check, delay, () => seenStartTime = sut.StartTime);
            var runStarted = DateTime.Now;

            await sut.Execute(null!, CancellationToken.None);

            seenStartTime.Should().BeOnOrAfter(runStarted, "the first check must see this run's start time, not the previous run's");
            watchdog!.FirstCheckError.Should().BeNull();
            sut.TimedOut.Should().BeFalse();
            step.Status.Should().Be(SequenceEntityStatus.FINISHED);
        }

        [Test]
        public void ByDefault_TheWatchdogIsNinas() {
            var sut = new IfTimeout();

            sut.CreateWatchdog(() => Task.CompletedTask, TimeSpan.FromSeconds(5)).Should().BeOfType<NINA.Sequencer.Conditions.ConditionWatchdog>();
        }
    }
}
