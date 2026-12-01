using Newtonsoft.Json;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Validations;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace NINA.Plugin.SequencerPlus {
    [ExportMetadata("Name", "DIY Trigger")]
    [ExportMetadata("Description", "This trigger will run the specified instructions when the underlying trigger is activated.")]
    [ExportMetadata("Icon", "WandSVG")]
    [ExportMetadata("Category", "Sequencer+ (Misc)")]
    [Export(typeof(ISequenceTrigger))]
    [JsonObject(MemberSerialization.OptIn)]
    public class DIYTrigger : SequenceTrigger, IValidatable {


        [ImportingConstructor]
        public DIYTrigger() {
            DropIntoDIYTriggersCommand = new GalaSoft.MvvmLight.Command.RelayCommand<DropIntoParameters>(DropInSequenceTrigger);
        }

        public override bool AllowMultiplePerSet => true;

        public ICommand DropIntoDIYTriggersCommand { get; set; }

        private bool isExpanded = true;

        // Open or closed in the editor, saved as NINA's Trigger On Unsafe saves it.
        [JsonProperty]
        public bool IsExpanded {
            get => isExpanded;
            set {
                isExpanded = value;
                RaisePropertyChanged();
            }
        }

        public override object Clone() {
            var clone = new DIYTrigger() {
                Icon = Icon,
                Name = Name,
                Category = Category,
                Description = Description,
                IsExpanded = IsExpanded,
                TriggerRunner = (SequentialContainer)TriggerRunner.Clone()
            };

            return clone;
        }

        private static object lockObj = new object();
        public bool InFlight { get; set; }

        private void DropInSequenceTrigger(DropIntoParameters parameters) {
            lock (lockObj) {
                ISequenceTrigger item;
                var source = parameters.Source as ISequenceTrigger;

                if (source.Parent != null && !parameters.Duplicate) {
                    item = source;
                } else {
                    item = (ISequenceTrigger)source.Clone();
                }

                if (item.Parent != TriggerRunner) {
                    item.Parent?.Remove(item);
                    item.AttachNewParent(TriggerRunner);
                }

                TriggerRunner.Triggers.Clear();
                TriggerRunner.Triggers.Add(item);
            }
        }

        private IList<string> issues = new List<string>();

        public IList<string> Issues {
            get => issues;
            set {
                issues = ImmutableList.CreateRange(value);
                RaisePropertyChanged();
            }
        }

        /// <summary>
        /// The actual running logic for when the trigger should run
        /// </summary>
        /// <param name="context"></param>
        /// <param name="progress"></param>
        /// <param name="token"></param>
        /// <returns></returns>
        public override async Task Execute(ISequenceContainer context, IProgress<ApplicationStatus> progress, CancellationToken token) {
            InFlight = true;
            SpendOneShotTrigger(TriggerRunner.Triggers.FirstOrDefault());
            // The instructions run in the firing instruction set's context, as before. The runner does not report
            // RUNNING while it moves, so the wrapped trigger does not re-initialise (Center After Drift, Trigger On Unsafe).
            TriggerRunner.Status = SequenceEntityStatus.CREATED;
            TriggerRunner.AttachNewParent(context);

            try {
                Logger.Info("DIY Trigger executing...");
                await new InstructionRun(TriggerRunner).Run(progress, token);
            } finally {
                InFlight = false;
                TriggerRunner.AttachNewParent(Parent);
                MirrorParentStatus();
            }
        }
        public override bool ShouldTrigger(ISequenceItem previousItem, ISequenceItem nextItem) {
            if (TriggerRunner.Triggers.FirstOrDefault()?.Status == SequenceEntityStatus.DISABLED) return false;
            if (InFlight) return false;
            if (TriggerRunner.Triggers.FirstOrDefault() == null) return false;
            var trigger = TriggerRunner.Triggers.FirstOrDefault();
            var result = trigger.ShouldTrigger(previousItem, nextItem);
            if (result) {
                Logger.Info("DIY Trigger " + trigger.Name + " ShouldTrigger returning true");
            }
            return result;
        }

        public override bool ShouldTriggerAfter(ISequenceItem previousItem, ISequenceItem nextItem) {
            if (TriggerRunner.Triggers.FirstOrDefault()?.Status == SequenceEntityStatus.DISABLED) return false;
            if (InFlight) return false;
            if (TriggerRunner.Triggers.FirstOrDefault() == null) return false;
            var trigger = TriggerRunner.Triggers.FirstOrDefault();
            var result = trigger.ShouldTriggerAfter(previousItem, nextItem);
            if (result) {
                Logger.Info("DIY Trigger " + trigger.Name + " ShouldTriggerAfter returning true");
            }
            return result;
        }

        // Per Nick Holland
        public override void SequenceBlockInitialize() {
            MirrorParentStatus();
            if (!InFlight && TriggerRunner.Triggers.FirstOrDefault() != null)
                TriggerRunner.Triggers.FirstOrDefault().SequenceBlockInitialize();
        }

        public override void SequenceBlockStarted() {
            MirrorParentStatus();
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
        // trigger's instruction set runs.
        private void MirrorParentStatus() {
            TriggerRunner.Status = Parent?.Status == SequenceEntityStatus.RUNNING
                ? SequenceEntityStatus.RUNNING : SequenceEntityStatus.CREATED;
        }

        // Runs the instructions without resetting or cleaning up the wrapped trigger: it shares the runner's instruction
        // list but holds no trigger, so NINA does not initialize, start, finish or tear down the wrapped trigger as part
        // of this run. Between the instructions the runner's trigger is still checked, as before; a wrapped S+ Autofocus or
        // Interrupt Trigger is already spent then (SpendOneShotTrigger), so it does not fire there. Attaching it notifies
        // nobody, as with NINA's own trigger-runner context container.
        private sealed class InstructionRun : SequentialContainer, ITriggerable {
            private readonly SequentialContainer runner;

            public InstructionRun(SequentialContainer runner) {
                this.runner = runner;
                Items = runner.Items;
                AttachNewParent(runner.Parent);
            }

            public override void AfterParentChanged() {
            }

            Task ITriggerable.RunTriggers(ISequenceItem previousItem, ISequenceItem nextItem, IProgress<ApplicationStatus> progress, CancellationToken token) =>
                runner.RunTriggers(previousItem, nextItem, progress, token);

            Task ITriggerable.RunTriggersAfter(ISequenceItem previousItem, ISequenceItem nextItem, IProgress<ApplicationStatus> progress, CancellationToken token) =>
                runner.RunTriggersAfter(previousItem, nextItem, progress, token);
        }

        private static void SpendOneShotTrigger(ISequenceTrigger trigger) {
            if (trigger is AutofocusTrigger autofocusTrigger) {
                autofocusTrigger.InFlight = true;
            } else if (trigger is InterruptTrigger interruptTrigger) {
                interruptTrigger.InFlight = true;
            }
        }

        public override void AfterParentChanged() {
            foreach (ISequenceTrigger item in TriggerRunner.Triggers) {
                if (item.Parent == null) item.AttachNewParent(TriggerRunner);
            }
            foreach (ISequenceItem item in TriggerRunner.Items) {
                if (item.Parent == null) item.AttachNewParent(TriggerRunner);
            }
            TriggerRunner.AttachNewParent(Parent);
            if (TriggerRunner.Triggers.Count > 0) {
                TriggerRunner.Triggers[0].AfterParentChanged();
            }
        }
        public virtual bool Validate() {
            // Validate the Items (this will update their status)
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
            return true;
        }
        public override string ToString() {
            return $"Category: {Category}, Item: {nameof(DIYTrigger)}";
        }
    }
}
