using FluentAssertions;
using NINA.Astrometry;
using NUnit.Framework;

namespace NINA.Plugin.SequencerPlus.Tests {

    // MoonSeparation is the angular distance between the target and the Moon, in degrees.
    [TestFixture]
    public class MoonSeparationTests {

        private static Coordinates J2000(double raHours, double decDegrees) {
            return new Coordinates(raHours, decDegrees, Epoch.J2000, Coordinates.RAType.Hours);
        }

        private static double Hours(int h, int m, double s) => h + m / 60.0 + s / 3600.0;

        private static double Degrees(int d, int m, double s) => d + m / 60.0 + s / 3600.0;

        [Test]
        public void VegaToAltair() {
            var vega = J2000(Hours(18, 36, 56.33635), Degrees(38, 47, 1.2802));
            var altair = J2000(Hours(19, 50, 46.99855), Degrees(8, 52, 5.9563));

            Symbol.AngularSeparation(vega, altair).Should().BeApproximately(34.195184, 1e-5);
            Symbol.AngularSeparation(altair, vega).Should().BeApproximately(34.195184, 1e-5);
        }

        [Test]
        public void QuarterOfTheEquator() {
            Symbol.AngularSeparation(J2000(0, 0), J2000(6, 0)).Should().BeApproximately(90, 1e-9);
        }

        [Test]
        public void PoleToEquator() {
            Symbol.AngularSeparation(J2000(3, 90), J2000(17, 0)).Should().BeApproximately(90, 1e-9);
        }

        [Test]
        public void AcrossZeroHours() {
            Symbol.AngularSeparation(J2000(23.9, 0), J2000(0.1, 0)).Should().BeApproximately(3, 1e-9);
        }

        [Test]
        public void SamePosition() {
            Symbol.AngularSeparation(J2000(5.5, -20), J2000(5.5, -20)).Should().BeApproximately(0, 1e-6);
        }
    }
}
