using FluentAssertions;
using Moq;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Editing;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NUnit.Framework;
using System;
using System.Linq;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // NINA's editor records a pick in the template drop-down as one bound value and undoes it through the setter.
    // Call Function ignores null there, because the view sends one whenever the templates reload, so undoing the
    // first pick failed ("Sequence edit replay failed") and blocked older undo, and undoing a Call Function switch
    // lost the argument values (SPT C2). It now gives the editor a snapshot of the function, its name and the
    // arguments.
    // ----------------------------------------------------------
    [TestFixture]
    public class TemplatePickUndoTests {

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

        // Replays a pick as NINA's editor does: a snapshot before and after the binding writes the value, restored
        // and checked by NINA's StateSequenceEdit (internal to NINA.Sequencer, reached by reflection).
        private static ISequenceEdit RecordPick(ISequenceCustomPropertyEditProvider owner, Action pick) {
            owner.TryCapturePropertyState(owner, "SelectedTemplate", out var before).Should().BeTrue();
            pick();
            owner.TryCapturePropertyState(owner, "SelectedTemplate", out var after).Should().BeTrue();
            before!.IsCurrent.Should().BeFalse("the pick changed the selection");
            Type edit = typeof(ISequenceEditHistory).Assembly.GetType("NINA.Sequencer.Editing.StateSequenceEdit", true)!;
            return (ISequenceEdit)Activator.CreateInstance(edit, new object?[] { "test", before, after, null, null, null })!;
        }

        private static TemplatedSequenceContainer Function(string name, params string[] arguments) {
            var function = new DefineFunction(new Mock<ISequenceMediator>().Object) { Name = name };
            foreach (var argument in arguments) function.Arguments.Add(new ArgumentItem(argument));
            return new TemplatedSequenceContainer(null, "User", function);
        }

        private static (SequenceRootContainer root, SequentialContainer outer) Live() {
            var root = new SequenceRootContainer();
            var outer = new SequentialContainer();
            root.Add(outer);
            return (root, outer);
        }

        private static CallFunction Call() => new CallFunction(new Mock<ISequenceMediator>().Object);

        private static string Arguments(CallFunction call) =>
            string.Join(", ", call.Arguments.Select(a => a.Label + "=" + a.Expression.Definition));

        // SPT C2: select a function in an empty Call Function, then undo.
        [Test]
        public void CallFunction_FirstPick_UndoGoesBackToNoFunction() {
            var add = Function("FNADD", "a", "b");
            var (_, outer) = Live();
            var call = Call();
            outer.Add(call);

            var edit = RecordPick(call, () => call.SelectedTemplate = add);
            var arguments = call.Arguments.ToArray();
            arguments.Should().HaveCount(2);

            EditorHistory.Undo(edit);
            call.SelectedTemplate.Should().BeNull();
            call.TemplateName.Should().BeNull();
            call.Arguments.Should().BeEmpty();

            EditorHistory.Redo(edit);
            call.SelectedTemplate.Should().BeSameAs(add);
            call.TemplateName.Should().Be("FNADD");
            call.Arguments.Should().Equal(arguments);
        }

        // SPT C2: switch the Call Function from SPTEST_FnAdd to SPTEST_FnStr, then undo: "a = 1, b = 2" again.
        [Test]
        public void CallFunction_Switch_UndoRestoresTheArgumentValues() {
            var add = Function("FNADD", "a", "b");
            var str = Function("FNSTR", "s");
            var (_, outer) = Live();
            var call = Call();
            outer.Add(call);
            call.SelectedTemplate = add;
            call.Arguments[0].Expression.Definition = "1";
            call.Arguments[1].Expression.Definition = "2";

            var edit = RecordPick(call, () => call.SelectedTemplate = str);
            Arguments(call).Should().Be("s=1");

            EditorHistory.Undo(edit);
            call.SelectedTemplate.Should().BeSameAs(add);
            call.TemplateName.Should().Be("FNADD");
            Arguments(call).Should().Be("a=1, b=2");

            EditorHistory.Redo(edit);
            call.SelectedTemplate.Should().BeSameAs(str);
            Arguments(call).Should().Be("s=1");
        }

        // A function with as many arguments relabels the same rows; undo gives the labels back.
        [Test]
        public void CallFunction_SwitchWithAsManyArguments_UndoRestoresTheLabels() {
            var add = Function("FNADD", "a", "b");
            var mul = Function("FNMUL", "x", "y");
            var (_, outer) = Live();
            var call = Call();
            outer.Add(call);
            call.SelectedTemplate = add;
            call.Arguments[0].Expression.Definition = "1";
            call.Arguments[1].Expression.Definition = "2";

            var edit = RecordPick(call, () => call.SelectedTemplate = mul);
            Arguments(call).Should().Be("x=1, y=2");

            EditorHistory.Undo(edit);
            Arguments(call).Should().Be("a=1, b=2");

            EditorHistory.Redo(edit);
            Arguments(call).Should().Be("x=1, y=2");
        }

        // Every other field keeps NINA's automatic capture.
        [Test]
        public void OtherFields_KeepNinasAutomaticCapture() {
            var call = Call();
            call.TryCapturePropertyState(call, nameof(CallFunction.Result), out var snapshot).Should().BeFalse();
            call.TryCapturePropertyState(call.Arguments, "SelectedTemplate", out snapshot).Should().BeFalse();
            snapshot.Should().BeNull();
        }
    }
}
