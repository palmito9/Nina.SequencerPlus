
using Newtonsoft.Json;
using NINA.Core.Model;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.ViewModel.Sequencer;
using System.Reflection;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Core.Utility;
using System.Linq;
using Accord.Math;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Serialization;
using System.Runtime.Serialization;
using System.Windows;
using NINA.Sequencer.Logic;
using Expression = NINA.Sequencer.Logic.Expression;
using NINA.Plugin.SequencerPlus.Runtime;
using NINA.Sequencer.Generators;

namespace NINA.Plugin.SequencerPlus {
    [ExportMetadata("Name", "Call")]
    [ExportMetadata("Description", "Call a Function (Template).")]
    [ExportMetadata("Icon", "BoxClosedSVG")]
    [ExportMetadata("Category", "Sequencer+ (Fun-ctions)")]
    [Export(typeof(ISequenceItem))]
    [JsonObject(MemberSerialization.OptIn)]
    [UsesExpressions]
    public partial class Call : IfCommand, IValidatable {

        static protected ISequenceMediator sequenceMediator;
        static protected ISequenceNavigationVM sequenceNavigationVM;
        static protected TemplateController ninaTemplateController;
        static protected TemplateControllerLite templateController;
        private static SequenceJsonConverter sequenceJsonConverter;
        private static IProfileService profileService;
        private static ISequencerFactory sequencerFactory;
        private static object TemplateLock = new object();  
        private readonly FunctionArgumentBinder argumentBinder = new FunctionArgumentBinder();

        public static int instanceNumber = 0;

        [ImportingConstructor]
        public Call(ISequenceMediator seqMediator, IProfileService pService) {
            sequenceMediator = seqMediator;
            profileService = pService;
            Instructions = new TemplateContainer();
            Instructions.AttachNewParent(Parent);
            Instructions.PseudoParent = this;
            Instructions.Name = Name;
            Instructions.Icon = Icon;
            Name = Name;
            Id = ++instanceNumber;

            Condition = new IfContainer();

            // Get the various NINA components we need
            if (sequenceNavigationVM == null || templateController == null) {
                FieldInfo fi = sequenceMediator.GetType().GetField("sequenceNavigation", BindingFlags.Instance | BindingFlags.NonPublic);
                if (fi != null) {
                    sequenceNavigationVM = (ISequenceNavigationVM)fi.GetValue(sequenceMediator);
                    ISequence2VM s2vm = sequenceNavigationVM.Sequence2VM;
                    if (s2vm != null) {
                        sequencerFactory = s2vm.SequencerFactory;
                        PropertyInfo pi = s2vm.GetType().GetRuntimeProperty("TemplateController");
                        ninaTemplateController = (TemplateController)pi.GetValue(s2vm);
                        fi = ninaTemplateController.GetType().GetField("sequenceJsonConverter", BindingFlags.Instance | BindingFlags.NonPublic);
                        sequenceJsonConverter = (SequenceJsonConverter)fi.GetValue(ninaTemplateController);
                        templateController = new TemplateControllerLite(sequenceJsonConverter, profileService);
                    }
                }
            }

            Argument1Expression.Type = "Any";
            Argument2Expression.Type = "Any";
            Argument3Expression.Type = "Any";
            Argument4Expression.Type = "Any";
            Argument5Expression.Type = "Any";
            Argument6Expression.Type = "Any";
        }

        [OnSerializing]
        public void OnSerializingMethod(StreamingContext context) {
            iInstructions = Instructions;
            Instructions = new TemplateContainer();
        }

        [OnSerialized]
        public void OnSerializedMethod(StreamingContext context) {
            Instructions = iInstructions;
        }

        private IfContainer iInstructions;

        public Call(Call copyMe) : this(sequenceMediator, profileService) {
            if (copyMe != null) {
                CopyMetaData(copyMe);
                try {
                    Instructions = (TemplateContainer)copyMe.Instructions.Clone();
                } catch (Exception) {
                    Instructions = copyMe.Instructions.Clone();
                }
                Instructions.PseudoParent = this;
                Instructions.Name = Name;
                Instructions.Icon = Icon;

                if (copyMe.Condition == null) {
                    Condition = new IfContainer();
                } else {
                    Condition = (IfContainer)copyMe.Condition.Clone();
                }
                TemplateName = copyMe.TemplateName;
                selectedTemplate = copyMe.selectedTemplate;
            }
        }

        [IsExpression]
        public partial double Argument1 { get; set; }

