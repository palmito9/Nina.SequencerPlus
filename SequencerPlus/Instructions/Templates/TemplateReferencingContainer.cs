using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NINA.Core.Model;
using NINA.Core.MyMessageBox;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Editing;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using NINA.ViewModel.Sequencer;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;

namespace NINA.Plugin.SequencerPlus {

    [JsonObject(MemberSerialization.OptIn)]
    public abstract class TemplateReferencingContainer : SequentialContainer, IValidatable, ISequenceCustomPropertyEditProvider, ISequenceAttachmentStateProvider {

        protected static ISequenceMediator sequenceMediator;
        protected static ISequenceNavigationVM sequenceNavigationVM;
        protected static TemplateController ninaTemplateController;

        private string iTemplateName;
        private TemplatedSequenceContainer selectedTemplate;
        private bool recursionLogged;
        private bool reentrantValidate;

        [JsonIgnore]
        public SequentialContainer Instructions { get; set; }

        [JsonProperty("Instructions")]
        private IfContainer ObsoleteInstructions {
            set { Instructions = (SequentialContainer)(object)value; }
        }

        [JsonProperty]
        public string TemplateName {
            get => iTemplateName;
            set { iTemplateName = value; RaisePropertyChanged(); }
        }

        public TemplatedSequenceContainer[] SortedTemplates {
            get {
                if (ninaTemplateController == null) return System.Array.Empty<TemplatedSequenceContainer>();
                lock (ninaTemplateController) {
                    var array = ninaTemplateController.Templates.ToArray();
                    System.Array.Sort(array, (a, b) => string.Compare(a.Container.Name, b.Container.Name));
                    return array;
                }
            }
        }

        public TemplatedSequenceContainer SelectedTemplate {
            get {
                // NINA replaces every template object when it reloads its templates. As in Call Function, return the
                // current one of the same name, so that a rebuilt drop-down still shows it; the expanded content stays.
                if (selectedTemplate != null && TemplateName != null && ninaTemplateController != null
                        && !ninaTemplateController.Templates.Contains(selectedTemplate)) {
                    TemplatedSequenceContainer current = FindTemplate(TemplateName);
                    if (current != null) {
                        selectedTemplate = current;
                    }
                }
                return selectedTemplate;
            }
            set {
                if (value == null) {
                    value = FindTemplate(TemplateName);
                    if (value == null) return;
                } else if (selectedTemplate != value) {
                    selectedTemplate = value;
                    if (Items.Count > 0) Items.Clear();
                    TemplateName = selectedTemplate.Container.Name;
                    ISequenceContainer clone = (ISequenceContainer)((ICloneable)SelectedTemplate.Container).Clone();
                    Items.Add((ISequenceItem)(object)clone);
                    clone.IsExpanded = false;
                    foreach (var item in Items) item.AttachNewParent(this);
                    RaisePropertyChanged(nameof(Items));
                    RaisePropertyChanged(nameof(SelectedTemplate));
                    // No Validate() here: when this setter runs during load it is invoked
                    // from AfterParentChanged or Validate() (re-entrant); the surrounding tree
                    // validation covers the freshly-expanded content exactly once.  Validating
                    // here re-walked the whole expanded subtree on every one of the (nested)
                    // template expansions — the load-time storm.
                }
            }
        }

        protected TemplateReferencingContainer(ISequenceMediator seqMediator) {
            DropIntoTemplateCommand = new GalaSoft.MvvmLight.Command.RelayCommand<DropIntoParameters>(DropIntoTemplate);
            sequenceMediator = seqMediator;
            if (sequenceNavigationVM != null && ninaTemplateController != null) return;
            FieldInfo field = seqMediator.GetType().GetField("sequenceNavigation", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null) return;
            sequenceNavigationVM = (ISequenceNavigationVM)field.GetValue(seqMediator);
            ISequence2VM sequence2VM = sequenceNavigationVM?.Sequence2VM;
            if (sequence2VM == null) return;
            ninaTemplateController = (TemplateController)sequence2VM.GetType().GetRuntimeProperty("TemplateController")?.GetValue(sequence2VM);
            if (ninaTemplateController == null) return;
            ((ObservableObject)ninaTemplateController).PropertyChanged += (sender, args) => {
                if (args.PropertyName == "TemplatesLoading") TemplatesLoadingHandler(sender, EventArgs.Empty);
            };
        }

        // A template dropped from the template list onto the content area selects it, as in v3.
        public System.Windows.Input.ICommand DropIntoTemplateCommand { get; }

