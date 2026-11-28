using FluentAssertions;
using Moq;
using NINA.Equipment.Equipment.MyCamera;
using NINA.Equipment.Equipment.MySafetyMonitor;
using NINA.Equipment.Equipment.MyTelescope;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Trigger.Connect;
using NINA.Sequencer.Trigger.Platesolving;
using NINA.WPF.Base.Interfaces.Mediator;
using NUnit.Framework;

namespace NINA.Plugin.SequencerPlus.Tests {

    // DIY Trigger, Conditional Trigger and Safe Trigger must give the trigger they wrap the whole block
    // lifecycle of their own container, and keep it armed across their own runs.
    // Center After Drift's image follower subscribes to IImageSaveMediator.BeforeImageSaved while it is armed,
    // so the number of subscribers shows how many wrapped triggers are armed.
    [TestFixture]
    public class WrapperTriggerLifecycleTests {

        private Mock<IImageSaveMediator> imageSave = null!;
        private Mock<ICameraMediator> camera = null!;
        private Mock<ITelescopeMediator> telescope = null!;
        private Mock<IProfileService> profile = null!;
        private Mock<ISafetyMonitorMediator> safety = null!;
        private int subscribers;
        private int reconnects;

        [SetUp]
        public void SetUp() {
            subscribers = 0;
            reconnects = 0;
            imageSave = new Mock<IImageSaveMediator>();
            imageSave.SetupAdd(m => m.BeforeImageSaved += It.IsAny<Func<object, BeforeImageSavedEventArgs, Task>>())
                .Callback(() => Interlocked.Increment(ref subscribers));
            imageSave.SetupRemove(m => m.BeforeImageSaved -= It.IsAny<Func<object, BeforeImageSavedEventArgs, Task>>())
                .Callback(() => Interlocked.Decrement(ref subscribers));

            camera = new Mock<ICameraMediator>();
            camera.Setup(m => m.GetInfo()).Returns(new CameraInfo { Connected = true });
            camera.Setup(m => m.Rescan()).ReturnsAsync(new List<string> { "camera" });
            camera.Setup(m => m.Connect()).Callback(() => Interlocked.Increment(ref reconnects)).ReturnsAsync(true);

            telescope = new Mock<ITelescopeMediator>();
            telescope.Setup(m => m.GetInfo()).Returns(new TelescopeInfo { Connected = true });

            profile = new Mock<IProfileService> { DefaultValue = DefaultValue.Mock };
            profile.Setup(p => p.ActiveProfile.CameraSettings.Id).Returns("camera");

            safety = new Mock<ISafetyMonitorMediator>();
            safety.Setup(m => m.GetInfo()).Returns(new SafetyMonitorInfo { Connected = true, IsSafe = false });
        }

        private CenterAfterDriftTrigger CenterAfterDrift() => new CenterAfterDriftTrigger(
            profile.Object, telescope.Object, new Mock<IFilterWheelMediator>().Object, new Mock<IGuiderMediator>().Object,
            new Mock<IImagingMediator>().Object, camera.Object, new Mock<IDomeMediator>().Object, new Mock<IDomeFollower>().Object,
            imageSave.Object, new Mock<IApplicationStatusMediator>().Object, new Mock<ISafetyMonitorMediator>().Object);

        private ReconnectOnDownloadFailure ReconnectOnDownloadFailure() =>
            new ReconnectOnDownloadFailure(profile.Object, camera.Object, new Mock<ISequenceMediator>().Object);

        private static T Wrap<T>(T wrapper, ISequenceTrigger wrapped) where T : SequenceTrigger {
            wrapped.AttachNewParent(wrapper.TriggerRunner);
            wrapper.TriggerRunner.Triggers.Add(wrapped);
            return wrapper;
        }

        private DIYTrigger Diy(ISequenceTrigger wrapped) => Wrap(new DIYTrigger(), wrapped);

        private ConditionalTrigger Conditional(ISequenceTrigger wrapped) {
            var conditional = Wrap(new ConditionalTrigger(), wrapped);
            conditional.PredicateExpression.Definition = "1";
            return conditional;
        }

        private SafeTrigger Safe(ISequenceTrigger wrapped) => Wrap(new SafeTrigger(safety.Object), wrapped);

        private static SequentialContainer InRoot(SequentialContainer container) {
            new SequenceRootContainer().Add(container);
            return container;
        }

