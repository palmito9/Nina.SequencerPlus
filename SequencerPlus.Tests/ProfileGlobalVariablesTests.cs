using FluentAssertions;
using NUnit.Framework;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Profile Global Variables are published to NINA's expressions as numbers when their value reads as a number.
    [TestFixture]
    public class ProfileGlobalVariableValueTests {

        [TestCase("100", 100.0)]
        [TestCase("2.5", 2.5)]
        [TestCase("-3", -3.0)]
        [TestCase(" 42 ", 42.0)]
        [TestCase("1e3", 1000.0)]
        public void ANumber_IsPublishedAsANumber(string value, double expected) {
            SequencerPlusPlugin.SymbolValue(value).Should().Be(expected);
        }

        // A comma is never a decimal separator here, whatever the system culture; NaN and Infinity stay text.
        [TestCase("M42")]
        [TestCase("1,5")]
        [TestCase("NaN")]
        [TestCase("Infinity")]
        [TestCase("")]
        public void AnythingElse_IsPublishedAsText(string value) {
            SequencerPlusPlugin.SymbolValue(value).Should().Be(value);
        }

        [Test]
        public void NoValue_IsPublishedAsEmptyText() {
            SequencerPlusPlugin.SymbolValue(null!).Should().Be(string.Empty);
        }
    }

    // v3's 10 Global Constants become a profile's Profile Global Variables: "All Profiles" slots from the shared .NET
    // settings, the others from the profile, falling back to the shared value as v3's getters did.
    [TestFixture]
    public class V3GlobalConstantsMigrationTests {

        private Dictionary<string, object> shared = null!;
        private Dictionary<string, string> profile = null!;

        [SetUp]
        public void SetUp() {
            shared = new Dictionary<string, object>();
            profile = new Dictionary<string, string>();
        }

        // The settings' defaults: Name<n> and Value<n> empty, All<n> True.
        private object Shared(string key) => shared.TryGetValue(key, out var v) ? v : key.StartsWith("All") ? true : string.Empty;

        private string Profile(string key, string defaultValue) => profile.TryGetValue(key, out var v) ? v : defaultValue;

        private (IList<ProfileVariable> Imported, IList<string> Skipped) Import(params ProfileVariable[] existing) =>
            V3GlobalConstantsMigration.Import(Shared, Profile, existing);

        [Test]
        public void AllProfilesConstants_BecomeProfileVariablesInSlotOrder() {
            shared["Name1"] = "BROADBAND_GAIN"; shared["Value1"] = "0";
            shared["Name2"] = "NARROWBAND_GAIN"; shared["Value2"] = "100";
            shared["Name3"] = "BROADBAND_OFFSET"; shared["Value3"] = "50";
            shared["Name4"] = "NARROWBAND_OFFSET"; shared["Value4"] = "50";

            var (imported, skipped) = Import();

            imported.Select(v => v.Name + "=" + v.Value).Should().Equal("BROADBAND_GAIN=0", "NARROWBAND_GAIN=100", "BROADBAND_OFFSET=50", "NARROWBAND_OFFSET=50");
            skipped.Should().BeEmpty();
        }

        [Test]
        public void APerProfileSlot_ComesFromTheProfile() {
            shared["All2"] = false;
            shared["Name2"] = "SHARED_NAME"; shared["Value2"] = "1";
            profile["Name2"] = "LOCAL_GAIN"; profile["Value2"] = "120";

            Import().Imported.Select(v => v.Name + "=" + v.Value).Should().Equal("LOCAL_GAIN=120");
        }

        [Test]
        public void APerProfileSlot_WithNothingInTheProfile_FallsBackToTheSharedValues() {
            shared["All3"] = false;
            shared["Name3"] = "X"; shared["Value3"] = "5";

            Import().Imported.Select(v => v.Name + "=" + v.Value).Should().Equal("X=5");
        }

        [Test]
        public void EmptySlots_AreIgnored() {
            var (imported, skipped) = Import();

            imported.Should().BeEmpty();
            skipped.Should().BeEmpty();
        }

        [Test]
        public void AnInvalidName_IsSkippedAndReported() {
            shared["Name1"] = "My Gain"; shared["Value1"] = "100";
            shared["Name2"] = "OK_NAME"; shared["Value2"] = "1";

            var (imported, skipped) = Import();

            imported.Select(v => v.Name).Should().Equal("OK_NAME");
            skipped.Should().Equal("My Gain");
        }

        [Test]
        public void ANameAlreadyDefined_IsNotImportedAgain() {
            shared["Name1"] = "GAIN"; shared["Value1"] = "100";

            var (imported, skipped) = Import(new ProfileVariable { Name = "GAIN", Value = "200" });

            imported.Should().BeEmpty();
            skipped.Should().Equal("GAIN");
        }

        [Test]
        public void AllTenSlotsAreRead_AndNamesAreTrimmed() {
            for (int n = 1; n <= 10; n++) {
                shared["Name" + n] = " C" + n + " ";
                shared["Value" + n] = n.ToString();
            }

            Import().Imported.Select(v => v.Name).Should().Equal("C1", "C2", "C3", "C4", "C5", "C6", "C7", "C8", "C9", "C10");
        }
    }
}
