using FluentAssertions;
using Moq;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NINA.Plugin.SequencerPlus.Tests {

    // A Template by Reference's drop-down showed empty after its view was rebuilt (collapse and expand) once NINA had
    // reloaded the templates: it kept the template object from before the reload, which NINA's TemplateController no
    // longer holds. As Call Function does, it now returns the current one of the same name; its content stays as expanded.
    [TestFixture]
    public class TemplateByReferenceSelectionTests {

        private static readonly FieldInfo ControllerField =
            typeof(TemplateReferencingContainer).GetField("ninaTemplateController", BindingFlags.Static | BindingFlags.NonPublic)!;

        private static readonly FieldInfo TemplatesField =
            typeof(TemplateController).GetField("<Templates>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!;

        private List<TemplatedSequenceContainer> templates = null!;
        private object? previousController;

        [SetUp]
        public void SetUp() {
            previousController = ControllerField.GetValue(null);
            var controller = (TemplateController)RuntimeHelpers.GetUninitializedObject(typeof(TemplateController));
            templates = new List<TemplatedSequenceContainer>();
            TemplatesField.SetValue(controller, templates);
            ControllerField.SetValue(null, controller);
        }

        [TearDown]
        public void TearDown() {
            ControllerField.SetValue(null, previousController);
        }

        // As NINA's TemplateController does on a reload: the same list, new instances.
        private void Load(params TemplatedSequenceContainer[] loaded) {
            templates.Clear();
            templates.AddRange(loaded);
        }

        private static TemplatedSequenceContainer Template(string name, int steps = 1) {
            var container = new SequentialContainer { Name = name };
            for (int i = 0; i < steps; i++) {
                container.Add(new SequentialContainer { Name = name + "-step" + i });
            }
            return new TemplatedSequenceContainer(new Mock<IProfileService>().Object, TemplateController.DefaultTemplatesGroup, container);
        }

        private static TemplateByReference Create() =>
            new TemplateByReference(new Mock<ISequenceMediator>().Object, new Mock<IProfileService>().Object);

        [Test]
        public void TemplatesReloaded_SelectedTemplateIsTheReloadedOne() {
            var before = Template("NOTIFY");
            Load(Template("ALPHA"), before);
            var sut = Create();
            sut.SelectedTemplate = before;

            var after = Template("NOTIFY");
            Load(Template("ALPHA"), after);

            sut.SelectedTemplate.Should().BeSameAs(after, "the drop-down can only show an item of its current list");
            sut.SortedTemplates.Should().Contain(sut.SelectedTemplate);
            sut.TemplateName.Should().Be("NOTIFY");
        }

        [Test]
        public void TemplatesReloaded_ContentStaysAsExpanded() {
            var before = Template("NOTIFY", steps: 1);
            Load(before);
            var sut = Create();
            sut.SelectedTemplate = before;
            var expanded = sut.Items.Single();

            Load(Template("NOTIFY", steps: 2));
            _ = sut.SelectedTemplate;

            sut.Items.Should().ContainSingle().Which.Should().BeSameAs(expanded, "the content is refreshed when the sequence is loaded again (9.1)");
            ((ISequenceContainer)sut.Items[0]).Items.Should().HaveCount(1);
        }

        [Test]
        public void TemplateGoneAfterTheReload_KeepsTheSelection() {
            var notify = Template("NOTIFY");
            Load(notify);
            var sut = Create();
            sut.SelectedTemplate = notify;

            Load(Template("ALPHA"));

            sut.SelectedTemplate.Should().BeSameAs(notify);
            sut.TemplateName.Should().Be("NOTIFY");
        }

        [Test]
        public void TemplateChosenInTheView_StillReplacesTheContent() {
            var alpha = Template("ALPHA");
            var notify = Template("NOTIFY");
            Load(alpha, notify);
            var sut = Create();
            sut.SelectedTemplate = notify;

            sut.SelectedTemplate = alpha;

            sut.SelectedTemplate.Should().BeSameAs(alpha);
            sut.TemplateName.Should().Be("ALPHA");
            ((ISequenceContainer)sut.Items.Single()).Name.Should().Be("ALPHA");
        }
    }
}