        private CountingInstruction Probe(List<int> seen) {
            var probe = new CountingInstruction();
            probe.OnExecute = _ => { lock (seen) seen.Add(Volatile.Read(ref subscribers)); };
            return probe;
        }

        private void RaiseDownloadTimeout() => camera.Raise(m => m.DownloadTimeout += null, camera.Object, EventArgs.Empty);

        // ---------------------------------------------------------------- DIY Trigger, GitHub issue cases

        [Test]
        public async Task Diy_SiblingContainers_EachIsArmedOnlyWhileItsContainerRuns() {
            var seen = new List<int>();
            var first = new SequentialContainer();
            first.Add(Probe(seen));
            first.Add(Diy(CenterAfterDrift()));
            var second = new SequentialContainer();
            second.Add(Probe(seen));
            second.Add(Diy(CenterAfterDrift()));
            var outer = InRoot(new SequentialContainer());
            outer.Add(first);
            outer.Add(second);

            await outer.Run(null!, CancellationToken.None);

            seen.Should().Equal(new[] { 1, 1 }, "only the running container's wrapped trigger is armed");
            subscribers.Should().Be(0, "every wrapped trigger is torn down with its container");
        }

        [Test]
        public async Task Diy_NestedContainers_StaysArmedThroughInnerContainers() {
            var seen = new List<int>();
            var inner = new SequentialContainer();
            inner.Add(Probe(seen));
            var outer = InRoot(new SequentialContainer());
            outer.Add(inner);
            outer.Add(Diy(CenterAfterDrift()));

            await outer.Run(null!, CancellationToken.None);

            seen.Should().Equal(new[] { 1 });
            subscribers.Should().Be(0);
        }

        [Test]
        public async Task Diy_CancelledContainer_TearsTheWrappedTriggerDown() {
            using var cts = new CancellationTokenSource();
            var container = InRoot(new SequentialContainer());
            var stop = new CountingInstruction { OnExecute = _ => cts.Cancel() };
            container.Add(stop);
            container.Add(new CountingInstruction());
            container.Add(Diy(CenterAfterDrift()));

            await FluentActions.Awaiting(() => container.Run(null!, cts.Token)).Should().ThrowAsync<OperationCanceledException>();

            subscribers.Should().Be(0);
        }

        [Test]
        public async Task Diy_FailingInstruction_TearsTheWrappedTriggerDownAtTheEnd() {
            var container = InRoot(new SequentialContainer());
            container.Add(new CountingInstruction { OnExecute = _ => throw new InvalidOperationException("fails") });
            container.Add(new CountingInstruction());
            container.Add(Diy(CenterAfterDrift()));

            await container.Run(null!, CancellationToken.None);

            subscribers.Should().Be(0);
        }

        [Test]
        public async Task Diy_RemovedWhileRunning_TearsTheWrappedTriggerDown() {
            var seen = new List<int>();
            var container = InRoot(new SequentialContainer());
            var diy = Diy(CenterAfterDrift());
            container.Add(new CountingInstruction { OnExecute = _ => container.Remove(diy) });
            container.Add(Probe(seen));
            container.Add(diy);

            await container.Run(null!, CancellationToken.None);

            seen.Should().Equal(new[] { 0 }, "a removed DIY Trigger must not leave its wrapped trigger armed");
            subscribers.Should().Be(0);
        }

        [Test]
        public async Task Diy_ParallelContainers_EachArmedWhileRunning_AllTornDownAfterwards() {
            var seen = new List<int>();
            using var bothRunning = new Barrier(2);
            var parallel = new ParallelContainer();
            new SequenceRootContainer().Add(parallel);
            for (int i = 0; i < 2; i++) {
                var branch = new SequentialContainer();
                branch.Add(new CountingInstruction {
                    OnExecute = _ => {
                        bothRunning.SignalAndWait(TimeSpan.FromSeconds(10));
                        lock (seen) seen.Add(Volatile.Read(ref subscribers));
                        bothRunning.SignalAndWait(TimeSpan.FromSeconds(10));
                    }
                });
                branch.Add(Diy(CenterAfterDrift()));
                parallel.Add(branch);
            }

            await parallel.Run(null!, CancellationToken.None);

            seen.Should().Equal(new[] { 2, 2 }, "both branches' wrapped triggers are armed while both run");
            subscribers.Should().Be(0);
        }

        // ---------------------------------------------------------------- armed across the wrapper's own runs

