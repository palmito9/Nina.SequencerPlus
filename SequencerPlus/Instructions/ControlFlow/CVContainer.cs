using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using System.ComponentModel.Composition;
using NINA.Sequencer.Container;
using NINA.Sequencer.Container.ExecutionStrategy;
using NINA.Core.Locale;
using NINA.Core.MyMessageBox;
using NINA.Core.Utility.Notification;
using NINA.Sequencer;
using NINA.ViewModel.Sequencer;
using System.Reflection;
using NINA.Sequencer.Interfaces.Mediator;
using System.Linq;
using System.Windows.Input;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using NINA.Sequencer.Logic;
using NINA.Core.Utility;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.CompilerServices;
using NINA.Sequencer.Editing;

namespace NINA.Plugin.SequencerPlus {
    [ExportMetadata("Name", "Constant/Variable Container")]
    [ExportMetadata("Description", "A scoped container for NINA Variable, Constant, and GlobalVariable instructions. Variables defined here are visible to all items inside this container.")]
    [ExportMetadata("Icon", "Pen_NoFill_SVG")]
    [ExportMetadata("Category", "Sequencer+ (Expressions)")]
    [Export(typeof(ISequenceItem))]
    [Export(typeof(ISequenceContainer))]

    public class CVContainer : SequenceContainer, IValidatable {

        static protected ISequenceMediator sequenceMediator;
        static protected ISequenceNavigationVM sequenceNavigationVM;
        internal static TemplateController ninaTemplateController;
        private static ISequencerFactory sequencerFactory;

        [ImportingConstructor]
        public CVContainer(ISequenceMediator seqMediator) : base(new SequentialStrategy()) {
            sequenceMediator = seqMediator;
            if (ninaTemplateController == null) {
                FieldInfo fi = sequenceMediator.GetType().GetField("sequenceNavigation", BindingFlags.Instance | BindingFlags.NonPublic);
                if (fi != null) {
                    sequenceNavigationVM = (ISequenceNavigationVM)fi.GetValue(sequenceMediator);
                    ISequence2VM s2vm = sequenceNavigationVM.Sequence2VM;
                    if (s2vm != null) {
                        sequencerFactory = s2vm.SequencerFactory;
                        PropertyInfo pi = s2vm.GetType().GetRuntimeProperty("TemplateController");
                        ninaTemplateController = (TemplateController)pi.GetValue(s2vm);
                    }
                }
            }
            SubscribeToItemsCollection();
        }

        private void SubscribeToItemsCollection() {
            if (Items is ObservableCollection<ISequenceItem> oc) {
                oc.CollectionChanged += OnItemsCollectionChanged;
            }
        }

        private void OnItemsCollectionChanged(object sender, NotifyCollectionChangedEventArgs e) {
            SyncParentScope();
        }

        // Parent scope: symbols defined here keep this container as their Parent (so delete, move
        // and drag behave as in any container) and are additionally entered into the parent's
        // symbol table, which is where NINA's FindSymbol looks when resolving from a sibling.
        // Identifier renames raise no notification; NINA's 5 s background Validate() re-syncs them.
        private readonly object parentScopeLock = new object();
        private ISequenceContainer parentScope;
        private readonly Dictionary<string, UserSymbol> parentScopeEntries = new Dictionary<string, UserSymbol>(StringComparer.Ordinal);

        private void SyncParentScope() {
            lock (parentScopeLock) {
                var desired = new Dictionary<string, UserSymbol>(StringComparer.Ordinal);
                if (Parent != null) {
                    foreach (var item in GetItemsSnapshot()) {
                        if (item is UserSymbol symbol && symbol.SParent() == this && !string.IsNullOrEmpty(symbol.Identifier)) {
                            desired.TryAdd(symbol.Identifier, symbol);
                        }
                    }
                }

                bool scopeChanged = !ReferenceEquals(parentScope, Parent);
                foreach (var entry in parentScopeEntries.ToList()) {
                    if (scopeChanged || !desired.TryGetValue(entry.Key, out var symbol) || !ReferenceEquals(symbol, entry.Value)) {
                        if (parentScope != null && UserSymbol.SymbolCache.TryGetValue(parentScope, out var table)) {
                            table.TryRemove(entry);
                        }
                        parentScopeEntries.Remove(entry.Key);
                        UserSymbol.SymbolDirty(entry.Value);
                    }
                }

                parentScope = Parent;
                if (parentScope == null) return;
                foreach (var entry in desired) {
                    if (parentScopeEntries.ContainsKey(entry.Key)) continue;
                    var table = UserSymbol.SymbolCache.GetOrAdd(parentScope, _ => new UserSymbol.SymbolDictionary());
                    // Same symbol already present (registered there under the old re-scoping design): adopt it.
                    if (ReferenceEquals(table.GetOrAdd(entry.Key, entry.Value), entry.Value)) {
                        parentScopeEntries[entry.Key] = entry.Value;
                    }
                }
            }
        }

        public CVContainer(CVContainer copyMe) : this(sequenceMediator) {
            if (copyMe != null) {
                CopyMetaData(copyMe);
            }
        }

