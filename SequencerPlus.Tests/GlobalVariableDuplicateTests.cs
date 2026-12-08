using FluentAssertions;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using NINA.Core.Model;
using NINA.Sequencer.Container;
using NUnit.Framework;
using System.Runtime.CompilerServices;

namespace NINA.Plugin.SequencerPlus.Tests {

    // A duplicated Global Variable that is renamed must not stay linked to the original:
    // the original keeps its name, and Set Variable on it leaves the copy alone.
    [TestFixture]
    public class GlobalVariableDuplicateTests {

        [SetUp]
        public void ResetSymbolState() {
            Symbol.SymbolCache.Clear();
            Symbol.Orphans.Clear();
            Symbol.SequencerPlusPluginObject ??= (SequencerPlusPlugin)RuntimeHelpers.GetUninitializedObject(typeof(SequencerPlusPlugin));
        }

        // A saved sequence holds each item without its parent; the loader attaches it again
        private sealed class WithoutParent : DefaultContractResolver {
            protected override IList<JsonProperty> CreateProperties(Type type, MemberSerialization memberSerialization) {
                return base.CreateProperties(type, memberSerialization).Where(p => p.PropertyName != "Parent").ToList();
            }
        }

        private static readonly JsonSerializerSettings SaveSettings = new JsonSerializerSettings { ContractResolver = new WithoutParent() };

        private static (SequenceRootContainer root, SequentialContainer container) Sequence() {
            var root = new SequenceRootContainer();
            var container = new SequentialContainer();
            root.Add(container);
            return (root, container);
        }

        private static SetGlobalVariable Declare(SequentialContainer container, string name, string value) {
            var gv = new SetGlobalVariable { Identifier = name, OriginalDefinition = value };
            container.Add(gv);
            return gv;
        }

        private static SetGlobalVariable Paste(SequentialContainer container, SetGlobalVariable original) {
            var copy = (SetGlobalVariable)original.Clone();
            container.Add(copy);
            return copy;
        }

        private static void Run(SetGlobalVariable gv) {
            gv.Execute(new Progress<ApplicationStatus>(), CancellationToken.None).Wait();
        }

        // What Set Variable does once it has found its target
        private static void SetVariable(SequentialContainer context, string name, string value) {
            Symbol sym = Symbol.FindSymbol(name, context);
            sym.Should().NotBeNull();
            sym.Definition = value;
            Symbol.SymbolDirty(sym);
        }

        private static object ValueOf(string name) {
            Symbol sym = Symbol.FindGlobalSymbol(name);
            sym.Should().NotBeNull();
            sym.Expr.Evaluate();
            return sym.Expr.Value;
        }

        [Test]
        public void RenamedCopy_OriginalKeepsItsName() {
            var (_, container) = Sequence();
            var original = Declare(container, "Obj1_G", "1");
            var copy = Paste(container, original);

            copy.Identifier = "Obj2_G";

            Symbol.FindGlobalSymbol("Obj1_G").Should().BeSameAs(original);
            Symbol.FindGlobalSymbol("Obj2_G").Should().BeSameAs(copy);
        }

        [Test]
        public void RenamedCopy_SetVariableOnOriginal_LeavesCopyAlone() {
            var (_, container) = Sequence();
            var original = Declare(container, "Obj1_G", "1");
            var copy = Paste(container, original);
            copy.Identifier = "Obj2_G";
            copy.OriginalDefinition = "2";

            Run(original);
            Run(copy);
            SetVariable(container, "Obj1_G", "5");

            ValueOf("Obj1_G").Should().Be(5.0);
            ValueOf("Obj2_G").Should().Be(2.0);
        }

        [Test]
        public void RenamedCopy_SetVariableOnCopy_LeavesOriginalAlone() {
            var (_, container) = Sequence();
            var original = Declare(container, "Obj1_G", "1");
            var copy = Paste(container, original);
            copy.Identifier = "Obj2_G";
            copy.OriginalDefinition = "2";

            Run(original);
            Run(copy);
            SetVariable(container, "Obj2_G", "7");

            ValueOf("Obj1_G").Should().Be(1.0);
            ValueOf("Obj2_G").Should().Be(7.0);
        }

        [Test]
        public void PastedCopy_KeepsTheNameButIsFlaggedUntilRenamed() {
            var (_, container) = Sequence();
            var original = Declare(container, "Obj1_G", "1");
            var copy = Paste(container, original);

            copy.Identifier.Should().Be("Obj1_G");
            copy.IsUnregisteredGlobal.Should().BeTrue();
            Symbol.FindGlobalSymbol("Obj1_G").Should().BeSameAs(original);
            copy.Validate();
            copy.Issues.Should().Contain(Symbol.AlreadyDefined("Obj1_G"));

            copy.Identifier = "Obj2_G";

            copy.IsUnregisteredGlobal.Should().BeFalse();
            copy.Validate();
            copy.Issues.Should().NotContain(Symbol.AlreadyDefined("Obj2_G"));
            original.Validate();
            original.Issues.Should().NotContain(Symbol.AlreadyDefined("Obj1_G"));
        }