        [Test]
        public async Task Diy_AfterItsOwnRun_WrappedCenterAfterDriftStillFollowsImages() {
            var seen = new List<int>();
            var container = InRoot(new SequentialContainer());
            var diy = Diy(CenterAfterDrift());
            container.Add(new CountingInstruction { OnExecute = _ => diy.Run(container, null!, CancellationToken.None).GetAwaiter().GetResult() });
            container.Add(Probe(seen));
            container.Add(diy);

            await container.Run(null!, CancellationToken.None);

            seen.Should().Equal(new[] { 1 }, "the wrapped trigger must be armed again after the DIY Trigger ran");
            subscribers.Should().Be(0);
        }

        [Test]
        public async Task Diy_ReconnectOnDownloadFailure_FiresAgainAfterItsOwnRun() {
            var container = InRoot(new SequentialContainer());
            var recovery = new CountingInstruction();
            var diy = Diy(ReconnectOnDownloadFailure());
            diy.TriggerRunner.Add(recovery);
            container.Add(new CountingInstruction { OnExecute = _ => RaiseDownloadTimeout() });
            container.Add(new CountingInstruction());
            container.Add(new CountingInstruction { OnExecute = _ => RaiseDownloadTimeout() });
            container.Add(new CountingInstruction());
            container.Add(diy);

            await container.Run(null!, CancellationToken.None);

            recovery.ExecuteCount.Should().Be(2, "the second download failure must trigger the DIY Trigger again");
        }

        // ---------------------------------------------------------------- Conditional Trigger and Safe Trigger

        [Test]
        public async Task Conditional_TearsTheWrappedTriggerDownWithItsContainer() {
            var seen = new List<int>();
            var container = InRoot(new SequentialContainer());
            container.Add(Probe(seen));
            container.Add(Conditional(CenterAfterDrift()));

            await container.Run(null!, CancellationToken.None);

            seen.Should().Equal(new[] { 1 });
            subscribers.Should().Be(0, "the wrapped trigger must not outlive its container");
        }

        [Test]
        public async Task Safe_ArmsTheWrappedTriggerWhileItsContainerRuns() {
            var seen = new List<int>();
            var container = InRoot(new SequentialContainer());
            container.Add(Probe(seen));
            container.Add(Safe(CenterAfterDrift()));

            await container.Run(null!, CancellationToken.None);

            seen.Should().Equal(new[] { 1 }, "Safe Trigger must arm the trigger it wraps");
            subscribers.Should().Be(0);
        }

        [Test]
        public async Task Conditional_AfterItsOwnRun_WrappedReconnectStillReactsToFailures() {
            bool armedAfterRun = false;
            var container = InRoot(new SequentialContainer());
            var reconnect = ReconnectOnDownloadFailure();
            var conditional = Conditional(reconnect);
            container.Add(new CountingInstruction { OnExecute = _ => conditional.Run(container, null!, CancellationToken.None).GetAwaiter().GetResult() });
            container.Add(new CountingInstruction {
                OnExecute = _ => {
                    RaiseDownloadTimeout();
                    armedAfterRun = reconnect.ShouldTrigger(null, null);
                }
            });
            container.Add(conditional);

            await container.Run(null!, CancellationToken.None);

            reconnects.Should().Be(1, "the Conditional Trigger ran Reconnect on Download Failure once");
            armedAfterRun.Should().BeTrue("the wrapped trigger must react to the next download failure");
        }

        [Test]
        public async Task Safe_AfterItsOwnRun_WrappedReconnectStillReactsToFailures() {
            bool armedAfterRun = false;
            var container = InRoot(new SequentialContainer());
            var reconnect = ReconnectOnDownloadFailure();
            var safe = Safe(reconnect);
            container.Add(new CountingInstruction { OnExecute = _ => safe.Run(container, null!, CancellationToken.None).GetAwaiter().GetResult() });
            container.Add(new CountingInstruction {
                OnExecute = _ => {
                    RaiseDownloadTimeout();
                    armedAfterRun = reconnect.ShouldTrigger(null, null);
                }
            });
            container.Add(safe);

            await container.Run(null!, CancellationToken.None);

            reconnects.Should().Be(1, "the Safe Trigger ran Reconnect on Download Failure once");
            armedAfterRun.Should().BeTrue("the wrapped trigger must react to the next download failure");
        }
    }
}
