using FluentAssertions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem.Expressions;
using NINA.Sequencer.SequenceItem.Utility;
using System.Reflection;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Row 46 item 4 (finding B3 of the NINA 1037 -> 1069 review): an expression is a consumer of every variable it
    // resolves, and that variable holds it until it is released. NINA releases the expressions of an item that is
    // removed from a sequence (ReleaseExpressionConsumers); its rule is that an owner of hand-written expressions, or of
    // instructions outside its Items, Conditions and Triggers, releases those too. Each case puts an instruction whose
    // expression reads a variable where the S+ instruction keeps it, removes the S+ instruction, and checks the variable.
    [TestFixture]
    public class ExpressionReleaseTests {

        private static readonly PropertyInfo ControllerProperty =
            typeof(CallFunction).GetProperty("NinaTemplateController", BindingFlags.Static | BindingFlags.NonPublic)!;

        private MockingSequencerFactory factory = null!;
        private SequentialContainer scope = null!;
        private Variable variable = null!;
        private object? previousController;

        [SetUp]
        public void SetUp() {
            previousController = ControllerProperty.GetValue(null);
            ControllerProperty.SetValue(null, null);
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
            factory = new MockingSequencerFactory();
            var root = new SequenceRootContainer();
            scope = new SequentialContainer();
            scope.AttachNewParent(root);
            variable = new Variable("relX", "5", scope);
        }

        [TearDown]
        public void TearDown() {
            ControllerProperty.SetValue(null, previousController);
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        // NINA's Wait for Time Span, its time read from the variable.
        private Expression Reader(ISequenceContainer into) {
            var wait = factory.GetItem<WaitForTimeSpan>();
            into.Add(wait);
            wait.TimeExpression.Definition = "relX";
            wait.TimeExpression.Evaluate();
            Holds(wait.TimeExpression).Should().BeTrue("the variable holds an expression that resolved it");
            return wait.TimeExpression;
        }

        private bool Holds(Expression expression) => variable.Consumers.ContainsKey(expression);

        [Test]
        public void When_RemovedFromTheSequence_ReleasesItsInstructions() {
            var when = factory.GetTrigger<WhenSwitch>();
            scope.Add(when);
            var inner = Reader(when.Instructions);

            scope.Remove(when);

            Holds(inner).Should().BeFalse("the When's instructions are attached to its parent, outside the lists NINA releases");
        }

        [Test]
        public void When_MovedToAnotherInstructionSet_ResolvesAgain() {
            var other = new SequentialContainer();
            scope.Add(other);
            var when = factory.GetTrigger<WhenSwitch>();
            scope.Add(when);
            var inner = Reader(when.Instructions);

            scope.Remove(when);
            other.Add(when);
            inner.Evaluate();

            Holds(inner).Should().BeTrue("a released expression resolves again when it is evaluated");
        }

        [Test]
        public void IfFails_RemovedFromTheSequence_ReleasesItsInstructionsAndTheWatchedInstruction() {
            var ifFailed = factory.GetItem<IfFailed>();
            scope.Add(ifFailed);
            ifFailed.Validate();
            var inner = Reader(ifFailed.Instructions);
            var watched = Reader(ifFailed.Condition);

            scope.Remove(ifFailed);

            Holds(inner).Should().BeFalse();
            Holds(watched).Should().BeFalse();
        }

        [Test]
        public void RepeatUntilAllSucceed_RemovedFromTheSequence_ReleasesItsInstructionsAndItsOwnExpression() {
            var repeat = factory.GetItem<RepeatUntilAllSucceed>();
            scope.Add(repeat);
            repeat.Validate();
            var inner = Reader(repeat.Instructions);
            repeat.WaitExpression.Definition = "relX";
            repeat.WaitExpression.Evaluate();
            Holds(repeat.WaitExpression).Should().BeTrue();

            scope.Remove(repeat);

            Holds(inner).Should().BeFalse("its generated release chains to the If command's");
            Holds(repeat.WaitExpression).Should().BeFalse();
        }

        [Test]
        public void IfThenElse_RemovedFromTheSequence_ReleasesItsElseInstructions() {
            var ifThenElse = new IfThenElse();
            scope.Add(ifThenElse);
            var inner = Reader(ifThenElse.ElseInstructions);

            scope.Remove(ifThenElse);

            Holds(inner).Should().BeFalse("NINA releases a container's Items; the Else instructions are not among them");
        }

        [Test]
        public void Return_RemovedFromTheSequence_ReleasesItsExpression() {
            var ret = new ReturnFunction();
            scope.Add(ret);
            ret.ReturnExpr.Definition = "relX";
            ret.ReturnExpr.Evaluate();
            Holds(ret.ReturnExpr).Should().BeTrue();

            scope.Remove(ret);

            Holds(ret.ReturnExpr).Should().BeFalse("Return's expression is written by hand, not generated");
        }

        [Test]
        public void Return_ReplacingItsExpression_ReleasesTheOldOne() {
            var ret = new ReturnFunction();
            scope.Add(ret);
            var old = ret.ReturnExpr;
            old.Definition = "relX";
            old.Evaluate();

            ret.ReturnExpr = new Expression("relX", ret);

            Holds(old).Should().BeFalse();
        }

        [Test]
        public void CallFunction_RemovedFromTheSequence_ReleasesItsArguments() {
            var call = new CallFunction((ISequenceMediator)null!);
            scope.Add(call);
            var arg = new ExpressionArg("Arg1", call);
            arg.Expression.Definition = "relX";
            call.Arguments.Add(arg);
            arg.Expression.Evaluate();
            Holds(arg.Expression).Should().BeTrue();

            scope.Remove(call);

            Holds(arg.Expression).Should().BeFalse();
        }

        [Test]
        public void CallFunction_Runs_LeaveNoExpressionBehind() {
            var call = new CallFunction((ISequenceMediator)null!);
            scope.Add(call);
            var arg = new ExpressionArg("Arg1", call);
            arg.Expression.Definition = "relX";
            call.Arguments.Add(arg);

            call.BindArguments();
            call.BindArguments();
            call.BindArguments();

            variable.Consumers.Keys.Where(e => !ReferenceEquals(e, arg.Expression) && ReferenceEquals(e.Context, call))
                .Should().BeEmpty("each run evaluates the arguments with a new expression, which it must release");
        }

        [Test]
        public void ExpressionArg_ReplacingItsExpression_ReleasesTheOldOne() {
            var call = new CallFunction((ISequenceMediator)null!);
            scope.Add(call);
            var arg = new ExpressionArg("Arg1", call);
            call.Arguments.Add(arg);
            var old = arg.Expression;
            old.Definition = "relX";
            old.Evaluate();

            arg.Expression = new Expression("relX", call);

            Holds(old).Should().BeFalse();
        }

        // These already released their instructions before row 46: on removal they attach them to the new (null) parent,
        // and NINA releases a container that loses its parent. Interrupt Trigger does the same, but its constructor needs
        // a WPF Application (its icon), so it is not built here.
        [Test]
        public void RelaxedLoop_RemovedFromTheSequence_ReleasesItsInstructions() {
            var loop = factory.GetCondition<LoopTrigger>();
            scope.Add(loop);
            var inner = Reader(loop.TriggerRunner);

            scope.Remove(loop);

            Holds(inner).Should().BeFalse();
        }

        [Test]
        public void DIYTrigger_RemovedFromTheSequence_ReleasesItsInstructions() {
            var trigger = factory.GetTrigger<DIYTrigger>();
            scope.Add(trigger);
            var inner = Reader(trigger.TriggerRunner);

            scope.Remove(trigger);

            Holds(inner).Should().BeFalse();
        }
    }
}
