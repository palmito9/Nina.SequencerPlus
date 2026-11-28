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
}
