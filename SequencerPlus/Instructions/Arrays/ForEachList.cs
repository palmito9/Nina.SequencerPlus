using Newtonsoft.Json;
using NINA.Core.Model;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Enum;
using NINA.Core.Utility;
using System.Text.RegularExpressions;
using NINA.Sequencer.Container;
using NINA.Core.Utility.Converters;
using System.Diagnostics;
using NINA.Sequencer.Conditions;
using System.Runtime.Serialization;
using System.Windows.Controls;
using System.Collections.ObjectModel;
using System.Linq;
using Accord.IO;

namespace NINA.Plugin.SequencerPlus {
    [ExportMetadata("Name", "For Each")]
    [ExportMetadata("Description", "Iterates over a list of Variables and Expressions, executing the embedded instructions for each")]
    [ExportMetadata("Icon", "ArraySVG")]
    [ExportMetadata("Category", "Sequencer+ (Fun-ctions)")]
    [Export(typeof(ISequenceItem))]
    [Export(typeof(ISequenceContainer))]
    [JsonObject(MemberSerialization.OptIn)]

    public class ForEachList : SequentialContainer, IValidatable {

        [ImportingConstructor]
        public ForEachList() {
        }

        public ForEachList(ForEachList copyMe) : this() {
            if (copyMe != null) {
                CopyMetaData(copyMe);
                Variable = copyMe.Variable;
                ListExpression = copyMe.ListExpression;
            }
        }

        // The LoopCondition is the loop's own counter, built from the list: the file gets an empty list in its
        // place, and saving leaves the live condition in the loop.
        [JsonIgnore]
        public new IList<ISequenceCondition> Conditions {
            get => base.Conditions;
            protected set => base.Conditions = value;
        }

        [JsonProperty(nameof(Conditions))]
        private IList<ISequenceCondition> SavedConditions {
            get => new ObservableCollection<ISequenceCondition>();
            set { }
        }

        [OnDeserialized]
        public new void OnDeserialized(StreamingContext context) {
        }


        public override Task Interrupt() {
            return this.Parent?.Interrupt();
        }

        [JsonProperty]
        public IfContainer Instructions { get; protected set; }

        public override object Clone() {
            ForEachList ic = new ForEachList(this);
            ic.Items = new ObservableCollection<ISequenceItem>(Items.Select(i => i.Clone() as ISequenceItem));
            foreach (var item in ic.Items) {
                item.AttachNewParent(ic);
            }
            AttachNewParent(Parent);
            if (ic.Conditions.Count == 0) {
                ic.Add(new LoopCondition());
            }
            return ic;
        }

        private string variable = "";

        [JsonProperty]
        public string Variable {
            get => variable;
            set {
                if (Parent == null) {
                    //return;
                }
                variable = value;
                RaisePropertyChanged();
            }
        }

        private string listExpression = "";

        [JsonProperty]
        public string ListExpression {
            get => listExpression;
            set {
                if (Parent == null) {
                    //return;
                }
                listExpression = value;
                RaisePropertyChanged();
            }
        }

        public string[] ETokens;
        public string[] VTokens;

