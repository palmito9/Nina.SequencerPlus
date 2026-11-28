using FluentAssertions;
using Moq;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Equipment.Equipment.MySafetyMonitor;
using NINA.Equipment.Equipment.MyTelescope;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Expressions;
using NINA.WPF.Base.Interfaces.Mediator;
using NUnit.Framework;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ══════════════════════════════════════════════════════════════
    // INTEGRATION TESTS — Part 2
    //
    // Adds end-to-end coverage for:
    //   8. SequentialContainer execution semantics (status propagation)
    //   9. WBU + Variable end-to-end: real variable mutated by WBU body
    // ══════════════════════════════════════════════════════════════

    // ──────────────────────────────────────────────────────────────
    // 8. SequentialContainer execution — multi-item sequence
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class SequentialContainerIntegrationTests {

        [Test]
        public async Task ContainerRun_ExecutesItemsInOrder() {
            var order = new System.Collections.Concurrent.ConcurrentQueue<string>();
            var a = new CountingInstruction { Name = "A", OnExecute = _ => order.Enqueue("A") };
            var b = new CountingInstruction { Name = "B", OnExecute = _ => order.Enqueue("B") };
            var c = new CountingInstruction { Name = "C", OnExecute = _ => order.Enqueue("C") };

            var root = new SequenceRootContainer();
            var seq  = new SequentialContainer();
            root.Add(seq);
            seq.Items.Add(a); a.AttachNewParent(seq);
            seq.Items.Add(b); b.AttachNewParent(seq);
            seq.Items.Add(c); c.AttachNewParent(seq);

            await seq.Run(null!, CancellationToken.None);

            order.Should().Equal(new[] { "A", "B", "C" });
        }

        [Test]
        public async Task ContainerRun_StatusBecomesFinished_AfterSuccess() {
            var root = new SequenceRootContainer();
            var seq  = new SequentialContainer();
            root.Add(seq);
            var item = new CountingInstruction();
            seq.Items.Add(item);
            item.AttachNewParent(seq);

            await seq.Run(null!, CancellationToken.None);

            seq.Status.Should().Be(SequenceEntityStatus.FINISHED);
            item.Status.Should().Be(SequenceEntityStatus.FINISHED);
        }

        [Test]
        public async Task ResetAll_ClearsItemStatus_AllowingReRun() {
            // This is the mechanism WBU's re-entry loop relies on.
            var root = new SequenceRootContainer();
            var seq  = new SequentialContainer();
            root.Add(seq);
            var item = new CountingInstruction();
            seq.Items.Add(item);
            item.AttachNewParent(seq);

            await seq.Run(null!, CancellationToken.None);
            item.Status.Should().Be(SequenceEntityStatus.FINISHED);
            item.ExecuteCount.Should().Be(1);

            // ResetAll then run again — count must increase
            seq.ResetAll();
            await seq.Run(null!, CancellationToken.None);

            item.ExecuteCount.Should().Be(2,
                "ResetAll + re-Run must execute the body again — this is the contract WBU depends on");
        }
    }

    // ──────────────────────────────────────────────────────────────
    // 9. WBU + Real Variable mutation
    //
    // The roof-collision scenario in the report:
    //   - WBU body contains an instruction that sets state (in production:
    //     opens the roof and unparks the mount).
    //   - Conditions oscillate during execution.
    //   - WBU must re-enter so the state-mutating logic re-runs.
    //
    // We model this by having the WBU body execute a Variable instruction
    // whose recorded execution count we can assert against.
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class WhenUnsafeWithVariableMutationTests {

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
            _telescopeMock.Setup(m => m.GetInfo()).Returns(new TelescopeInfo {
                Connected = false, CanSlew = false, Slewing = false
            });
        }

        [TearDown]
        public void TearDown() {
            WhenUnsafe.WasSafe = true;
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        private sealed class TestableWhenUnsafe : WhenUnsafe {
            public System.Collections.Generic.Queue<bool> CheckResults = new();
            public TestableWhenUnsafe(ISafetyMonitorMediator s, ISequenceMediator sm, IApplicationStatusMediator a,
                ISwitchMediator sw, IWeatherDataMediator w, ICameraMediator c, ITelescopeMediator t)
                : base(s, sm, a, sw, w, c, t) { }
            public void SetTriggerRunner(SequentialContainer c) => TriggerRunner = c;
            public override bool Check() =>
                CheckResults.Count > 0 ? CheckResults.Dequeue() : true;
        }

        /// <summary>
        /// Integration of the exact bug-report scenario, simplified.
        ///
        /// In production:
        ///   - ONCE SAFE inside WBU opens the roof when conditions are SAFE.
        ///   - Telescope deparks afterwards.
        ///   - If conditions return to UNSAFE during this, WBU re-runs to
        ///     park and close the roof again.
        ///
        /// We simulate the "state mutation" with two counting instructions
        /// representing "park action" and "close roof action".  Both must
        /// run on every WBU iteration.
        /// </summary>
        [Test]
        public async Task WbuBody_RoofCollisionScenario_AllActionsRunOnEachReEntry() {
            var parkAction      = new CountingInstruction { Name = "ParkMount" };
            var closeRoofAction = new CountingInstruction { Name = "CloseRoof" };

            var body = new SequentialContainer();
            body.Items.Add(parkAction);     parkAction.AttachNewParent(body);
            body.Items.Add(closeRoofAction); closeRoofAction.AttachNewParent(body);

            var wbu = new TestableWhenUnsafe(_safetyMock.Object, _seqMock.Object, _appStatusMock.Object,
                _switchMock.Object, _weatherMock.Object, _cameraMock.Object, _telescopeMock.Object);
            wbu.SetTriggerRunner(body);

            // Bug scenario:
            //  iter 1: UNSAFE → WBU runs body
            //  Check  : still UNSAFE → re-enter (the missing behaviour
            //           that caused the original collision)
            //  iter 2: UNSAFE → WBU runs body again
            //  Check  : SAFE → exit
            wbu.CheckResults.Enqueue(false);
            wbu.CheckResults.Enqueue(true);

            await ((When)wbu).Execute(null!, CancellationToken.None);

            // Both safety actions must have run twice, not once.
            // Before the fix: park=1, closeRoof=1, and the second
            // unsafe condition would be ignored → collision.
            parkAction.ExecuteCount.Should().Be(2,
                "ParkMount must run on every WBU re-entry");
            closeRoofAction.ExecuteCount.Should().Be(2,
                "CloseRoof must run on every WBU re-entry");
        }

        [Test]
        public async Task NonWbuTrigger_DoesNotReEnter_EvenIfPredicateStillTrue() {
            // Sanity check: only WhenUnsafe gets the re-entry behaviour.
            // The Execute() guard is `!(this is WhenUnsafe) || Check()`,
            // so when `this is NOT WhenUnsafe`, the loop always breaks.
            //
            // We model this by passing a Check sequence that would
            // cause WBU to re-enter, then verify a plain When subclass
            // does NOT re-enter.
            var counter = new CountingInstruction();
            var body    = new SequentialContainer();
            body.Items.Add(counter);
            counter.AttachNewParent(body);

            // Use a non-WBU concrete subclass (WhenSwitch is the other one)
            var notWbu = new WhenSwitch(_safetyMock.Object, _seqMock.Object, _appStatusMock.Object,
                _switchMock.Object, _weatherMock.Object, _cameraMock.Object, _telescopeMock.Object);
            // WhenSwitch inherits TriggerRunner setter from SequenceTrigger as protected.
            // Set it via reflection since this is a test-only modification.
            typeof(NINA.Sequencer.Trigger.SequenceTrigger)
                .GetProperty("TriggerRunner")!
                .SetValue(notWbu, body);

            await ((When)notWbu).Execute(null!, CancellationToken.None);

            counter.ExecuteCount.Should().Be(1,
                "non-WBU triggers must NOT re-enter — the loop break guard `!(this is WhenUnsafe) || Check()` short-circuits");
        }
    }
}
