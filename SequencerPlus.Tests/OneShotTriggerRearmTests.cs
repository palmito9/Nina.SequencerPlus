using FluentAssertions;
using Moq;
using NINA.Core.Enum;
using NINA.Core.Utility.WindowService;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.Mediator;
using NINA.PlateSolving.Interfaces;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Container;
using NINA.Sequencer.Trigger;
using NINA.WPF.Base.Interfaces;
using NINA.WPF.Base.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.ViewModel;
using NUnit.Framework;
using System.Windows;
using System.Windows.Media;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Interrupt Trigger and Autofocus Trigger fire once and then stay spent. Reset Progress, with the sequence
    // not running, must re-arm them; the resets between loop iterations during a run must leave them spent.
    [TestFixture]
    public class OneShotTriggerRearmTests {

        [OneTimeSetUp]
        public void ProvideWpfResources() {
            var thread = new Thread(() => {
                if (Application.Current == null) {
                    _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                }
                foreach (var key in new[] { "HourglassSVG", "CameraSVG" }) {
                    if (Application.Current!.Resources[key] == null) {
                        var geometry = new GeometryGroup();
                        geometry.Freeze();
                        Application.Current.Resources[key] = geometry;
                    }
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
        }

        private static (SequenceRootContainer root, SequentialContainer container) Host(ISequenceTrigger trigger) {
            var root = new SequenceRootContainer();
            var container = new SequentialContainer();
            root.Add(container);
            container.Add(trigger);
            return (root, container);
        }

        private static AutofocusTrigger CreateAutofocusTrigger() {
            var camera = new Mock<ICameraMediator>();
            camera.Setup(m => m.GetInfo()).Returns(new NINA.Equipment.Equipment.MyCamera.CameraInfo());
            var focuser = new Mock<IFocuserMediator>();
            focuser.Setup(m => m.GetInfo()).Returns(new NINA.Equipment.Equipment.MyFocuser.FocuserInfo());
            return new AutofocusTrigger(
                new Mock<IProfileService>().Object, camera.Object, new Mock<ITelescopeMediator>().Object,
                focuser.Object, new Mock<IApplicationStatusMediator>().Object, new Mock<IMeridianFlipVMFactory>().Object,
                new Mock<IGuiderMediator>().Object, new Mock<IImageHistoryVM>().Object, new Mock<IFilterWheelMediator>().Object,
                new Mock<IAutoFocusVMFactory>().Object, new Mock<IDomeMediator>().Object, new Mock<IDomeFollower>().Object,
                new Mock<IPlateSolverFactory>().Object, new Mock<IWindowServiceFactory>().Object, new Mock<IImagingMediator>().Object);
        }

        [Test]
        public void InterruptTrigger_ResetProgress_RearmsItAndResetsItsInstructions() {
            var sut = new InterruptTrigger();
            var (root, _) = Host(sut);
            sut.InFlight = true;
            sut.Runner.Items[0].Status = SequenceEntityStatus.FINISHED;
            sut.ShouldTrigger(null, null).Should().BeFalse();

            root.ResetAll();

            sut.ShouldTrigger(null, null).Should().BeTrue("Reset Progress must re-arm the trigger");
            sut.Runner.Items[0].Status.Should().Be(SequenceEntityStatus.CREATED, "its instructions must run again");
        }

        [Test]
        public void InterruptTrigger_ResetDuringTheRun_LeavesItSpent() {
            var sut = new InterruptTrigger();
            var (root, container) = Host(sut);
            sut.InFlight = true;
            root.Status = SequenceEntityStatus.RUNNING;

            container.ResetAll();

            sut.ShouldTrigger(null, null).Should().BeFalse("a reset between loop iterations must not re-arm a one-shot trigger");
        }

        [Test]
        public void AutofocusTrigger_ResetProgress_RearmsIt() {
            var sut = CreateAutofocusTrigger();
            var (root, _) = Host(sut);
            sut.InFlight = true;
            sut.ShouldTrigger(null, null).Should().BeFalse();

            root.ResetAll();

            sut.ShouldTrigger(null, null).Should().BeTrue("Reset Progress must re-arm the trigger");
        }

        [Test]
        public void AutofocusTrigger_ResetDuringTheRun_LeavesItSpent() {
            var sut = CreateAutofocusTrigger();
            var (root, container) = Host(sut);
            sut.InFlight = true;
            root.Status = SequenceEntityStatus.RUNNING;

            container.ResetAll();

            sut.ShouldTrigger(null, null).Should().BeFalse("a reset between loop iterations must not re-arm a one-shot trigger");
        }
    }
}
