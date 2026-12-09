using FluentAssertions;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Reflection;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Sequencer+ 3's roof names keep their names. While Sequencer Powerups is installed, which defines them too, the
    // upgrader writes them with the SequencerPlus_ prefix and shows the warning on the names both plugins define, once.
    [TestFixture]
    public class RoofNameUpgradeTests {

        private Func<bool> savedInstalled = null!;
        private Action<string> savedWarn = null!;
        private readonly List<string> warnings = new List<string>();
        private bool powerupsInstalled;

        [SetUp]
        public void SetUp() {
            savedInstalled = PowerupsOverlap.PowerupsInstalled;
            savedWarn = PowerupsOverlap.Warn;
            PowerupsOverlap.PowerupsInstalled = () => powerupsInstalled;
            PowerupsOverlap.Warn = warnings.Add;
            warnings.Clear();
            PowerupsOverlap.Reset();
        }

        [TearDown]
        public void TearDown() {
            PowerupsOverlap.PowerupsInstalled = savedInstalled;
            PowerupsOverlap.Warn = savedWarn;
            PowerupsOverlap.Reset();
        }

        private static string UpdateSymbols(string input) =>
            (string)typeof(SequencerPlusUpgrader).GetMethod("UpdateSymbols", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, new object[] { input })!;

        [Test]
        public void WithoutPowerups_RoofNamesKeepTheirNames_AndNothingWarns() {
            powerupsInstalled = false;

            UpdateSymbols("RoofStatus == RoofOpen || RoofStatus == RoofNotOpen || RoofStatus == RoofCannotOpenOrRead")
                .Should().Be("RoofStatus == RoofOpen || RoofStatus == RoofNotOpen || RoofStatus == RoofCannotOpenOrRead");
            warnings.Should().BeEmpty();
        }

        [Test]
        public void WithPowerups_RoofNamesTakeThePrefix_AndOneWarningSaysSo() {
            powerupsInstalled = true;

            UpdateSymbols("RoofStatus == RoofOpen || RoofStatus == RoofNotOpen || RoofStatus == RoofCannotOpenOrRead")
                .Should().Be("SequencerPlus_RoofStatus == SequencerPlus_RoofOpen || SequencerPlus_RoofStatus == SequencerPlus_RoofNotOpen"
                    + " || SequencerPlus_RoofStatus == SequencerPlus_RoofCannotOpenOrRead");
            UpdateSymbols("RoofStatus != RoofOpen").Should().Be("SequencerPlus_RoofStatus != SequencerPlus_RoofOpen");

            warnings.Should().ContainSingle().Which.Should().StartWith("Sequencer Powerups is installed").And.Contain("RoofStatus, RoofOpen, RoofNotOpen and RoofCannotOpenOrRead");
        }

        [Test]
        public void WithPowerups_OtherNamesDoNotWarn() {
            powerupsInstalled = true;

            UpdateSymbols("TIME + 1").Should().Be("NINA_Uptime + 1");
            UpdateSymbols("SequencerPlus_RoofStatus").Should().Be("SequencerPlus_RoofStatus");
            warnings.Should().BeEmpty();
        }

        [Test]
        public void PlainRoofNames_AreFoundLikeTheSharedFunctions() {
            // What the per-sequence warning and the validation issue look for.
            ExpressionHelper.FindPowerupsSharedFunctions("RoofStatus == RoofOpen && format(1, 'F0') == '1' && SequencerPlus.RoofNotOpen == 0 && RoofStatusX == 1")
                .Should().Equal("format", "RoofStatus", "RoofOpen");
        }

        [Test]
        public void PowerupsInstalledLater_IsSeenByTheNextFile() {
            powerupsInstalled = false;
            UpdateSymbols("RoofStatus").Should().Be("RoofStatus");

            powerupsInstalled = true;
            UpdateSymbols("RoofStatus").Should().Be("SequencerPlus_RoofStatus");
        }
    }
}
