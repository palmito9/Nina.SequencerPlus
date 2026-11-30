using FluentAssertions;
using Moq;
using Newtonsoft.Json.Linq;
using NINA.Core.Model;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Expressions;
using NINA.Sequencer.Serialization;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Utility.DateTimeProvider;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // Save, Save As and a Save Sequence instruction during a run serialize the live sequence.  For Each's loop
    // condition and the generated content of Template by Reference and Call Function are written as empty lists,
    // as before, but the live instruction is no longer changed: S+'s save hooks swapped in a new loop condition
    // and copies of the content, which stopped a running For Each assigning its variables (to-do 21), left the
    // content detached (to-do 20, SPT C6) and made NINA's undo refuse earlier edits (to-do 19, SPT C3).
    // ----------------------------------------------------------
    [TestFixture]
    public class SaveKeepsLiveListsTests {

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

        private static string Save(ISequenceContainer root) =>
            new SequenceJsonConverter(new SequencerPlusUpgraderStage8Tests.FakeSequencerFactory()).Serialize(root);

        // The instructions' saved JSON objects of the given type, wherever they are in the file.
        private static List<JObject> Saved(string json, Type type) {
            string typeName = type.FullName + ", " + type.Assembly.GetName().Name;
            return JObject.Parse(json).DescendantsAndSelf().OfType<JObject>()
                .Where(o => (string?)o["$type"] == typeName).ToList();
        }

        // Records the loop variable on every pass and saves the sequence on the given pass.
        private sealed class SaveDuringRun : SequenceItem {
            public Func<ISequenceContainer> Root = null!;
            public string VariableName = "";
            public int SaveAt;
            public readonly List<string> Seen = new List<string>();
            private int runs;

            public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
                runs++;
                Seen.Add(UserSymbol.FindSymbol(VariableName, Parent)?.Expr.Definition ?? "(none)");
                if (runs == SaveAt) Save(Root());
                return Task.CompletedTask;
            }

            public override object Clone() => new SaveDuringRun();
        }

        // Clones registered prototypes, as NINA's SequencerFactory does; other containers by Activator.
        private sealed class PrototypeSequencerFactory : ISequencerFactory {
            public IList<ISequenceCondition> Conditions { get; } = new List<ISequenceCondition>();
            public IList<ISequenceContainer> Container { get; } = new List<ISequenceContainer>();
            public IList<ISequenceItem> Items { get; } = new List<ISequenceItem>();
            public IList<ISequenceTrigger> Triggers { get; } = new List<ISequenceTrigger>();
            public IList<IDateTimeProvider> DateTimeProviders { get; } = new List<IDateTimeProvider>();
            public IList<ISequenceEntityUpgrader> Upgraders { get; } = new List<ISequenceEntityUpgrader>();
            public ICollectionView ItemsView { get; } = null!;
            public ICollectionView InstructionsView { get; } = null!;
            public ICollectionView ConditionsView { get; } = null!;
            public ICollectionView TriggersView { get; } = null!;
            public string ViewFilter { get; set; } = "";
            public T GetCondition<T>() where T : ISequenceCondition => (T)Activator.CreateInstance(typeof(T))!;
            public T GetContainer<T>() where T : ISequenceContainer =>
                (T)(Container.FirstOrDefault(x => x.GetType() == typeof(T))?.Clone() ?? Activator.CreateInstance(typeof(T))!);
            public T GetItem<T>() where T : ISequenceItem =>
                (T)(Items.FirstOrDefault(x => x.GetType() == typeof(T))?.Clone() ?? Activator.CreateInstance(typeof(T))!);
            public T GetTrigger<T>() where T : ISequenceTrigger => (T)Activator.CreateInstance(typeof(T))!;
        }

        private static (SequenceRootContainer root, SequentialContainer outer) Live() {
            var root = new SequenceRootContainer();
            var outer = new SequentialContainer();
            root.Add(outer);
            return (root, outer);
        }

        private static ForEachList ForEach(string list) {
            var loop = new ForEachList { Variable = "slLoop", ListExpression = list };
            loop.Items.Clear();
            loop.Add(new LoopCondition());
            return loop;
        }

        private static TemplateByReference Reference() =>
            new TemplateByReference(new Mock<ISequenceMediator>().Object, new Mock<IProfileService>().Object);

        // To-do 21: For Each over 1;2;3, saved during its first pass, kept the variable at 1 and stopped after two passes.
        [Test]
        public async Task ForEach_SavedDuringItsRun_KeepsAssigningAndCounting() {
            var (root, outer) = Live();
            new GlobalVariable("slLoop", "0", outer);
            var loop = ForEach("1;2;3");
            var body = new SaveDuringRun { Root = () => root, VariableName = "slLoop", SaveAt = 1 };
            loop.Add(body);
            outer.Add(loop);
            loop.Validate();
            var condition = loop.Conditions.Single();

            await loop.Execute(null!, CancellationToken.None);

            body.Seen.Should().Equal("1", "2", "3");
            loop.Conditions.Should().ContainSingle().Which.Should().BeSameAs(condition);
        }

        [Test]
        public void ForEach_Save_KeepsItsLoopConditionAndWritesAnEmptyList() {
            var (root, outer) = Live();
            var loop = ForEach("1;2;3");
            outer.Add(loop);
            var conditions = loop.Conditions;
            var condition = conditions.Single();

            string json = Save(root);

            loop.Conditions.Should().BeSameAs(conditions);
            loop.Conditions.Should().ContainSingle().Which.Should().BeSameAs(condition);
            var saved = Saved(json, typeof(ForEachList)).Single();
            ((JArray)saved["Conditions"]!["$values"]!).Should().BeEmpty();
        }

        // A saved For Each gets its loop condition from NINA's prototype when it is loaded, not from the file: one, not two.
        [Test]
        public void ForEach_SavedAndLoaded_HasOneLoopCondition() {
            var (root, outer) = Live();
            outer.Add(ForEach("1;2;3"));
            string json = Save(root);
            var factory = new PrototypeSequencerFactory();
            factory.Container.Add(new ForEachList());

            var loaded = new SequenceJsonConverter(factory).Deserialize(json);

            var loop = loaded.Items.OfType<SequentialContainer>().Single().Items.OfType<ForEachList>().Single();
            loop.Conditions.Should().ContainSingle().Which.Should().BeOfType<LoopCondition>();
            loop.ListExpression.Should().Be("1;2;3");
        }

        // To-do 20 (SPT C6): after a save the content was a copy whose parent was not the Template by Reference.
        [Test]
        public void TemplateByReference_Save_KeepsItsContentAttachedAndWritesAnEmptyList() {
            var (root, outer) = Live();
            var reference = Reference();
            outer.Add(reference);
            var content = new HistoryItem("Content");
            reference.Add(content);
            var items = reference.Items;

            string json = Save(root);

            reference.Items.Should().BeSameAs(items);
            reference.Items.Should().ContainSingle().Which.Should().BeSameAs(content);
            content.Parent.Should().BeSameAs(reference);
            var saved = Saved(json, typeof(TemplateByReference)).Single();
            ((JArray)saved["Items"]!["$values"]!).Should().BeEmpty();
        }

        [Test]
        public void TemplateByReference_AfterASave_ItsContentStillSeesTheOuterVariables() {
            var (root, outer) = Live();
            new Variable("slOuter", "7", outer);
            var reference = Reference();
            outer.Add(reference);
            reference.Add(new HistoryItem("Content"));

            Save(root);

            UserSymbol.FindSymbol("slOuter", reference.Items.Single().Parent).Should().NotBeNull();
        }

        [Test]
        public void CallFunction_Save_KeepsItsBodyAndWritesAnEmptyList() {
            var (root, outer) = Live();
            var call = new CallFunction(new Mock<ISequenceMediator>().Object);
            outer.Add(call);
            var body = new HistoryItem("Body");
            call.Add(body);
            var items = call.Items;

            string json = Save(root);

            call.Items.Should().BeSameAs(items);
            call.Items.Should().ContainSingle().Which.Should().BeSameAs(body);
            body.Parent.Should().BeSameAs(call);
            var saved = Saved(json, typeof(CallFunction)).Single();
            ((JArray)saved["Items"]!["$values"]!).Should().BeEmpty();
        }

        // To-do 19 (SPT C3): an earlier edit involving these lists could not be undone after a save.
        [Test]
        public void AddedForEach_CanStillBeUndoneAfterASave() {
            var (root, outer) = Live();
            var loop = ForEach("1;2;3");
            loop.Add(new HistoryItem("Body"));

            var edit = EditorHistory.Record(root, () => outer.Add(loop));
            Save(root);

            EditorHistory.Undo(edit);
            outer.Items.Should().BeEmpty();
            EditorHistory.Redo(edit!);
            outer.Items.Should().Equal(loop);
        }

        [Test]
        public void AddedTemplateByReference_CanStillBeUndoneAfterASave() {
            var (root, outer) = Live();
            var reference = Reference();
            reference.Add(new HistoryItem("Content"));

            var edit = EditorHistory.Record(root, () => outer.Add(reference));
            Save(root);

            EditorHistory.Undo(edit);
            outer.Items.Should().BeEmpty();
            EditorHistory.Redo(edit!);
            outer.Items.Should().Equal(reference);
        }

        [Test]
        public void EditInsideTemplateByReferenceContent_CanStillBeUndoneAfterASave() {
            var (root, outer) = Live();
            var reference = Reference();
            outer.Add(reference);
            var a = new HistoryItem("A");
            var b = new HistoryItem("B");
            reference.Add(a);
            reference.Add(b);

            var edit = EditorHistory.Record(root, () => b.Detach());
            Save(root);

            EditorHistory.Undo(edit);
            reference.Items.Should().Equal(a, b);
        }

        // Saving no longer re-adds a loop condition; NINA's prototype gives each For Each its own (Clone).
        [Test]
        public void ForEachClone_HasItsLoopCondition() {
            var clone = (ForEachList)new ForEachList().Clone();

            clone.Conditions.Should().ContainSingle().Which.Should().BeOfType<LoopCondition>();
        }

        // The lists are declared again on these types; reflection by name must still find exactly one.
        [TestCase(typeof(ForEachList), "Conditions")]
        [TestCase(typeof(ForEachInArray), "Conditions")]
        [TestCase(typeof(TemplateByReference), "Items")]
        [TestCase(typeof(CallFunction), "Items")]
        public void ReflectionByName_FindsTheList(Type type, string name) {
            FluentActions.Invoking(() => type.GetProperty(name)).Should().NotThrow();
            type.GetProperty(name)!.PropertyType.Should().Be(name == "Items" ? typeof(IList<ISequenceItem>) : typeof(IList<ISequenceCondition>));
            TypeDescriptor.GetProperties(type).Find(name, false).Should().NotBeNull();
        }
    }
}
