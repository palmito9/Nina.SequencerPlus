using FluentAssertions;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Editing;
using NINA.Sequencer.SequenceItem;
using NUnit.Framework;
using System.Collections;
using System.Reflection;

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
}
