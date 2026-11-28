using FluentAssertions;
using Moq;
using NINA.Sequencer.Interfaces.Mediator;
using NUnit.Framework;
using System.Collections.Generic;
using System.Linq;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ──────────────────────────────────────────────────────────────
    // ArgumentItem
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class ArgumentItemTests {

        [Test]
        public void Constructor_SetsName() {
            var item = new ArgumentItem("myArg");
            item.Name.Should().Be("myArg");
        }

        [Test]
        public void NameSetter_UpdatesName() {
            var item = new ArgumentItem("first");
            item.Name = "second";
            item.Name.Should().Be("second");
        }

        [TestCase("a")]
        [TestCase("MyArg")]
        [TestCase("arg1")]
        public void Constructor_VariousNames(string name) {
            new ArgumentItem(name).Name.Should().Be(name);
        }
    }

    // ──────────────────────────────────────────────────────────────
    // DefineFunction — property and argument management
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class DefineFunctionTests {

        private Mock<ISequenceMediator> _mediatorMock = null!;

        [SetUp]
        public void SetUp() {
            _mediatorMock = new Mock<ISequenceMediator>();
        }

        private DefineFunction Create() =>
            new DefineFunction(_mediatorMock.Object);

        // ----------------------------------------------------------
        // Initial state
        // ----------------------------------------------------------

        [Test]
        public void Constructor_ArgumentsCollectionIsEmpty() {
            Create().Arguments.Should().BeEmpty();
        }

        [Test]
        public void Constructor_FunctionNameIsEmpty() {
            Create().FunctionName.Should().BeEmpty();
        }

        [Test]
        public void Constructor_CommandsAreNotNull() {
            var sut = Create();
            sut.AddArgumentCommand.Should().NotBeNull();
            sut.RemoveArgumentCommand.Should().NotBeNull();
        }

        // ----------------------------------------------------------
        // FunctionName propagates to Name
        // ----------------------------------------------------------

        [Test]
        public void FunctionName_WhenSet_UpdatesName() {
            var sut = Create();
            sut.FunctionName = "MyFunction";
            sut.Name.Should().Be("MyFunction");
        }

        [Test]
        public void FunctionName_WhenSetToEmpty_NameIsNotOverwritten() {
            var sut = Create();
            sut.FunctionName = "Initial";
            sut.FunctionName = "";            // empty → Name should NOT change
            sut.Name.Should().Be("Initial");
        }

        [Test]
        public void FunctionName_WhenSetToWhitespace_NameIsNotOverwritten() {
            var sut = Create();
            sut.FunctionName = "Initial";
            sut.FunctionName = "   ";
            sut.Name.Should().Be("Initial");
        }

        // ----------------------------------------------------------
        // Argument list management
        // ----------------------------------------------------------

        [Test]
        public void AddArgumentCommand_AddsArgumentWithGeneratedName() {
            var sut = Create();
            sut.AddArgumentCommand.Execute(null);
            sut.Arguments.Should().HaveCount(1);
            sut.Arguments[0].Name.Should().Be("arg1");
        }

        [Test]
        public void AddArgumentCommand_SecondCall_IncrementsIndex() {
            var sut = Create();
            sut.AddArgumentCommand.Execute(null);
            sut.AddArgumentCommand.Execute(null);
            sut.Arguments.Should().HaveCount(2);
            sut.Arguments[1].Name.Should().Be("arg2");
        }

        [Test]
        public void RemoveArgumentCommand_RemovesSpecifiedArgument() {
            var sut = Create();
            sut.AddArgumentCommand.Execute(null);
            sut.AddArgumentCommand.Execute(null);
            var toRemove = sut.Arguments[0];

            sut.RemoveArgumentCommand.Execute(toRemove);

            sut.Arguments.Should().HaveCount(1);
            sut.Arguments.Should().NotContain(toRemove);
        }

        [Test]
        public void RemoveArgumentCommand_WhenArgumentNotInList_IsNoOp() {
            var sut = Create();
            sut.AddArgumentCommand.Execute(null);
            var notInList = new ArgumentItem("x");

            sut.RemoveArgumentCommand.Execute(notInList);

            sut.Arguments.Should().HaveCount(1);
        }

        [Test]
        public void RemoveArgumentCommand_WithNull_IsNoOp() {
            var sut = Create();
            sut.AddArgumentCommand.Execute(null);

            sut.RemoveArgumentCommand.Execute(null);

            sut.Arguments.Should().HaveCount(1);
        }

        // ----------------------------------------------------------
        // Validate — with null parent (unattached)
        // When DefineFunction has no parent, Validate() should
        // report no issues regardless of FunctionName validity,
        // because validation only applies inside a sequence.
        // ----------------------------------------------------------

        [Test]
        public void Validate_UnattachedWithEmptyFunctionName_ReturnsTrue() {
            var sut = Create();
            sut.FunctionName = "";

            sut.Validate().Should().BeTrue();
            sut.Issues.Should().BeEmpty();
        }

        [Test]
        public void Validate_UnattachedWithValidFunctionName_ReturnsTrue() {
            var sut = Create();
            sut.FunctionName = "ValidName";

            sut.Validate().Should().BeTrue();
            sut.Issues.Should().BeEmpty();
        }

        [Test]
        public void Validate_UnattachedWithInvalidFunctionName_StillReturnsTrue() {
            var sut = Create();
            sut.FunctionName = "123invalid";

            sut.Validate().Should().BeTrue("validation is skipped when unattached");
        }

        // ----------------------------------------------------------
        // Clone
        // ----------------------------------------------------------

        [Test]
        public void Clone_PreservesFunctionNameAndArguments() {
            var sut = Create();
            sut.FunctionName = "Cloned";
            sut.AddArgumentCommand.Execute(null);
            sut.AddArgumentCommand.Execute(null);

            var clone = (DefineFunction)sut.Clone();

            clone.FunctionName.Should().Be("Cloned");
            clone.Arguments.Should().HaveCount(2);
            clone.Arguments[0].Name.Should().Be("arg1");
            clone.Arguments[1].Name.Should().Be("arg2");
        }

        [Test]
        public void Clone_ArgumentsAreNewInstances() {
            var sut = Create();
            sut.AddArgumentCommand.Execute(null);

            var clone = (DefineFunction)sut.Clone();

            clone.Arguments[0].Should().NotBeSameAs(sut.Arguments[0]);
        }
    }

    // ──────────────────────────────────────────────────────────────
    // ExpressionArg
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class ExpressionArgTests {

        [Test]
        public void DefaultConstructor_LabelIsEmpty() {
            var arg = new ExpressionArg();
            arg.Label.Should().BeEmpty();
        }

        [Test]
        public void DefaultConstructor_ExpressionIsNotNull() {
            var arg = new ExpressionArg();
            arg.Expression.Should().NotBeNull();
        }

        [Test]
        public void LabeledConstructor_SetsLabel() {
            var arg = new ExpressionArg("myLabel", null!);
            arg.Label.Should().Be("myLabel");
        }

        [Test]
        public void LabeledConstructor_ExpressionIsNotNull() {
            var arg = new ExpressionArg("x", null!);
            arg.Expression.Should().NotBeNull();
        }

        [Test]
        public void LabeledConstructor_ExpressionHasDoubleType() {
            var arg = new ExpressionArg("x", null!);
            arg.Expression.Type.Should().Be("Double");
        }

        [Test]
        public void LabeledConstructor_ExpressionDefaultIsZero() {
            var arg = new ExpressionArg("x", null!);
            arg.Expression.Default.Should().Be(0.0);
        }

        [Test]
        public void LabelSetter_UpdatesLabel() {
            var arg = new ExpressionArg("old", null!);
            arg.Label = "new";
            arg.Label.Should().Be("new");
        }
    }
}
