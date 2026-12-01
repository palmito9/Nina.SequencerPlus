using FluentAssertions;
using Moq;
using NINA.Astrometry;
using NINA.Core.Enum;
using NINA.Core.Utility.WindowService;
using NINA.Equipment.Equipment.MyTelescope;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.Mediator;
using NINA.PlateSolving.Interfaces;
using NINA.Profile.Interfaces;
using NINA.Sequencer.SequenceItem;
using NINA.WPF.Base.Interfaces;
using NINA.WPF.Base.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.ViewModel;
using System.Reflection;
using System.Windows;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Row 48: NINA 1067 (833b639d1) corrected its meridian flip timing for sidereal against SI time, and DIY Meridian
    // Flip is a copy of NINA's Meridian Flip trigger. The first test is NINA's own (MeridianFlipTriggerTest,
    // ShouldTrigger_ProjectsCivilRemainingTimeAcrossSiderealBoundary); the second checks the edges of the delayed-flip
    // window, where the old and the corrected bounds differ. The trigger's time to the flip is pinned, as NINA's test pins
    // the one the telescope reports. The trigger reads WPF resources in field initializers, so this fixture provides a
    // WPF Application as EditorHistoryInterruptTriggerTests does.
    [TestFixture]
    public class DIYMeridianFlipTimingTests {

        private static readonly FieldInfo AppInstance = typeof(Application).GetField("_appInstance", BindingFlags.Static | BindingFlags.NonPublic)!;
        private static readonly FieldInfo AppCreated = typeof(Application).GetField("_appCreatedInThisAppDomain", BindingFlags.Static | BindingFlags.NonPublic)!;

        private bool createdApplication;

        [OneTimeSetUp]
        public void ProvideWpfApplication() {
            var thread = new Thread(() => {
                if (Application.Current == null) {
                    AppCreated.SetValue(null, false);
                    _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    createdApplication = true;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
        }

        [OneTimeTearDown]
        public void RemoveWpfApplication() {
            if (!createdApplication) return;
            AppInstance.SetValue(null, null);
            AppCreated.SetValue(null, false);
        }

        // NINA sets the plugin's profile service when it loads the plugin; the trigger's runner reads it for the site.
        private IProfileService? previousProfileService;

        [SetUp]
        public void SaveProfileService() => previousProfileService = SequencerPlusPlugin.ProfileService;

        [TearDown]
        public void RestoreProfileService() => SequencerPlusPlugin.ProfileService = previousProfileService!;

        private sealed class PinnedTimeTrigger : DIYMeridianFlipTrigger {
            public PinnedTimeTrigger(MockingSequencerFactory f) : base(
                f.Service<IProfileService>(), f.Service<ICameraMediator>(), f.Service<ITelescopeMediator>(), f.Service<IFocuserMediator>(),
                f.Service<IApplicationStatusMediator>(), f.Service<IMeridianFlipVMFactory>(), f.Service<IGuiderMediator>(),
                f.Service<IImageHistoryVM>(), f.Service<IFilterWheelMediator>(), f.Service<IAutoFocusVMFactory>(), f.Service<IDomeMediator>(),
                f.Service<IDomeFollower>(), f.Service<IPlateSolverFactory>(), f.Service<IWindowServiceFactory>(), f.Service<IImagingMediator>()) {
            }

            public double Hours { get; set; }

            public override double TimeToMeridianFlip { get => Hours; set { } }
        }

        private static readonly Coordinates Target = new Coordinates(Angle.ByHours(0), Angle.ByDegree(20), Epoch.JNOW);

        private static PinnedTimeTrigger Trigger(double hoursToFlip, double siderealTime, PierSide reported) {
            var factory = new MockingSequencerFactory();
            SequencerPlusPlugin.ProfileService = factory.Service<IProfileService>();
            Mock.Get(factory.Service<IProfileService>()).Setup(p => p.ActiveProfile.MeridianFlipSettings.UseSideOfPier).Returns(true);
            Mock.Get(factory.Service<ITelescopeMediator>()).Setup(t => t.GetInfo()).Returns(new TelescopeInfo {
                Connected = true,
                TrackingEnabled = true,
                TimeToMeridianFlip = hoursToFlip,
                Coordinates = Target,
                SiderealTime = siderealTime,
                SideOfPier = reported
            });
            return new PinnedTimeTrigger(factory) { Hours = hoursToFlip };
        }

        private static ISequenceItem NextItemTaking(TimeSpan duration) {
            var next = new Mock<ISequenceItem>();
            next.Setup(x => x.GetEstimatedDuration()).Returns(duration);
            return next.Object;
        }

        [TestCase(11.96662, PierSide.pierWest)]
        [TestCase(23.96662, PierSide.pierEast)]
        public void ShouldTrigger_ProjectsCivilRemainingTimeAcrossSiderealBoundary(double siderealTime, PierSide projectedSide) {
            var sut = Trigger(TimeSpan.FromMinutes(2).TotalHours, siderealTime, projectedSide);

            sut.ShouldTrigger(null!, NextItemTaking(TimeSpan.FromMinutes(3)))
                .Should().BeFalse("the reported pier side matches the side at the projected sidereal instant");
        }

        // 12 sidereal hours are 11.9672 civil hours. A flip that should have happened is done late only within the
        // first hour after it was due: between 10.9672 and 11.9672 hours to the next one, not between 11 and 12.
        [TestCase(11.98, false)]
        [TestCase(10.98, true)]
        public void ShouldTrigger_DelayedFlipWindowIsTwelveSiderealHours(double hoursToFlip, bool expected) {
            const double siderealTime = 6;
            var expectedSide = NINA.Astrometry.MeridianFlip.ExpectedPierSide(Target, Angle.ByHours(siderealTime));
            var otherSide = expectedSide == PierSide.pierEast ? PierSide.pierWest : PierSide.pierEast;
            var sut = Trigger(hoursToFlip, siderealTime, otherSide);

            sut.ShouldTrigger(null!, NextItemTaking(TimeSpan.FromMinutes(3))).Should().Be(expected);
        }
    }
}
