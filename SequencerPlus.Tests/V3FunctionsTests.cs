using FluentAssertions;
using Moq;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Logic;
using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace NINA.Plugin.SequencerPlus.Tests {

    [TestFixture]
    public class V3FunctionsTests {

        private sealed class Args : ISymbolFunctionArguments {
            private readonly object[] values;

            public Args(params object[] values) {
                this.values = values;
            }

            public int Count => values.Length;

            public object Evaluate(int index) => values[index];
        }

        private readonly Dictionary<string, SymbolFunction> functions = new Dictionary<string, SymbolFunction>();
        private IProfileService savedProfileService = null!;
        private Func<DateTime, double, double> savedLocalSiderealTime = null!;

        [SetUp]
        public void SetUp() {
            functions.Clear();
            var provider = new Mock<ISymbolProvider>();
            provider.Setup(p => p.RegisterFunction(It.IsAny<SymbolFunction>()))
                .Callback<SymbolFunction>(f => functions.Add(f.Key, f));
            SequencerPlusPlugin.RegisterV3Functions(provider.Object);
            PluginGlobals.Arrays.Clear();
            savedProfileService = SequencerPlusPlugin.ProfileService;
            savedLocalSiderealTime = SequencerPlusPlugin.LocalSiderealTime;
        }

        [TearDown]
        public void TearDown() {
            PluginGlobals.Arrays.Clear();
            SequencerPlusPlugin.ProfileService = savedProfileService;
            SequencerPlusPlugin.LocalSiderealTime = savedLocalSiderealTime;
        }

        private object Call(string name, params object[] args) {
            var function = functions[name];
            var arguments = new Args(args);
            function.ValidateArgs(name, arguments);
            return function.Implementation(arguments);
        }

        [Test]
        public void RegistersTheEightV3Names_UnderTheSequencerPlusProvider() {
            functions.Keys.Should().BeEquivalentTo(
                "CtoF", "MStoMPH", "KPHtoMPH", "altitude", "length", "sumOfValues", "averageOfValues", "dateTime");
            functions.Values.Should().OnlyContain(f => f.Category == SequencerPlusPlugin.SymbolProviderName);
        }

        [TestCase(0.0, 32.0)]
        [TestCase(100.0, 212.0)]
        [TestCase(-40.0, -40.0)]
        public void CtoF_ConvertsCelsiusToFahrenheit(double celsius, double fahrenheit) {
            Convert.ToDouble(Call("CtoF", celsius)).Should().BeApproximately(fahrenheit, 1e-9);
        }

        [Test]
        public void MStoMPH_And_KPHtoMPH_UseV3sFactors() {
            Convert.ToDouble(Call("MStoMPH", 10.0)).Should().BeApproximately(22.37, 1e-9);
            Convert.ToDouble(Call("KPHtoMPH", 100)).Should().BeApproximately(62.1, 1e-9);
        }

        [Test]
        public void DateTime_ReturnsZero_WithOrWithoutArguments() {
            Call("dateTime").Should().Be(0);
            Call("dateTime", 5.0).Should().Be(0);
        }

        [Test]
        public void ArrayFunctions_ReadTheNamedArray() {
            var array = new PluginGlobals.Array { [1] = 2.0, [2] = 4.0, [3] = 9.0 };
            PluginGlobals.Arrays["Temps"] = array;

            Call("length", "Temps").Should().Be(3);
            Convert.ToDouble(Call("sumOfValues", "Temps")).Should().Be(15.0);
            Convert.ToDouble(Call("averageOfValues", "Temps")).Should().Be(5.0);
        }

        [Test]
        public void ArrayFunctions_ReturnMinusOne_ForAMissingArray() {
            Call("length", "Nope").Should().Be(-1);
            Call("sumOfValues", "Nope").Should().Be(-1);
            Call("averageOfValues", "Nope").Should().Be(-1);
        }

        [Test]
        public void Altitude_OfAnObjectOnTheMeridian_IsNinetyMinusTheZenithDistance() {
            const double latitude = 47.0;
            const double longitude = 8.0;
            var profileService = new Mock<IProfileService>();
            profileService.SetupGet(p => p.ActiveProfile.AstrometrySettings.Latitude).Returns(latitude);
            profileService.SetupGet(p => p.ActiveProfile.AstrometrySettings.Longitude).Returns(longitude);
            SequencerPlusPlugin.ProfileService = profileService.Object;
            var sidereal = new List<double>();
            SequencerPlusPlugin.LocalSiderealTime = (date, lon) => { sidereal.Add(lon); return 10.0; };

            Convert.ToDouble(Call("altitude", 10.0, 30.0)).Should().BeApproximately(90 - (latitude - 30.0), 1e-9);
            Convert.ToDouble(Call("altitude", 4.0, 30.0)).Should().BeApproximately(
                NINA.Astrometry.AstroUtil.GetAltitude(90.0, latitude, 30.0), 1e-9, "six hours east of the meridian");
            sidereal.Should().Equal(longitude, longitude);
        }

        [Test]
        public void WrongArgumentCount_IsRejected() {
            FluentActions.Invoking(() => Call("CtoF")).Should().Throw<ArgumentException>();
            FluentActions.Invoking(() => Call("altitude", 1.0)).Should().Throw<ArgumentException>();
        }
    }
}
