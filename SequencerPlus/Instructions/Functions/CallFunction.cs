using System;
using System.Collections.Generic;
using System.Globalization;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using GalaSoft.MvvmLight.Command;
using RelayCommand = GalaSoft.MvvmLight.Command.RelayCommand;
using Newtonsoft.Json;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Editing;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Expressions;
using NINA.Sequencer.Validations;
using NINA.ViewModel.Sequencer;
using CommunityToolkit.Mvvm.ComponentModel;
using NinaExpression = NINA.Sequencer.Logic.Expression;

namespace NINA.Plugin.SequencerPlus {

    [ExportMetadata("Name", "Call Function")]
    [ExportMetadata("Description", "Call into a Function Template with optional arguments")]
    [ExportMetadata("Icon", "WandSVG")]
    [ExportMetadata("Category", "Sequencer+ (Fun-ctions)")]
    [Export(typeof(ISequenceContainer))]
    [Export(typeof(ISequenceItem))]
    [JsonObject(MemberSerialization.OptIn)]
    public class CallFunction : SequentialContainer, IValidatable, ISequenceCustomPropertyEditProvider {

        private static ISequenceMediator sequenceMediator;
        private static ISequenceNavigationVM sequenceNavigationVM;
        internal static TemplateController NinaTemplateController { get; private set; }

        private TemplatedSequenceContainer selectedTemplate;
        private readonly List<Variable> argumentVariables = new List<Variable>();
        private readonly Dictionary<string, NINA.Sequencer.Logic.UserSymbol> boundReferences = new Dictionary<string, NINA.Sequencer.Logic.UserSymbol>(StringComparer.Ordinal);

        [JsonProperty]
        public string TemplateName { get; set; }

        [JsonProperty]
        public ObservableCollection<ExpressionArg> Arguments { get; set; }

        [JsonProperty]
        public string Result { get; set; } = string.Empty;

        public System.Windows.Input.ICommand AddArgumentCommand { get; private set; }
        public System.Windows.Input.ICommand RemoveArgumentCommand { get; private set; }

        public TemplatedSequenceContainer[] SortedTemplates {
            get {
                if (NinaTemplateController == null) return System.Array.Empty<TemplatedSequenceContainer>();
                lock (NinaTemplateController) {
                    var array = NinaTemplateController.Templates.ToArray();
                    System.Array.Sort(array, (a, b) => string.Compare(a.Container.Name, b.Container.Name));
                    return array;
                }
            }
        }

        public TemplatedSequenceContainer SelectedTemplate {
            get {
                if (selectedTemplate != null && TemplateName != null && NinaTemplateController != null && !NinaTemplateController.Templates.Contains(selectedTemplate)) {
                    TemplatedSequenceContainer current = FindTemplate(TemplateName);
                    if (current != null) {
                        selectedTemplate = current;
                    }
                }
                return selectedTemplate;
            }
            set {
                if (value == null) {
                    return;
                }
                selectedTemplate = value;
                TemplateName = selectedTemplate?.Container?.Name;
                if (selectedTemplate?.Container is DefineFunction df) {
                    SyncArgumentsFromDefineFunction(df);
                }
                RaisePropertyChanged(nameof(SelectedTemplate));
                RaisePropertyChanged(nameof(TemplateName));
                Validate();
            }
        }

        // Undo of a function pick restores the function, its name and the arguments with their values together. Going
        // back to no function needs this, as the setter ignores null, and choosing a function relabels or rebuilds the
        // arguments.
        public bool TryCapturePropertyState(object source, string propertyName, out ISequenceEditSnapshot snapshot) {
            snapshot = null;
            if (!ReferenceEquals(source, this) || propertyName != nameof(SelectedTemplate)) return false;
            snapshot = new FunctionSelection(this);
            return true;
        }

        private sealed class FunctionSelection : ISequenceEditSnapshot {
            private readonly CallFunction owner;
            private readonly TemplatedSequenceContainer template;
            private readonly string name;
            private readonly ExpressionArg[] arguments;
            private readonly string[] labels;
            private readonly string[] definitions;

