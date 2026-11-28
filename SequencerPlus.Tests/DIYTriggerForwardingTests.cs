using FluentAssertions;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Expressions;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Utility;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // DIY Trigger passes the whole lifecycle on to the trigger it wraps and shows it a running parent, as
    // Conditional and Safe Trigger do since patch 27.  Its own instructions ran in the container that also
    // holds the wrapped trigger, so each firing reset the wrapped trigger and cleaned it up afterwards; that
    // no longer happens.  The wrapped trigger is still checked between the instructions, which is how a
    // one-shot trigger spends itself, and the instructions still run in the firing instruction set's context,
    // so they see its scoped variables, which NINA's Custom Trigger does not allow.
    // ----------------------------------------------------------
    [TestFixture]
    public class DIYTriggerForwardingTests {

        internal sealed class WatchingTrigger : SequenceTrigger {
            public List<string> Calls { get; } = new List<string>();
            public int Checks;
            public int Detached;

            private string ParentStatus => Parent?.Status.ToString() ?? "none";

            public override bool ShouldTrigger(ISequenceItem previousItem, ISequenceItem nextItem) {
                Checks++;
                return false;
            }

            public override bool ShouldTriggerAfter(ISequenceItem previousItem, ISequenceItem nextItem) {
                Checks++;
                return false;
            }

            public override Task Execute(ISequenceContainer context, IProgress<ApplicationStatus> progress, CancellationToken token) => Task.CompletedTask;
            public override object Clone() => new WatchingTrigger();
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

        // Spends itself in Execute, as S+ Autofocus Trigger and Interrupt Trigger do.
        internal sealed class OneShotTrigger : SequenceTrigger {
            public bool Fired;

            public override bool ShouldTrigger(ISequenceItem previousItem, ISequenceItem nextItem) => !Fired;

            public override Task Execute(ISequenceContainer context, IProgress<ApplicationStatus> progress, CancellationToken token) {
                Fired = true;
                return Task.CompletedTask;
            }

            public override object Clone() => new OneShotTrigger();
        }

        internal sealed class CountingInstruction : SequenceItem {
            public int Runs;

            public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
                Runs++;
                return Task.CompletedTask;
            }

            public override object Clone() => new CountingInstruction();
        }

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

        private static DIYTrigger Diy(SequentialContainer scope, WatchingTrigger inner, params ISequenceItem[] instructions) {
            var diy = new DIYTrigger();
            if (inner != null) {
                diy.TriggerRunner.Triggers.Add(inner);
                inner.AttachNewParent(diy.TriggerRunner);
            }
            foreach (var instruction in instructions) diy.TriggerRunner.Add(instruction);
            diy.AttachNewParent(scope);
            if (inner != null) inner.Detached = 0;
            return diy;
        }

        [Test]
        public void PassesOnTheWholeLifecycle() {
            var inner = new WatchingTrigger();
            var diy = Diy(RunningScope(), inner);

            diy.Initialize();
            diy.SequenceBlockInitialize();
            diy.SequenceBlockStarted();
            diy.SequenceBlockFinished();
            diy.SequenceBlockTeardown();
            diy.Teardown();

            inner.Calls.Should().Equal(
                "Initialize", "BlockInitialize RUNNING", "BlockStarted RUNNING", "BlockFinished RUNNING", "BlockTeardown RUNNING", "Teardown");
            diy.TriggerRunner.Status.Should().Be(SequenceEntityStatus.CREATED, "the instruction set has ended");
        }

        [Test]
        public async Task Firing_DoesNotResetOrCleanUpTheWrappedTrigger() {
            var scope = RunningScope();
            var inner = new WatchingTrigger();
            var instruction = new CountingInstruction();
            var diy = Diy(scope, inner, instruction);
            diy.SequenceBlockInitialize();
            inner.Calls.Clear();

            await diy.Run(scope, null, CancellationToken.None);

            diy.Status.Should().Be(SequenceEntityStatus.FINISHED);
            instruction.Runs.Should().Be(1);
            inner.Calls.Should().BeEmpty("the DIY instructions' run must not reset or clean up the wrapped trigger");
            inner.Detached.Should().Be(0, "a detached Center After Drift or Trigger On Unsafe tears itself down");
            diy.TriggerRunner.Parent.Should().BeSameAs(scope);
            diy.TriggerRunner.Status.Should().Be(SequenceEntityStatus.RUNNING, "the instruction set is still running");
        }

        [Test]
        public async Task Firing_LetsAOneShotWrappedTriggerSpendItself() {
            var scope = RunningScope();
            var inner = new OneShotTrigger();
            var instruction = new CountingInstruction();
            var diy = new DIYTrigger();
            diy.TriggerRunner.Triggers.Add(inner);
            inner.AttachNewParent(diy.TriggerRunner);
            diy.TriggerRunner.Add(instruction);
            diy.AttachNewParent(scope);

            diy.ShouldTrigger(null, instruction).Should().BeTrue();
            await diy.Run(scope, null, CancellationToken.None);

            instruction.Runs.Should().Be(1);
            inner.Fired.Should().BeTrue("the wrapped trigger is checked between the DIY instructions and spends itself there");
            diy.ShouldTrigger(null, instruction).Should().BeFalse("a spent one-shot trigger must not fire the DIY Trigger again");
        }

        [Test]
        public async Task Instructions_StillSeeTheFiringInstructionSetsScopedVariables() {
            var scope = RunningScope();
            var firing = new SequentialContainer();
            firing.AttachNewParent(scope);
            firing.Status = SequenceEntityStatus.RUNNING;
            var variable = new Variable("diyScoped", "0", firing);
            var setVariable = new ResetVariable { Variable = "diyScoped" };
            setVariable.Expr.Definition = "7";
            var diy = Diy(scope, null, setVariable);

            await diy.Run(firing, null, CancellationToken.None);

            setVariable.Status.Should().Be(SequenceEntityStatus.FINISHED);
            variable.Expr.Value.Should().Be(7);
        }
    }
}
