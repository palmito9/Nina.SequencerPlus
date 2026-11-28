using FluentAssertions;
using Moq;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.Mediator;
using NUnit.Framework;
using System.Collections.ObjectModel;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ──────────────────────────────────────────────────────────────
    // ResetSequence
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class ResetSequenceTests {

        [Test]
        public void Constructor_DoesNotThrow() {
            FluentActions.Invoking(() => new ResetSequence()).Should().NotThrow();
        }

        [Test]
        public void Clone_ReturnsResetSequenceInstance() {
            new ResetSequence().Clone().Should().BeOfType<ResetSequence>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = new ResetSequence();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void ToString_ContainsResetSequence() {
            new ResetSequence().ToString().Should().Contain("ResetSequence");
        }
    }

    // ──────────────────────────────────────────────────────────────
    // LoopTrigger (ISequenceCondition — similar to RelaxedLoop)
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class LoopTriggerTests {

        [Test]
        public void Constructor_TriggerRunnerIsNotNull() {
            new LoopTrigger().TriggerRunner.Should().NotBeNull();
        }

        [Test]
        public void Constructor_IssuesIsEmpty() {
            new LoopTrigger().Issues.Should().BeEmpty();
        }

        [Test]
        public void Constructor_DropIntoDIYTriggersCommandIsNotNull() {
            new LoopTrigger().DropIntoDIYTriggersCommand.Should().NotBeNull();
        }

        [Test]
        public void Clone_ReturnsLoopTriggerInstance() {
            new LoopTrigger().Clone().Should().BeOfType<LoopTrigger>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = new LoopTrigger();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void Clone_TriggerRunnerIsNewInstance() {
            var sut = new LoopTrigger();
            var clone = (LoopTrigger)sut.Clone();
            clone.TriggerRunner.Should().NotBeSameAs(sut.TriggerRunner);
        }

        [Test]
        public void Validate_ReturnsFalse_WhenNoConditions() {
            var sut = new LoopTrigger();
            sut.Validate().Should().BeFalse();
        }

        [Test]
        public void Validate_IssuesContainConditionMessage_WhenNoConditions() {
            var sut = new LoopTrigger();
            sut.Validate();
            sut.Issues.Should().Contain(s => s.Contains("Condition"));
        }

        [Test]
        public void ToString_ContainsLoopTrigger() {
            new LoopTrigger().ToString().Should().Contain("LoopTrigger");
        }

        [Test]
        public void Check_ReturnsFalse_WhenNoConditions() {
            new LoopTrigger().Check(null!, null!).Should().BeFalse();
        }
    }

    // ──────────────────────────────────────────────────────────────
    // DIYTrigger
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class DIYTriggerTests {

        [Test]
        public void Constructor_DoesNotThrow() {
            FluentActions.Invoking(() => new DIYTrigger()).Should().NotThrow();
        }

        [Test]
        public void Constructor_InFlightIsFalse() {
            new DIYTrigger().InFlight.Should().BeFalse();
        }

        [Test]
        public void Constructor_DropIntoDIYTriggersCommandIsNotNull() {
            new DIYTrigger().DropIntoDIYTriggersCommand.Should().NotBeNull();
        }

        [Test]
        public void Constructor_TriggerRunnerIsNotNull() {
            // TriggerRunner is inherited from SequenceTrigger base class
            new DIYTrigger().TriggerRunner.Should().NotBeNull();
        }

        [Test]
        public void Clone_ReturnsDIYTriggerInstance() {
            new DIYTrigger().Clone().Should().BeOfType<DIYTrigger>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = new DIYTrigger();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void Clone_TriggerRunnerIsNewInstance() {
            var sut = new DIYTrigger();
            var clone = (DIYTrigger)sut.Clone();
            clone.TriggerRunner.Should().NotBeSameAs(sut.TriggerRunner);
        }
    }

    // ──────────────────────────────────────────────────────────────
    // ForEachList (base of ForEachInArray)
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class ForEachListTests {

        [Test]
        public void Constructor_DoesNotThrow() {
            FluentActions.Invoking(() => new ForEachList()).Should().NotThrow();
        }

        [Test]
        public void Variable_DefaultIsEmpty() {
            // ForEachList initialises Variable to "" (not null)
            new ForEachList().Variable.Should().BeEmpty();
        }

        [Test]
        public void ListExpression_DefaultIsEmpty() {
            new ForEachList().ListExpression.Should().BeEmpty();
        }

        [Test]
        public void Variable_Setter() {
            var sut = new ForEachList();
            sut.Variable = "x";
            sut.Variable.Should().Be("x");
        }

        [Test]
        public void ListExpression_Setter() {
            var sut = new ForEachList();
            sut.ListExpression = "1,2,3";
            sut.ListExpression.Should().Be("1,2,3");
        }
    }

    // ──────────────────────────────────────────────────────────────
    // InitializeArray (v4: plain-string Identifier + ExpressionExpander)
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class InitializeArrayTests {

        [Test]
        public void Constructor_IdentifierIsEmpty() {
            new InitializeArray().Identifier.Should().BeEmpty();
        }

        [Test]
        public void Constructor_IssuesIsEmpty() {
            new InitializeArray().Issues.Should().BeEmpty();
        }

        [Test]
        public void Identifier_SetterRoundTrip() {
            var sut = new InitializeArray { Identifier = "myArray" };
            sut.Identifier.Should().Be("myArray");
        }

        [Test]
        public void Clone_ReturnsInitializeArrayInstance() {
            new InitializeArray().Clone().Should().BeOfType<InitializeArray>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = new InitializeArray();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void Clone_PreservesIdentifier() {
            var sut = new InitializeArray { Identifier = "preserved" };
            ((InitializeArray)sut.Clone()).Identifier.Should().Be("preserved");
        }

        [Test]
        public void ToString_ContainsInitializeArray() {
            new InitializeArray().ToString().Should().Contain("Initialize Array");
        }

        [Test]
        public void ValidSymbol_Pattern_AcceptsValidName() {
            System.Text.RegularExpressions.Regex.IsMatch("myArray", InitializeArray.VALID_SYMBOL).Should().BeTrue();
        }

        [Test]
        public void ValidSymbol_Pattern_RejectsLeadingDigit() {
            System.Text.RegularExpressions.Regex.IsMatch("1invalid", InitializeArray.VALID_SYMBOL).Should().BeFalse();
        }

        [Test]
        public void Validate_FailsForEmptyIdentifier() {
            var sut = new InitializeArray();
            sut.Validate().Should().BeFalse();
            sut.Issues.Should().Contain(s => s.Contains("name"));
        }

        [Test]
        public void Validate_FailsForInvalidName() {
            var sut = new InitializeArray { Identifier = "1bad" };
            sut.Validate().Should().BeFalse();
        }

        [Test]
        public void Validate_AcceptsValidName() {
            var sut = new InitializeArray { Identifier = "good_name" };
            sut.Validate().Should().BeTrue();
        }

        [Test]
        public void Validate_AcceptsPlaceholderName() {
            // Names containing {…} are runtime-expanded — skip the alphanumeric check
            var sut = new InitializeArray { Identifier = "prefix_{x}_suffix" };
            sut.Validate().Should().BeTrue();
        }
    }

    // ──────────────────────────────────────────────────────────────
    // PutArray
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class PutArrayTests {

        [Test]
        public void Constructor_IdentifierIsEmpty() {
            new PutArray().Identifier.Should().BeEmpty();
        }

        [Test]
        public void Constructor_IndexExpressionIsNotNull() {
            new PutArray().IndexExpression.Should().NotBeNull();
        }

        [Test]
        public void Constructor_ValueExpressionIsNotNull() {
            new PutArray().ValueExpression.Should().NotBeNull();
        }

        [Test]
        public void Constructor_IssuesIsEmpty() {
            new PutArray().Issues.Should().BeEmpty();
        }

        [Test]
        public void Identifier_SetterRoundTrip() {
            var sut = new PutArray { Identifier = "Foo" };
            sut.Identifier.Should().Be("Foo");
        }

        [Test]
        public void Clone_ReturnsPutArrayInstance() {
            new PutArray().Clone().Should().BeOfType<PutArray>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = new PutArray();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void Clone_PreservesIdentifier() {
            var sut = new PutArray { Identifier = "Bar" };
            var clone = (PutArray)sut.Clone();
            clone.Identifier.Should().Be("Bar");
        }

        [Test]
        public void ToString_ContainsPutArray() {
            new PutArray().ToString().Should().Contain("Put Array");
        }

        [Test]
        public void Validate_FailsForEmptyIdentifier() {
            new PutArray().Validate().Should().BeFalse();
        }

        [Test]
        public void Validate_AcceptsValidIdentifier() {
            new PutArray { Identifier = "MyArr" }.Validate().Should().BeTrue();
        }

        [Test]
        public void Validate_AcceptsPlaceholderIdentifier() {
            new PutArray { Identifier = "Prefix_{Counter}" }.Validate().Should().BeTrue();
        }
    }

    // ──────────────────────────────────────────────────────────────
    // GetArray
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class GetArrayTests {

        [Test]
        public void Constructor_IdentifierIsEmpty() {
            new GetArray().Identifier.Should().BeEmpty();
        }

        [Test]
        public void Constructor_IndexExpressionIsNotNull() {
            new GetArray().IndexExpression.Should().NotBeNull();
        }

        [Test]
        public void Constructor_ResultVariableIsEmpty() {
            new GetArray().ResultVariable.Should().BeEmpty();
        }

        [Test]
        public void Constructor_IssuesIsEmpty() {
            new GetArray().Issues.Should().BeEmpty();
        }

        [Test]
        public void Identifier_SetterRoundTrip() {
            var sut = new GetArray { Identifier = "Foo" };
            sut.Identifier.Should().Be("Foo");
        }

        [Test]
        public void ResultVariable_SetterRoundTrip() {
            var sut = new GetArray { ResultVariable = "myVar" };
            sut.ResultVariable.Should().Be("myVar");
        }

        [Test]
        public void Clone_ReturnsGetArrayInstance() {
            new GetArray().Clone().Should().BeOfType<GetArray>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = new GetArray();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void Clone_PreservesIdentifierAndResultVariable() {
            var sut = new GetArray { Identifier = "Arr", ResultVariable = "v" };
            var clone = (GetArray)sut.Clone();
            clone.Identifier.Should().Be("Arr");
            clone.ResultVariable.Should().Be("v");
        }

        [Test]
        public void ToString_ContainsGetArray() {
            new GetArray().ToString().Should().Contain("Get Array");
        }

        [Test]
        public void Validate_FailsForEmptyIdentifier() {
            new GetArray { ResultVariable = "v" }.Validate().Should().BeFalse();
        }

        [Test]
        public void Validate_FailsForEmptyResultVariable() {
            new GetArray { Identifier = "Foo" }.Validate().Should().BeFalse();
        }

        [Test]
        public void Validate_AcceptsValidNameAndVariable() {
            new GetArray { Identifier = "Foo", ResultVariable = "v" }.Validate().Should().BeTrue();
        }
    }

    // ──────────────────────────────────────────────────────────────
    // SafeTrigger
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class SafeTriggerTests {

        private Mock<ISafetyMonitorMediator> _safetyMock = null!;

        [SetUp]
        public void SetUp() {
            _safetyMock = new Mock<ISafetyMonitorMediator>();
            _safetyMock.Setup(m => m.GetInfo()).Returns(new NINA.Equipment.Equipment.MySafetyMonitor.SafetyMonitorInfo());
        }

        private SafeTrigger Create() => new SafeTrigger(_safetyMock.Object);

        [Test]
        public void Constructor_SafeTriggerCommandIsNotNull() {
            Create().SafeTriggerCommand.Should().NotBeNull();
        }

        [Test]
        public void Constructor_InFlightIsFalse() {
            Create().InFlight.Should().BeFalse();
        }

        [Test]
        public void Constructor_IssuesIsEmpty() {
            Create().Issues.Should().BeEmpty();
        }

        [Test]
        public void Clone_ReturnsSafeTriggerInstance() {
            Create().Clone().Should().BeOfType<SafeTrigger>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = Create();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void Clone_TriggerRunnerIsNewInstance() {
            var sut = Create();
            var clone = (SafeTrigger)sut.Clone();
            clone.TriggerRunner.Should().NotBeSameAs(sut.TriggerRunner);
        }

        [Test]
        public void Validate_ReturnsFalse_WhenNoTriggers() {
            var sut = Create();
            sut.Validate().Should().BeFalse();
        }

        [Test]
        public void Validate_IssuesContainNoTriggerMessage() {
            var sut = Create();
            sut.Validate();
            sut.Issues.Should().Contain(s => s.Contains("trigger") || s.Contains("Trigger"));
        }

        [Test]
        public void ShouldTrigger_ReturnsFalse_WhenNoInnerTrigger() {
            // SafetyMonitorInfo.IsSafe defaults to false → returns false before checking inner trigger
            Create().ShouldTrigger(null!, null!).Should().BeFalse();
        }

        [Test]
        public void ShouldTriggerAfter_ReturnsFalse_WhenNoInnerTrigger() {
            Create().ShouldTriggerAfter(null!, null!).Should().BeFalse();
        }
    }

    // ──────────────────────────────────────────────────────────────
    // OnceSafe
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class OnceSafeTests {

        private Mock<ISafetyMonitorMediator> _safetyMock = null!;

        [SetUp]
        public void SetUp() {
            _safetyMock = new Mock<ISafetyMonitorMediator>();
            _safetyMock.Setup(m => m.GetInfo()).Returns(new NINA.Equipment.Equipment.MySafetyMonitor.SafetyMonitorInfo());
        }

        private OnceSafe Create() => new OnceSafe(_safetyMock.Object);

        [Test]
        public void Constructor_InstructionsIsNotNull() {
            Create().Instructions.Should().NotBeNull();
        }

        [Test]
        public void Constructor_InstructionsHasTwoConditions() {
            // Constructor adds LoopCondition + SafetyMonitorCondition
            Create().Instructions.Conditions.Should().HaveCount(2);
        }

        [Test]
        public void Clone_ReturnsOnceSafeInstance() {
            Create().Clone().Should().BeOfType<OnceSafe>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = Create();
            sut.Clone().Should().NotBeSameAs(sut);
        }
    }

    // ──────────────────────────────────────────────────────────────
    // WhenSwitch (concrete subclass of abstract When)
    // Tests constructor with fully-mocked mediators
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class WhenSwitchTests {

        private Mock<ISafetyMonitorMediator>      _safetyMock    = null!;
        private Mock<ISequenceMediator>            _seqMock       = null!;
        private Mock<IApplicationStatusMediator>   _appStatusMock = null!;
        private Mock<ISwitchMediator>              _switchMock    = null!;
        private Mock<IWeatherDataMediator>         _weatherMock   = null!;
        private Mock<ICameraMediator>              _cameraMock    = null!;
        private Mock<ITelescopeMediator>           _telescopeMock = null!;

        [SetUp]
        public void SetUp() {
            _safetyMock    = new Mock<ISafetyMonitorMediator>();
            _seqMock       = new Mock<ISequenceMediator>();
            _appStatusMock = new Mock<IApplicationStatusMediator>();
            _switchMock    = new Mock<ISwitchMediator>();
            _weatherMock   = new Mock<IWeatherDataMediator>();
            _cameraMock    = new Mock<ICameraMediator>();
            _telescopeMock = new Mock<ITelescopeMediator>();
        }

        private WhenSwitch Create() =>
            new WhenSwitch(_safetyMock.Object, _seqMock.Object, _appStatusMock.Object,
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
        public void Constructor_PredicateExpressionIsNotNull() {
            Create().PredicateExpression.Should().NotBeNull();
        }

        [Test]
        public void Constructor_ConditionWatchdogIsNullUntilSequenceStarts() {
            // Watchdog is created lazily in SequenceBlockInitialize() (via
            // EnsureWatchdog) — eager construction during template load
            // triggered the NINA ObjectDisposedException flood.
            Create().ConditionWatchdog.Should().BeNull();
        }

        [Test]
        public void Interrupt_DefaultIsTrue() {
            Create().Interrupt.Should().BeTrue();
        }

        [Test]
        public void Clone_ReturnsWhenSwitchInstance() {
            Create().Clone().Should().BeOfType<WhenSwitch>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = Create();
            sut.Clone().Should().NotBeSameAs(sut);
        }
    }
}