            public FunctionSelection(CallFunction owner) {
                this.owner = owner;
                template = owner.selectedTemplate;
                name = owner.TemplateName;
                arguments = owner.Arguments.ToArray();
                labels = arguments.Select(a => a.Label).ToArray();
                definitions = arguments.Select(a => a.Expression?.Definition).ToArray();
            }

            public string Description => name;

            public bool IsCurrent => (owner.selectedTemplate == null) == (template == null) && owner.TemplateName == name
                && owner.Arguments.SequenceEqual(arguments, ReferenceEqualityComparer.Instance)
                && arguments.Select(a => a.Label).SequenceEqual(labels)
                && arguments.Select(a => a.Expression?.Definition).SequenceEqual(definitions);

            public void Restore() {
                owner.selectedTemplate = template;
                owner.TemplateName = name;
                for (int i = 0; i < arguments.Length; i++) {
                    arguments[i].Label = labels[i];
                    if (arguments[i].Expression != null && definitions[i] != null) arguments[i].Expression.Definition = definitions[i];
                }
                if (!owner.Arguments.SequenceEqual(arguments, ReferenceEqualityComparer.Instance)) {
                    owner.Arguments.Clear();
                    foreach (var argument in arguments) owner.Arguments.Add(argument);
                }
                owner.RaisePropertyChanged(nameof(SelectedTemplate));
                owner.RaisePropertyChanged(nameof(TemplateName));
                owner.Validate();
            }
        }

        internal static void EnsureInitialized(ISequenceMediator seqMediator) {
            if (seqMediator == null || NinaTemplateController != null) return;
            sequenceMediator = seqMediator;
            FieldInfo field = seqMediator.GetType().GetField("sequenceNavigation", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field != null) {
                sequenceNavigationVM = (ISequenceNavigationVM)field.GetValue(seqMediator);
                ISequence2VM sequence2VM = sequenceNavigationVM?.Sequence2VM;
                if (sequence2VM != null) {
                    var tc = (TemplateController)sequence2VM.GetType().GetRuntimeProperty("TemplateController")?.GetValue(sequence2VM);
                    NinaTemplateController = tc;
                }
            }
        }

        [ImportingConstructor]
        public CallFunction(ISequenceMediator seqMediator) {
            EnsureInitialized(seqMediator);
            if (NinaTemplateController != null) {
                ((ObservableObject)NinaTemplateController).PropertyChanged += (sender, args) => {
                    if (args.PropertyName == "TemplatesLoading") RaisePropertyChanged(nameof(SortedTemplates));
                };
            }
            Arguments = new ObservableCollection<ExpressionArg>();
            AddArgumentCommand = new RelayCommand(AddArgument);
            RemoveArgumentCommand = new RelayCommand<ExpressionArg>(RemoveArgument);
        }

        private CallFunction(CallFunction copyMe) : this(sequenceMediator) {
            if (copyMe == null) return;
            CopyMetaData(copyMe);
            TemplateName = copyMe.TemplateName;
            Arguments = new ObservableCollection<ExpressionArg>(
                copyMe.Arguments.Select(a => CloneArgument(a)));
            Result = copyMe.Result;
        }

        // The clone keeps each argument's expression (definition, type and default), so it passes
        // the same values as the original.
        private ExpressionArg CloneArgument(ExpressionArg source) {
            var arg = new ExpressionArg(source.Label, this);
            if (source.Expression != null) {
                arg.Expression = new NinaExpression(source.Expression, (ISequenceEntity)(object)this) {
                    SymbolBroker = SequencerPlusPlugin.SymbolBroker
                };
            }
            return arg;
        }

        private void AddArgument() {
            var arg = new ExpressionArg("Arg" + (Arguments.Count + 1), this);
            var broker = SymbolBroker ?? SequencerPlusPlugin.SymbolBroker;
            if (broker != null) {
                arg.Expression.SymbolBroker = broker;
                arg.Expression.Context = (ISequenceEntity)(object)this;
            }
            Arguments.Add(arg);
        }

        private void RemoveArgument(ExpressionArg arg) {
            if (arg != null) Arguments.Remove(arg);
        }

