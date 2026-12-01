using FluentAssertions;
using NINA.Sequencer.Logic;
using System.Globalization;
using System.Reflection;

namespace NINA.Plugin.SequencerPlus.Tests {

    // format and string_concat turned numbers into text with the PC's culture. NINA reads text that looks like a number
    // back with the invariant culture, so on a comma-decimal Windows format(1.5, 'F2') ("1,50") and
    // string_concat('', 1.5) ("1,5") became 150 and 15. Both now write numbers with the invariant culture, as NINA does.
    [TestFixture]
    public class PowerupsFunctionCultureTests {

        private sealed class Args : ISymbolFunctionArguments {
            private readonly object[] values;

            public Args(params object[] values) {
                this.values = values;
            }

            public int Count => values.Length;

            public object Evaluate(int index) => values[index];
        }

        private CultureInfo saved = null!;

        [SetUp]
        public void SetUp() {
            saved = CultureInfo.CurrentCulture;
        }

        [TearDown]
        public void TearDown() {
            CultureInfo.CurrentCulture = saved;
        }

        private static object Call(string implementation, params object[] args) =>
            typeof(SequencerPlusPlugin).GetMethod(implementation, BindingFlags.NonPublic | BindingFlags.Static)!
                .Invoke(null, new object[] { new Args(args) })!;

        [TestCase("de-DE")]
        [TestCase("fr-FR")]
        [TestCase("en-US")]
        public void Format_WritesWithTheInvariantCulture(string culture) {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

            Call("FormatImpl", 1.5, "F2").Should().Be("1.50");
            Call("FormatImpl", 1.5, "0.00 mm").Should().Be("1.50 mm");
            Call("FormatImpl", 1234.5, "N2").Should().Be("1,234.50");
            Call("FormatImpl", 2, "D3").Should().Be("002");
            Call("FormatImpl", "1.5", "F2").Should().Be("1.50");
        }

        [TestCase("de-DE")]
        [TestCase("fr-FR")]
        [TestCase("en-US")]
        public void StringConcat_WritesNumbersWithTheInvariantCulture(string culture) {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

            Call("StringConcatImpl", "T=", 1.5).Should().Be("T=1.5");
            Call("StringConcatImpl", "", 1.5).Should().Be("1.5");
            Call("StringConcatImpl", "a", "b").Should().Be("ab");
        }
    }
}
