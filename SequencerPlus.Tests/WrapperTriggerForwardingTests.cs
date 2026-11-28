using FluentAssertions;
using Moq;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Equipment.Equipment.MySafetyMonitor;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Utility;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // Conditional Trigger and Safe Trigger pass the whole lifecycle on to the trigger they wrap, as
    // NINA's Custom Trigger does, and their runner reports RUNNING while the instruction set runs and
    // the expression is true / the monitor reports safe: NINA triggers such as Center After Drift and
    // Trigger On Unsafe act only while their parent is RUNNING.  A firing no longer moves or detaches
    // the runner, which made such triggers tear themselves down.
    // ----------------------------------------------------------
    [TestFixture]
    public class WrapperTriggerForwardingTests {

        internal sealed class RecordingTrigger : SequenceTrigger {
            public List<string> Calls { get; } = new List<string>();
            public int Detached;

            private string ParentStatus => Parent?.Status.ToString() ?? "none";

            public override bool ShouldTrigger(ISequenceItem previousItem, ISequenceItem nextItem) => false;
            public override Task Execute(ISequenceContainer context, IProgress<ApplicationStatus> progress, CancellationToken token) => Task.CompletedTask;
            public override object Clone() => new RecordingTrigger();
            public override void Initialize() => Calls.Add("Initialize");
            public override void Teardown() => Calls.Add("Teardown");
            public override void SequenceBlockInitialize() => Calls.Add("BlockInitialize " + ParentStatus);
            public override void SequenceBlockStarted() => Calls.Add("BlockStarted " + ParentStatus);
            public override void SequenceBlockFinished() => Calls.Add("BlockFinished " + ParentStatus);
            public override void SequenceBlockTeardown() => Calls.Add("BlockTeardown " + ParentStatus);

            public override void AfterParentChanged() {
                if (!ItemUtility.IsInRootContainer(Parent)) Detached++;
            }
        }

        private static readonly string[] WholeLifecycle = {
            "Initialize", "BlockInitialize RUNNING", "BlockStarted RUNNING", "BlockFinished RUNNING", "BlockTeardown RUNNING", "Teardown"
        };

        [SetUp]
        public void SetUp() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        [TearDown]
        public void TearDown() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        private static SequentialContainer RunningScope() {
            var root = new SequenceRootContainer();
            var scope = new SequentialContainer();
            scope.AttachNewParent(root);
            scope.Status = SequenceEntityStatus.RUNNING;
            return scope;
        }

        private static RecordingTrigger Wrap(SequenceTrigger wrapper, SequentialContainer scope) {
            var inner = new RecordingTrigger();
            wrapper.TriggerRunner.Triggers.Add(inner);
            inner.AttachNewParent(wrapper.TriggerRunner);
            wrapper.AttachNewParent(scope);
            inner.Detached = 0;
            return inner;
        }

        private static ConditionalTrigger Conditional(string predicate) {
            var trigger = new ConditionalTrigger();
            trigger.PredicateExpression.Definition = predicate;
            return trigger;
        }

        private static SafeTrigger Safe(Func<bool> isSafe) {
            var safety = new Mock<ISafetyMonitorMediator>();
            safety.Setup(m => m.GetInfo()).Returns(() => new SafetyMonitorInfo { Connected = true, IsSafe = isSafe() });
            return new SafeTrigger(safety.Object);
        }

        private static void RunWholeBlock(SequenceTrigger wrapper) {
            wrapper.Initialize();
            wrapper.SequenceBlockInitialize();
            wrapper.SequenceBlockStarted();
            wrapper.SequenceBlockFinished();
            wrapper.SequenceBlockTeardown();
            wrapper.Teardown();
        }

        [Test]
        public void Conditional_PassesOnTheWholeLifecycle() {
            var wrapper = Conditional("1");
            var inner = Wrap(wrapper, RunningScope());

            RunWholeBlock(wrapper);

            inner.Calls.Should().Equal(WholeLifecycle);
            wrapper.TriggerRunner.Status.Should().Be(SequenceEntityStatus.CREATED, "the instruction set has ended");
        }

        [Test]
        public void Conditional_RunnerIsRunningOnlyWhileTheExpressionIsTrue() {
            var wrapper = Conditional("0");
            var inner = Wrap(wrapper, RunningScope());

            wrapper.SequenceBlockInitialize();
            inner.Calls.Should().Equal("BlockInitialize CREATED");

            wrapper.PredicateExpression.Definition = "1";
            wrapper.ShouldTrigger(null, null);
            wrapper.TriggerRunner.Status.Should().Be(SequenceEntityStatus.RUNNING);

            wrapper.PredicateExpression.Definition = "0";
            wrapper.ShouldTriggerAfter(null, null);
            wrapper.TriggerRunner.Status.Should().Be(SequenceEntityStatus.CREATED);
        }

        [Test]
        public async Task Conditional_Firing_KeepsTheInnerTriggerAttached() {
            var scope = RunningScope();
            var wrapper = Conditional("1");
            var inner = Wrap(wrapper, scope);
            wrapper.SequenceBlockInitialize();

            await wrapper.Run(scope, null, CancellationToken.None);

            wrapper.Status.Should().Be(SequenceEntityStatus.FINISHED);
            inner.Detached.Should().Be(0, "a detached Center After Drift or Trigger On Unsafe tears itself down");
            wrapper.TriggerRunner.Parent.Should().BeSameAs(scope);
            wrapper.TriggerRunner.Status.Should().Be(SequenceEntityStatus.RUNNING, "the instruction set is still running");
        }

        [Test]
        public void Safe_PassesOnTheWholeLifecycle() {
            var wrapper = Safe(() => true);
            var inner = Wrap(wrapper, RunningScope());

            RunWholeBlock(wrapper);

            inner.Calls.Should().Equal(WholeLifecycle);
            wrapper.TriggerRunner.Status.Should().Be(SequenceEntityStatus.CREATED, "the instruction set has ended");
        }

        [Test]
        public void Safe_RunnerIsRunningOnlyWhileSafe() {
            bool safe = false;
            var wrapper = Safe(() => safe);
            var inner = Wrap(wrapper, RunningScope());

            wrapper.SequenceBlockInitialize();
            inner.Calls.Should().Equal("BlockInitialize CREATED");

            safe = true;
            wrapper.ShouldTrigger(null, null);
            wrapper.TriggerRunner.Status.Should().Be(SequenceEntityStatus.RUNNING);

            safe = false;
            wrapper.ShouldTriggerAfter(null, null);
            wrapper.TriggerRunner.Status.Should().Be(SequenceEntityStatus.CREATED);
        }

        [Test]
        public async Task Safe_Firing_KeepsTheInnerTriggerAttached() {
            var scope = RunningScope();
            var wrapper = Safe(() => true);
            var inner = Wrap(wrapper, scope);
            wrapper.SequenceBlockInitialize();

            await wrapper.Run(scope, null, CancellationToken.None);

            wrapper.Status.Should().Be(SequenceEntityStatus.FINISHED);
            inner.Detached.Should().Be(0, "a detached Center After Drift or Trigger On Unsafe tears itself down");
            wrapper.TriggerRunner.Parent.Should().BeSameAs(scope);
            wrapper.TriggerRunner.Status.Should().Be(SequenceEntityStatus.RUNNING, "the instruction set is still running");
        }
    }
}