        private void DropIntoTemplate(DropIntoParameters parameters) {
            if (parameters?.Source is TemplatedSequenceContainer template) SelectedTemplate = template;
        }

        // Undo of a template pick restores the template, its name and the content built from it together. Going
        // back to no template needs this: the setter ignores null, which the view sends whenever the templates reload.
        public bool TryCapturePropertyState(object source, string propertyName, out ISequenceEditSnapshot snapshot) {
            snapshot = null;
            if (!ReferenceEquals(source, this) || propertyName != nameof(SelectedTemplate)) return false;
            snapshot = new TemplateSelection(this, withContent: true);
            return true;
        }

        // A drop changes the content, which the editor's lists record, and the selection, restored from this.
        public ISequenceEditSnapshot CaptureAttachmentState() => new TemplateSelection(this, withContent: false);

        private sealed class TemplateSelection : ISequenceEditSnapshot {
            private readonly TemplateReferencingContainer owner;
            private readonly TemplatedSequenceContainer template;
            private readonly string name;
            private readonly ISequenceItem[] content;

            public TemplateSelection(TemplateReferencingContainer owner, bool withContent) {
                this.owner = owner;
                template = owner.selectedTemplate;
                name = owner.TemplateName;
                content = withContent ? owner.Items.ToArray() : null;
            }

            public string Description => name;

            public bool IsCurrent => (owner.selectedTemplate == null) == (template == null) && owner.TemplateName == name
                && (content == null || owner.Items.SequenceEqual(content, System.Collections.Generic.ReferenceEqualityComparer.Instance));

            public void Restore() {
                owner.selectedTemplate = template;
                owner.TemplateName = name;
                if (content != null && !owner.Items.SequenceEqual(content, System.Collections.Generic.ReferenceEqualityComparer.Instance)) {
                    owner.Items.Clear();
                    foreach (var item in content) {
                        owner.Items.Add(item);
                        item.AttachNewParent(owner);
                    }
                    owner.RaisePropertyChanged(nameof(Items));
                }
                owner.RaisePropertyChanged(nameof(SelectedTemplate));
            }
        }

        public void TemplatesLoadingHandler(object sender, EventArgs e) {
            if (sender is TemplateController tc && !tc.TemplatesLoading) {
                RaisePropertyChanged(nameof(SortedTemplates));
            }
        }

        // The content is built from the template: the file gets an empty list in its place, and saving
        // leaves the live content attached.
        [JsonIgnore]
        public new System.Collections.Generic.IList<ISequenceItem> Items {
            get => base.Items;
            protected set => base.Items = value;
        }

        [JsonProperty(nameof(Items))]
        private System.Collections.Generic.IList<ISequenceItem> SavedItems {
            get => new ObservableCollection<ISequenceItem>();
            set { }
        }

        protected void CopyFromBase(TemplateReferencingContainer copyMe) {
            if (copyMe != null) CopyMetaData(copyMe);
        }

        private int TemplateCompare(TemplatedSequenceContainer a, TemplatedSequenceContainer b) {
            return string.Compare(a.Container.Name, b.Container.Name);
        }

        // Clones stay unexpanded.  A clone is detached (template copy, duplicate, drag source) and
        // expands once it is attached under the sequence root.  Expanding here re-cloned and
        // re-attached the whole referenced template on every clone, recursively for nested references.
        protected object CloneBase(TemplateReferencingContainer clone, string templateName) {
            clone.TemplateName = templateName;
            return clone;
        }

        // Expanded content is never serialized (OnSerializing clears it), so references inside
        // templates and detached clones do not need it; it is built only for the live sequence.
        private bool ExpandIfLive() {
            if (SelectedTemplate != null || TemplateName == null || !UserSymbol.IsAttachedToRoot(this)) return false;
            if (IsRecursive()) {
                if (!recursionLogged) {
                    Logger.Warning($"The template '{TemplateName}' references itself; it is not expanded.");
                    recursionLogged = true;
                }
                return false;
            }
            TemplatedSequenceContainer found = FindTemplate(TemplateName);
            if (found == null) return false;
            SelectedTemplate = found;
            return true;
        }

        private bool IsRecursive() {
            for (ISequenceContainer p = Parent; p != null; p = p.Parent) {
                if (p is TemplateReferencingContainer t && TemplateName.Equals(t.TemplateName)) return true;
            }
            return false;
        }

        // Expansion changes Items, which the UI binds to; NINA's background validation runs off the UI thread.
        private static bool OnUiThread() {
            var dispatcher = Application.Current?.Dispatcher;
            return dispatcher == null || dispatcher.CheckAccess();
        }

