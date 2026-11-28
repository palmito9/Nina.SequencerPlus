using FluentAssertions;
using Moq;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NUnit.Framework;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Call's template drop-down showed empty after its view was rebuilt (collapse and expand) once the templates had
    // been reloaded: the Call kept the template object from before the reload, which the new list no longer holds.
    [TestFixture]
    public class CallTemplateSelectionTests {

        private static readonly FieldInfo ControllerField =
            typeof(Call).GetField("templateController", BindingFlags.Static | BindingFlags.NonPublic)!;

        private TemplateControllerLite controller = null!;
        private object? previousController;

        [SetUp]
        public void SetUp() {
            previousController = ControllerField.GetValue(null);
            controller = (TemplateControllerLite)RuntimeHelpers.GetUninitializedObject(typeof(TemplateControllerLite));
            ControllerField.SetValue(null, controller);
        }

        [TearDown]
        public void TearDown() {
            ControllerField.SetValue(null, previousController);
        }

        private static TemplatedSequenceContainer Template(string name) =>
            new TemplatedSequenceContainer(new Mock<IProfileService>().Object, TemplateControllerLite.DefaultTemplatesGroup,
                new SequentialContainer { Name = name });

        private static Call CreateCall() => new Call(new Mock<ISequenceMediator>().Object, new Mock<IProfileService>().Object);

        [Test]
        public void TemplatesReloaded_SelectedTemplateIsTheReloadedOne() {
            var before = Template("NOTIFY");
            controller.TBRTemplates = new List<TemplatedSequenceContainer> { Template("ALPHA"), before };
            var sut = CreateCall();
            sut.SelectedTemplate = before;

            var after = Template("NOTIFY");
            controller.TBRTemplates = new List<TemplatedSequenceContainer> { Template("ALPHA"), after };

            sut.SelectedTemplate.Should().BeSameAs(after, "the drop-down can only show an item of its current list");
            sut.SortedTemplates.Should().Contain(sut.SelectedTemplate);
            sut.TemplateName.Should().Be("NOTIFY");
        }

        [Test]
        public void NullFromTheView_KeepsTheSelectionAndTheInstructions() {
            var notify = Template("NOTIFY");
            controller.TBRTemplates = new List<TemplatedSequenceContainer> { notify };
            var sut = CreateCall();
            sut.SelectedTemplate = notify;
            sut.Instructions.Add(new CountingInstruction());

            sut.SelectedTemplate = null!;

            sut.SelectedTemplate.Should().BeSameAs(notify);
            sut.TemplateName.Should().Be("NOTIFY");
            sut.Instructions.Items.Should().HaveCount(1, "a refresh of the view must not clear the Call's instructions");
        }

        [Test]
        public void TemplateChosenInTheView_ReplacesTheSelection() {
            var alpha = Template("ALPHA");
            var notify = Template("NOTIFY");
            controller.TBRTemplates = new List<TemplatedSequenceContainer> { alpha, notify };
            var sut = CreateCall();
            sut.SelectedTemplate = notify;

            sut.SelectedTemplate = alpha;

            sut.SelectedTemplate.Should().BeSameAs(alpha);
            sut.TemplateName.Should().Be("ALPHA");
        }
    }
}
