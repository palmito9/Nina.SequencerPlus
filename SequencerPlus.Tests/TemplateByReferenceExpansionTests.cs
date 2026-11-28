using FluentAssertions;
using Moq;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NUnit.Framework;
using System.Collections.Generic;
using System.Linq;

namespace NINA.Plugin.SequencerPlus.Tests {

    [TestFixture]
    public class TemplateByReferenceExpansionTests {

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

        private static TemplateByReference Reference(string templateName) =>
            new TemplateByReference(new Mock<ISequenceMediator>().Object, new Mock<IProfileService>().Object) { TemplateName = templateName };

        private void AddTemplate(string name, params NINA.Sequencer.SequenceItem.ISequenceItem[] items) {
            var container = new SequentialContainer { Name = name };
            foreach (var item in items) container.Add(item);
            templates[name] = new TemplatedSequenceContainer(null, "User", container);
        }

        private static SequentialContainer LiveContainer() {
            var root = new SequenceRootContainer();
            var outer = new SequentialContainer();
            root.Add(outer);
            return outer;
        }

        [Test]
        public void Clone_StaysUnexpanded() {
            AddTemplate("B", new CountingInstruction());
            var reference = Reference("B");

            var clone = (TemplateByReference)reference.Clone();

            clone.TemplateName.Should().Be("B");
            clone.Items.Should().BeEmpty("a detached clone expands only once it is attached to the live sequence");
        }

        [Test]
        public void DetachedReference_ValidateDoesNotExpand() {
            AddTemplate("B", new CountingInstruction());
            var reference = Reference("B");

            reference.Validate().Should().BeTrue();

            reference.Items.Should().BeEmpty();
        }

        [Test]
        public void AttachingUnderTheRoot_ExpandsTheTemplate() {
            AddTemplate("B", new CountingInstruction());
            var reference = Reference("B");

            LiveContainer().Add(reference);

            reference.Items.Should().ContainSingle();
            var expanded = (ISequenceContainer)reference.Items[0];
            expanded.Name.Should().Be("B");
            expanded.Items.Should().ContainSingle().Which.Should().BeOfType<CountingInstruction>();
            expanded.Items[0].Should().NotBeSameAs(templates["B"].Container.Items[0], "the template itself is cloned, never shared");
        }

        [Test]
        public void NestedReference_ExpandsWhenItsParentExpands() {
            AddTemplate("B", new CountingInstruction());
            AddTemplate("A", Reference("B"));
            var reference = Reference("A");

            LiveContainer().Add(reference);

            var nested = ((ISequenceContainer)reference.Items[0]).Items.OfType<TemplateByReference>().Single();
            nested.Items.Should().ContainSingle("the nested reference is attached to the live sequence through its parent");
            ((ISequenceContainer)nested.Items[0]).Items.Should().ContainSingle();
        }

        [Test]
        public void MissingTemplate_IsReported() {
            var reference = Reference("Missing");
            LiveContainer().Add(reference);

            reference.Validate().Should().BeFalse();

            reference.Issues.Should().Contain(i => i.Contains("'Missing' was not found"));
        }

        [Test]
        public void SelfReferencingTemplate_IsNotExpandedAndIsReported() {
            AddTemplate("A", Reference("A"));
            var reference = Reference("A");

            LiveContainer().Add(reference);

            var inner = ((ISequenceContainer)reference.Items[0]).Items.OfType<TemplateByReference>().Single();
            inner.Items.Should().BeEmpty("expanding it again would recurse forever");
            inner.Validate().Should().BeFalse();
            inner.Issues.Should().Contain(i => i.Contains("references itself"));
        }
    }
}
