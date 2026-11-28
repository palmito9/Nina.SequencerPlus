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
            return base.Validate();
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
