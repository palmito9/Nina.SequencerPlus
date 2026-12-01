using Accord.Diagnostics;
using Newtonsoft.Json;
using NINA.Astrometry;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer.Container;
using NINA.Sequencer.Editing;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Utility;
using NINA.Sequencer.Validations;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace NINA.Plugin.SequencerPlus {

    [ExportMetadata("Name", "Interrupt Trigger")]
    [ExportMetadata("Description", "This trigger will stop execution after the currently running instruction, allowing you to add whatever instructions you want before proceeding.")]
    [ExportMetadata("Icon", "SequenceSVG")]
    [ExportMetadata("Category", "Sequencer+ (Misc)")]
    [Export(typeof(ISequenceTrigger))]
    
    [JsonObject(MemberSerialization.OptIn)]
    public class InterruptTrigger : SequenceTrigger, IValidatable, IDSOTargetProxy, ISequenceTriggerEditor {

        private GeometryGroup HourglassIcon = (GeometryGroup)Application.Current.Resources["HourglassSVG"];

        [JsonProperty]
        public IfContainer Runner { get; set; }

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

        // NINA's edit history (1058+): the instructions run on an interrupt sit in Runner, outside
        // TriggerRunner, so they are declared here, as NINA's Programmable Meridian Flip does.
        IEnumerable<ISequenceContainer> ISequenceTriggerEditor.GetAdditionalEditorContainers() {
            yield return Runner;
        }

        [ImportingConstructor]
        public InterruptTrigger() {
            Runner = new IfContainer();
            Runner.AttachNewParent(Parent);
            Runner.PseudoParent = this;
            AddItem(Runner, new WaitIndefinitely() { Name="Wait Indefinitely", Icon = HourglassIcon }); ;
        }

        private void AddItem(IfContainer runner, ISequenceItem item) {
            runner.Items.Add(item);
            item.AttachNewParent(runner);
        }

        private InterruptTrigger(InterruptTrigger copyMe) {
            CopyMetaData(copyMe);
            Name = copyMe.Name;
            Icon = copyMe.Icon;
            IsExpanded = copyMe.IsExpanded;
            Runner = (IfContainer)copyMe.Runner.Clone();
            Runner.AttachNewParent(Parent);
            Runner.PseudoParent = this;
        }

        public override object Clone() {
            return new InterruptTrigger(this);
        }

        public bool InFlight { get; set; }

        // A reset to CREATED while the sequence is not running (Reset Progress) re-arms the trigger;
        // the resets between loop iterations happen while it runs and leave it spent.  NINA resets only
        // TriggerRunner, so the Runner holding the instructions is reset here.
        protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e) {
            base.OnPropertyChanged(e);
            if (e.PropertyName == nameof(Status) && Status == SequenceEntityStatus.CREATED
                    && ItemUtility.GetRootContainer(Parent)?.Status != SequenceEntityStatus.RUNNING) {
                InFlight = false;
                Runner?.ResetAll();
            }
        }

        public IList<string> Issues => new List<string>();

        public override async Task Execute(ISequenceContainer context, IProgress<ApplicationStatus> progress, CancellationToken token) {
            InFlight = true;
            try {
                Target = DSOTarget.FindTarget(Parent);
                if (Target != null) {
                    Logger.Info("Found Target: " + Target);
                    UpdateChildren(Runner);
                }
                await Runner.Run(progress, token);
            } finally {
                //InFlight = false;
            }
        }


        public override void AfterParentChanged() {
            foreach (ISequenceTrigger item in Runner.Triggers) {
                if (item.Parent == null) item.AttachNewParent(Runner);
            }
            foreach (ISequenceItem item in Runner.Items) {
                if (item.Parent == null) item.AttachNewParent(Runner);
            }
            Runner.AttachNewParent(Parent);
        }

        public InputTarget DSOProxyTarget() {
            return Target;
        }
        
        public InputTarget Target = null;

        public InputTarget FindTarget(ISequenceContainer c) {
            while (c != null) {
                if (c is IDeepSkyObjectContainer dso) {
                    return dso.Target;
                } else {
                    c = c.Parent;
                }
            }
            return null;
        }

        private void UpdateChildren(ISequenceContainer c) {
            foreach (var item in c.Items) {
                item.AfterParentChanged();
            }
        }

        public override bool ShouldTrigger(ISequenceItem previousItem, ISequenceItem nextItem) {
            return !InFlight;
        }

        /// <summary>
        /// This string will be used for logging
        /// </summary>
        /// <returns></returns>
        public override string ToString() {
            return $"Category: {Category}, Item: {nameof(InterruptTrigger)}";
        }

        public bool Validate() {
            // Make sure a proper tree is maintained
            foreach (ISequenceItem item in Runner.Items) {
                item.AttachNewParent(Runner);
            }
            try {
                Target = DSOTarget.FindTarget(Parent);
                if (Target != null) {
                    //Logger.Info("Found Target: " + Target);
                    UpdateChildren(Runner);
                }
            } finally {
                //InFlight = false;
            }

            Runner.Validate();

            return true;
        }
    }
}