using Newtonsoft.Json;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Linq;

namespace NINA.Plugin.SequencerPlus {

    // Else branch of IfThenElse.  It is not part of its owner's Items, so NINA's MoveUp/MoveDown
    // would look it up with IndexOf == -1 at the boundaries; those two cases are handled here.
    // Exported as a container only so it deserializes without appearing in the instruction list.
    [ExportMetadata("Name", "")]
    [Export(typeof(ISequenceContainer))]
    [JsonObject(MemberSerialization.OptIn)]
    public class ElseContainer : SequentialContainer, ISequenceContainer {

        [ImportingConstructor]
        public ElseContainer() : base() {
            Name = "Else";
        }

        public override object Clone() {
            var clone = new ElseContainer {
                Icon = Icon,
                Name = Name,
                Category = Category,
                Description = Description,
                Items = new ObservableCollection<ISequenceItem>(Items.Select(i => i.Clone() as ISequenceItem))
            };
            foreach (var item in clone.Items) {
                item.AttachNewParent(clone);
            }
            return clone;
        }

        // The first Else item moves to the end of Then.
        public new void MoveUp(ISequenceItem item) {
            if (Items.IndexOf(item) == 0 && Parent is IfThenElse owner) {
                owner.Items.Add(item);
                item.Parent?.Remove(item);
                item.AttachNewParent(owner);
                GetRootContainer(this)?.SetChanged();
                return;
            }
            base.MoveUp(item);
        }

        // The last Else item moves out of the If/Then/Else, directly below it.
        public new void MoveDown(ISequenceItem item) {
            if (Items.Count > 0 && Items.IndexOf(item) == Items.Count - 1 && Parent is IfThenElse owner) {
                var outer = owner.Parent;
                if (outer == null) return;
                outer.Items.Insert(outer.Items.IndexOf(owner) + 1, item);
                item.Parent?.Remove(item);
                item.AttachNewParent(outer);
                GetRootContainer(this)?.SetChanged();
                return;
            }
            base.MoveDown(item);
        }
    }
}
