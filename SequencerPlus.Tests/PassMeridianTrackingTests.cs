using FluentAssertions;
using Moq;
using NINA.Astrometry;
using NINA.Core.Model;
using NINA.Equipment.Equipment.MyTelescope;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Profile.Interfaces;
using NUnit.Framework;
using System.Reflection;

namespace NINA.Plugin.SequencerPlus.Tests {

    // PassMeridian+ must not leave tracking off when its wait ends early.
    [TestFixture]
    public class PassMeridianTrackingTests {

        private sealed class TestablePassMeridian : PassMeridian {
            private readonly TimeSpan wait;

            public TestablePassMeridian(ITelescopeMediator telescopeMediator, IProfileService profileService, TimeSpan wait)
                : base(telescopeMediator, profileService) {
                this.wait = wait;
            }

            public override double MinutesAfterMeridian { get => 0; set { } }

            protected override TimeSpan CalculateMinimumTimeRemaining() => wait;
        }

        private static readonly PropertyInfo WaitingProperty =
            typeof(PassMeridian).GetProperty("Waiting", BindingFlags.Instance | BindingFlags.NonPublic)!;

        private Mock<ITelescopeMediator> telescope = null!;
        private Mock<IProfileService> profile = null!;

        [SetUp]
        public void SetUp() {
            telescope = new Mock<ITelescopeMediator>();
            telescope.Setup(m => m.GetInfo()).Returns(new TelescopeInfo {
                Connected = true,
                Coordinates = new Coordinates(Angle.ByHours(10), Angle.ByDegree(20), Epoch.JNOW),
                SiderealTime = 9.5
            });
            profile = new Mock<IProfileService>();
        }

        private TestablePassMeridian Create(TimeSpan wait) => new TestablePassMeridian(telescope.Object, profile.Object, wait);

        private static bool IsWaiting(PassMeridian passMeridian) => (bool)WaitingProperty.GetValue(passMeridian)!;

        private static async Task WaitForFlipStatusUpdate(PassMeridian passMeridian) {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (passMeridian.FlipStatus == "Waiting..." && DateTime.UtcNow < deadline) await Task.Delay(50);
            passMeridian.FlipStatus.Should().StartWith("Flip expected at", "the wait must have started before it is cancelled");
        }

        [Test]
        public async Task CancelledDuringTheWait_ResumesTrackingAndResetsItsState() {
            var sut = Create(TimeSpan.FromMinutes(10));
            using var cts = new CancellationTokenSource();

            var run = sut.Execute(new Progress<ApplicationStatus>(), cts.Token);
            await WaitForFlipStatusUpdate(sut);
            IsWaiting(sut).Should().BeTrue();
            cts.Cancel();

            await FluentActions.Awaiting(() => run).Should().ThrowAsync<OperationCanceledException>();
            telescope.Verify(m => m.SetTrackingEnabled(false), Times.Once);
            telescope.Verify(m => m.SetTrackingEnabled(true), Times.Once, "tracking must be resumed when the wait is cancelled");
            IsWaiting(sut).Should().BeFalse();
            sut.FlipStatus.Should().Be("Waiting...");
        }

        [Test]
        public async Task WaitCompletes_ResumesTrackingOnce() {
            var sut = Create(TimeSpan.FromMilliseconds(1100));

            await sut.Execute(new Progress<ApplicationStatus>(), CancellationToken.None);

            telescope.Verify(m => m.SetTrackingEnabled(false), Times.Once);
            telescope.Verify(m => m.SetTrackingEnabled(true), Times.Once);
            IsWaiting(sut).Should().BeFalse();
        }

        [Test]
        public async Task ScopeAlreadyPast_LeavesTrackingAlone() {
            var sut = Create(TimeSpan.Zero);

            await sut.Execute(new Progress<ApplicationStatus>(), CancellationToken.None);

            telescope.Verify(m => m.SetTrackingEnabled(It.IsAny<bool>()), Times.Never);
            IsWaiting(sut).Should().BeFalse();
        }

        [Test]
        public async Task TelescopeNotConnected_FailsWithoutTouchingTracking() {
            telescope.Setup(m => m.GetInfo()).Returns(new TelescopeInfo { Connected = false });
            var sut = Create(TimeSpan.FromMinutes(10));

            await FluentActions.Awaiting(() => sut.Execute(new Progress<ApplicationStatus>(), CancellationToken.None))
                .Should().ThrowAsync<SequenceEntityFailedException>();

            telescope.Verify(m => m.SetTrackingEnabled(It.IsAny<bool>()), Times.Never);
        }

        [Test]
        public async Task StoppingTrackingThrows_DoesNotResumeTrackingAndClearsWaiting() {
            telescope.Setup(m => m.SetTrackingEnabled(false)).Throws(new InvalidOperationException("mount error"));
            var sut = Create(TimeSpan.FromMinutes(10));

            await FluentActions.Awaiting(() => sut.Execute(new Progress<ApplicationStatus>(), CancellationToken.None))
                .Should().ThrowAsync<InvalidOperationException>();

            telescope.Verify(m => m.SetTrackingEnabled(true), Times.Never, "this instruction never stopped tracking");
            IsWaiting(sut).Should().BeFalse();
        }

        [Test]
        public async Task ResumingTrackingThrowsAfterCancel_StillEndsAsCancelled() {
            telescope.Setup(m => m.SetTrackingEnabled(true)).Throws(new InvalidOperationException("mount error"));
            var sut = Create(TimeSpan.FromMinutes(10));
            using var cts = new CancellationTokenSource();

            var run = sut.Execute(new Progress<ApplicationStatus>(), cts.Token);
            cts.Cancel();

            await FluentActions.Awaiting(() => run).Should().ThrowAsync<OperationCanceledException>();
            IsWaiting(sut).Should().BeFalse();
        }
    }
}
