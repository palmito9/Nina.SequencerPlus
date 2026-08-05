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
using System.Text;
using NINA.Sequencer.Logic;
using NINA.Sequencer.Generators;

namespace NINA.Plugin.SequencerPlus {
    [ExportMetadata("Name", "If/Then/Else")]
    [ExportMetadata("Description", "Executes an instruction set if the Expression is True (or 1)")]
    [ExportMetadata("Icon", "IfSVG")]
    [ExportMetadata("Category", "Sequencer+ (Expressions)")]
    [Export(typeof(ISequenceItem))]
    [JsonObject(MemberSerialization.OptIn)]
    [UsesExpressions]

    public partial class IfThenElse : IfCommand, IValidatable, ITrueFalse {

        [ImportingConstructor]
        public IfThenElse() {
            Instructions = new IfContainer();
            Instructions.AttachNewParent(Parent);
            Instructions.PseudoParent = this;
            Instructions.Name = Name;
            Instructions.Icon = Icon;
            ElseInstructions = new IfContainer();
            ElseInstructions.AttachNewParent(Parent);
            ElseInstructions.PseudoParent = this;
            ElseInstructions.Name = Name;
            ElseInstructions.Icon = Icon;
        }

        public IfThenElse(IfThenElse copyMe) : this() {
            if (copyMe != null) {
                CopyMetaData(copyMe);
                Instructions = (IfContainer)copyMe.Instructions.Clone();
                Instructions.AttachNewParent(Parent);
                Instructions.PseudoParent = this;
                Instructions.Name = Name;
                Instructions.Icon = Icon;
                ElseInstructions = (IfContainer)copyMe.ElseInstructions.Clone();
                ElseInstructions.AttachNewParent(Parent);
                ElseInstructions.PseudoParent = this;
                ElseInstructions.Name = Name;
                ElseInstructions.Icon = Icon;
            }
        }

        [JsonProperty]
        public IfContainer ElseInstructions { get; set; }

        [IsExpression]
        public partial double Predicate { get; set; }

        public bool Check() {

            return false;
        }

        public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {

            Logger.Info("Execute, Predicate: " + PredicateExpression.Definition);
            if (string.IsNullOrEmpty(PredicateExpression.Definition)) {
                Status = SequenceEntityStatus.FAILED;
                return;
            }

            try {
                PredicateExpression.Evaluate();

                if (!string.Equals(PredicateExpression.ValueString, "0", StringComparison.OrdinalIgnoreCase) && (PredicateExpression.Error == null)) {
                    Logger.Info("Predicate is true; running Then");
                    await Instructions.Run(progress, token);
                } else {
                    Logger.Info("Predicate is false; running Else");
                    await ElseInstructions.Run(progress, token);
                }
            } catch (ArgumentException ex) {
                Logger.Info("If error: " + ex.Message);
                Status = SequenceEntityStatus.FAILED;
            }
        }

        [JsonProperty]
        [Obsolete("Use PredicateExpression instead.")]
        public Expression IfExpr {
            get => PredicateExpression;
            set {
                PredicateExpression.Definition = value?.Definition ?? string.Empty;
                RaisePropertyChanged(nameof(IfExpr));
            }
        }
        public bool ShouldSerializeIfExpr() => false;

        public override string ToString() {
            return $"Category: {Category}, Item: {nameof(IfThenElse)}, Expr: {PredicateExpression}";
        }

        public IList<string> Switches { get; set; } = null;

        public override void ResetProgress() {
            base.ResetProgress();
            ElseInstructions.ResetAll();
            foreach (ISequenceItem item in ElseInstructions.Items) {
                item.ResetProgress();
            }
        }

        public override void ResetAll() {
            base.ResetAll();
            ElseInstructions.ResetAll();
        }


        public override void AfterParentChanged() {
            base.AfterParentChanged();
            foreach (ISequenceItem item in ElseInstructions.Items) {
                item.AfterParentChanged();
            }
        }

        public new bool Validate() {

            var i = new List<string>();

            ValidateInstructions(Instructions);
            ValidateInstructions(ElseInstructions);

            Expression.ValidateExpressions(i, PredicateExpression);

            Issues = i;
            return i.Count == 0;
        }

    }
}