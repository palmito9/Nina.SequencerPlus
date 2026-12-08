using FluentAssertions;
using Moq;
using NINA.Astrometry;
using NINA.Core.Model.Equipment;
using NINA.Core.Utility;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Utility;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.WPF.Base.Interfaces.Mediator;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace NINA.Plugin.SequencerPlus.Tests {

    // MoonSeparation: the angular distance in degrees between the target NINA publishes while a target container runs
    // (NINA_TargetRAJ2000, NINA_TargetDecJ2000) and the Moon, now. Empty while no target container runs.
    //
    // The angle comes from NINA's native SOFA and NOVAS libraries and its JPL ephemeris (External next to the binaries),
    // which NINA's packages do not ship: the tests marked "native" are skipped without them (CI, a plain build) and run
    // once they are copied from a NINA 3.3 install into the test output. The others replace the angle with a stand-in.
    [TestFixture]
    public class MoonSeparationSymbolTests {

        private static readonly ObserverInfo Observer = new ObserverInfo { Latitude = 46.5, Longitude = 6.6, Elevation = 500 };
        private static readonly DateTime When = new DateTime(2026, 12, 5, 22, 0, 0, DateTimeKind.Utc);

        private Func<DateTime> savedNow = null!;
        private Func<double, double, DateTime, ObserverInfo, double> savedSeparation = null!;

        [SetUp]
        public void SetUp() {
            savedNow = MoonSeparationSymbol.UtcNow;
            savedSeparation = MoonSeparationSymbol.Separation;
            MoonSeparationSymbol.UtcNow = () => When;
        }

        [TearDown]
        public void TearDown() {
            MoonSeparationSymbol.Stop();
            MoonSeparationSymbol.UtcNow = savedNow;
            MoonSeparationSymbol.Separation = savedSeparation;
        }

        private static double StandIn(double raHours, double decDegrees, DateTime utc, ObserverInfo observer) => raHours * 10 + decDegrees;

        // NOVAS also needs NINA's JPL ephemeris (External\JPLEPH) for the Moon: without it, the Moon's place is wrong.
        private static void RequireNativeAstrometry() {
            const string missing = " is not in the test output; copy External\\x64\\SOFA, External\\x64\\NOVAS and External\\JPLEPH from a NINA 3.3 install to run this test";
            try {
                AstroUtil.GetMoonPosition(DateTime.UtcNow, new ObserverInfo());
            } catch (Exception e) when (e is DllNotFoundException || e.InnerException is DllNotFoundException) {
                Assert.Ignore("NINA's native SOFA or NOVAS library" + missing);
            }
            // Where NINA's NOVAS looks for it (NOVAS.EphemerisLocation).
            if (!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "External", "JPLEPH"))) Assert.Ignore("NINA's JPL ephemeris" + missing);
        }

        // The Moon's place at When, moved north by decOffset degrees, as J2000 coordinates.
        private static Coordinates NearTheMoon(double decOffset) {
            NOVAS.SkyPosition moon = AstroUtil.GetMoonPosition(When, Observer);
            return new Coordinates(Angle.ByHours(moon.RA), Angle.ByDegree(moon.Dec + decOffset), Epoch.JNOW, When).Transform(Epoch.J2000);
        }

        private delegate bool TryGetValueCallback(string key, out object? value);

        // A broker that reads the given values when asked, as NINA's: a target value it holds may be null.
        private static Mock<ISymbolBroker> Broker(Dictionary<string, object?> values) {
            var broker = new Mock<ISymbolBroker>();
            broker.Setup(b => b.TryGetValue(It.IsAny<string>(), out It.Ref<object>.IsAny))
                .Returns(new TryGetValueCallback((string key, out object? value) => values.TryGetValue(key, out value)));
            return broker;
        }

        private static Mock<ISymbolBroker> Broker(object? ra, object? dec) =>
            Broker(new Dictionary<string, object?> { ["NINA_TargetRAJ2000"] = ra, ["NINA_TargetDecJ2000"] = dec });

        private static SymbolChangedEventArgs Change(string provider, string key, object? value) =>
            new SymbolChangedEventArgs(SymbolChangeKind.Updated, new Symbol(key, value, provider, null, Symbol.SymbolType.SYMBOL_NORMAL), null, value);

        // ── The angle (native) ───────────────────────────────────────

        [Test]
        public void Degrees_TargetAtTheMoon_IsZero() {
            RequireNativeAstrometry();
            Coordinates target = NearTheMoon(0);

            MoonSeparationSymbol.Degrees(target.RA, target.Dec, When, Observer).Should().BeApproximately(0, 0.001);
        }

        [Test]
        public void Degrees_TargetTenDegreesNorthOfTheMoon_IsTen() {
            // The J2000 target is taken to the Moon's epoch: compared as J2000 against the Moon's place of date, it would be
            // about 0.35 degrees off in 2026.
            RequireNativeAstrometry();
            Coordinates target = NearTheMoon(10);

            MoonSeparationSymbol.Degrees(target.RA, target.Dec, When, Observer).Should().BeApproximately(10, 0.001);
        }

        [Test]
        public void Degrees_FollowsTheMoon() {
            RequireNativeAstrometry();
            Coordinates target = NearTheMoon(30);

            double later = MoonSeparationSymbol.Degrees(target.RA, target.Dec, When.AddHours(2), Observer);

            later.Should().NotBeApproximately(30, 0.1, "the Moon moves about half a degree an hour against the stars");
        }

        // ── The value published ──────────────────────────────────────

        [Test]
        public void Current_WithATarget_IsItsSeparation() {
            MoonSeparationSymbol.Separation = StandIn;

            object? value = MoonSeparationSymbol.Current(Broker(5.5, 22.0).Object, Observer, When);

            value.Should().Be(77.0);
        }

        [TestCase(null, null)]
        [TestCase(5.5, null)]
        [TestCase(null, 22.0)]
        public void Current_WithoutATarget_IsEmpty(double? ra, double? dec) {
            // NINA sets its target values to null when no target container runs.
            MoonSeparationSymbol.Separation = StandIn;

            MoonSeparationSymbol.Current(Broker(ra, dec).Object, Observer, When).Should().BeNull();
        }

        [Test]
        public void Current_WithoutAProfile_IsEmpty() {
            MoonSeparationSymbol.Separation = StandIn;

            MoonSeparationSymbol.Current(Broker(5.5, 22.0).Object, null!, When).Should().BeNull();
        }

        [Test]
        public void Current_WhenTheAngleFails_IsEmpty() {
            MoonSeparationSymbol.Separation = (_, _, _, _) => throw new DllNotFoundException("SOFA");

            MoonSeparationSymbol.Current(Broker(5.5, 22.0).Object, Observer, When).Should().BeNull();
        }

        [Test]
        public void IsTargetChange_OnlyNinasTargetCoordinates() {
            MoonSeparationSymbol.IsTargetChange(Change("NINA", "TargetRAJ2000", 5.5)).Should().BeTrue();
            MoonSeparationSymbol.IsTargetChange(Change("NINA", "TargetDecJ2000", 22.0)).Should().BeTrue();
            MoonSeparationSymbol.IsTargetChange(Change("Mount", "RightAscensionJ2000", 5.5)).Should().BeFalse("a slew does not change it");
            MoonSeparationSymbol.IsTargetChange(Change("NINA", "MoonAltitude", 12.0)).Should().BeFalse();
            MoonSeparationSymbol.IsTargetChange(Change("SequencerPlus", "MoonSeparation", 40.0)).Should().BeFalse();
        }

        [Test]
        public void TargetChange_RepublishesAtOnce_AndStopRemovesIt() {
            MoonSeparationSymbol.Separation = StandIn;
            var values = new Dictionary<string, object?> { ["NINA_TargetRAJ2000"] = null, ["NINA_TargetDecJ2000"] = null };
            var broker = Broker(values);
            var published = new List<object?>();
            var provider = new Mock<ISymbolProvider>();
            provider.Setup(p => p.AddOrUpdateSymbol("MoonSeparation", It.IsAny<object>())).Callback<string, object>((_, value) => published.Add(value));

            MoonSeparationSymbol.Start(broker.Object, provider.Object, () => Observer, watch: false);
            published.Should().Equal(new object?[] { null }, "no target container runs yet");

            values["NINA_TargetRAJ2000"] = 5.5;
            values["NINA_TargetDecJ2000"] = 22.0;
            broker.Raise(b => b.SymbolUpdated += null, broker.Object, Change("NINA", "TargetDecJ2000", 22.0));
            published.Should().Equal(new object?[] { null, 77.0 });

            broker.Raise(b => b.SymbolUpdated += null, broker.Object, Change("Mount", "Altitude", 50.0));
            published.Should().HaveCount(2, "only NINA's target values trigger a refresh");

            values["NINA_TargetRAJ2000"] = null;
            broker.Raise(b => b.SymbolUpdated += null, broker.Object, Change("NINA", "TargetRAJ2000", null));
            published.Should().Equal(new object?[] { null, 77.0, null }, "the target container ended");

            MoonSeparationSymbol.Stop();
            provider.Verify(p => p.RemoveSymbol("MoonSeparation"), Times.Once);
            broker.Raise(b => b.SymbolUpdated += null, broker.Object, Change("NINA", "TargetRAJ2000", 5.5));
            published.Should().HaveCount(3, "a stopped symbol no longer listens");
        }

        [Test]
        public void ObserverOf_TakesTheProfilesPlace() {
            var profile = new Mock<IProfileService> { DefaultValue = DefaultValue.Mock };
            profile.Setup(p => p.ActiveProfile.AstrometrySettings.Latitude).Returns(46.5);
            profile.Setup(p => p.ActiveProfile.AstrometrySettings.Longitude).Returns(6.6);
            profile.Setup(p => p.ActiveProfile.AstrometrySettings.Elevation).Returns(500);

            ObserverInfo observer = MoonSeparationSymbol.ObserverOf(profile.Object);

            observer.Latitude.Should().Be(46.5);
            observer.Longitude.Should().Be(6.6);
            observer.Elevation.Should().Be(500);
            MoonSeparationSymbol.ObserverOf(null!).Should().BeNull();
        }

        // ── Uses outside a target container ──────────────────────────

        private static Annotation Note(string name, string text) => new Annotation { Name = name, Text = text };

        private static (SequenceRootContainer Root, DeepSkyObjectContainer Target) Sequence(params ISequenceItem[] outside) {
            var factory = new MockingSequencerFactory();
            var root = new SequenceRootContainer { Name = "Night" };
            var set = new SequentialContainer { Name = "Start" };
            foreach (var item in outside) { set.Add(item); }
            root.Add(set);
            DeepSkyObjectContainer target = factory.GetContainer<DeepSkyObjectContainer>();
            target.Name = "M31";
            root.Add(target);
            return (root, target);
        }

        [Test]
        public void UsesOutsideATargetContainer_AreFound_ByInstruction() {
            var (root, target) = Sequence(Note("Before", "Moon at {MoonSeparation}"), Note("Plain", "no value here"));
            target.Add(Note("Inside", "Moon at {MoonSeparation}"));

            MoonSeparationSymbol.FindUsesOutsideTargets(new object[] { root }).Select(e => e.Name).Should().Equal("Before");
        }

        [Test]
        public void UsesInASequencerPlusIfContainerOutsideATarget_AreFound() {
            // Sequencer+'s If container passes its parent's target on, but is no target container.
            var ifContainer = new IfContainer { Name = "If" };
            ifContainer.Add(Note("In If", "{MoonSeparation}"));
            var (root, target) = Sequence(ifContainer);
            var inTarget = new IfContainer { Name = "If in target" };
            inTarget.Add(Note("In If in target", "{MoonSeparation}"));
            target.Add(inTarget);

            MoonSeparationSymbol.FindUsesOutsideTargets(new object[] { root }).Select(e => e.Name).Should().Equal("In If");
        }

        [Test]
        public void UsesInsideTargetContainersOnly_AreNotFound() {
            var (root, target) = Sequence(Note("Plain", "Moon separation is fine"));
            target.Add(Note("Inside", "{SequencerPlus.MoonSeparation} {MoonSeparation}"));

            MoonSeparationSymbol.FindUsesOutsideTargets(new object[] { root }).Should().BeEmpty();
        }

        [Test]
        public void CheckUses_WarnsOncePerInstruction_AndAgainWhenItComesBack() {
            var warnings = new List<string>();
            Action<string> savedWarn = MoonSeparationSymbol.Warn;
            MoonSeparationSymbol.Warn = warnings.Add;
            MoonSeparationSymbol.ResetWarnings();
            try {
                Annotation before = Note("Before", "Moon at {MoonSeparation}");
                var (root, _) = Sequence(before);
                var start = (SequentialContainer)root.Items[0];

                MoonSeparationSymbol.CheckUses(root);
                MoonSeparationSymbol.CheckUses(root);
                warnings.Should().ContainSingle().Which.Should()
                    .StartWith("The sequence 'Night' uses MoonSeparation outside a target container, in 'Before'.")
                    .And.Contain("Move it into a target container.");

                // Deleted and made again: a new instruction, warned about again.
                start.Remove(before);
                MoonSeparationSymbol.CheckUses(root);
                start.Add(Note("Again", "{MoonSeparation}"));
                MoonSeparationSymbol.CheckUses(root);
                warnings.Should().HaveCount(2);
                warnings[1].Should().Contain("in 'Again'.");

                // Edited away and back: forgotten, then warned about again.
                var again = (Annotation)start.Items[0];
                again.Text = "nothing";
                MoonSeparationSymbol.CheckUses(root);
                again.Text = "{MoonSeparation}";
                MoonSeparationSymbol.CheckUses(root);
                warnings.Should().HaveCount(3);

                // A second instruction: only it is named.
                start.Add(Note("Second", "{MoonSeparation}"));
                MoonSeparationSymbol.CheckUses(root);
                warnings.Should().HaveCount(4);
                warnings[3].Should().Contain("in 'Second'.").And.NotContain("'Again'");
            } finally {
                MoonSeparationSymbol.Warn = savedWarn;
                MoonSeparationSymbol.ResetWarnings();
            }
        }

        // ── Through NINA's own symbol broker (native) ────────────────

        // As a target container sets and clears its target (DeepSkyObjectContainer.Execute).
        [Test]
        public void ThroughNinasSymbolBroker_FollowsTheRunningTarget() {
            RequireNativeAstrometry();
            PropertyInfo instance = typeof(SymbolBroker).GetProperty("Instance", BindingFlags.Static | BindingFlags.NonPublic)!;
            instance.Should().NotBeNull("NINA's SymbolBroker keeps the last one made in Instance, which new expressions use");
            object? savedInstance = instance.GetValue(null);
            var profile = new Mock<IProfileService> { DefaultValue = DefaultValue.Mock };
            profile.Setup(p => p.ActiveProfile.FilterWheelSettings.FilterWheelFilters).Returns(new ObserveAllCollection<FilterInfo>());
            SymbolBroker broker = new SymbolBroker(profile.Object, new Mock<ISwitchMediator>().Object, new Mock<IWeatherDataMediator>().Object,
                new Mock<ICameraMediator>().Object, new Mock<IDomeMediator>().Object, new Mock<IFlatDeviceMediator>().Object,
                new Mock<IFilterWheelMediator>().Object, new Mock<IRotatorMediator>().Object, new Mock<ISafetyMonitorMediator>().Object,
                new Mock<IFocuserMediator>().Object, new Mock<ITelescopeMediator>().Object, new Mock<IGuiderMediator>().Object,
                new Mock<IImagingMediator>().Object);
            try {
                ISymbolProvider plus = broker.RegisterSymbolProvider(SequencerPlusPlugin.SymbolProviderName);
                ISymbolProvider nina = broker.GetInternalProvider("NINA");
                Coordinates target = NearTheMoon(25);
                MoonSeparationSymbol.Start(broker, plus, () => Observer, watch: false);

                // Read by its plain name, as expressions write it: NINA has no MoonSeparation of its own.
                broker.TryGetValue("MoonSeparation", out object? before).Should().BeTrue();
                before.Should().BeNull();

                broker.AddOrUpdateSymbol(nina, "TargetName", "Near the Moon");
                broker.AddOrUpdateSymbol(nina, "TargetRAJ2000", target.RA);
                broker.AddOrUpdateSymbol(nina, "TargetDecJ2000", target.Dec);

                broker.TryGetValue("MoonSeparation", out object? running).Should().BeTrue();
                running.Should().BeOfType<double>().Which.Should().BeApproximately(25, 0.001);

                broker.AddOrUpdateSymbol(nina, "TargetRAJ2000", null);
                broker.AddOrUpdateSymbol(nina, "TargetDecJ2000", null);
                broker.TryGetValue("MoonSeparation", out object? after).Should().BeTrue();
                after.Should().BeNull();

                MoonSeparationSymbol.Stop();
                broker.TryGetValue("MoonSeparation", out _).Should().BeFalse();
            } finally {
                MoonSeparationSymbol.Stop();
                (typeof(SymbolBroker).GetField("_conditionWatchdog", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(broker) as ConditionWatchdog)?.Cancel();
                broker.Dispose();
                instance.SetValue(null, savedInstance);
            }
        }
    }
}