        public string ValidateArguments () {
            
            ETokens = ListExpression.Split(";", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            VTokens = Variable.Split(",", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (ETokens.Length == 0 || VTokens.Length == 0) {
                return "There must be at least one Variable and List Expression";
            }

            foreach (string et in ETokens) {
                string[] ets = et.Split(",", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (ets.Length != VTokens.Length) {
                    return "Each group in the Expression list must have " + VTokens.Length + " items; one for each Variable";
                }
            }

            return null;
        }

        public override void ResetProgress() {
            base.ResetProgress();
            LoopCondition lp = Conditions[0] as LoopCondition;
            lp.CompletedIterations = 0;
        }

        // The loop variables are assigned before the first iteration and then whenever the LoopCondition
        // counts a finished iteration, i.e. before the next iteration starts.
        public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            LoopCondition loop = Conditions.Count > 0 ? Conditions[0] as LoopCondition : null;
            bool assign = ValidateArguments() == null;
            if (assign && loop != null) loop.PropertyChanged += LoopIterationChanged;
            try {
                if (assign) AssignLoopVariables(loop?.CompletedIterations ?? 0);
                await base.Execute(progress, token);
            } finally {
                if (assign && loop != null) loop.PropertyChanged -= LoopIterationChanged;
            }
        }

        private void LoopIterationChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e) {
            if (e.PropertyName == nameof(LoopCondition.CompletedIterations) && sender is LoopCondition loop) {
                AssignLoopVariables(loop.CompletedIterations);
            }
        }

        private void AssignLoopVariables(int iteration) {
            if (ETokens == null || VTokens == null || iteration < 0 || iteration >= ETokens.Length) return;
            string[] values = ETokens[iteration].Split(",", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            for (int i = 0; i < VTokens.Length && i < values.Length; i++) {
                try {
                    AssignLoopVariable(VTokens[i], values[i]);
                } catch (Exception ex) {
                    Logger.Error($"{Name}: could not assign {VTokens[i]} = {values[i]}: {ex.Message}");
                }
            }
        }

        // For Each in Array's items are the Array's elements and indices, not expressions written in a list.
        protected virtual bool ItemsAreValues => false;

        // Like NINA's Set Variable: the group's expression is evaluated and its value assigned to the
        // Variable of that name in scope; without one, a Variable is created in this instruction's scope.
        // An Array element or index that is not a valid expression is assigned as its text.
        private void AssignLoopVariable(string name, string definition) {
            var expr = new NINA.Sequencer.Logic.Expression(definition, this) {
                SymbolBroker = SymbolBroker ?? SequencerPlusPlugin.SymbolBroker
            };
            expr.Evaluate();
            string value = definition;
            bool asText = false;
            if (expr.Error == null && expr.StringValue != null) {
                value = ReturnFunction.EncodeNCalcString(expr.StringValue);
            } else if (expr.Error == null && !double.IsNaN(expr.Value)) {
                value = expr.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            } else if (expr.Error != null && ItemsAreValues && !NINA.Sequencer.Logic.Expression.JustWarnings(expr.Error)) {
                value = ReturnFunction.EncodeNCalcString(definition);
                asText = true;
            }
            NINA.Sequencer.Logic.UserSymbol sym = NINA.Sequencer.Logic.UserSymbol.FindSymbol(name, this);
            if (sym is NINA.Sequencer.SequenceItem.Expressions.Variable existing) {
                if (expr.StringValue != null || asText) existing.Expr.Error = null;
                existing.Expr.Definition = value;
                NINA.Sequencer.Logic.UserSymbol.SymbolDirty(existing);
            } else if (sym == null) {
                _ = new NINA.Sequencer.SequenceItem.Expressions.Variable(name, value, this);
            } else {
                Logger.Warning($"{Name}: {name} is not a Variable and is not assigned");
                return;
            }
            Logger.Info($"{Name}: {name} = {value}");
        }

        public override string ToString() {
            return $"Category: {Category}, Item: {nameof(ForEachList)}, Variable: {Variable}, List Expression: {ListExpression}";
        }

        // v3 Switches property removed — only consumer was deleted ExprComboControl.

        protected bool IsAttachedToRoot() {
            ISequenceContainer p = Parent;
            while (p != null) {
                if (p is SequenceRootContainer) {
                    return true;
                }
                p = p.Parent;
            }
            return false;
        }

        public new bool Validate() {

            var i = new List<string>();
            if (!IsAttachedToRoot()) return true;

            string e = ValidateArguments();
            if (e != null) {
                i.Add(e);
            } else if (Conditions.Count > 0) {
                LoopCondition lp = Conditions[0] as LoopCondition;
                if (lp != null) {
                    lp.Iterations = ETokens.Length;
                }
            }

            foreach (ISequenceItem item in Items) {
                if (item is IValidatable v) {
                    _ = v.Validate();
                }
            }

            Issues = i;
            RaisePropertyChanged("Issues");
            return i.Count == 0;
        }
    }
}