        [IsExpression]
        public partial double Argument2 { get; set; }

        [IsExpression]
        public partial double Argument3 { get; set; }

        [IsExpression]
        public partial double Argument4 { get; set; }

        [IsExpression]
        public partial double Argument5 { get; set; }

        [IsExpression]
        public partial double Argument6 { get; set; }

        [IsExpression]
        public partial string ResultVariable { get; set; }

        [JsonProperty, Obsolete("Use Argument1Expression instead.")]
        public Expression Arg1Expr { get => Argument1Expression; set => CopyDefinition(value, Argument1Expression, nameof(Arg1Expr)); }
        public bool ShouldSerializeArg1Expr() => false;

        [JsonProperty, Obsolete("Use Argument2Expression instead.")]
        public Expression Arg2Expr { get => Argument2Expression; set => CopyDefinition(value, Argument2Expression, nameof(Arg2Expr)); }
        public bool ShouldSerializeArg2Expr() => false;

        [JsonProperty, Obsolete("Use Argument3Expression instead.")]
        public Expression Arg3Expr { get => Argument3Expression; set => CopyDefinition(value, Argument3Expression, nameof(Arg3Expr)); }
        public bool ShouldSerializeArg3Expr() => false;

        [JsonProperty, Obsolete("Use Argument4Expression instead.")]
        public Expression Arg4Expr { get => Argument4Expression; set => CopyDefinition(value, Argument4Expression, nameof(Arg4Expr)); }
        public bool ShouldSerializeArg4Expr() => false;

        [JsonProperty, Obsolete("Use Argument5Expression instead.")]
        public Expression Arg5Expr { get => Argument5Expression; set => CopyDefinition(value, Argument5Expression, nameof(Arg5Expr)); }
        public bool ShouldSerializeArg5Expr() => false;

        [JsonProperty, Obsolete("Use Argument6Expression instead.")]
        public Expression Arg6Expr { get => Argument6Expression; set => CopyDefinition(value, Argument6Expression, nameof(Arg6Expr)); }
        public bool ShouldSerializeArg6Expr() => false;

        [JsonProperty, Obsolete("Use ResultVariableExpression instead.")]
        public Expression ResultExpr { get => ResultVariableExpression; set => CopyDefinition(value, ResultVariableExpression, nameof(ResultExpr)); }
        public bool ShouldSerializeResultExpr() => false;

        private void CopyDefinition(Expression source, Expression target, string propertyName) {
            target.Definition = source?.Definition ?? string.Empty;
            RaisePropertyChanged(propertyName);
        }

        public int Id { get; set; }

        private string iTemplateName = null;
        [JsonProperty]
        public string TemplateName {
            get {
                return iTemplateName;
            }
            set {
                iTemplateName = value;
                RaisePropertyChanged("TemplateName");
            }
        }

        public bool TemplateNameIsTrue {
            get {
                return TemplateName == null;
            }
        }

        public IList<TemplatedSequenceContainer> Templates {
            get {
                lock (TemplateLock) {
                    return templateController.TBRTemplates;
                }
            }
        }

        private int TemplateCompare(TemplatedSequenceContainer a, TemplatedSequenceContainer b) {
            return String.Compare(a.Container.Name, b.Container.Name);

        }

        public TemplatedSequenceContainer[] SortedTemplates {
            get {
                lock (TemplateLock) {
                    IList<TemplatedSequenceContainer> l = Templates;
                    TemplatedSequenceContainer[] lCopy = Templates.ToArray();
                    lCopy.Sort(TemplateCompare);
                    return lCopy;
                }
            }
        }

        private TemplatedSequenceContainer selectedTemplate;
        public TemplatedSequenceContainer SelectedTemplate {
            get => selectedTemplate;
            set {
                if (value == null) {
                    value = FindTemplate(TemplateName);
                    if (value == null) {
                        return;
                    }
                }
                selectedTemplate = value;
                if (Instructions.Items.Count > 0) {
                    Instructions.Items.Clear();
                }
                TemplateName = selectedTemplate.Container.Name;

                RaisePropertyChanged("SelectedTemplate");
                RaisePropertyChanged("TemplateNameIsTrue");
                Validate();
            }
        }

        private Stack<string> cycleStack = new Stack<string>();

        private TemplatedSequenceContainer FindTemplate(string name) {

            lock (TemplateLock) {
                for (int i = 0; i < 4; i++) {
                    try {
                        foreach (var tmp in Templates) {
                            if (tmp.Container.Name.Equals(name)) {
                                return tmp;
                            }
                        }
                    } catch (Exception) {
                        Thread.Sleep(100);
                    }
                }
                return null;
            }
        }

