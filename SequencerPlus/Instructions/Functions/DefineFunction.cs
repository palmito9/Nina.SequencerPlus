using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using GalaSoft.MvvmLight.Command;
using Newtonsoft.Json;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.MyMessageBox;
using NINA.Core.Utility.Notification;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;

namespace NINA.Plugin.SequencerPlus {

    [ExportMetadata("Name", "Define Function")]
    [ExportMetadata("Description", "Define a Function with a name and optional arguments")]
    [ExportMetadata("Icon", "Pen_NoFill_SVG")]
    [ExportMetadata("Category", "Sequencer+ (Fun-ctions)")]
    [Export(typeof(ISequenceItem))]
    [Export(typeof(ISequenceContainer))]
    [JsonObject(MemberSerialization.OptIn)]
    public class DefineFunction : SequentialContainer, IValidatable {

        private static readonly string VALID_SYMBOL = "^[a-zA-Z][a-zA-Z0-9_]*$";

        private ISequenceMediator sequenceMediator;
        private bool showConditionsAndTriggers;
        private string functionName = string.Empty;
        private ObservableCollection<ArgumentItem> arguments;
        private IList<string> issues = new List<string>();

        [JsonProperty]
        public bool ShowConditionsAndTriggers {
            get => showConditionsAndTriggers;
            set {
                showConditionsAndTriggers = value;
                RaisePropertyChanged();
                RaisePropertyChanged(nameof(ConditionsAndTriggersVisible));
            }
        }

        public bool ConditionsAndTriggersVisible {
            get {
                if (!ShowConditionsAndTriggers && Conditions.Count <= 0) {
                    return Triggers.Count > 0;
                }
                return true;
            }
        }

        public ICommand ToggleConditionsAndTriggersCommand { get; private set; }

        [JsonProperty]
        public string FunctionName {
            get => functionName;
            set {
                functionName = value;
                RaisePropertyChanged();
                if (!string.IsNullOrWhiteSpace(value)) {
                    Name = value;
                }
            }
        }

        [JsonProperty]
        public ObservableCollection<ArgumentItem> Arguments {
            get => arguments;
            set { arguments = value; RaisePropertyChanged(); }
        }

        public ICommand AddArgumentCommand { get; private set; }
        public ICommand RemoveArgumentCommand { get; private set; }
        public ICommand SaveAsFunctionTemplateCommand { get; private set; }

        [ImportingConstructor]
        public DefineFunction(ISequenceMediator seqMediator) {
            sequenceMediator = seqMediator;
            Arguments = new ObservableCollection<ArgumentItem>();
            AddArgumentCommand = new RelayCommand(AddArgument);
            RemoveArgumentCommand = new RelayCommand<ArgumentItem>(RemoveArgument);
            SaveAsFunctionTemplateCommand = new RelayCommand(SaveTemplate);
            ToggleConditionsAndTriggersCommand = new RelayCommand<object>(_ => {
                ShowConditionsAndTriggers = !ShowConditionsAndTriggers;
            });
        }

        private DefineFunction(DefineFunction cloneMe) : this((ISequenceMediator)null) {
            if (cloneMe == null) return;
            CopyMetaData(cloneMe);
            FunctionName = cloneMe.FunctionName;
            Arguments = new ObservableCollection<ArgumentItem>(cloneMe.Arguments.Select(a => new ArgumentItem(a.Name)));
            Items = new ObservableCollection<ISequenceItem>(cloneMe.Items.Select(i => (ISequenceItem)i.Clone()));
            foreach (var item in Items) item.AttachNewParent(this);
        }

        public override object Clone() {
            return new DefineFunction(this);
        }

        private void SaveTemplate() {
            CVContainer.EnsureInitialized();
            SaveAsFunctionTemplate(CVContainer.ninaTemplateController);
        }

        private void AddArgument() {
            Arguments.Add(new ArgumentItem($"arg{Arguments.Count + 1}"));
        }

        private void RemoveArgument(ArgumentItem argument) {
            if (argument != null && Arguments.Contains(argument)) {
                Arguments.Remove(argument);
            }
        }

        public void SaveAsFunctionTemplate(object templateController) {
            if (string.IsNullOrWhiteSpace(FunctionName)) {
                Notification.ShowWarning("Please specify a function name before saving as template");
                return;
            }
            try {
                var clone = (ISequenceContainer)Clone();
                clone.AttachNewParent(null);
                clone.ResetAll();
                clone.Name = FunctionName;

                var tc = templateController as TemplateController;
                if (tc == null) {
                    Notification.ShowError("Template controller not available");
                    return;
                }

                bool exists = tc.UserTemplates.Any(t => t.Container.Name == FunctionName);
                bool doSave = true;
                if (exists) {
                    doSave = MyMessageBox.Show(
                        string.Format(Loc.Instance["LblTemplate_OverwriteTemplateMessageBox_Text"], FunctionName),
                        Loc.Instance["LblTemplate_OverwriteTemplateMessageBox_Caption"],
                        MessageBoxButton.OKCancel,
                        MessageBoxResult.Cancel) == MessageBoxResult.OK;
                }
                if (doSave) {
                    tc.AddNewUserTemplate(clone);
                    Notification.ShowSuccess(exists
                        ? string.Format(Loc.Instance["LblTemplate_Updated"], FunctionName)
                        : string.Format(Loc.Instance["LblTemplate_Created"], FunctionName));
                }
            } catch (Exception ex) {
                NINA.Core.Utility.Logger.Error("Failed to save function template: " + ex.Message, ex);
                Notification.ShowError("Failed to save template: " + ex.Message);
            }
        }

        public override bool Validate() {
            base.Validate();
            var list = new List<string>();
            if (Parent != null && !(Parent is CallFunction)) {
                if (string.IsNullOrWhiteSpace(FunctionName)) {
                    list.Add("Function name must be specified");
                } else if (!Regex.IsMatch(FunctionName, VALID_SYMBOL)) {
                    list.Add("Function name must be alphanumeric and start with a letter");
                }
                var seen = new HashSet<string>();
                foreach (var arg in Arguments) {
                    if (string.IsNullOrWhiteSpace(arg.Name)) {
                        list.Add("Argument names cannot be empty");
                    } else if (!Regex.IsMatch(arg.Name, VALID_SYMBOL)) {
                        list.Add($"Argument '{arg.Name}' must be alphanumeric and start with a letter");
                    } else if (!seen.Add(arg.Name)) {
                        list.Add($"Argument name '{arg.Name}' is duplicated");
                    }
                }
            }
            Issues = list;
            return list.Count == 0;
        }

        public override void AfterParentChanged() {
            base.AfterParentChanged();
            Validate();
        }

        public override void ResetProgress() {
            base.ResetProgress();
            // v4: clear NINA's UserSymbol cache for this container so any local
            // symbols defined inside the function are released on reset.  v3
            // used the plugin's parallel cache (now removed).
            NINA.Sequencer.Logic.UserSymbol.SymbolCache.TryRemove(this,
                out NINA.Sequencer.Logic.UserSymbol.SymbolDictionary _);
        }

        public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            NINA.Core.Utility.Logger.Info($"Execute Function: {FunctionName}({string.Join(", ", Arguments.Select(a => a.Name))})");
            await base.Execute(progress, token);
        }

        public override string ToString() {
            return $"Category: {Category}, Item: {Name}, Name: {FunctionName}, Arguments: {string.Join(", ", Arguments.Select(a => a.Name))}";
        }
    }
}
