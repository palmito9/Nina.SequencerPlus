using FluentAssertions;
using Moq;
using NINA.Core.Enum;
using NINA.Equipment.Equipment.MyTelescope;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.Mediator;
using NUnit.Framework;
using System.Reflection;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Cloudy Nights #21: after an unsafe episode that is over before the restarted sequence runs the
    // When Becomes Unsafe body, Triggered stayed set and blocked every later interrupt.
    [TestFixture]
    public class WhenUnsafeLatchTests {

        private sealed class TestableWhenUnsafe : WhenUnsafe {
            public volatile bool Safe = true;

            public TestableWhenUnsafe(ISafetyMonitorMediator safetyMediator, ISequenceMediator sequenceMediator,
                IApplicationStatusMediator applicationStatusMediator, ISwitchMediator switchMediator,
                IWeatherDataMediator weatherMediator, ICameraMediator cameraMediator, ITelescopeMediator telescopeMediator)
                : base(safetyMediator, sequenceMediator, applicationStatusMediator, switchMediator,
                    weatherMediator, cameraMediator, telescopeMediator) { }

            public override bool Check() => Safe;
        }

        private static readonly MethodInfo InterruptWhenMethod =
            typeof(When).GetMethod("InterruptWhen", BindingFlags.Instance | BindingFlags.NonPublic)!;

        private static readonly PropertyInfo TriggeredProperty =
            typeof(When).GetProperty("Triggered", BindingFlags.Instance | BindingFlags.NonPublic)!;

        private static readonly FieldInfo PluginSequenceMediatorField =
            typeof(SequencerPlusPlugin).GetField("SequenceMediator", BindingFlags.Static | BindingFlags.NonPublic)!;

        private Mock<ISequenceMediator> sequence = null!;
        private Mock<ITelescopeMediator> telescope = null!;
        private volatile bool sequenceRunning;
        private TestableWhenUnsafe sut = null!;

        [SetUp]
        public void SetUp() {
            sequence = new Mock<ISequenceMediator>();
            sequence.Setup(m => m.Initialized).Returns(true);
            sequence.Setup(m => m.IsAdvancedSequenceRunning()).Returns(() => sequenceRunning);
            sequence.Setup(m => m.CancelAdvancedSequence()).Callback(() => sequenceRunning = false);
            sequence.Setup(m => m.StartAdvancedSequence(It.IsAny<bool>())).Callback(() => sequenceRunning = true).Returns(Task.CompletedTask);
            PluginSequenceMediatorField.SetValue(null, sequence.Object);

            telescope = new Mock<ITelescopeMediator>();
            telescope.Setup(m => m.GetInfo()).Returns(new TelescopeInfo { Connected = false });

            sut = new TestableWhenUnsafe(new Mock<ISafetyMonitorMediator>().Object, sequence.Object,
                new Mock<IApplicationStatusMediator>().Object, new Mock<ISwitchMediator>().Object,
                new Mock<IWeatherDataMediator>().Object, new Mock<ICameraMediator>().Object, telescope.Object);
            sut.ConditionWatchdog = null;

            var root = new SequenceRootContainer();
            var target = new SequentialContainer();
            root.Add(target);
            sut.AttachNewParent(target);
            target.Status = SequenceEntityStatus.RUNNING;
            sequenceRunning = true;
        }

        [TearDown]
        public void TearDown() {
            PluginSequenceMediatorField.SetValue(null, null);
            WhenUnsafe.RunningItem = null;
            WhenUnsafe.WasSafe = true;
        }

        private Task InterruptWhen() => (Task)InterruptWhenMethod.Invoke(sut, null)!;

        private bool Triggered => (bool)TriggeredProperty.GetValue(sut)!;

        [Test]
        public async Task ShortUnsafeEpisode_BodyNeverRan_NextEpisodeStillInterrupts() {
            sut.Safe = false;
            await InterruptWhen();
            sequence.Verify(m => m.CancelAdvancedSequence(), Times.Once);
            Triggered.Should().BeTrue();

            sut.Safe = true;
            await InterruptWhen();
            Triggered.Should().BeFalse("the episode is over, so the interrupt must re-arm");

            sut.Safe = false;
            await InterruptWhen();
            sequence.Verify(m => m.CancelAdvancedSequence(), Times.Exactly(2), "a new unsafe episode must interrupt again");
            sequence.Verify(m => m.StartAdvancedSequence(true), Times.Exactly(2));
        }

        [Test]
        public async Task StillUnsafe_BodyNotRunYet_DoesNotRestartAgain() {
            sut.Safe = false;
            await InterruptWhen();
            sequence.Verify(m => m.CancelAdvancedSequence(), Times.Once);

            await InterruptWhen();
            await InterruptWhen();

            Triggered.Should().BeTrue("the episode is not over");
            sequence.Verify(m => m.CancelAdvancedSequence(), Times.Once, "a running episode must not restart the sequence again");
        }

        [Test]
        public async Task SafeAndNotTriggered_DoesNothing() {
            sut.Safe = true;
            await InterruptWhen();

            Triggered.Should().BeFalse();
            sequence.Verify(m => m.CancelAdvancedSequence(), Times.Never);
        }
    }
}
