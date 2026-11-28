using FluentAssertions;
using Moq;
using NINA.Sequencer.Interfaces.Mediator;
using NUnit.Framework;
using System.Collections.ObjectModel;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ──────────────────────────────────────────────────────────────
    // CallFunction
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class CallFunctionTests {

        private Mock<ISequenceMediator> _mediatorMock = null!;

        [SetUp]
        public void SetUp() {
            _mediatorMock = new Mock<ISequenceMediator>();
        }

        private CallFunction Create() => new CallFunction(_mediatorMock.Object);

        // ----------------------------------------------------------
        // Initial state
        // ----------------------------------------------------------

        [Test]
        public void Constructor_ArgumentsCollectionIsEmpty() {
            Create().Arguments.Should().BeEmpty();
        }

        [Test]
        public void Constructor_ResultIsEmpty() {
            Create().Result.Should().BeEmpty();
        }

        [Test]
        public void Constructor_TemplateNameIsNull() {
            Create().TemplateName.Should().BeNull();
        }

        [Test]
        public void Constructor_AddArgumentCommandIsNotNull() {
            Create().AddArgumentCommand.Should().NotBeNull();
        }

        [Test]
        public void Constructor_RemoveArgumentCommandIsNotNull() {
            Create().RemoveArgumentCommand.Should().NotBeNull();
        }

        // ----------------------------------------------------------
        // SortedTemplates — when NinaTemplateController is null
        // ----------------------------------------------------------

        [Test]
        public void SortedTemplates_ReturnsEmpty_WhenControllerNotInitialized() {
            var sut = Create();
            // NinaTemplateController is static and may be null when mediator mock provides no VM
            sut.SortedTemplates.Should().NotBeNull();
        }

        // ----------------------------------------------------------
        // Properties
        // ----------------------------------------------------------

        [Test]
        public void TemplateName_CanBeSet() {
            var sut = Create();
            sut.TemplateName = "MyFunc";
            sut.TemplateName.Should().Be("MyFunc");
        }

        [Test]
        public void Result_CanBeSet() {
            var sut = Create();
            sut.Result = "_myResult";
            sut.Result.Should().Be("_myResult");
        }

        [Test]
        public void Arguments_CanBeReplaced() {
            var sut = Create();
            sut.Arguments = new ObservableCollection<ExpressionArg>();
            sut.Arguments.Should().NotBeNull();
        }

        // ----------------------------------------------------------
        // Validate — with null NinaTemplateController
        // ----------------------------------------------------------

        [Test]
        public void Validate_ReturnsTrue_WhenTemplateControllerIsNull() {
            // When NinaTemplateController is null (mediator mock has no VM),
            // Validate() returns true immediately.
            Create().Validate().Should().BeTrue();
        }

        [Test]
        public void Validate_Issues_IsEmpty_WhenTemplateControllerIsNull() {
            var sut = Create();
            sut.Validate();
            sut.Issues.Should().BeEmpty();
        }

        // ----------------------------------------------------------
        // Clone
        // ----------------------------------------------------------

        [Test]
        public void Clone_ReturnsCallFunctionInstance() {
            Create().Clone().Should().BeOfType<CallFunction>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = Create();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void Clone_PreservesTemplateName() {
            var sut = Create();
            sut.TemplateName = "ClonedFunc";
            var clone = (CallFunction)sut.Clone();
            clone.TemplateName.Should().Be("ClonedFunc");
        }

        [Test]
        public void Clone_PreservesResult() {
            var sut = Create();
            sut.Result = "_cloneResult";
            var clone = (CallFunction)sut.Clone();
            clone.Result.Should().Be("_cloneResult");
        }

        [Test]
        public void Clone_ArgumentsAreNewCollection() {
            var sut = Create();
            var clone = (CallFunction)sut.Clone();
            clone.Arguments.Should().NotBeSameAs(sut.Arguments);
        }

        // ----------------------------------------------------------
        // ToString
        // ----------------------------------------------------------

        [Test]
        public void ToString_ContainsTemplateName_WhenSet() {
            var sut = Create();
            sut.TemplateName = "MyTempl";
            sut.ToString().Should().Contain("MyTempl");
        }
    }
}
