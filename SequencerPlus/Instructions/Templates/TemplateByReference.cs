using Newtonsoft.Json;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.SequenceItem;
using System.ComponentModel.Composition;

namespace NINA.Plugin.SequencerPlus {

    // ────────────────────────────────────────────────────────────────────────
    // v4: thin subclass of TemplateReferencingContainer (the v4 base that owns
    // all template-expansion logic), matching isbeorn's shipping WhenPlugin 4.
    //
    // The v3 implementation was an IfCommand with a separate `Instructions`
    // container and an AfterParentChanged() override that re-attached the entire
    // cloned template (Instructions.AttachNewParent(Parent)) on EVERY parent
    // change.  Under NINA's native expression engine that re-globalizes every
    // UserSymbol in the cloned subtree per parent change, so loading a sequence
    // with many (nested) TemplateByReference instances re-globalized the same
    // symbols over and over — a load-time cascade lasting minutes.
    //
    // TemplateReferencingContainer is a plain SequentialContainer: the referenced
    // template is cloned into Items once (via SelectedTemplate), and ordinary
    // SequentialContainer parent handling applies — no wholesale re-globalization
    // on every parent change.
    // ────────────────────────────────────────────────────────────────────────
    [ExportMetadata("Name", "Template by Reference")]
    [ExportMetadata("Description", "Incorporate a template by reference.  Please read the description on the plugin page.")]
    [ExportMetadata("Icon", "BoxClosedSVG")]
    [ExportMetadata("Category", "Sequencer+ (Misc)")]
    [Export(typeof(ISequenceContainer))]
    [Export(typeof(ISequenceItem))]
    [JsonObject(MemberSerialization.OptIn)]
    public class TemplateByReference : TemplateReferencingContainer {

        [ImportingConstructor]
        public TemplateByReference(ISequenceMediator seqMediator, IProfileService pService) : base(seqMediator) {
        }

        public TemplateByReference(TemplateByReference copyMe) : base(sequenceMediator) {
            CopyFromBase(copyMe);
        }

        public override object Clone() {
            TemplateByReference clone = new TemplateByReference(this);
            return CloneBase(clone, TemplateName);
        }

        public override string ToString() {
            return $"Category: {Category}, Item: {nameof(TemplateByReference)}, TemplateName: {TemplateName}";
        }
    }
}
