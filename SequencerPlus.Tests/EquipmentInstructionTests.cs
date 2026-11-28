using FluentAssertions;
using Moq;
using NINA.Core.Model;
using NINA.Equipment.Equipment.MySafetyMonitor;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.Mediator;
using NUnit.Framework;
using System.Collections.Generic;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ──────────────────────────────────────────────────────────────
    // GSSend (Send via Ground Station)
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class GSSendTests {

        [Test]
        public void Constructor_DoesNotThrow() {
            FluentActions.Invoking(() => new GSSend()).Should().NotThrow();
        }

        [Test]
        public void Constructor_ConditionIsNotNull() {
            new GSSend().Condition.Should().NotBeNull();
        }

        [Test]
        public void Constructor_InstructionsIsNotNull() {
            new GSSend().Instructions.Should().NotBeNull();
        }

        [Test]
        public void Constructor_DropIntoIfCommandIsNotNull() {
            new GSSend().DropIntoIfCommand.Should().NotBeNull();
        }

        [Test]
        public void Clone_ReturnsGSSendInstance() {
            new GSSend().Clone().Should().BeOfType<GSSend>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = new GSSend();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void ProcessedScript_ReturnsNull_WhenInputIsNull() {
            new GSSend().ProcessedScript(null!).Should().BeNull();
        }

        [Test]
        public void ProcessedScript_ReturnsInputUnchanged_WhenNoExpressionPlaceholders() {
            new GSSend().ProcessedScript("plain text").Should().Be("plain text");
        }
    }

    // ──────────────────────────────────────────────────────────────
    // GNSSend (Send via GNS)
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class GNSSendTests {

        [Test]
        public void Constructor_DoesNotThrow() {
            FluentActions.Invoking(() => new GNSSend()).Should().NotThrow();
        }

        [Test]
        public void Constructor_ConditionIsNotNull() {
            new GNSSend().Condition.Should().NotBeNull();
        }

        [Test]
        public void Constructor_InstructionsIsNotNull() {
            new GNSSend().Instructions.Should().NotBeNull();
        }

        [Test]
        public void Constructor_DropIntoIfCommandIsNotNull() {
            new GNSSend().DropIntoIfCommand.Should().NotBeNull();
        }

        [Test]
        public void Clone_ReturnsGNSSendInstance() {
            new GNSSend().Clone().Should().BeOfType<GNSSend>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = new GNSSend();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void ProcessedScript_ReturnsNull_WhenInputIsNull() {
            new GNSSend().ProcessedScript(null!).Should().BeNull();
        }

        [Test]
        public void ProcessedScript_ReturnsInputUnchanged_WhenNoExpressionPlaceholders() {
            new GNSSend().ProcessedScript("hello world").Should().Be("hello world");
        }
    }

    // ──────────────────────────────────────────────────────────────
    // SPLogger (static utility)
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class SPLoggerTests {

        [SetUp]
        public void SetUp() {
            // Reset to known state
            SPLogger.LogLevel = SPLogger.Level.INFO;
        }

        [Test]
        public void Level_HasInfoDebugError() {
            // Sanity check that enum members exist
            System.Enum.IsDefined(typeof(SPLogger.Level), SPLogger.Level.INFO).Should().BeTrue();
            System.Enum.IsDefined(typeof(SPLogger.Level), SPLogger.Level.DEBUG).Should().BeTrue();
            System.Enum.IsDefined(typeof(SPLogger.Level), SPLogger.Level.ERROR).Should().BeTrue();
        }

        [Test]
        public void LogLevel_DefaultIsInfo() {
            SPLogger.LogLevel.Should().Be(SPLogger.Level.INFO);
        }

        [Test]
        public void LogLevel_Setter() {
            SPLogger.LogLevel = SPLogger.Level.DEBUG;
            SPLogger.LogLevel.Should().Be(SPLogger.Level.DEBUG);
        }

        [Test]
        public void Debug_DoesNotThrow() {
            FluentActions.Invoking(() => SPLogger.Debug("test message")).Should().NotThrow();
        }

        [Test]
        public void Warn_DoesNotThrow() {
            FluentActions.Invoking(() => SPLogger.Warn("test message")).Should().NotThrow();
        }

        [Test]
        public void Error_DoesNotThrow() {
            FluentActions.Invoking(() => SPLogger.Error("test message")).Should().NotThrow();
        }
    }

    // ──────────────────────────────────────────────────────────────
    // FlipRotator
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class FlipRotatorTests {

        private Mock<IRotatorMediator> _rotatorMock = null!;

        [SetUp]
        public void SetUp() {
            _rotatorMock = new Mock<IRotatorMediator>();
        }

        private FlipRotator Create() => new FlipRotator(_rotatorMock.Object);

        [Test]
        public void Constructor_DoesNotThrow() {
            FluentActions.Invoking(Create).Should().NotThrow();
        }

        [Test]
        public void Constructor_IssuesIsEmpty() {
            Create().Issues.Should().BeEmpty();
        }

        [Test]
        public void Clone_ReturnsFlipRotatorInstance() {
            Create().Clone().Should().BeOfType<FlipRotator>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = Create();
            sut.Clone().Should().NotBeSameAs(sut);
        }
    }

    // ──────────────────────────────────────────────────────────────
    // RotateImage (DIYMFRotateImage)
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class RotateImageTests {

        private Mock<IImagingMediator> _imagingMock = null!;

        [SetUp]
        public void SetUp() {
            _imagingMock = new Mock<IImagingMediator>();
        }

        private RotateImage Create() => new RotateImage(_imagingMock.Object);

        [Test]
        public void Constructor_DoesNotThrow() {
            FluentActions.Invoking(Create).Should().NotThrow();
        }

        [Test]
        public void Constructor_IssuesIsEmpty() {
            Create().Issues.Should().BeEmpty();
        }

        [Test]
        public void Clone_ReturnsRotateImageInstance() {
            Create().Clone().Should().BeOfType<RotateImage>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = Create();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void ToString_ContainsRotateImage() {
            Create().ToString().Should().Contain("RotateImage");
        }
    }

    // ──────────────────────────────────────────────────────────────
    // DoFlip
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class DoFlipTests {

        private Mock<ITelescopeMediator> _telescopeMock = null!;
        private Mock<IDomeMediator>      _domeMock      = null!;
        private Mock<IDomeFollower>      _domeFollower  = null!;

        [SetUp]
        public void SetUp() {
            _telescopeMock = new Mock<ITelescopeMediator>();
            _domeMock      = new Mock<IDomeMediator>();
            _domeFollower  = new Mock<IDomeFollower>();
        }

        private DoFlip Create() =>
            new DoFlip(_telescopeMock.Object, _domeMock.Object, _domeFollower.Object);

        [Test]
        public void Constructor_DoesNotThrow() {
            FluentActions.Invoking(Create).Should().NotThrow();
        }

        [Test]
        public void Constructor_IssuesIsEmpty() {
            Create().Issues.Should().BeEmpty();
        }

        [Test]
        public void Clone_ReturnsDoFlipInstance() {
            Create().Clone().Should().BeOfType<DoFlip>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = Create();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void Clone_PreservesFlipStatus() {
            var sut = Create();
            sut.FlipStatus = "ready";
            var clone = (DoFlip)sut.Clone();
            clone.FlipStatus.Should().Be("ready");
        }
    }

    // ──────────────────────────────────────────────────────────────
    // PassMeridian
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class PassMeridianTests {

        private Mock<ITelescopeMediator> _telescopeMock = null!;
        private Mock<IProfileService>    _profileMock   = null!;

        [SetUp]
        public void SetUp() {
            _telescopeMock = new Mock<ITelescopeMediator>();
            _profileMock   = new Mock<IProfileService>();
        }

        private PassMeridian Create() =>
            new PassMeridian(_telescopeMock.Object, _profileMock.Object);

        [Test]
        public void Constructor_DoesNotThrow() {
            FluentActions.Invoking(Create).Should().NotThrow();
        }

        [Test]
        public void Constructor_FlipStatusIsWaiting() {
            Create().FlipStatus.Should().Contain("Waiting");
        }

        [Test]
        public void Clone_ReturnsPassMeridianInstance() {
            Create().Clone().Should().BeOfType<PassMeridian>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = Create();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void Clone_PreservesFlipStatus() {
            var sut = Create();
            sut.FlipStatus = "custom";
            var clone = (PassMeridian)sut.Clone();
            clone.FlipStatus.Should().Be("custom");
        }
    }

    // ──────────────────────────────────────────────────────────────
    // SwitchFilter (deprecated shell in v4 — NINA's native SwitchFilter
    // takes over via the v4 sequence upgrader)
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class SwitchFilterTests {

        private static SwitchFilter Create() => new SwitchFilter();

        [Test]
        public void Constructor_DoesNotThrow() {
            FluentActions.Invoking(() => Create()).Should().NotThrow();
        }

        [Test]
        public void Constructor_FilterExprDefaultsToCurrent() {
            Create().FilterExpr.Should().Be("(Current)");
        }

        [Test]
        public void Constructor_FilterDefaultsToMinusOne() {
            Create().Filter.Should().Be(-1);
        }

        [Test]
        public void Clone_PreservesFilterExpr() {
            var sut = Create();
            sut.FilterExpr = "Ha";
            var clone = (SwitchFilter)sut.Clone();
            clone.FilterExpr.Should().Be("Ha");
        }

        [Test]
        public void Execute_ThrowsSequenceItemSkipped() {
            FluentActions.Invoking(() => Create().Execute(null, default).GetAwaiter().GetResult())
                .Should().Throw<SequenceItemSkippedException>();
        }
    }

    // ──────────────────────────────────────────────────────────────
    // WhenUnsafe — basic construction (re-entry behaviour tested
    // separately in WhenUnsafeReEntryTests.cs)
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class WhenUnsafeBasicTests {

        private Mock<ISafetyMonitorMediator>     _safetyMock    = null!;
        private Mock<ISequenceMediator>           _seqMock       = null!;
        private Mock<IApplicationStatusMediator>  _appStatusMock = null!;
        private Mock<ISwitchMediator>             _switchMock    = null!;
        private Mock<IWeatherDataMediator>        _weatherMock   = null!;
        private Mock<ICameraMediator>             _cameraMock    = null!;
        private Mock<ITelescopeMediator>          _telescopeMock = null!;

        [SetUp]
        public void SetUp() {
            _safetyMock    = new Mock<ISafetyMonitorMediator>();
            _seqMock       = new Mock<ISequenceMediator>();
            _appStatusMock = new Mock<IApplicationStatusMediator>();
            _switchMock    = new Mock<ISwitchMediator>();
            _weatherMock   = new Mock<IWeatherDataMediator>();
            _cameraMock    = new Mock<ICameraMediator>();
            _telescopeMock = new Mock<ITelescopeMediator>();
            _safetyMock.Setup(m => m.GetInfo()).Returns(new SafetyMonitorInfo());
        }

        private WhenUnsafe Create() =>
            new WhenUnsafe(_safetyMock.Object, _seqMock.Object, _appStatusMock.Object,
                _switchMock.Object, _weatherMock.Object, _cameraMock.Object, _telescopeMock.Object);

        [Test]
        public void Constructor_DoesNotThrow() {
            FluentActions.Invoking(Create).Should().NotThrow();
        }

        [Test]
        public void Constructor_InstructionsIsNotNull() {
            Create().Instructions.Should().NotBeNull();
        }

        [Test]
        public void Interrupt_DefaultIsTrue() {
            Create().Interrupt.Should().BeTrue();
        }

        [Test]
        public void Clone_ReturnsWhenUnsafeInstance() {
            Create().Clone().Should().BeOfType<WhenUnsafe>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = Create();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void ToString_ContainsWhenUnsafe() {
            Create().ToString().Should().Contain("WhenUnsafe");
        }
    }
}
