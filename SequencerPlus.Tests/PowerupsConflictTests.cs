using FluentAssertions;
using NUnit.Framework;

namespace NINA.Plugin.SequencerPlus.Tests {

    [TestFixture]
    public class PowerupsConflictTests {

        [TestCase("array_length('Temps') > 3", "array_length")]
        [TestCase("array_sum ('Temps')", "array_sum")]
        [TestCase("1 + array_average(\"x\")", "array_average")]
        public void SharedFunction_IsDetected(string definition, string function) {
            ExpressionHelper.FindPowerupsSharedFunctions(definition).Should().Equal(function);
        }

        [Test]
        public void SeveralSharedFunctions_AreEachReportedOnce() {
            ExpressionHelper.FindPowerupsSharedFunctions("array_sum('a') / array_length('a') + array_sum('b')")
                .Should().Equal("array_sum", "array_length");
        }

        [TestCase("SequencerPlus_array_length('Temps')")]
        [TestCase("my_array_length + 1")]
        [TestCase("array_lengthy('x')")]
        [TestCase("string_concat('a', 'b')")]
        [TestCase("")]
        [TestCase(null)]
        public void OtherUses_AreNotReported(string? definition) {
            ExpressionHelper.FindPowerupsSharedFunctions(definition!).Should().BeEmpty();
        }
    }
}