        public CVContainer(IExecutionStrategy strategy) : base(strategy) {
        }

        public override object Clone() {
            // Do not replace Items — the CollectionChanged subscription (from the constructor
            // via this(sequenceMediator)) must stay on the same ObservableCollection instance.
            var clone = new CVContainer(this);
            clone.Icon = Icon;
            clone.Name = Name;
            foreach (var item in Items) {
                var clonedItem = item.Clone() as ISequenceItem;
                if (clonedItem != null) {
                    clone.Items.Add(clonedItem);       // CollectionChanged fires; clone.Parent=null → no re-scope yet
                    clonedItem.AttachNewParent(clone); // attach to clone for containment
                }
            }
            return clone;
        }

        // Mirrors SequenceContainer.AfterParentChanged.  Sequences saved by the earlier re-scoping
        // design carry "Parent" refs to this container's parent; those items are re-attached here
        // (which notifies them once) instead of being notified and then re-attached.
        public override void AfterParentChanged() {
            foreach (var item in GetItemsSnapshot()) {
                if (item.Parent != this) {
                    item.AttachNewParent(this);
                } else {
                    item.AfterParentChanged();
                }
                ValidateQuietly(item as IValidatable);
            }
            foreach (var condition in GetConditionsSnapshot()) {
                condition.AfterParentChanged();
                ValidateQuietly(condition as IValidatable);
            }
            foreach (var trigger in GetTriggersSnapshot()) {
                trigger.AfterParentChanged();
                ValidateQuietly(trigger as IValidatable);
            }
            SyncParentScope();
            TrackLinkedTemplate();
        }

        // A NINA linked template keeps this container's variables to itself: they are entered into the linked
        // template, not into the instruction set around it. A linked template that brings one in on its way into
        // the sequence (Ctrl+drop or the Linked Templates menu entry of a template, or a duplicate) is swapped for a
        // plain copy right after it lands, as a step of its own in NINA's undo history. One that brings it in where it
        // already is (expanded or run) is flagged.
        internal const string LinkedTemplateIssue = "As a NINA linked template, this Constant/Variable Container keeps its variables to itself. Delete the linked template and drag the template in without Ctrl to add a copy.";

        internal static Action<Action> ScheduleOnEditor = action => {
            Dispatcher dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null) action();
            else dispatcher.BeginInvoke(DispatcherPriority.Normal, action);
        };
        internal static Func<ISequenceContainer, ISequenceEditHistory> HistoryLookup = FindHistory;
        internal static Action<string> ShowLinkWarning = message => Notification.ShowWarning(message);

        // NINA builds a linked template's content again each time the linked template runs: one toast per linked template.
        private static readonly ConditionalWeakTable<LinkedTemplateContainer, object> warnedLinkedTemplates = new ConditionalWeakTable<LinkedTemplateContainer, object>();

        private ISequenceContainer lastParent;
        private bool linkCopyPending;
        private bool copiedOutOfLink;
        private bool suppressLinkHandling;

        private void TrackLinkedTemplate() {
            ISequenceContainer parent = Parent;
            bool entered = !ReferenceEquals(parent, lastParent);
            lastParent = parent;
            if (suppressLinkHandling) return;
            if (parent is LinkedTemplateContainer linked) {
                if (entered) {
                    if (linked.Parent == null) {
                        linkCopyPending = !copiedOutOfLink;
                    } else if (!copiedOutOfLink && warnedLinkedTemplates.TryAdd(linked, new object())) {
                        ShowLinkWarning($"\"{Name}\" is a NINA linked template, so its Constant/Variable Container keeps its variables to itself. Delete the linked template and drag the template in without Ctrl to add a copy.");
                    }
                } else if (linkCopyPending && InSequence(linked)) {
                    linkCopyPending = false;
                    ScheduleOnEditor(() => CopyOutOf(linked));
                }
            } else if (entered) {
                linkCopyPending = false;
            }
        }

        private static bool InSequence(ISequenceEntity entity) {
            var seen = new HashSet<ISequenceEntity>(ReferenceEqualityComparer.Instance);
            for (ISequenceEntity current = entity; current != null && seen.Add(current); current = current.Parent) {
                if (current is ISequenceRootContainer) return true;
            }
            return false;
        }

        private void CopyOutOf(LinkedTemplateContainer linked) {
            try {
                if (!ReferenceEquals(Parent, linked) || !(linked.Parent is SequenceContainer holder) || !InSequence(holder)) return;
                int index = holder.Items.IndexOf(linked);
                if (index < 0) return;
                copiedOutOfLink = true;
                var edit = new LinkedTemplateCopy(this, linked, holder, index);
                ISequenceEditHistory history = HistoryLookup(holder);
                using (history?.BeginTransaction(edit.Description)) {
                    edit.Redo();
                    history?.RecordApplied(edit);
                }
                ShowLinkWarning($"\"{Name}\" was added as a copy, not as a linked template: as a NINA linked template, its Constant/Variable Container would keep its variables to itself.");
            } catch (Exception ex) {
                Logger.Error(ex);
            }
        }