        private void RequestExpansion() {
            if (OnUiThread()) {
                ExpandIfLive();
            } else {
                Application.Current.Dispatcher.BeginInvoke(new Action(() => ExpandIfLive()));
            }
        }

        public override void AfterParentChanged() {
            if (OnUiThread()) {
                // Expansion attaches the fresh content, which notifies it once; the base pass would repeat that.
                if (ExpandIfLive()) return;
            } else if (SelectedTemplate == null && TemplateName != null) {
                RequestExpansion();
            }
            base.AfterParentChanged();
        }

        internal static Func<string, TemplatedSequenceContainer> TemplateLookupOverride;

        protected TemplatedSequenceContainer FindTemplate(string name) {
            if (name == null) return null;
            if (TemplateLookupOverride != null) return TemplateLookupOverride(name);
            if (ninaTemplateController == null) return null;
            lock (ninaTemplateController) {
                for (int i = 0; i < 4; i++) {
                    try {
                        foreach (var t in SortedTemplates) {
                            if (t.Container.Name.Equals(name)) return t;
                        }
                        return null;
                    } catch (Exception) {
                        Thread.Sleep(100);
                    }
                }
                return null;
            }
        }

        public override void ResetProgress() {
            base.ResetProgress();
            ShowMenu = false;
        }

        public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            await base.Execute(progress, token);
        }

        private void UpdateChangedTemplates(string name) {
            if (name == null) return;
            for (ISequenceContainer parent = Parent; parent != null; parent = parent.Parent) {
                if (parent is SequenceRootContainer root) {
                    try {
                        UpdateChangedTemplate(root, name.Split('.')[0]);
                    } catch (Exception ex) {
                        Logger.Warning("Exception trying to parse template file name: " + name + " Error: " + ex.Message);
                    }
                    break;
                }
            }
        }

        private void UpdateChangedTemplate(ISequenceContainer p, string name) {
            foreach (var item in p.Items) {
                if (item is ISequenceContainer container) {
                    UpdateChangedTemplate(container, name);
                } else if (item is TemplateReferencingContainer trc && trc.TemplateName != null && trc.TemplateName.Equals(name)) {
                    if (MyMessageBox.Show(
                        $"An instruction set named '{trc.Parent?.Name}' includes a reference to template '{name}', which has just been changed.  Do you want this instruction set to be updated as well?",
                        "Update instruction set?", MessageBoxButton.YesNo, MessageBoxResult.No) == MessageBoxResult.Yes) {
                        trc.SelectedTemplate = FindTemplate(name);
                        Logger.Info("Updated due to '" + name + "' changed, " + trc.SelectedTemplate?.Container?.Name);
                        Notification.ShowSuccess($"The instruction set '{trc.Parent?.Name}' has been updated.");
                    }
                }
            }
        }

        public override bool Validate() {
            if (ninaTemplateController == null && TemplateLookupOverride == null) return true;
            // Re-entrancy guard.  Expanding a template (SelectedTemplate setter) calls
            // AttachNewParent over the cloned subtree, whose AfterParentChanged can call
            // back into this Validate while we are still inside it.  Without the guard,
            // each of the (deeply nested) 26 template references re-validates its whole
            // subtree many times — re-evaluating every expression on each pass and
            // producing tens of thousands of caught NCalc/Format exceptions on load.
            if (reentrantValidate) {
                return Issues == null || Issues.Count == 0;
            }
            reentrantValidate = true;
            try {
                var list = new System.Collections.Generic.List<string>();
                if (SelectedTemplate == null && TemplateName == null) {
                    list.Add("A template must be selected!");
                } else if (TemplateName != null && SelectedTemplate == null) {
                    if (FindTemplate(TemplateName) == null) {
                        list.Add($"The specified template '{TemplateName}' was not found.");
                    } else if (UserSymbol.IsAttachedToRoot(this) && IsRecursive()) {
                        list.Add($"The template '{TemplateName}' references itself and cannot be expanded.");
                    } else {
                        RequestExpansion();
                    }
                } else if (SelectedTemplate == null) {
                    list.Add($"The specified template '{TemplateName}' was not found.");
                }
                // base.Validate() validates every child in Items exactly once.  It runs
                // AFTER the expansion above so the freshly-added content is covered.  The
                // previous code ran base.Validate() before expansion AND a second explicit
                // foreach afterwards — two full passes per call.
                base.Validate();
                Issues = list;
                return list.Count == 0;
            } finally {
                reentrantValidate = false;
            }
        }
    }
}
