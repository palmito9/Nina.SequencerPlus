using FluentAssertions;
using Moq;
using NINA.Astrometry;
using NINA.Astrometry.Interfaces;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Equipment.Equipment.MyDome;
using NINA.Equipment.Equipment.MyTelescope;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces;
using NINA.Sequencer.Logic;
using NINA.Sequencer.Serialization;
using NUnit.Framework;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Wait to Pass Meridian and Flip Scope work anywhere, now that DIY Meridian Flip is gone (Carl, 4 Dec, 15:42:58 and
    // 15:52:41 UTC). Wait to Pass Meridian has its own 'Minutes after meridian', taken from the profile when it is added; it
    // waits, tracking off, until the scope is that far past the meridian, and not at all when it already is. Flip Scope
    // flips to the target of the enclosing target container, without one to where the scope pointed before Wait to Pass
    // Meridian stopped tracking, otherwise to where it points now.
    [TestFixture]
    public class MeridianFlipInstructionTests {

        private Mock<ITelescopeMediator> telescope = null!;
        private Mock<IProfileService> profile = null!;
        private Mock<IDomeMediator> dome = null!;
        private Mock<IDomeFollower> domeFollower = null!;

        private static Coordinates At(double raHours, double decDegrees) => new Coordinates(Angle.ByHours(raHours), Angle.ByDegree(decDegrees), Epoch.JNOW);

        [SetUp]
        public void SetUp() {
            telescope = new Mock<ITelescopeMediator>();
            ScopeAt(At(10, 20), siderealTime: 9.5);
            telescope.Setup(m => m.MeridianFlip(It.IsAny<Coordinates>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
            profile = new Mock<IProfileService>();
            ProfileMinutes(7);
            dome = new Mock<IDomeMediator>();
            dome.Setup(m => m.GetInfo()).Returns(new DomeInfo { Connected = false });
            domeFollower = new Mock<IDomeFollower>();
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        [TearDown]
        public void TearDown() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        private void ScopeAt(Coordinates coordinates, double siderealTime) =>
            telescope.Setup(m => m.GetInfo()).Returns(new TelescopeInfo { Connected = true, Coordinates = coordinates, SiderealTime = siderealTime });

        private void ProfileMinutes(double minutes) =>
            profile.Setup(p => p.ActiveProfile.MeridianFlipSettings.MinutesAfterMeridian).Returns(minutes);

        private sealed class WaitProbe : PassMeridian {
            public WaitProbe(ITelescopeMediator telescopeMediator, IProfileService profileService) : base(telescopeMediator, profileService) {
            }

            public TimeSpan Wait() => CalculateMinimumTimeRemaining();
        }

        private PassMeridian Wait() => new PassMeridian(telescope.Object, profile.Object);

        private DoFlip Flip() => new DoFlip(telescope.Object, dome.Object, domeFollower.Object);

        private static Task Run(NINA.Sequencer.SequenceItem.SequenceItem item) => item.Execute(new Progress<ApplicationStatus>(), CancellationToken.None);

        private sealed class TargetSet : SequentialContainer, IDeepSkyObjectContainer {
            public InputTarget Target { get; set; } = null!;
            public NighttimeData NighttimeData => null!;
        }

        // ── Wait to Pass Meridian: its own setting ────────────────

        [Test]
        public void NewInstruction_TakesTheProfilesMinutesAfterMeridian() {
            Wait().MinutesAfterMeridian.Should().Be(7);
        }

        [Test]
        public void AddedToASequence_TakesTheProfilesSettingOfThatMoment() {
            var prototype = Wait();
            ProfileMinutes(12);
            var added = (PassMeridian)prototype.Clone();

            new SequentialContainer().Add(added);

            added.MinutesAfterMeridian.Should().Be(12, "NINA adds a copy of the instruction it holds since it started");
        }

        [Test]
        public void SetBeforeItIsAdded_KeepsThatSetting() {
            var added = (PassMeridian)Wait().Clone();
            added.MinutesAfterMeridian = 4;
            ProfileMinutes(15);

            new SequentialContainer().Add(added);

            added.MinutesAfterMeridian.Should().Be(4);
        }

        [Test]
        public void CopyOfAnAddedInstruction_KeepsItsSetting() {
            var added = (PassMeridian)Wait().Clone();
            var set = new SequentialContainer();
            set.Add(added);
            added.MinutesAfterMeridian = 3;
            ProfileMinutes(15);

            var copy = (PassMeridian)added.Clone();
            set.Add(copy);

            copy.MinutesAfterMeridian.Should().Be(3);
        }

        [Test]
        public void SavedAndOpenedAgain_KeepsItsSetting() {
            var factory = new MockingSequencerFactory();
            var root = new SequenceRootContainer { Name = "Sequence" };
            var outer = new SequentialContainer { Name = "Outer" };
            root.Add(outer);
            var wait = factory.GetItem<PassMeridian>();
            outer.Add(wait);
            wait.MinutesAfterMeridian = 3;
            string saved = new SequenceJsonConverter(factory).Serialize(root);
            saved.Should().Contain("\"MinutesAfterMeridian\": 3.0");

            var loaded = new SequenceJsonConverter(new MockingSequencerFactory()).Deserialize(saved);

            loaded.Items.OfType<SequentialContainer>().Single().Items.OfType<PassMeridian>().Single().MinutesAfterMeridian.Should().Be(3);
        }

        // ── Wait to Pass Meridian: the wait ───────────────────────

        [Test]
        public void ScopeHalfAnHourEastOfTheMeridian_WaitsUntilTheMinutesAfter_AtTheSiderealRate() {
            var sut = new WaitProbe(telescope.Object, profile.Object) { MinutesAfterMeridian = 10 };

            sut.Wait().TotalSeconds.Should().BeApproximately((0.5 + 10 / 60.0) * 3600 / SiderealShiftTrackingRate.SIDEREAL_SEC_PER_SI_SEC, 0.001);
        }

        [Test]
        public void ScopeAcrossThe24HourBoundary_WaitsTheShortWay() {
            ScopeAt(At(0.25, 20), siderealTime: 23.75);
            var sut = new WaitProbe(telescope.Object, profile.Object) { MinutesAfterMeridian = 0 };

            sut.Wait().TotalHours.Should().BeApproximately(0.5 / SiderealShiftTrackingRate.SIDEREAL_SEC_PER_SI_SEC, 1e-6);
        }

        [TestCase(10.5)]
        [TestCase(10 + 10 / 60.0)]
        public void ScopeAlreadyThatFarPast_DoesNotWait(double siderealTime) {
            ScopeAt(At(10, 20), siderealTime);
            var sut = new WaitProbe(telescope.Object, profile.Object) { MinutesAfterMeridian = 10 };

            sut.Wait().Should().Be(TimeSpan.Zero);
        }

        [Test]
        public async Task Run_RemembersWhereTheScopePointed_UntilReset() {
            ScopeAt(At(10, 20), siderealTime: 11);
            var sut = Wait();

            await Run(sut);

            sut.PositionBeforeWaiting.Should().NotBeNull();
            sut.PositionBeforeWaiting!.RA.Should().BeApproximately(10, 1e-9);
            telescope.Verify(m => m.SetTrackingEnabled(It.IsAny<bool>()), Times.Never, "the scope was already past");

            sut.ResetProgress();

            sut.PositionBeforeWaiting.Should().BeNull();
        }

        [Test]
        public void OutsideADiyMeridianFlip_IsValid() {
            var sut = Wait();
            new SequentialContainer().Add(sut);

            sut.Validate().Should().BeTrue();
            sut.Issues.Should().BeEmpty();
        }

        [Test]
        public void TelescopeNotConnected_IsAnIssue() {
            telescope.Setup(m => m.GetInfo()).Returns(new TelescopeInfo { Connected = false });
            var sut = Wait();

            sut.Validate().Should().BeFalse();
            sut.Issues.Should().Equal(Loc.Instance["LblTelescopeNotConnected"]);
        }

        // ── Flip Scope ────────────────────────────────────────────

        // NINA's own sky object computes rise and transit through native libraries the tests do not have; a stand-in
        // takes the coordinates.
        [Test]
        public async Task InATargetContainer_FlipsToItsTarget() {
            var target = new InputTarget(Angle.ByDegree(50), Angle.ByDegree(10), null) {
                DeepSkyObject = new Mock<IDeepSkyObject>().Object,
                InputCoordinates = new InputCoordinates(new Coordinates(Angle.ByHours(5), Angle.ByDegree(30), Epoch.J2000))
            };
            var set = new TargetSet { Target = target };
            var sut = Flip();
            set.Add(sut);

            await Run(sut);

            telescope.Verify(m => m.MeridianFlip(It.Is<Coordinates>(c => Math.Abs(c.RA - 5) < 1e-9 && Math.Abs(c.Dec - 30) < 1e-9), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task WithoutATarget_FlipsWhereTheScopePointedBeforeWaitToPassMeridian() {
            ScopeAt(At(3, 20), siderealTime: 4);
            telescope.Setup(m => m.GetCurrentPosition()).Returns(At(3.5, 20));
            var set = new SequentialContainer();
            var wait = Wait();
            var sut = Flip();
            set.Add(wait);
            set.Add(new SequentialContainer());
            set.Add(sut);

            await Run(wait);
            await Run(sut);

            telescope.Verify(m => m.MeridianFlip(It.Is<Coordinates>(c => Math.Abs(c.RA - 3) < 1e-9), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task WithoutATarget_FindsTheWaitInsideAnEarlierInstructionSet() {
            ScopeAt(At(3, 20), siderealTime: 4);
            telescope.Setup(m => m.GetCurrentPosition()).Returns(At(3.5, 20));
            var outer = new SequentialContainer();
            var earlier = new SequentialContainer();
            var wait = Wait();
            earlier.Add(wait);
            var later = new SequentialContainer();
            var sut = Flip();
            later.Add(sut);
            outer.Add(earlier);
            outer.Add(later);

            await Run(wait);
            await Run(sut);

            telescope.Verify(m => m.MeridianFlip(It.Is<Coordinates>(c => Math.Abs(c.RA - 3) < 1e-9), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task WithoutATargetOrAWaitThatRan_FlipsWhereTheScopePointsNow() {
            telescope.Setup(m => m.GetCurrentPosition()).Returns(At(3.5, 20));
            var set = new SequentialContainer();
            set.Add(Wait());
            var sut = Flip();
            set.Add(sut);

            await Run(sut);

            telescope.Verify(m => m.MeridianFlip(It.Is<Coordinates>(c => Math.Abs(c.RA - 3.5) < 1e-9), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task DomeNotFollowing_IsSynchronizedAfterTheFlip() {
            telescope.Setup(m => m.GetCurrentPosition()).Returns(At(3.5, 20));
            dome.Setup(m => m.GetInfo()).Returns(new DomeInfo { Connected = true, CanSetAzimuth = true });
            domeFollower.Setup(m => m.IsFollowing).Returns(false);
            domeFollower.Setup(m => m.TriggerTelescopeSync()).ReturnsAsync(true);
            var sut = Flip();
            new SequentialContainer().Add(sut);

            await Run(sut);

            domeFollower.Verify(m => m.TriggerTelescopeSync(), Times.Once);
        }

        [Test]
        public async Task DomeSynchronizationThatThrows_DoesNotFailTheFlip() {
            telescope.Setup(m => m.GetCurrentPosition()).Returns(At(3.5, 20));
            dome.Setup(m => m.GetInfo()).Returns(new DomeInfo { Connected = true, CanSetAzimuth = true });
            domeFollower.Setup(m => m.IsFollowing).Returns(false);
            domeFollower.Setup(m => m.TriggerTelescopeSync()).ThrowsAsync(new Exception("Dome radius not configured properly. The calculated scope position is beyond the dome."));
            var sut = Flip();
            new SequentialContainer().Add(sut);

            await Run(sut);

            telescope.Verify(m => m.MeridianFlip(It.IsAny<Coordinates>(), It.IsAny<CancellationToken>()), Times.Once);
            domeFollower.Verify(m => m.TriggerTelescopeSync(), Times.Once);
        }

        [Test]
        public void FlipScopeOutsideADiyMeridianFlip_IsValid() {
            var sut = Flip();
            new SequentialContainer().Add(sut);

            sut.Validate().Should().BeTrue();
            sut.Issues.Should().BeEmpty();
        }
    }
}
