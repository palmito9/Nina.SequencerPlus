using FluentAssertions;
using Moq;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem.Expressions;
using NUnit.Framework;

namespace NINA.Plugin.SequencerPlus.Tests {

    [TestFixture]
    public class CVContainerScopeTests {

        private sealed class CountingVariable : Variable {
            public int AfterParentChangedCount;
            public override void AfterParentChanged() {
                AfterParentChangedCount++;
                base.AfterParentChanged();
            }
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

        private static (SequenceRootContainer root, SequentialContainer outer, CVContainer cv, CountingVariable variable) BuildDetached(string identifier = "test") {
            var root = new SequenceRootContainer();
            var outer = new SequentialContainer();
            root.Add(outer);
            var cv = new CVContainer(new Mock<ISequenceMediator>().Object);
            var variable = new CountingVariable { Identifier = identifier };
            cv.Items.Add(variable);
            variable.AttachNewParent(cv);
            variable.AfterParentChangedCount = 0;
            return (root, outer, cv, variable);
        }

        [Test]
        public void AttachingContainer_NotifiesEachVariableOnce_AndKeepsItInTheContainer() {
            var (_, outer, cv, variable) = BuildDetached();

            outer.Add(cv);

            variable.AfterParentChangedCount.Should().Be(1,
                "each notification rebuilds the variable's expressions; it must not be repeated");
            variable.Parent.Should().BeSameAs(cv, "containment stays normal so delete/move/drag work");
        }

        [Test]
        public void Variable_IsVisibleFromTheContainersParentScope() {
            var (_, outer, cv, variable) = BuildDetached();

            outer.Add(cv);

            UserSymbol.FindSymbol("test", outer).Should().BeSameAs(variable,
                "a sibling of the container resolves symbols starting from the container's parent");
            UserSymbol.FindSymbol("test", cv).Should().BeSameAs(variable);
        }

        [Test]
        public void DeletingVariable_RemovesItFromContainerAndParentScope() {
            var (_, outer, cv, variable) = BuildDetached();
            outer.Add(cv);

            variable.Detach();

            cv.Items.Should().NotContain(variable);
            variable.Parent.Should().BeNull();
            UserSymbol.FindSymbol("test", outer).Should().BeNull();
        }

        [Test]
        public void MovingContainer_MovesTheParentScopeEntry() {
            var (root, outer, cv, variable) = BuildDetached();
            var other = new SequentialContainer();
            root.Add(other);
            outer.Add(cv);

            outer.Remove(cv);
            other.Add(cv);

            UserSymbol.FindSymbol("test", outer).Should().BeNull();
            UserSymbol.FindSymbol("test", other).Should().BeSameAs(variable);
        }

        [Test]
        public void RenamingVariable_IsPickedUpOnValidate() {
            var (_, outer, cv, variable) = BuildDetached();
            outer.Add(cv);

            variable.Identifier = "renamed";
            cv.Validate();

            UserSymbol.FindSymbol("renamed", outer).Should().BeSameAs(variable);
            UserSymbol.FindSymbol("test", outer).Should().BeNull("the old name must not linger in the parent scope");
        }

        [Test]
        public void LegacyState_ItemParentedToTheContainersParent_IsReattachedAndItsEntryAdopted() {
            // The earlier re-scoping design left the variable's Parent pointing at the container's
            // parent, where NINA itself registered it.
            var root = new SequenceRootContainer();
            var outer = new SequentialContainer();
            root.Add(outer);
            var cv = new CVContainer(new Mock<ISequenceMediator>().Object);
            var variable = new CountingVariable { Identifier = "test" };
            cv.Items.Add(variable);
            variable.AttachNewParent(outer);
            variable.AfterParentChangedCount = 0;

            outer.Add(cv);

            variable.Parent.Should().BeSameAs(cv);
            variable.AfterParentChangedCount.Should().Be(1);
            UserSymbol.FindSymbol("test", outer).Should().BeSameAs(variable);

            variable.Detach();

            UserSymbol.FindSymbol("test", outer).Should().BeNull("the adopted entry is owned and cleaned up");
        }

        [Test]
        public void NonSymbolItems_KeepTheContainerAsParent() {
            var (_, outer, cv, _) = BuildDetached();
            var instruction = new CountingInstruction();
            cv.Items.Add(instruction);
            instruction.AttachNewParent(cv);

            outer.Add(cv);

            instruction.Parent.Should().BeSameAs(cv);
        }
    }
}