        private void WithoutLinkHandling(Action action) {
            bool previous = suppressLinkHandling;
            suppressLinkHandling = true;
            try {
                action();
            } finally {
                suppressLinkHandling = previous;
            }
        }

        // The editor history of the sequence view showing the container (NINA's plugin interface for own edits).
        private static ISequenceEditHistory FindHistory(ISequenceContainer holder) {
            Application application = Application.Current;
            if (application == null) return null;
            foreach (Window window in application.Windows) {
                var pending = new Stack<DependencyObject>();
                pending.Push(window);
                while (pending.Count > 0) {
                    DependencyObject node = pending.Pop();
                    if (node is FrameworkElement element && ReferenceEquals(element.DataContext, holder)) {
                        ISequenceEditHistory history = SequenceEditContext.GetHistory(element);
                        if (history != null) return history;
                    }
                    int count = VisualTreeHelper.GetChildrenCount(node);
                    for (int i = 0; i < count; i++) pending.Push(VisualTreeHelper.GetChild(node, i));
                }
            }
            return null;
        }

        private sealed class LinkedTemplateCopy : ISequenceEdit {
            private readonly CVContainer copy;
            private readonly LinkedTemplateContainer linked;
            private readonly SequenceContainer holder;
            private readonly int index;

            public LinkedTemplateCopy(CVContainer copy, LinkedTemplateContainer linked, SequenceContainer holder, int index) {
                this.copy = copy;
                this.linked = linked;
                this.holder = holder;
                this.index = index;
                Description = $"Copy instead of linked template: {copy.Name}";
            }

            public string Description { get; }

            public bool CanUndo => index < holder.Items.Count && ReferenceEquals(holder.Items[index], copy)
                && ReferenceEquals(copy.Parent, holder) && linked.Parent == null;

            public bool CanRedo => index < holder.Items.Count && ReferenceEquals(holder.Items[index], linked)
                && ReferenceEquals(linked.Parent, holder) && ReferenceEquals(copy.Parent, linked);

            public void Undo() {
                copy.WithoutLinkHandling(() => {
                    holder.Remove(copy);
                    linked.Add(copy);
                    holder.InsertIntoSequenceBlocks(index, linked);
                });
            }

            public void Redo() {
                copy.WithoutLinkHandling(() => {
                    holder.Remove(linked);
                    holder.InsertIntoSequenceBlocks(index, copy);
                });
                ValidateQuietly(copy);
            }
        }

        private static void ValidateQuietly(IValidatable validatable) {
            if (validatable == null) return;
            try {
                validatable.Validate();
            } catch (Exception ex) {
                Logger.Error(ex);
            }
        }

        private GalaSoft.MvvmLight.Command.RelayCommand addTemplate;

        public ICommand AddTemplateCommand => addTemplate ??= new GalaSoft.MvvmLight.Command.RelayCommand(AddTemplate);

        public bool ShowAddTemplate {  get; set; }

        public override bool Validate() {
            SyncParentScope();
            bool valid = base.Validate();
            var issues = Parent is LinkedTemplateContainer ? new List<string> { LinkedTemplateIssue } : new List<string>();
            if (!issues.SequenceEqual(Issues)) {
                Issues = new ObservableCollection<string>(issues);
                RaisePropertyChanged(nameof(Issues));
            }
            return valid && issues.Count == 0;
        }

        internal static void EnsureInitialized() {
            if (ninaTemplateController != null || sequenceMediator == null) return;
            FieldInfo fi = sequenceMediator.GetType().GetField("sequenceNavigation", BindingFlags.Instance | BindingFlags.NonPublic);
            if (fi != null) {
                var navVm = fi.GetValue(sequenceMediator) as ISequenceNavigationVM;
                ISequence2VM s2vm = navVm?.Sequence2VM;
                if (s2vm != null) {
                    PropertyInfo pi = s2vm.GetType().GetRuntimeProperty("TemplateController");
                    ninaTemplateController = pi?.GetValue(s2vm) as TemplateController;
                }
            }
        }

        private void AddTemplate() {
            ISequenceContainer clonedContainer = Clone() as ISequenceContainer;
            clonedContainer.AttachNewParent(null);
            clonedContainer.ResetAll();
 
            bool addTemplate = true;
            var templateExists = ninaTemplateController.UserTemplates.Any(t => t.Container.Name == clonedContainer.Name);
            if (templateExists) {
                var result = MyMessageBox.Show(string.Format(Loc.Instance["LblTemplate_OverwriteTemplateMessageBox_Text"], clonedContainer.Name),
                    Loc.Instance["LblTemplate_OverwriteTemplateMessageBox_Caption"], System.Windows.MessageBoxButton.OKCancel, System.Windows.MessageBoxResult.Cancel);
                addTemplate = result == System.Windows.MessageBoxResult.OK;
            }

            if (addTemplate) {
                ninaTemplateController.AddNewUserTemplate(clonedContainer);
                if (templateExists) {
                    Notification.ShowSuccess(string.Format(Loc.Instance["LblTemplate_Updated"], clonedContainer.Name));
                } else {
                    Notification.ShowSuccess(string.Format(Loc.Instance["LblTemplate_Created"], clonedContainer.Name));
                }
            }
        }
    }
}
