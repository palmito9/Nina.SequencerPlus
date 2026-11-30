using FluentAssertions;
using Moq;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Editing;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // NINA's editor records a pick in the template drop-down as one bound value and undoes it through the setter.
    // Template by Reference and Call Function ignore null there, because the view sends one whenever the templates
    // reload, so undoing the first pick failed ("Sequence edit replay failed") and blocked older undo, and undoing a
    // Call Function switch lost the argument values (SPT C2). Both now give the editor a snapshot of the template,
    // its name and the content or the arguments. A template dropped onto a Template by Reference's content area
    // selects it again, as in v3, and is recorded as one undo step.
    // ----------------------------------------------------------
    [TestFixture]
    public class TemplatePickUndoTests {

        private Dictionary<string, TemplatedSequenceContainer> templates = null!;

        [SetUp]
        public void SetUp() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
            templates = new Dictionary<string, TemplatedSequenceContainer>();
            TemplateReferencingContainer.TemplateLookupOverride = name => templates.TryGetValue(name, out var t) ? t : null;
        }

        [TearDown]
        public void TearDown() {
            TemplateReferencingContainer.TemplateLookupOverride = null;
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

        private TemplatedSequenceContainer Template(string name, params ISequenceItem[] items) {
            var container = new SequentialContainer { Name = name };
            foreach (var item in items) container.Add(item);
            var template = new TemplatedSequenceContainer(null, "User", container);
            templates[name] = template;
            return template;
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

        private static TemplateByReference Reference() =>
            new TemplateByReference(new Mock<ISequenceMediator>().Object, new Mock<IProfileService>().Object);

        private static CallFunction Call() => new CallFunction(new Mock<ISequenceMediator>().Object);

        private static string Arguments(CallFunction call) =>
            string.Join(", ", call.Arguments.Select(a => a.Label + "=" + a.Expression.Definition));

        private static string RepositoryRoot() {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent) {
                if (File.Exists(Path.Combine(directory.FullName, "SequencerPlus.sln"))) return directory.FullName;
            }
            throw new DirectoryNotFoundException("SequencerPlus.sln not found above " + AppContext.BaseDirectory);
        }

        // SPT C2: select a template in an empty Template by Reference, then undo.
        [Test]
        public void TemplateByReference_FirstPick_UndoGoesBackToNoTemplate() {
            var leaf = Template("LEAF", new HistoryItem("Leaf item"));
            var (_, outer) = Live();
            var reference = Reference();
            outer.Add(reference);

            var edit = RecordPick(reference, () => reference.SelectedTemplate = leaf);
            var content = reference.Items.Single();

            EditorHistory.Undo(edit);
            reference.SelectedTemplate.Should().BeNull();
            reference.TemplateName.Should().BeNull();
            reference.Items.Should().BeEmpty();

            EditorHistory.Redo(edit);
            reference.SelectedTemplate.Should().BeSameAs(leaf);
            reference.TemplateName.Should().Be("LEAF");
            reference.Items.Should().Equal(content);
            content.Parent.Should().BeSameAs(reference);
        }

        // SPT C2: switch the Template by Reference to another template; undo and redo follow each step.
        [Test]
        public void TemplateByReference_Switch_UndoAndRedoFollowEachStep() {
            var basic = Template("BASIC", new HistoryItem("Basic item"));
            var leaf = Template("LEAF", new HistoryItem("Leaf item"));
            var (_, outer) = Live();
            var reference = Reference();
            outer.Add(reference);
            reference.SelectedTemplate = basic;
            var basicContent = reference.Items.Single();

            var edit = RecordPick(reference, () => reference.SelectedTemplate = leaf);
            var leafContent = reference.Items.Single();

            EditorHistory.Undo(edit);
            reference.SelectedTemplate.Should().BeSameAs(basic);
            reference.TemplateName.Should().Be("BASIC");
            reference.Items.Should().Equal(basicContent);
            basicContent.Parent.Should().BeSameAs(reference);

            EditorHistory.Redo(edit);
            reference.SelectedTemplate.Should().BeSameAs(leaf);
            reference.TemplateName.Should().Be("LEAF");
            reference.Items.Should().Equal(leafContent);
        }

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

        // v3: a template dropped onto the content area selects it; one undo step brings the former one back.
        [Test]
        public void TemplateByReference_Drop_SelectsTheTemplate_AndUndoRestoresTheFormerOne() {
            var basic = Template("BASIC", new HistoryItem("Basic item"));
            var leaf = Template("LEAF", new HistoryItem("Leaf item"));
            var (root, outer) = Live();
            var reference = Reference();
            outer.Add(reference);
            reference.SelectedTemplate = basic;
            var basicContent = reference.Items.Single();

            var edit = EditorHistory.Record(root, () => reference.DropIntoTemplateCommand.Execute(new DropIntoParameters(leaf)));
            reference.SelectedTemplate.Should().BeSameAs(leaf);
            var leafContent = reference.Items.Single();

            EditorHistory.Undo(edit);
            reference.SelectedTemplate.Should().BeSameAs(basic);
            reference.TemplateName.Should().Be("BASIC");
            reference.Items.Should().Equal(basicContent);
            basicContent.Parent.Should().BeSameAs(reference);

            EditorHistory.Redo(edit!);
            reference.SelectedTemplate.Should().BeSameAs(leaf);
            reference.TemplateName.Should().Be("LEAF");
            reference.Items.Should().Equal(leafContent);
        }

        [Test]
        public void TemplateByReference_DropOntoAnEmptyOne_UndoGoesBackToNoTemplate() {
            var leaf = Template("LEAF", new HistoryItem("Leaf item"));
            var (root, outer) = Live();
            var reference = Reference();
            outer.Add(reference);

            var edit = EditorHistory.Record(root, () => reference.DropIntoTemplateCommand.Execute(new DropIntoParameters(leaf)));
            reference.TemplateName.Should().Be("LEAF");

            EditorHistory.Undo(edit);
            reference.SelectedTemplate.Should().BeNull();
            reference.TemplateName.Should().BeNull();
            reference.Items.Should().BeEmpty();
        }

        // An edit elsewhere is not disturbed by the selection the editor now captures for each Template by Reference.
        [Test]
        public void EditNextToATemplateByReference_UndoesAsBefore() {
            var basic = Template("BASIC", new HistoryItem("Basic item"));
            var (root, outer) = Live();
            var reference = Reference();
            outer.Add(reference);
            reference.SelectedTemplate = basic;
            var other = new HistoryItem("Other");
            outer.Add(other);

            var edit = EditorHistory.Record(root, () => other.Detach());

            EditorHistory.Undo(edit);
            outer.Items.Should().Equal(reference, other);
            reference.SelectedTemplate.Should().BeSameAs(basic);
        }

        // Every other field keeps NINA's automatic capture.
        [Test]
        public void OtherFields_KeepNinasAutomaticCapture() {
            var reference = Reference();
            reference.TryCapturePropertyState(reference, nameof(TemplateByReference.TemplateName), out var snapshot).Should().BeFalse();
            snapshot.Should().BeNull();

            var call = Call();
            call.TryCapturePropertyState(call, nameof(CallFunction.Result), out snapshot).Should().BeFalse();
            call.TryCapturePropertyState(call.Arguments, "SelectedTemplate", out snapshot).Should().BeFalse();
            snapshot.Should().BeNull();
        }

        // The drop zone's data context is the Template by Reference (v3 bound it to a TemplateContainer, which v4 no
        // longer shows): its command must be a public property of Template by Reference, and the drop is recorded.
        [Test]
        public void TemplateDropTarget_UsesTemplateByReferencesCommandAndIsRecorded() {
            var xaml = XDocument.Load(Path.Combine(RepositoryRoot(), "SequencerPlus", "Views", "WhenTemplates.xaml"));

            var drop = xaml.Descendants()
                .Where(e => e.Name.LocalName == "DropIntoBehavior" && (string?)e.Attribute("OnDropCommand") == "DropIntoTemplateCommand")
                .Should().ContainSingle().Which;
            ((string?)drop.Attribute("RecordSequenceStructure")).Should().Be("True");
            var zone = drop.Ancestors().First(e => e.Name.LocalName == "Grid");
            zone.Attribute("DataContext").Should().BeNull("the drop zone's data context is the Template by Reference");
            typeof(TemplateByReference).GetProperty("DropIntoTemplateCommand", BindingFlags.Public | BindingFlags.Instance).Should().NotBeNull();
        }
    }
}
