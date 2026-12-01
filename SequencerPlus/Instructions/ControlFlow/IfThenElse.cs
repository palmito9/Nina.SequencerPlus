using Newtonsoft.Json;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer.Container;
using NINA.Sequencer.Editing;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus {

    // A NINA Conditional Instruction Set (Then = Items) with an Else branch.
    // NINA's ConditionalStrategy evaluates the predicate once; when it is false it marks the
    // Then items skipped and throws SequenceItemSkippedException, which is what selects Else.
    // A skip thrown by a nested item is absorbed by that item's own Run() and never reaches here.
    [ExportMetadata("Name", "If/Then/Else")]
    [ExportMetadata("Description", "Runs the Then instructions if the Expression is true (not 0), otherwise the Else instructions")]
    [ExportMetadata("Icon", "IfSVG")]
    [ExportMetadata("Category", "Sequencer+ (Expressions)")]
    [Export(typeof(ISequenceItem))]
    [Export(typeof(ISequenceContainer))]
    [JsonObject(MemberSerialization.OptIn)]
    public class IfThenElse : ConditionalContainer, ISequenceContainer, ISequenceEditorChildProvider {

        private ElseContainer elseInstructions;

        [ImportingConstructor]
        public IfThenElse() : base() {
            ElseInstructions = new ElseContainer();
        }

        [JsonProperty]
        public ElseContainer ElseInstructions {
            get => elseInstructions;
            set {
                elseInstructions = value;
                if (value != null && value.Parent != this) {
                    value.AttachNewParent(this);
                }
                RaisePropertyChanged();
            }
        }

        // NINA's edit history (1058+) reaches only Items, Conditions and Triggers unless an entity declares
        // its other lists; undo and redo would otherwise lose instructions moved into or out of Else.
        public IEnumerable<ISequenceEditorChildList> GetEditorChildLists() {
            yield return new FixedEditorChildList(nameof(ElseInstructions), () => ElseInstructions);
        }

        public override object Clone() {
            var clone = new IfThenElse();
            clone.CopyMetaData(this);
            clone.IsExpanded = IsExpanded;
            clone.Items = new ObservableCollection<ISequenceItem>(Items.Select(i => i.Clone() as ISequenceItem));
            foreach (var item in clone.Items) {
                item.AttachNewParent(clone);
            }
            clone.PredicateExpression = new Expression(PredicateExpression, clone);
            clone.ElseInstructions = (ElseContainer)ElseInstructions.Clone();
            return clone;
        }

        public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            try {
                await base.Execute(progress, token);
            } catch (SequenceItemSkippedException) {
                Logger.Info($"{Name}: running Else instructions");
                await ElseInstructions.Run(progress, token);
                return;
            }
            MarkCreatedItemsSkipped(ElseInstructions);
        }

        public override async Task Interrupt() {
            try {
                await base.Interrupt();
            } catch (SequenceItemSkippedException) {
                // base.Interrupt awaits the Then phase, which ended with the skip that selected Else.
            } finally {
                if (ElseInstructions != null) {
                    await ElseInstructions.Interrupt();
                }
            }
        }

        public override void AfterParentChanged() {
            base.AfterParentChanged();
            ElseInstructions?.AfterParentChanged();
        }

        // NINA releases the expressions of a detached container's own lists; the Else instructions are not among them.
        public override void ReleaseExpressionConsumers() {
            base.ReleaseExpressionConsumers();
            ElseInstructions?.ReleaseExpressionConsumers();
        }

        public override bool Validate() {
            var valid = base.Validate();
            var conflicts = new System.Collections.Generic.List<string>();
            ExpressionHelper.AddPowerupsConflictIssues(conflicts, PredicateExpression);
            if (conflicts.Count > 0) {
                Issues = Issues.Concat(conflicts).ToList();
                RaisePropertyChanged(nameof(Issues));
                valid = false;
            }
            return (ElseInstructions?.Validate() ?? true) && valid;
        }

        public override void ResetAll() {
            base.ResetAll();
            ElseInstructions?.ResetAll();
        }

        public override void ResetProgress() {
            base.ResetProgress();
            ElseInstructions?.ResetProgress();
        }

        // The last Then item moves into the top of Else instead of out of the block.
        public new void MoveDown(ISequenceItem item) {
            if (ElseInstructions != null && Items.Count > 0 && Items.IndexOf(item) == Items.Count - 1) {
                ElseInstructions.Items.Insert(0, item);
                item.Parent?.Remove(item);
                item.AttachNewParent(ElseInstructions);
                GetRootContainer(this)?.SetChanged();
                return;
            }
            base.MoveDown(item);
        }

        public override string ToString() {
            return $"Category: {Category}, Container: {nameof(IfThenElse)}, Predicate: {PredicateExpression.Definition}";
        }

        private static void MarkCreatedItemsSkipped(ISequenceContainer container) {
            if (container == null) return;
            foreach (var item in container.GetItemsSnapshot()) {
                if (item.Status == SequenceEntityStatus.DISABLED) continue;
                if (item is ISequenceContainer child) {
                    MarkCreatedItemsSkipped(child);
                }
                if (item.Status == SequenceEntityStatus.CREATED) {
                    item.Skip();
                }
            }
        }
    }
}
