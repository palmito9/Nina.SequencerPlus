using FluentAssertions;
using Moq;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Equipment.Equipment.MySafetyMonitor;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Editing;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NINA.WPF.Base.Interfaces.Mediator;
using NUnit.Framework;
using System.Collections;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace NINA.Plugin.SequencerPlus.Tests {

    // NINA 1058+ records a structural edit as before and after copies of every child list its
    // SequenceEditorGraph reaches, and undo and redo restore exactly those lists. A list it cannot
    // reach is neither recorded nor restored: an instruction moved out of it is lost on undo or redo.
    // These tests drive NINA's own journal classes (internal to NINA.Sequencer, reached by reflection)
    // around the model operations the editor's commands perform.
    internal static class EditorHistory {

        private static readonly Assembly Sequencer = typeof(ISequenceEditHistory).Assembly;

        public static ISequenceEdit? Record(ISequenceContainer root, Action edit) {
            Type snapshot = Sequencer.GetType("NINA.Sequencer.Editing.SequenceStructureSnapshot", true)!;
            object capture = snapshot.GetMethod("Capture", BindingFlags.Public | BindingFlags.Static)!
                .Invoke(null, new object?[] { root, "test", (Action<Action>)(replay => replay()), null, null })!;
            edit();
            return (ISequenceEdit?)snapshot.GetMethod("Complete")!.Invoke(capture, null);
        }

        public static List<(object Owner, string Name)> Lists(ISequenceEntity root) {
            Type graph = Sequencer.GetType("NINA.Sequencer.Editing.SequenceEditorGraph", true)!;
            MethodInfo read = graph.GetMethod("Read", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
            var lists = new List<(object, string)>();
            foreach (object entry in (IEnumerable)read.Invoke(null, new object[] { root, true })!) {
                object list = entry.GetType().GetField("Item1")!.GetValue(entry)!;
                object owner = list.GetType().GetProperty("Owner")!.GetValue(list)!;
                object children = list.GetType().GetField("children", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(list)!;
                lists.Add((owner, (string)children.GetType().GetProperty("Name")!.GetValue(children)!));
            }
            return lists;
        }

        public static ISequenceEdit Undo(ISequenceEdit? edit) {
            edit.Should().NotBeNull("the editor history must record the edit");
            edit!.CanUndo.Should().BeTrue();
            edit.Undo();
            return edit;
        }

        public static void Redo(ISequenceEdit edit) {
            edit.CanRedo.Should().BeTrue();
            edit.Redo();
        }
    }

    internal sealed class HistoryItem : SequenceItem {

        public HistoryItem(string name) {
            Name = name;
        }

        public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) => Task.CompletedTask;

        public override object Clone() => new HistoryItem(Name);
    }

    [TestFixture]
    public class EditorHistoryIfThenElseTests {

        private SequenceRootContainer root = null!;
        private IfThenElse ite = null!;
        private HistoryItem a = null!, b = null!, x = null!, y = null!;

        [SetUp]
        public void SetUp() {
            root = new SequenceRootContainer();
            var outer = new SequentialContainer();
            root.Add(outer);
            ite = new IfThenElse();
            outer.Add(ite);
            a = new HistoryItem("Then A");
            b = new HistoryItem("Then B");
            x = new HistoryItem("Else X");
            y = new HistoryItem("Else Y");
            ite.Add(a);
            ite.Add(b);
            ite.ElseInstructions.Add(x);
            ite.ElseInstructions.Add(y);
        }

        [Test]
        public void TheEditHistoryReachesTheElseInstructions() {
            var lists = EditorHistory.Lists(root);

            lists.Should().Contain(l => ReferenceEquals(l.Owner, ite) && l.Name == nameof(IfThenElse.ElseInstructions));
            lists.Should().Contain(l => ReferenceEquals(l.Owner, ite.ElseInstructions) && l.Name == "Items");
        }

        // SPT-20 C1-a: drag an Else item between two Then items, then undo and redo.
        [Test]
        public void ElseItemDroppedIntoThen_UndoPutsItBackIntoElse() {
            var edit = EditorHistory.Record(root, () => ite.DropIntoCommand.Execute(new DropIntoParameters(x, b, DropTargetEnum.Top)));
            ite.Items.Should().Equal(a, x, b);
            ite.ElseInstructions.Items.Should().Equal(y);

            EditorHistory.Undo(edit);
            ite.Items.Should().Equal(a, b);
            ite.ElseInstructions.Items.Should().Equal(x, y);
            x.Parent.Should().BeSameAs(ite.ElseInstructions);

            EditorHistory.Redo(edit!);
            ite.Items.Should().Equal(a, x, b);
            ite.ElseInstructions.Items.Should().Equal(y);
            x.Parent.Should().BeSameAs(ite);
        }

        // SPT-20 C1-b: Move Down on the last Then item moves it to the top of Else.
        [Test]
        public void LastThenItemMovedDownIntoElse_UndoAndRedoKeepItInOneList() {
            var edit = EditorHistory.Record(root, () => ((ISequenceContainer)ite).MoveDown(b));
            ite.Items.Should().Equal(a);
            ite.ElseInstructions.Items.Should().Equal(b, x, y);

            EditorHistory.Undo(edit);
            ite.Items.Should().Equal(a, b);
            ite.ElseInstructions.Items.Should().Equal(x, y);

            EditorHistory.Redo(edit!);
            ite.Items.Should().Equal(a);
            ite.ElseInstructions.Items.Should().Equal(b, x, y);
            b.Parent.Should().BeSameAs(ite.ElseInstructions);
        }

        // SPT-20 C1-c: delete an Else item, then undo.
        [Test]
        public void ElseItemDeleted_UndoRestoresIt() {
            var edit = EditorHistory.Record(root, () => y.Detach());
            ite.ElseInstructions.Items.Should().Equal(x);

            EditorHistory.Undo(edit);
            ite.ElseInstructions.Items.Should().Equal(x, y);
            y.Parent.Should().BeSameAs(ite.ElseInstructions);

            EditorHistory.Redo(edit!);
            ite.ElseInstructions.Items.Should().Equal(x);
        }
    }

    [TestFixture]
    public class EditorHistoryWhenTests {

        private sealed record WhenSetup(SequenceRootContainer Root, SequentialContainer Outer, When When, HistoryItem Body, HistoryItem Outside);

        private static WhenSetup Build(Type type) {
            var safety = new Mock<ISafetyMonitorMediator>();
            safety.Setup(m => m.GetInfo()).Returns(new SafetyMonitorInfo());
            var when = (When)Activator.CreateInstance(type, safety.Object, new Mock<ISequenceMediator>().Object,
                new Mock<IApplicationStatusMediator>().Object, new Mock<ISwitchMediator>().Object, new Mock<IWeatherDataMediator>().Object,
                new Mock<ICameraMediator>().Object, new Mock<ITelescopeMediator>().Object)!;
            var root = new SequenceRootContainer();
            var outer = new SequentialContainer();
            root.Add(outer);
            outer.Add(when);
            var body = new HistoryItem("Body");
            when.Instructions.Add(body);
            var outside = new HistoryItem("Outside");
            outer.Add(outside);
            return new WhenSetup(root, outer, when, body, outside);
        }

        [TestCase(typeof(WhenUnsafe))]
        [TestCase(typeof(WhenSwitch))]
        public void TheEditHistoryReachesTheInstructions(Type type) {
            var s = Build(type);

            EditorHistory.Lists(s.Root).Should().Contain(l => ReferenceEquals(l.Owner, s.When.Instructions) && l.Name == "Items");
        }

        // SPT-20 C1-c for the When body.
        [TestCase(typeof(WhenUnsafe))]
        [TestCase(typeof(WhenSwitch))]
        public void BodyItemDeleted_UndoRestoresIt(Type type) {
            var s = Build(type);

            var edit = EditorHistory.Record(s.Root, () => s.Body.Detach());
            s.When.Instructions.Items.Should().BeEmpty();

            EditorHistory.Undo(edit);
            s.When.Instructions.Items.Should().Equal(s.Body);
            s.Body.Parent.Should().BeSameAs(s.When.Instructions);

            EditorHistory.Redo(edit!);
            s.When.Instructions.Items.Should().BeEmpty();
        }

        // SPT-20 C1-a for the When body: an instruction dragged from outside into the body.
        [TestCase(typeof(WhenUnsafe))]
        [TestCase(typeof(WhenSwitch))]
        public void ItemDroppedIntoTheBody_UndoAndRedoKeepItInOneList(Type type) {
            var s = Build(type);

            var edit = EditorHistory.Record(s.Root,
                () => s.When.Instructions.DropIntoCommand.Execute(new DropIntoParameters(s.Outside, s.Body, DropTargetEnum.Bottom)));
            s.When.Instructions.Items.Should().Equal(s.Body, s.Outside);
            s.Outer.Items.Should().BeEmpty();

            EditorHistory.Undo(edit);
            s.When.Instructions.Items.Should().Equal(s.Body);
            s.Outer.Items.Should().Equal(s.Outside);

            EditorHistory.Redo(edit!);
            s.When.Instructions.Items.Should().Equal(s.Body, s.Outside);
            s.Outer.Items.Should().BeEmpty();
            s.Outside.Parent.Should().BeSameAs(s.When.Instructions);
        }
    }

    // Interrupt Trigger reads a WPF resource in a field initializer, so this fixture provides a WPF Application
    // and the resource as OneShotTriggerRearmTests does, and removes the Application again afterwards. WPF allows
    // one Application per AppDomain and remembers that one was created even after _appInstance is reset, so both
    // fixtures can run, in either order, only if that flag is cleared as well.
    [TestFixture]
    public class EditorHistoryInterruptTriggerTests {

        private static readonly FieldInfo AppInstance = typeof(Application).GetField("_appInstance", BindingFlags.Static | BindingFlags.NonPublic)!;
        private static readonly FieldInfo AppCreated = typeof(Application).GetField("_appCreatedInThisAppDomain", BindingFlags.Static | BindingFlags.NonPublic)!;

        private bool createdApplication;

        [OneTimeSetUp]
        public void ProvideWpfResources() {
            var thread = new Thread(() => {
                if (Application.Current == null) {
                    AppCreated.SetValue(null, false);
                    _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    createdApplication = true;
                }
                if (Application.Current!.Resources["HourglassSVG"] == null) {
                    var geometry = new GeometryGroup();
                    geometry.Freeze();
                    Application.Current.Resources["HourglassSVG"] = geometry;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
        }

        [OneTimeTearDown]
        public void RemoveWpfApplication() {
            if (!createdApplication) return;
            AppInstance.SetValue(null, null);
            AppCreated.SetValue(null, false);
        }

        private sealed record InterruptSetup(SequenceRootContainer Root, SequentialContainer Outer, InterruptTrigger Trigger, ISequenceItem Wait, HistoryItem Outside);

        private static InterruptSetup Build() {
            var root = new SequenceRootContainer();
            var outer = new SequentialContainer();
            root.Add(outer);
            var trigger = new InterruptTrigger();
            outer.Add(trigger);
            var outside = new HistoryItem("Outside");
            outer.Add(outside);
            return new InterruptSetup(root, outer, trigger, trigger.Runner.Items.Single(), outside);
        }

        [Test]
        public void TheEditHistoryReachesTheRunner() {
            var s = Build();

            EditorHistory.Lists(s.Root).Should().Contain(l => ReferenceEquals(l.Owner, s.Trigger.Runner) && l.Name == "Items");
        }

        // SPT-20 C1-c for the Interrupt Trigger runner: delete its Wait Indefinitely, then undo.
        [Test]
        public void RunnerItemDeleted_UndoRestoresIt() {
            var s = Build();

            var edit = EditorHistory.Record(s.Root, () => s.Wait.Detach());
            s.Trigger.Runner.Items.Should().BeEmpty();

            EditorHistory.Undo(edit);
            s.Trigger.Runner.Items.Should().Equal(s.Wait);
            s.Wait.Parent.Should().BeSameAs(s.Trigger.Runner);

            EditorHistory.Redo(edit!);
            s.Trigger.Runner.Items.Should().BeEmpty();
        }

        // SPT-20 C1-a for the Interrupt Trigger runner: an instruction dragged from outside into it.
        [Test]
        public void ItemDroppedIntoTheRunner_UndoAndRedoKeepItInOneList() {
            var s = Build();

            var edit = EditorHistory.Record(s.Root,
                () => s.Trigger.Runner.DropIntoCommand.Execute(new DropIntoParameters(s.Outside, s.Wait, DropTargetEnum.Bottom)));
            s.Trigger.Runner.Items.Should().Equal(s.Wait, s.Outside);
            s.Outer.Items.Should().BeEmpty();

            EditorHistory.Undo(edit);
            s.Trigger.Runner.Items.Should().Equal(s.Wait);
            s.Outer.Items.Should().Equal(s.Outside);

            EditorHistory.Redo(edit!);
            s.Trigger.Runner.Items.Should().Equal(s.Wait, s.Outside);
            s.Outer.Items.Should().BeEmpty();
            s.Outside.Parent.Should().BeSameAs(s.Trigger.Runner);
        }
    }

    [TestFixture]
    public class EditorHistoryRelaxedLoopTests {

        private sealed record LoopSetup(SequenceRootContainer Root, LoopTrigger Relaxed, LoopCondition Condition);

        private static LoopSetup Build() {
            var root = new SequenceRootContainer();
            var outer = new SequentialContainer();
            root.Add(outer);
            var relaxed = new LoopTrigger();
            outer.Add(relaxed);
            var condition = new LoopCondition { Iterations = 3 };
            relaxed.TriggerRunner.Add(condition);
            return new LoopSetup(root, relaxed, condition);
        }

        [Test]
        public void TheEditHistoryReachesTheWrappedCondition() {
            var s = Build();

            var lists = EditorHistory.Lists(s.Root);

            lists.Should().Contain(l => ReferenceEquals(l.Owner, s.Relaxed) && l.Name == nameof(LoopTrigger.TriggerRunner));
            lists.Should().Contain(l => ReferenceEquals(l.Owner, s.Relaxed.TriggerRunner) && l.Name == "Conditions");
        }

        // SPT-20 "C1 Relaxed Loop TriggerRunner": delete its condition, then undo.
        [Test]
        public void WrappedConditionDeleted_UndoRestoresIt() {
            var s = Build();

            var edit = EditorHistory.Record(s.Root, () => s.Condition.Detach());
            s.Relaxed.TriggerRunner.Conditions.Should().BeEmpty();

            EditorHistory.Undo(edit);
            s.Relaxed.TriggerRunner.Conditions.Should().Equal(s.Condition);
            s.Condition.Parent.Should().BeSameAs(s.Relaxed.TriggerRunner);

            EditorHistory.Redo(edit!);
            s.Relaxed.TriggerRunner.Conditions.Should().BeEmpty();
        }
    }

    [TestFixture]
    public class EditorHistoryWatchedInstructionTests {

        private sealed record WatchSetup(SequenceRootContainer Root, IfCommand Command, HistoryItem Watched, HistoryItem Body);

        private static WatchSetup Build(Type type) {
            var root = new SequenceRootContainer();
            var outer = new SequentialContainer();
            root.Add(outer);
            var command = (IfCommand)Activator.CreateInstance(type)!;
            outer.Add(command);
            var watched = new HistoryItem("Watched");
            command.Condition.Add(watched);
            var body = new HistoryItem("Body");
            command.Add(body);
            return new WatchSetup(root, command, watched, body);
        }

        [TestCase(typeof(IfFailed))]
        [TestCase(typeof(IfTimeout))]
        public void TheEditHistoryReachesTheWatchedInstruction(Type type) {
            var s = Build(type);

            var lists = EditorHistory.Lists(s.Root);

            lists.Should().Contain(l => ReferenceEquals(l.Owner, s.Command) && l.Name == nameof(IfCommand.Condition));
            lists.Should().Contain(l => ReferenceEquals(l.Owner, s.Command.Condition) && l.Name == "Items");
        }

        // SPT-20 "C1 If Fails Condition": delete the instruction to check, then undo.
        [TestCase(typeof(IfFailed))]
        [TestCase(typeof(IfTimeout))]
        public void WatchedInstructionDeleted_UndoRestoresIt(Type type) {
            var s = Build(type);

            var edit = EditorHistory.Record(s.Root, () => s.Watched.Detach());
            s.Command.Condition.Items.Should().BeEmpty();

            EditorHistory.Undo(edit);
            s.Command.Condition.Items.Should().Equal(s.Watched);
            s.Watched.Parent.Should().BeSameAs(s.Command.Condition);

            EditorHistory.Redo(edit!);
            s.Command.Condition.Items.Should().BeEmpty();
        }

        // The instructions were already visible through IfCommand's own Items; this guards that.
        [TestCase(typeof(IfFailed))]
        [TestCase(typeof(IfTimeout))]
        public void BodyItemDeleted_UndoRestoresIt(Type type) {
            var s = Build(type);

            var edit = EditorHistory.Record(s.Root, () => s.Body.Detach());
            s.Command.Items.Should().BeEmpty();

            EditorHistory.Undo(edit);
            s.Command.Items.Should().Equal(s.Body);

            EditorHistory.Redo(edit!);
            s.Command.Items.Should().BeEmpty();
        }
    }

    // A drop onto one of S+'s own slots runs an S+ command, which NINA records only because WhenTemplates.xaml
    // sets RecordSequenceStructure on that drop target. These tests replay what each of those commands changes.
    [TestFixture]
    public class EditorHistoryDropCommandTests {

        private sealed class HistoryTrigger : SequenceTrigger {

            public HistoryTrigger(string name) {
                Name = name;
            }

            public override bool ShouldTrigger(ISequenceItem previousItem, ISequenceItem nextItem) => false;

            public override Task Execute(ISequenceContainer context, IProgress<ApplicationStatus> progress, CancellationToken token) => Task.CompletedTask;

            public override object Clone() => new HistoryTrigger(Name);
        }

        private static (SequenceRootContainer root, SequentialContainer outer) Host() {
            var root = new SequenceRootContainer();
            var outer = new SequentialContainer();
            root.Add(outer);
            return (root, outer);
        }

        private static void ReplaceWrappedTrigger(SequenceTrigger wrapper, ICommand drop) {
            var (root, outer) = Host();
            outer.Add(wrapper);
            var original = new HistoryTrigger("Original");
            wrapper.TriggerRunner.Add(original);
            var replacement = new HistoryTrigger("Replacement");
            outer.Add(replacement);

            var edit = EditorHistory.Record(root, () => drop.Execute(new DropIntoParameters(replacement)));
            wrapper.TriggerRunner.Triggers.Should().Equal(replacement);
            outer.Triggers.Should().Equal(wrapper);

            EditorHistory.Undo(edit);
            wrapper.TriggerRunner.Triggers.Should().Equal(original);
            outer.Triggers.Should().Equal(wrapper, replacement);

            EditorHistory.Redo(edit!);
            wrapper.TriggerRunner.Triggers.Should().Equal(replacement);
            outer.Triggers.Should().Equal(wrapper);
        }

        [Test]
        public void DIYTrigger_WrappedTriggerReplacedByItsDrop_UndoRestoresTheOriginal() {
            var wrapper = new DIYTrigger();
            ReplaceWrappedTrigger(wrapper, wrapper.DropIntoDIYTriggersCommand);
        }

        [Test]
        public void ConditionalTrigger_WrappedTriggerReplacedByItsDrop_UndoRestoresTheOriginal() {
            var wrapper = new ConditionalTrigger();
            ReplaceWrappedTrigger(wrapper, wrapper.DropIntoDIYTriggersCommand);
        }

        [Test]
        public void SafeTrigger_WrappedTriggerReplacedByItsDrop_UndoRestoresTheOriginal() {
            var wrapper = new SafeTrigger(new Mock<ISafetyMonitorMediator>().Object);
            ReplaceWrappedTrigger(wrapper, wrapper.SafeTriggerCommand);
        }

        // SPT-20 "C1 Relaxed Loop TriggerRunner": drop a new condition onto the Relaxed Loop, then undo.
        [Test]
        public void RelaxedLoop_ConditionReplacedByItsDrop_UndoRestoresTheOriginal() {
            var (root, outer) = Host();
            var relaxed = new LoopTrigger();
            outer.Add(relaxed);
            var original = new LoopCondition { Iterations = 3 };
            relaxed.TriggerRunner.Add(original);
            var replacement = new LoopCondition { Iterations = 5 };
            outer.Add(replacement);

            var edit = EditorHistory.Record(root, () => relaxed.DropIntoDIYTriggersCommand.Execute(new DropIntoParameters(replacement)));
            relaxed.TriggerRunner.Conditions.Should().Equal(replacement);
            outer.Conditions.Should().Equal(relaxed);

            EditorHistory.Undo(edit);
            relaxed.TriggerRunner.Conditions.Should().Equal(original);
            outer.Conditions.Should().Equal(relaxed, replacement);

            EditorHistory.Redo(edit!);
            relaxed.TriggerRunner.Conditions.Should().Equal(replacement);
            outer.Conditions.Should().Equal(relaxed);
        }

        private static void ReplaceWatchedInstruction(IfCommand command, ICommand drop) {
            var (root, outer) = Host();
            outer.Add(command);
            var original = new HistoryItem("Original");
            command.Condition.Add(original);
            var replacement = new HistoryItem("Replacement");
            outer.Add(replacement);

            var edit = EditorHistory.Record(root, () => drop.Execute(new DropIntoParameters(replacement)));
            command.Condition.Items.Should().Equal(replacement);
            outer.Items.Should().Equal(command);

            EditorHistory.Undo(edit);
            command.Condition.Items.Should().Equal(original);
            outer.Items.Should().Equal(command, replacement);

            EditorHistory.Redo(edit!);
            command.Condition.Items.Should().Equal(replacement);
            outer.Items.Should().Equal(command);
        }

        // SPT-20: "If Fails: drop an Annotation onto the 'instruction to check' slot, then Ctrl+Z".
        [Test]
        public void IfFailed_WatchedInstructionReplacedByItsDrop_UndoRestoresTheOriginal() {
            var command = new IfFailed();
            ReplaceWatchedInstruction(command, command.DropIntoIfCommand);
        }

        [Test]
        public void IfTimeout_WatchedInstructionReplacedByItsDrop_UndoRestoresTheOriginal() {
            var command = new IfTimeout();
            ReplaceWatchedInstruction(command, command.DropIntoIfCommand);
        }
    }
}
