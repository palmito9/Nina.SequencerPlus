using Newtonsoft.Json;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Generators;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Validations;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace NINA.Plugin.SequencerPlus {

    [ExportMetadata("Name", "Conditional Trigger")]
    [ExportMetadata("Description", "The specified trigger will only be active when the Expression is true.")]
    [ExportMetadata("Icon", "WandSVG")]
    [ExportMetadata("Category", "Sequencer+ (Misc)")]
    [Export(typeof(ISequenceTrigger))]
    [JsonObject(MemberSerialization.OptIn)]
    [UsesExpressions]
    public partial class ConditionalTrigger : SequenceTrigger, IValidatable, ITrueFalse {

        private static object lockObj = new object();

        public override bool AllowMultiplePerSet => true;

        public ICommand DropIntoDIYTriggersCommand { get; set; }

        public bool InFlight { get; set; }

        [IsExpression(Default = 0)]
        public partial double Predicate { get; set; }

        public IList<string> Issues { get; set; } = new List<string>();

        [ImportingConstructor]
        public ConditionalTrigger() {
            DropIntoDIYTriggersCommand = new GalaSoft.MvvmLight.Command.RelayCommand<DropIntoParameters>(DropInSequenceTrigger);
        }

        public ConditionalTrigger(ConditionalTrigger copyMe) : this() {
            if (copyMe != null) {
                CopyMetaData(copyMe);
                TriggerRunner = (SequentialContainer)copyMe.TriggerRunner.Clone();
                PredicateExpression.Definition = copyMe.PredicateExpression.Definition;
            }
        }

        private void DropInSequenceTrigger(DropIntoParameters parameters) {
            lock (lockObj) {
                ISequenceTrigger item;
                var source = parameters.Source as ISequenceTrigger;

                if (source.Parent != null && !parameters.Duplicate) {
                    item = source;
                } else {
                    item = (ISequenceTrigger)source.Clone();
                }

                if (item is ConditionalTrigger) return;

                if (item.Parent != TriggerRunner) {
                    item.Parent?.Remove(item);
                    item.AttachNewParent(TriggerRunner);
                }

                TriggerRunner.Triggers.Clear();
                TriggerRunner.Triggers.Add(item);
            }
        }

        public override async Task Execute(ISequenceContainer context, IProgress<ApplicationStatus> progress, CancellationToken token) {
            InFlight = true;

            try {
                if (TriggerRunner.Triggers.Count > 0) {
                    ISequenceTrigger t = TriggerRunner.Triggers[0];
                    await t.Run(context, progress, token);
                }
            } finally {
                InFlight = false;
                MirrorParentStatus(!SkipTrigger());
            }
        }

        private bool SkipTrigger() {
            PredicateExpression.Evaluate();
            // [IsExpression(Default = 0)] makes ValueString render an evaluated 0 as the default "{0}",
            // so the value is tested; an empty predicate still never skips.
            return !string.IsNullOrWhiteSpace(PredicateExpression.Definition)
                    && PredicateExpression.Value == 0
                    && PredicateExpression.Error == null;
        }

        public override bool ShouldTrigger(ISequenceItem previousItem, ISequenceItem nextItem) {
            if (InFlight) return false;
            bool skip = SkipTrigger();
            MirrorParentStatus(!skip);
            if (TriggerRunner.Triggers.FirstOrDefault()?.Status == SequenceEntityStatus.DISABLED) return false;
            if (skip) return false;
            if (TriggerRunner.Triggers.FirstOrDefault() == null) return false;
            return TriggerRunner.Triggers.FirstOrDefault().ShouldTrigger(previousItem, nextItem);
        }

        public override bool ShouldTriggerAfter(ISequenceItem previousItem, ISequenceItem nextItem) {
            if (InFlight) return false;
            bool skip = SkipTrigger();
            MirrorParentStatus(!skip);
            if (TriggerRunner.Triggers.FirstOrDefault()?.Status == SequenceEntityStatus.DISABLED) return false;
            if (skip) return false;
            if (TriggerRunner.Triggers.FirstOrDefault() == null) return false;
            return TriggerRunner.Triggers.FirstOrDefault().ShouldTriggerAfter(previousItem, nextItem);
        }

        public override void SequenceBlockInitialize() {
            MirrorParentStatus(!SkipTrigger());
            if (!InFlight && TriggerRunner.Triggers.FirstOrDefault() != null)
                TriggerRunner.Triggers.FirstOrDefault().SequenceBlockInitialize();
        }

        public override void SequenceBlockStarted() {
            MirrorParentStatus(!SkipTrigger());
            TriggerRunner.Triggers.FirstOrDefault()?.SequenceBlockStarted();
        }

        public override void SequenceBlockFinished() {
            TriggerRunner.Triggers.FirstOrDefault()?.SequenceBlockFinished();
        }

        public override void SequenceBlockTeardown() {
            TriggerRunner.Triggers.FirstOrDefault()?.SequenceBlockTeardown();
            TriggerRunner.Status = SequenceEntityStatus.CREATED;
        }

        public override void Initialize() {
            TriggerRunner.Triggers.FirstOrDefault()?.Initialize();
        }

        public override void Teardown() {
            TriggerRunner.Triggers.FirstOrDefault()?.Teardown();
        }

        // The wrapped trigger's parent is the runner. As in NINA's Custom Trigger it reports RUNNING while this
        // trigger's instruction set runs, and here only while the expression lets the wrapped trigger act.
        private void MirrorParentStatus(bool active) {
            TriggerRunner.Status = active && Parent?.Status == SequenceEntityStatus.RUNNING
                ? SequenceEntityStatus.RUNNING : SequenceEntityStatus.CREATED;
        }

        public override void AfterParentChanged() {
            base.AfterParentChanged();
            foreach (ISequenceTrigger item in TriggerRunner.Triggers) {
                if (item.Parent == null) item.AttachNewParent(TriggerRunner);
            }
            foreach (ISequenceItem item in TriggerRunner.Items) {
                if (item.Parent == null) item.AttachNewParent(TriggerRunner);
            }
            TriggerRunner.AttachNewParent(Parent);
            // No eager Evaluate() here — fires NCalcParameterNotDefined storm
            // on template scan at NINA startup.  ShouldTrigger() / Execute()
            // evaluate at the correct time.
        }

        public virtual bool Validate() {
            if (TriggerRunner == null) return true;
            foreach (ISequenceTrigger item in TriggerRunner.Triggers) {
                if (item is IValidatable vitem) {
                    _ = vitem.Validate();
                }
            }
            foreach (ISequenceItem item in TriggerRunner.Items) {
                if (item is IValidatable vitem) {
                    _ = vitem.Validate();
                }
            }

            var i = new List<string>();
            Expression.ValidateExpressions(i, PredicateExpression);
            ExpressionHelper.AddPowerupsConflictIssues(i, PredicateExpression);

            if (TriggerRunner.Triggers.Count == 0) {
                i.Add("There must be a Trigger specified for this instruction");
            }
            Issues = i;
            return i.Count == 0;
        }

        public override string ToString() {
            return $"Category: {Category}, Item: {nameof(ConditionalTrigger)}";
        }
    }
}