        public override void ResetProgress() {
            base.ResetProgress();
            //Instructions.Items.Clear();
            Instructions.IsExpanded = false;
            if (UserSymbol.SymbolCache.TryGetValue(Parent, out var cached)) {
                if (Argument1Expression.Definition.Length > 0) cached.TryRemove("Arg1", out _);
                if (Argument2Expression.Definition.Length > 0) cached.TryRemove("Arg2", out _);
                if (Argument3Expression.Definition.Length > 0) cached.TryRemove("Arg3", out _);
                if (Argument4Expression.Definition.Length > 0) cached.TryRemove("Arg4", out _);
                if (Argument5Expression.Definition.Length > 0) cached.TryRemove("Arg5", out _);
                if (Argument6Expression.Definition.Length > 0) cached.TryRemove("Arg6", out _);
            }
        }

        private static int CallID = 0;

        private void AssignArgument(Expression expr, string name) {
            if (string.IsNullOrWhiteSpace(expr.Definition)) return;
            argumentBinder.Bind(expr, name, Parent);
            Logger.Info("Call argument " + name + ", expression = " + expr.Definition + " evaluated to " + expr.ValueString);
        }

        public async override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            TemplatedSequenceContainer tc = SelectedTemplate;
            if (tc == null) {
                throw new SequenceEntityFailedException("Selected Function/Template not found");
            }

            AssignArgument(Argument1Expression, "Arg1");
            AssignArgument(Argument2Expression, "Arg2");
            AssignArgument(Argument3Expression, "Arg3");
            AssignArgument(Argument4Expression, "Arg4");
            AssignArgument(Argument5Expression, "Arg5");
            AssignArgument(Argument6Expression, "Arg6");

            var templateName = tc.Container.Name;
            TemplatedSequenceContainer tsc = FindTemplate(templateName);
            if (tsc == null) {
                throw new SequenceEntityFailedException("Can't find template with name: " + templateName);
            }

            ISequenceContainer clone = (ISequenceContainer)tsc.Container.Clone();
            clone.Name += (++CallID).ToString();
            Application.Current.Dispatcher.Invoke(new Action(() => { Instructions.Items.Clear(); }));
            Application.Current.Dispatcher.Invoke(new Action(() => { Instructions.Items.Add(clone); }));
            foreach (ISequenceItem item in Instructions.Items) {
                item.AttachNewParent(Instructions);
            }
            Instructions.IsExpanded = true;
            IsExpanded = true;
            RaisePropertyChanged("IsExpanded");

            Logger.Info("Call, Execute " + clone.Name + ", Symbols:");
            if (UserSymbol.SymbolCache.TryGetValue(Parent, out var symbols)) {
                foreach (var symbol in symbols) {
                    Logger.Info(symbol.Value.ToString());
                }
            }

            await Instructions.Run(progress, token);
        }

        public override void AfterParentChanged() {
            // New; provide link up the chain
            Instructions.AttachNewParent(Parent);
            Instructions.PseudoParent = this;
        }

        public override bool Validate() {

            if (templateController == null) return true;

            var i = new List<string>();

            if (SelectedTemplate == null && TemplateName == null) {
                i.Add("A template must be selected!");
            } else if (TemplateName != null && SelectedTemplate == null) {
                TemplatedSequenceContainer tc = FindTemplate(TemplateName);
                if (tc != null) {
                    SelectedTemplate = tc;
                } else {
                    i.Add("The specified template '" + TemplateName + "' was not found.");
                }
            } else if (SelectedTemplate == null) {
                i.Add("The specified template '" + TemplateName + "' was not found.");
            }

            if (templateController.Updated) {
                SelectedTemplate = FindTemplate(TemplateName);
                _ = SortedTemplates;
                RaisePropertyChanged("SortedTemplates");
            }

            foreach (ISequenceItem item in Instructions.Items) {
                if (item is IValidatable val) {
                    _ = val.Validate();
                }
            }

            Expression.ValidateExpressions(i, Argument1Expression, Argument2Expression, Argument3Expression, Argument4Expression, Argument5Expression, Argument6Expression, ResultVariableExpression);

            Issues = i;
            return i.Count == 0;
        }

        public override string ToString() {
            return $"Category: {Category}, Item: {nameof(Call)}, TemplateName: {TemplateName}";
        }
    }
}