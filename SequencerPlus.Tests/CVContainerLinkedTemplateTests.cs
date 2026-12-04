using FluentAssertions;
using Moq;
using NINA.Core.Enum;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Editing;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem.Expressions;
using NUnit.Framework;

namespace NINA.Plugin.SequencerPlus.Tests {

    // A NINA linked template keeps a Constant/Variable Container's variables to itself. A linked template that brings
    // one into the sequence (Ctrl+drop, the Linked Templates menu entry, a duplicate) is swapped for a plain copy once the
    // drop is done, as a step of its own in NINA's undo history; one built where it already is (expanded or run) is
    // flagged. The drops go through the editor's own command, recorded by NINA's own history (internal, by reflection).
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class CVContainerLinkedTemplateTests {

        private static readonly Type HistoryType = typeof(ISequenceEditHistory).Assembly.GetType("NINA.Sequencer.Editing.SequenceEditHistory", true)!;

        private readonly List<Action> scheduled = new List<Action>();
        private readonly List<string> toasts = new List<string>();
        private Action<Action> savedSchedule = null!;
        private Func<ISequenceContainer, ISequenceEditHistory> savedLookup = null!;
        private Action<string> savedToast = null!;
        private object? history;

        [SetUp]
        public void SetUp() {
            savedSchedule = CVContainer.ScheduleOnEditor;
            savedLookup = CVContainer.HistoryLookup;
            savedToast = CVContainer.ShowLinkWarning;
            scheduled.Clear();
            toasts.Clear();
            CVContainer.ScheduleOnEditor = scheduled.Add;
            CVContainer.ShowLinkWarning = toasts.Add;
            CVContainer.HistoryLookup = _ => (ISequenceEditHistory)history!;
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        [TearDown]
        public void TearDown() {
            (history as IDisposable)?.Dispose();
            history = null;
            CVContainer.ScheduleOnEditor = savedSchedule;
            CVContainer.HistoryLookup = savedLookup;
            CVContainer.ShowLinkWarning = savedToast;
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        // What the editor's dispatcher runs once the drop is done.
        private void RunScheduled() {
            var actions = scheduled.ToList();
            scheduled.Clear();
            foreach (var action in actions) action();
        }

        private (SequenceRootContainer root, SequentialContainer holder) Sequence(bool recorded = true) {
            var root = new SequenceRootContainer();
            var holder = new SequentialContainer { Name = "Holder" };
            root.Add(holder);
            if (recorded) history = Activator.CreateInstance(HistoryType, root);
            return (root, holder);
        }

        private static TemplatedSequenceContainer Template() {
            var container = new CVContainer(new Mock<ISequenceMediator>().Object) { Name = "CV Template" };
            container.Items.Add(new Variable("linkVar", "5", container));
            var profile = new Mock<IProfileService> { DefaultValue = DefaultValue.Mock };
            var reference = new TemplateReference { SourceKind = TemplateReferenceSourceKind.User, RelativePath = "CV Template.template.json", DisplayName = "CV Template" };
            return new TemplatedSequenceContainer(profile.Object, "LblTemplate_UserTemplates", container, reference, null);
        }

        private static void Drop(SequenceContainer target, IDroppable source, bool duplicate = false) =>
            target.DropIntoCommand.Execute(new DropIntoParameters(source) { Position = DropTargetEnum.Center, Duplicate = duplicate });

        private bool Undo() => (bool)HistoryType.GetMethod("Undo")!.Invoke(history, null)!;

        private bool Redo() => (bool)HistoryType.GetMethod("Redo")!.Invoke(history, null)!;

        private int Steps => (int)HistoryType.GetProperty("Position")!.GetValue(history)!;

        [Test]
        public void CtrlDrop_TheLinkedTemplateIsSwappedForACopy_AsAStepOfItsOwn() {
            var (_, holder) = Sequence();

            Drop(holder, Template().CreateLinkedContainer());

            var linked = holder.Items.Should().ContainSingle().Which.Should().BeOfType<LinkedTemplateContainer>().Subject;
            var copy = linked.Items.Should().ContainSingle().Which.Should().BeOfType<CVContainer>().Subject;
            UserSymbol.FindSymbol("linkVar", holder).Should().BeNull("in the linked template the variable stays inside it");
            Steps.Should().Be(1);

            RunScheduled();

            holder.Items.Should().Equal(copy);
            copy.Parent.Should().BeSameAs(holder);
            linked.Parent.Should().BeNull();
            UserSymbol.FindSymbol("linkVar", holder).Should().NotBeNull("the copy enters its variables into the instruction set around it");
            copy.Validate();
            copy.Issues.Should().BeEmpty();
            Steps.Should().Be(2);
            toasts.Should().Equal("\"CV Template\" was added as a copy, not as a linked template: as a NINA linked template, "
                + "its Constant/Variable Container would keep its variables to itself.");
        }

        [Test]
        public void CtrlDrop_UndoBringsTheLinkedTemplateBackFirst_ThenRemovesIt_AndRedoDoesBothAgain() {
            var (_, holder) = Sequence();
            Drop(holder, Template().CreateLinkedContainer());
            var linked = (LinkedTemplateContainer)holder.Items.Single();
            var copy = (CVContainer)linked.Items.Single();
            RunScheduled();

            Undo().Should().BeTrue();
            holder.Items.Should().Equal(linked);
            linked.Items.Should().Equal(copy);
            copy.Parent.Should().BeSameAs(linked);
            copy.Validate().Should().BeFalse();
            copy.Issues.Should().Equal(CVContainer.LinkedTemplateIssue);

            Undo().Should().BeTrue();
            holder.Items.Should().BeEmpty();

            Redo().Should().BeTrue();
            holder.Items.Should().Equal(linked);
            Redo().Should().BeTrue();
            holder.Items.Should().Equal(copy);
            copy.Parent.Should().BeSameAs(holder);

            scheduled.Should().BeEmpty("undo and redo must not swap again");
            toasts.Should().HaveCount(1);
        }

        [Test]
        public void DropWithoutCtrl_AddsTheTemplatesCopy_AndNothingIsSwapped() {
            var (_, holder) = Sequence();

            Drop(holder, Template());

            holder.Items.Should().ContainSingle().Which.Should().BeOfType<CVContainer>();
            scheduled.Should().BeEmpty();
            toasts.Should().BeEmpty();
        }

        [Test]
        public void CtrlDrop_WithoutAnEditorHistory_StillSwaps() {
            var (_, holder) = Sequence(recorded: false);

            Drop(holder, Template().CreateLinkedContainer());
            var copy = (CVContainer)((LinkedTemplateContainer)holder.Items.Single()).Items.Single();
            RunScheduled();

            holder.Items.Should().Equal(copy);
            toasts.Should().HaveCount(1);
        }

        // A linked template dropped where the sequence does not reach yet is swapped once it does.
        [Test]
        public void LinkedTemplateOutsideTheSequence_IsSwappedWhenItArrives() {
            var (root, _) = Sequence(recorded: false);
            var detached = new SequentialContainer { Name = "Detached" };
            Drop(detached, Template().CreateLinkedContainer());
            var copy = (CVContainer)((LinkedTemplateContainer)detached.Items.Single()).Items.Single();
            scheduled.Should().BeEmpty();

            root.Add(detached);
            RunScheduled();

            detached.Items.Should().Equal(copy);
        }

        [Test]
        public void DuplicatedLinkedTemplate_TheDuplicateIsSwapped() {
            var (_, holder) = Sequence();
            var linked = new LinkedTemplateContainer();
            holder.Add(linked);
            linked.MaterializeFromTemplate(Template());
            toasts.Clear();

            Drop(holder, linked, duplicate: true);
            RunScheduled();

            holder.Items.Should().HaveCount(2);
            holder.Items[0].Should().BeSameAs(linked);
            holder.Items[1].Should().BeOfType<CVContainer>();
            toasts.Should().ContainSingle().Which.Should().Contain("was added as a copy");
        }

        // NINA builds a linked template's content when it is expanded or run; that one is not swapped but flagged, with
        // one toast per linked template, however often NINA builds it again.
        [Test]
        public void LinkedTemplateBuiltWhereItIs_IsFlagged_WithOneToast() {
            var (root, holder) = Sequence();
            var template = Template();
            var linked = new LinkedTemplateContainer();
            holder.Add(linked);

            linked.MaterializeFromTemplate(template);
            var inside = (CVContainer)linked.Items.Single();
            inside.Validate().Should().BeFalse();
            inside.Issues.Should().Equal(CVContainer.LinkedTemplateIssue);
            linked.MaterializeFromTemplate(template);
            var other = new SequentialContainer();
            root.Add(other);
            other.Add(linked);

            scheduled.Should().BeEmpty();
            toasts.Should().Equal("\"CV Template\" is a NINA linked template, so its Constant/Variable Container keeps its variables to itself. "
                + "Delete the linked template and drag the template in without Ctrl to add a copy.");
        }
    }
}
