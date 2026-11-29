using FluentAssertions;
using Moq;
using NINA.Equipment.Equipment.MySafetyMonitor;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem.Expressions;
using NINA.WPF.Base.Interfaces.Mediator;
using NUnit.Framework;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // WhenUnsafe.CheckSafe — the SAFE override (also used by Once Safe).
    // As in v3, only an executed SAFE Variable with a valid value overrides
    // the safety monitor; an unexecuted one, or a value in error, leaves the
    // monitor reading in charge.
    // ----------------------------------------------------------
    [TestFixture]
    public class WhenUnsafeSafeOverrideTests {

        private Mock<ISafetyMonitorMediator>     _safetyMock    = null!;
        private Mock<ISequenceMediator>           _seqMock       = null!;
        private Mock<IApplicationStatusMediator>  _appStatusMock = null!;
        private Mock<ISwitchMediator>             _switchMock    = null!;
        private Mock<IWeatherDataMediator>        _weatherMock   = null!;
        private Mock<ICameraMediator>             _cameraMock    = null!;
        private Mock<ITelescopeMediator>          _telescopeMock = null!;

        [SetUp]
        public void SetUp() {
            WhenUnsafe.WasSafe = true;
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();

            _safetyMock    = new Mock<ISafetyMonitorMediator>();
            _seqMock       = new Mock<ISequenceMediator>();
            _appStatusMock = new Mock<IApplicationStatusMediator>();
            _switchMock    = new Mock<ISwitchMediator>();
            _weatherMock   = new Mock<IWeatherDataMediator>();
            _cameraMock    = new Mock<ICameraMediator>();
            _telescopeMock = new Mock<ITelescopeMediator>();
        }

        [TearDown]
        public void TearDown() {
            WhenUnsafe.WasSafe = true;
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        private void SetMonitor(bool connected, bool isSafe) {
            _safetyMock.Setup(m => m.GetInfo())
                .Returns(new SafetyMonitorInfo { Connected = connected, IsSafe = isSafe });
        }

        // A WhenUnsafe in an instruction set that is attached to a sequence root, so that a
        // SAFE Variable defined in that set is registered and found by CheckSafe.
        private WhenUnsafe CreateInScope(out SequentialContainer scope) {
            var root = new SequenceRootContainer();
            scope = new SequentialContainer();
            scope.AttachNewParent(root);
            var wbu = new WhenUnsafe(_safetyMock.Object, _seqMock.Object, _appStatusMock.Object,
                _switchMock.Object, _weatherMock.Object, _cameraMock.Object, _telescopeMock.Object);
            wbu.AttachNewParent(scope);
            return wbu;
        }

        [Test]
        public void ExecutedSafeOne_OverridesUnsafeMonitor() {
            SetMonitor(connected: true, isSafe: false);
            var wbu = CreateInScope(out var scope);
            _ = new Variable("SAFE", "1", scope);   // this constructor executes the Variable

            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeTrue();
        }

        [Test]
        public void ExecutedSafeZero_OverridesSafeMonitor() {
            SetMonitor(connected: true, isSafe: true);
            var wbu = CreateInScope(out var scope);
            _ = new Variable("SAFE", "0", scope);

            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeFalse();
        }

        [Test]
        public void UnexecutedSafeVariable_AfterReset_DoesNotOverrideUnsafeMonitor() {
            SetMonitor(connected: true, isSafe: false);
            var wbu = CreateInScope(out var scope);
            var safe = new Variable("SAFE", "1", scope);
            safe.ResetProgress();                    // loop reset or a new run: SAFE has not executed yet

            safe.Executed.Should().BeFalse();
            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeFalse(
                "an unexecuted SAFE Variable must not override an unsafe monitor");
        }

        [Test]
        public void UnexecutedSafeVariable_WithSavedValue_DoesNotOverrideUnsafeMonitor() {
            SetMonitor(connected: true, isSafe: false);
            var wbu = CreateInScope(out var scope);
            var safe = new Variable("SAFE", "1", scope);
            safe.Executed = false;                   // loaded from a file: the saved value is still in Expr

            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeFalse(
                "a SAFE Variable that has not executed in this run must not override an unsafe monitor");
        }

        [Test]
        public void SafeVariableInError_DoesNotOverrideUnsafeMonitor() {
            SetMonitor(connected: true, isSafe: false);
            var wbu = CreateInScope(out var scope);
            _ = new Variable("SAFE", "sptUndefinedSymbolForSafe", scope);

            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeFalse(
                "a SAFE value that cannot be evaluated must not override an unsafe monitor");
        }

        [Test]
        public void NoMonitorAndNoSafe_IsSafe() {
            SetMonitor(connected: false, isSafe: false);
            var wbu = CreateInScope(out _);

            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeTrue();
        }

        [Test]
        public void NoMonitor_UnexecutedSafeVariable_IsSafe() {
            SetMonitor(connected: false, isSafe: false);
            var wbu = CreateInScope(out var scope);
            var safe = new Variable("SAFE", "0", scope);
            safe.ResetProgress();

            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeTrue(
                "an instruction set must be able to define SAFE before When Becomes Unsafe fires");
        }

        [Test]
        public void NoMonitor_ExecutedSafeZero_IsUnsafe() {
            SetMonitor(connected: false, isSafe: false);
            var wbu = CreateInScope(out var scope);
            _ = new Variable("SAFE", "0", scope);

            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeFalse();
        }

        [Test]
        public void NoMonitor_ExecutedSafeOne_IsSafe() {
            SetMonitor(connected: false, isSafe: false);
            var wbu = CreateInScope(out var scope);
            _ = new Variable("SAFE", "1", scope);

            WhenUnsafe.CheckSafe(wbu, _safetyMock.Object).Should().BeTrue();
        }
    }
}