        [Test]
        public void SameNameDeclaredTwice_SecondIsFlagged() {
            var (_, container) = Sequence();
            var first = Declare(container, "Obj1_G", "1");
            var second = Declare(container, "Obj1_G", "3");

            second.IsUnregisteredGlobal.Should().BeTrue();
            second.Validate().Should().BeFalse();
            second.Issues.Should().Contain(Symbol.AlreadyDefined("Obj1_G"));
            Symbol.FindGlobalSymbol("Obj1_G").Should().BeSameAs(first);
        }

        [Test]
        public void OriginalDeleted_UnrenamedCopyTakesTheName() {
            var (_, container) = Sequence();
            var original = Declare(container, "Obj1_G", "1");
            var copy = Paste(container, original);

            container.Remove(original);
            copy.Validate();

            copy.IsUnregisteredGlobal.Should().BeFalse();
            copy.Issues.Should().NotContain(Symbol.AlreadyDefined("Obj1_G"));
            Symbol.FindGlobalSymbol("Obj1_G").Should().BeSameAs(copy);
        }

        [Test]
        public void CopyDeletedBeforeRename_OriginalKeepsItsName() {
            var (_, container) = Sequence();
            var original = Declare(container, "Obj1_G", "1");
            var copy = Paste(container, original);

            container.Remove(copy);

            Symbol.FindGlobalSymbol("Obj1_G").Should().BeSameAs(original);
        }

        [Test]
        public void CopyRenamedBack_OriginalKeepsItsName() {
            var (_, container) = Sequence();
            var original = Declare(container, "Obj1_G", "1");
            var copy = Paste(container, original);
            copy.Identifier = "Obj2_G";

            copy.Identifier = "Obj1_G";

            Symbol.FindGlobalSymbol("Obj1_G").Should().BeSameAs(original);
            Symbol.FindGlobalSymbol("Obj2_G").Should().BeNull();
        }

        [Test]
        public void RenamedOriginal_FreesItsOldName() {
            var (_, container) = Sequence();
            var original = Declare(container, "Obj1_G", "1");

            original.Identifier = "Obj3_G";

            Symbol.FindGlobalSymbol("Obj1_G").Should().BeNull();
            Symbol.FindGlobalSymbol("Obj3_G").Should().BeSameAs(original);
        }

        [Test]
        public void SaveAndReload_EachVariableKeepsItsOwnName() {
            var (oldRoot, oldContainer) = Sequence();
            var original = Declare(oldContainer, "Obj1_G", "1");
            var copy = Paste(oldContainer, original);
            copy.Identifier = "Obj2_G";
            copy.OriginalDefinition = "2";

            string json1 = JsonConvert.SerializeObject(original, SaveSettings);
            string json2 = JsonConvert.SerializeObject(copy, SaveSettings);

            // Loading the saved sequence replaces the root; the old one stays as it was
            var (_, container) = Sequence();
            var reloaded1 = JsonConvert.DeserializeObject<SetGlobalVariable>(json1)!;
            var reloaded2 = JsonConvert.DeserializeObject<SetGlobalVariable>(json2)!;
            container.Add(reloaded1);
            container.Add(reloaded2);

            Symbol.FindGlobalSymbol("Obj1_G").Should().BeSameAs(reloaded1);
            Symbol.FindGlobalSymbol("Obj2_G").Should().BeSameAs(reloaded2);

            Run(reloaded1);
            Run(reloaded2);
            SetVariable(container, "Obj1_G", "5");

            ValueOf("Obj1_G").Should().Be(5.0);
            ValueOf("Obj2_G").Should().Be(2.0);
        }

        [Test]
        public void ReloadedSequence_TakesOverNamesFromThePreviousSequence() {
            var (_, oldContainer) = Sequence();
            Declare(oldContainer, "Obj1_G", "1");

            var (_, container) = Sequence();
            var reloaded = Declare(container, "Obj1_G", "1");

            Symbol.FindGlobalSymbol("Obj1_G").Should().BeSameAs(reloaded);
        }

        [Test]
        public void DeletedVariable_NameCanBeDeclaredAgain() {
            var (_, container) = Sequence();
            var original = Declare(container, "Obj1_G", "1");
            container.Remove(original);

            var fresh = Declare(container, "Obj1_G", "1");

            Symbol.FindGlobalSymbol("Obj1_G").Should().BeSameAs(fresh);
        }
    }
}
