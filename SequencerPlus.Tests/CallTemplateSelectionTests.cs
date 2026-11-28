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

    // Call Function's template drop-down showed empty after its view was rebuilt (collapse and expand) once NINA had
    // reloaded the templates: the Call Function kept the template object from before the reload, which NINA's
    // TemplateController no longer holds (every reload replaces the user template instances in its list).
    [TestFixture]
    public class CallTemplateSelectionTests {

        private static readonly PropertyInfo ControllerProperty =
            typeof(CallFunction).GetProperty("NinaTemplateController", BindingFlags.Static | BindingFlags.NonPublic)!;

        private static readonly FieldInfo TemplatesField =
            typeof(TemplateController).GetField("<Templates>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!;

        private TemplateController controller = null!;
        private List<TemplatedSequenceContainer> templates = null!;
        private object? previousController;

        [SetUp]
        public void SetUp() {
            previousController = ControllerProperty.GetValue(null);
            controller = (TemplateController)RuntimeHelpers.GetUninitializedObject(typeof(TemplateController));
            templates = new List<TemplatedSequenceContainer>();
            TemplatesField.SetValue(controller, templates);
            ControllerProperty.SetValue(null, controller);
        }

        [TearDown]
        public void TearDown() {
            ControllerProperty.SetValue(null, previousController);
        }

        // As NINA's TemplateController does on a reload: the same list, new instances.
        private void Load(params TemplatedSequenceContainer[] loaded) {
            templates.Clear();
            templates.AddRange(loaded);
        }

        private static TemplatedSequenceContainer Template(string name) =>
            new TemplatedSequenceContainer(new Mock<IProfileService>().Object, TemplateController.DefaultTemplatesGroup,
                new SequentialContainer { Name = name });

        private static CallFunction CreateCall() => new CallFunction(new Mock<ISequenceMediator>().Object);

        [Test]
        public void TemplatesReloaded_SelectedTemplateIsTheReloadedOne() {
            var before = Template("NOTIFY");
            Load(Template("ALPHA"), before);
            var sut = CreateCall();
            sut.SelectedTemplate = before;

            var after = Template("NOTIFY");
            Load(Template("ALPHA"), after);

            sut.SelectedTemplate.Should().BeSameAs(after, "the drop-down can only show an item of its current list");
            sut.SortedTemplates.Should().Contain(sut.SelectedTemplate);
            sut.TemplateName.Should().Be("NOTIFY");
        }

        [Test]
        public void NullFromTheView_KeepsTheSelectionAndTheInstructions() {
            var notify = Template("NOTIFY");
            Load(notify);
            var sut = CreateCall();
            sut.SelectedTemplate = notify;
            sut.Add(new CountingInstruction());

            sut.SelectedTemplate = null!;

            sut.SelectedTemplate.Should().BeSameAs(notify);
            sut.TemplateName.Should().Be("NOTIFY");
            sut.Items.Should().HaveCount(1, "a refresh of the view must not clear the Call Function's instructions");
        }

        [Test]
        public void TemplateChosenInTheView_ReplacesTheSelection() {
            var alpha = Template("ALPHA");
            var notify = Template("NOTIFY");
            Load(alpha, notify);
            var sut = CreateCall();
            sut.SelectedTemplate = notify;

            sut.SelectedTemplate = alpha;

            sut.SelectedTemplate.Should().BeSameAs(alpha);
            sut.TemplateName.Should().Be("ALPHA");
        }
    }
}
