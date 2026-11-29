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
using System.Reflection;
using System.Windows;
using System.Windows.Media;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Interrupt Trigger and Autofocus Trigger fire once and then stay spent. Reset Progress, with the sequence
    // not running, must re-arm them; the resets between loop iterations during a run must leave them spent.
    [TestFixture]
    public class OneShotTriggerRearmTests {

        private bool createdApplication;

        [OneTimeSetUp]
        public void ProvideWpfResources() {
            var thread = new Thread(() => {
                if (Application.Current == null) {
                    _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    createdApplication = true;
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

        // v4: Template by Reference expands inline only while there is no WPF Application; otherwise it posts the
        // expansion to the Application's dispatcher, whose thread has ended here. The Application created above must
        // not outlive this fixture, or TemplateByReferenceExpansionTests stop expanding.
        [OneTimeTearDown]
        public void RemoveWpfApplication() {
            if (!createdApplication) return;
            typeof(Application).GetField("_appInstance", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, null);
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

        private static (DIYTrigger diy, DIYTriggerForwardingTests.CountingInstruction instruction) WrapInDiy(ISequenceTrigger trigger) {
            var root = new SequenceRootContainer();
            var scope = new SequentialContainer();
            scope.AttachNewParent(root);
            scope.Status = SequenceEntityStatus.RUNNING;
            var instruction = new DIYTriggerForwardingTests.CountingInstruction();
            var diy = new DIYTrigger();
            diy.TriggerRunner.Triggers.Add(trigger);
            trigger.AttachNewParent(diy.TriggerRunner);
            diy.TriggerRunner.Add(instruction);
            diy.AttachNewParent(scope);
            return (diy, instruction);
        }

        private static async Task RunWithin(DIYTrigger diy, TimeSpan limit) {
            var run = Task.Run(() => diy.Run(diy.Parent, null, CancellationToken.None));
            (await Task.WhenAny(run, Task.Delay(limit))).Should().BeSameAs(run, "the wrapped trigger's own instructions must not run inside DIY");
            await run;
        }

        [Test]
        public async Task DIY_FiringOnAWrappedInterruptTrigger_SpendsItWithoutRunningItsInstructions() {
            var sut = new InterruptTrigger();
            var own = new DIYTriggerForwardingTests.CountingInstruction();
            sut.Runner.Add(own);
            var (diy, instruction) = WrapInDiy(sut);

            diy.ShouldTrigger(null, instruction).Should().BeTrue();
            await RunWithin(diy, TimeSpan.FromSeconds(10));

            instruction.Runs.Should().Be(1);
            own.Runs.Should().Be(0, "only the DIY instructions run when DIY fires");
            sut.InFlight.Should().BeTrue();
            diy.ShouldTrigger(null, instruction).Should().BeFalse("a spent one-shot trigger must not fire the DIY Trigger again");
        }

        [Test]
        public async Task DIY_FiringOnAWrappedAutofocusTrigger_SpendsItWithoutItsAutofocus() {
            var sut = CreateAutofocusTrigger();
            var (diy, instruction) = WrapInDiy(sut);

            diy.ShouldTrigger(null, instruction).Should().BeTrue();
            await RunWithin(diy, TimeSpan.FromSeconds(10));

            instruction.Runs.Should().Be(1);
            sut.InFlight.Should().BeTrue();
            sut.TriggerRunner.Items.Should().NotBeEmpty();
            sut.TriggerRunner.Items.Should().OnlyContain(i => i.Status == SequenceEntityStatus.CREATED, "the trigger's own Run Autofocus must not run");
            diy.ShouldTrigger(null, instruction).Should().BeFalse("a spent one-shot trigger must not fire the DIY Trigger again");
        }
    }
}