        private void SyncArgumentsFromDefineFunction(DefineFunction df) {
            if (df?.Arguments == null) return;
            if (Arguments.Count == df.Arguments.Count) {
                for (int i = 0; i < Arguments.Count; i++)
                    Arguments[i].Label = df.Arguments[i].Name;
                return;
            }
            var savedExprs = Arguments.Select(a => a.Expression?.Definition ?? "").ToList();
            Arguments.Clear();
            for (int i = 0; i < df.Arguments.Count; i++) {
                var arg = new ExpressionArg(df.Arguments[i].Name, this);
                if (i < savedExprs.Count) arg.Expression.Definition = savedExprs[i];
                Arguments.Add(arg);
            }
        }

        protected TemplatedSequenceContainer FindTemplate(string name) {
            if (NinaTemplateController == null || name == null) return null;
            lock (NinaTemplateController) {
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

        // The body is a copy of the function made for a run: the file gets an empty list in its place, and
        // saving leaves the live body in place.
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

        public override object Clone() => new CallFunction(this);

        // NINA releases the expressions of a detached container's items; the arguments' expressions are this
        // instruction's own.
        public override void ReleaseExpressionConsumers() {
            base.ReleaseExpressionConsumers();
            if (Arguments == null) return;
            foreach (var arg in Arguments) {
                arg.Expression?.ReleaseConsumers();
            }
        }

        public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            var template = SelectedTemplate ?? FindTemplate(TemplateName)
                ?? throw new SequenceEntityFailedException("Selected Function not found: " + TemplateName);

            BindArguments();

            ISequenceContainer clone = (ISequenceContainer)((ICloneable)template.Container).Clone();
            clone.Name = "Function";

            Application.Current.Dispatcher.Invoke(() => Items.Clear());
            Application.Current.Dispatcher.Invoke(() => Items.Add((ISequenceItem)(object)clone));
            foreach (var item in Items) item.AttachNewParent(this);

            // The body opens when the function runs and stays open, as v3's Call left it; Reset Progress closes it.
            IsExpanded = true;
            RaisePropertyChanged(nameof(IsExpanded));

            // Pre-declare the result Variable in the caller's scope so ReturnFunction.Execute()
            // can locate it via UserSymbol.FindSymbol().  The "_" prefix on Result signals that
            // a scoped Variable should be auto-created; the actual name is the suffix.
            if (!string.IsNullOrEmpty(Result) && Result.StartsWith("_")) {
                string resultName = Result.Substring(1);
                // Created once per scope: an earlier execution (of this or another Call Function in the
                // same instruction set) already registered it, and a second registration would collide.
                if (Parent == null || !(NINA.Sequencer.Logic.UserSymbol.SymbolCache.TryGetValue(Parent, out var scope)
                                        && scope.ContainsKey(resultName))) {
                    new Variable(resultName, "", Parent);
                }
            }

            await base.Execute(progress, token);
        }

        internal void BindArguments() {
            var broker = SymbolBroker ?? SequencerPlusPlugin.SymbolBroker;
            // A previous run of this instance left its argument Variables registered in this scope;
            // release them so the new ones register under the same names.
            foreach (var previous in argumentVariables) {
                ((IDroppable)(object)previous).AttachNewParent(null);
            }
            argumentVariables.Clear();
            var scope = NINA.Sequencer.Logic.UserSymbol.SymbolCache.GetOrAdd(this, _ => new NINA.Sequencer.Logic.UserSymbol.SymbolDictionary());
            foreach (var bound in boundReferences) {
                scope.TryRemove(bound);
            }
            boundReferences.Clear();
            foreach (var arg in Arguments) {
                if (string.IsNullOrWhiteSpace(arg.Label)) continue;
                string referenced = ReferencedName(arg.Expression.Definition);
                if (referenced != null) {
                    var target = Parent == null ? null : NINA.Sequencer.Logic.UserSymbol.FindSymbol(referenced, Parent);
                    if (target == null) {
                        throw new SequenceEntityFailedException(MissingReference(arg.Label, referenced));
                    }
                    if (!scope.TryAdd(arg.Label, target)) {
                        throw new SequenceEntityFailedException($"Argument {arg.Label}: the name {arg.Label} is already in use in this call");
                    }
                    boundReferences[arg.Label] = target;
                    continue;
                }
                using var evalExpr = new NinaExpression(arg.Expression.Definition, (ISequenceEntity)(object)this);
                evalExpr.Type = arg.Expression.Type ?? "Double";
                evalExpr.SymbolBroker = broker;
                evalExpr.Evaluate();
                // Every argument, number or text, is a Variable in this call's scope: a nested call or a
                // global symbol with the same name is not overwritten, and nothing outlives the call's scope.
                // The constructor attaches the Variable here and evaluates it; attaching it again would
                // re-create its expression unevaluated, which loses a text value.
                var argVar = new Variable(arg.Label, ArgumentDefinition(arg.Label, evalExpr), (ISequenceContainer)(object)this);
                argumentVariables.Add(argVar);
            }
        }

        internal static string ReferencedName(string definition) {
            string text = definition?.Trim();
            if (string.IsNullOrEmpty(text) || text.Length < 2 || text[0] != '_' || text[1] == '_') return null;
            string name = text.Substring(1);
            return NINA.Sequencer.Logic.UserSymbol.ValidSymbolRegex.IsMatch(name) ? name : null;
        }

        private static string MissingReference(string label, string name) =>
            $"Argument {label}: _{name} passes {name} by reference, but no variable {name} is in scope";

        private void AddMissingReferences(IList<string> issues) {
            if (Parent == null) return;
            ExpressionArg[] args;
            try {
                args = Arguments?.ToArray() ?? System.Array.Empty<ExpressionArg>();
            } catch (InvalidOperationException) {
                return;
            }
            foreach (var arg in args) {
                string referenced = ReferencedName(arg?.Expression?.Definition);
                if (referenced == null || IsParameterOfEnclosingFunction(referenced)) continue;
                if (NINA.Sequencer.Logic.UserSymbol.FindSymbol(referenced, Parent) == null) {
                    issues.Add(MissingReference(arg.Label, referenced));
                }
            }
        }

        private bool IsParameterOfEnclosingFunction(string name) {
            for (ISequenceContainer container = Parent; container != null; container = container.Parent) {
                if (container is DefineFunction function && function.Arguments.Any(a => a.Name == name)) return true;
            }
            return false;
        }

        // The definition of an argument's Variable: the value the argument has in the caller, written so
        // that the function reads the same number or text.  The value decides, not ValueString, which is
        // display text (the Default as "{0}", recent times as clock text, an error as its message).
        internal static string ArgumentDefinition(string label, NinaExpression evaluated) {
            if (evaluated.Error != null) {
                throw new SequenceEntityFailedException($"Argument {label} cannot be evaluated: {evaluated.Error}");
            }
            if (double.IsNegativeInfinity(evaluated.Value) || double.IsNaN(evaluated.Value)) {
                string text = double.IsNegativeInfinity(evaluated.Value) ? evaluated.StringValue ?? string.Empty : string.Empty;
                return ReturnFunction.EncodeNCalcString(text);
            }
            return evaluated.Value.ToString("R", CultureInfo.InvariantCulture);
        }

        public override void AfterParentChanged() {
            base.AfterParentChanged();
            var broker = SymbolBroker ?? SequencerPlusPlugin.SymbolBroker;
            foreach (var arg in Arguments) {
                if (arg?.Expression != null) {
                    arg.Expression.SymbolBroker = broker;
                    arg.Expression.Context = (ISequenceEntity)(object)this;
                    if (!string.IsNullOrEmpty(arg.Expression.Definition))
                        arg.Expression.Evaluate();
                }
            }
            Validate();
        }

        public override void ResetProgress() {
            base.ResetProgress();
            Items.Clear();
            IsExpanded = false;
        }

        public override bool Validate() {
            var list = new List<string>();
            AddMissingReferences(list);
            if (NinaTemplateController == null) {
                if (list.Count == 0) return true;
            } else if (selectedTemplate == null && TemplateName == null) {
                list.Add("A template must be selected!");
            } else if (TemplateName != null && selectedTemplate == null) {
                TemplatedSequenceContainer found = FindTemplate(TemplateName);
                if (found != null) {
                    SelectedTemplate = found;
                } else {
                    list.Add($"The specified template '{TemplateName}' was not found.");
                }
            }
            Issues = list;
            RaisePropertyChanged(nameof(Issues));
            return list.Count == 0;
        }

        public override string ToString() =>
            $"Category: {Category}, Item: {Name}, TemplateName: {TemplateName}";

    }
}
