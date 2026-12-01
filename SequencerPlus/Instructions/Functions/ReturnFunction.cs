using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Generators;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Expressions;
using NINA.Sequencer.Validations;
using NinaExpression = NINA.Sequencer.Logic.Expression;

namespace NINA.Plugin.SequencerPlus {

    [ExportMetadata("Name", "Return")]
    [ExportMetadata("Description", "Return a value from a Function")]
    [ExportMetadata("Icon", "MoveFocuserRelativeSVG")]
    [ExportMetadata("Category", "Sequencer+ (Fun-ctions)")]
    [Export(typeof(ISequenceItem))]
    [JsonObject(MemberSerialization.OptIn)]
    [UsesExpressions]
    public partial class ReturnFunction : SequenceItem, IValidatable {

        private IList<string> issues = new List<string>();
        private NinaExpression returnExpr;

        [JsonProperty(Order = 0)]
        public double ReturnValue {
            get {
                ReturnExpr.Evaluate(true);
                return ReturnExpr.Value;
            }
            set {
                ReturnExpr.Definition = (value == ReturnExpr.Default && ReturnExpr.DefaultString != null)
                    ? string.Empty
                    : Convert.ToString(value, CultureInfo.InvariantCulture);
            }
        }

        public IList<string> Issues {
            get => issues;
            set { issues = value; RaisePropertyChanged(); }
        }

        [JsonProperty(Order = -1)]
        public NinaExpression ReturnExpr {
            get {
                if (returnExpr == null) {
                    returnExpr = new NinaExpression((string)null, (ISequenceEntity)null);
                    returnExpr.Context = (ISequenceEntity)(object)this;
                    returnExpr.Type = "Double";
                    returnExpr.SymbolBroker = SymbolBroker ?? SequencerPlusPlugin.SymbolBroker;
                }
                return returnExpr;
            }
            set {
                if (!ReferenceEquals(returnExpr, value)) returnExpr?.ReleaseConsumers();
                returnExpr = value;
                if (value != null) RaisePropertyChanged();
            }
        }

        [JsonProperty(Order = 1)]
        public string ReturnValueDefinition {
            get => ReturnExpr.Definition;
            set { ReturnExpr.Definition = value; }
        }

        [ImportingConstructor]
        public ReturnFunction() { }

        private ReturnFunction(ReturnFunction cloneMe) : this() {
            CopyMetaData(cloneMe);
        }

        public override void AfterParentChanged() {
            base.AfterParentChanged();
            if (returnExpr != null) {
                returnExpr.SymbolBroker = SymbolBroker ?? SequencerPlusPlugin.SymbolBroker;
                returnExpr.Context = (ISequenceEntity)(object)this;
                if (!string.IsNullOrEmpty(returnExpr.Definition)) {
                    returnExpr.Type = "Double";
                    returnExpr.Evaluate();
                    if (!string.IsNullOrEmpty(returnExpr.Error)) {
                        returnExpr.Type = "String";
                        returnExpr.Evaluate();
                    }
                }
            }
            Validate();
        }

        // NINA releases the expressions it generates for an item; this one is written by hand.
        public override void ReleaseExpressionConsumers() {
            base.ReleaseExpressionConsumers();
            returnExpr?.ReleaseConsumers();
        }

        public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            for (ISequenceContainer parent = Parent; parent != null; parent = parent.Parent) {
                if (parent is CallFunction callFunction) {
                    parent.Interrupt();
                    parent.Status = SequenceEntityStatus.FINISHED;
                    foreach (var item in parent.Items) item.Status = SequenceEntityStatus.FINISHED;

                    string resultVar = callFunction.Result;
                    if (resultVar != null && resultVar.StartsWith("_")) resultVar = resultVar.Substring(1);
                    if (string.IsNullOrEmpty(resultVar)) return Task.CompletedTask;

                    ReturnExpr.SymbolBroker = SymbolBroker ?? SequencerPlusPlugin.SymbolBroker;
                    ReturnExpr.Evaluate();

                    UserSymbol sym = UserSymbol.FindSymbol(resultVar, callFunction.Parent);
                    if (sym is Variable variable) {
                        // A number is passed as its value: ValueString is display text (recent times as clock text).
                        double value = ReturnExpr.Value;
                        variable.Expr.Definition = double.IsNegativeInfinity(value)
                            ? EncodeNCalcString(ReturnExpr.StringValue ?? string.Empty)
                            : double.IsNaN(value) ? string.Empty
                            : value.ToString("R", CultureInfo.InvariantCulture);
                        variable.Expr.Evaluate();
                        Logger.Info($"ReturnFunction: set '{resultVar}' = '{variable.Expr.ValueString}'");
                        return Task.CompletedTask;
                    }
                    throw new SequenceEntityFailedException($"Result Variable '{resultVar}' is not defined");
                }
            }
            throw new SequenceEntityFailedException("Return is not within a Call instruction");
        }

        public bool Validate() {
            var list = new List<string>();
            if (returnExpr != null) {
                if (!string.IsNullOrEmpty(returnExpr.Error)) {
                    returnExpr.Type = "String";
                    returnExpr.Evaluate();
                }
                NinaExpression.ValidateExpressions(list, returnExpr);
                ExpressionHelper.AddPowerupsConflictIssues(list, returnExpr);
            }
            Issues = list;
            return list.Count == 0;
        }

        public override string ToString() =>
            $"Category: {Category}, Item: {nameof(ReturnFunction)}, Result: {ReturnExpr.ValueString}";

        public override object Clone() {
            ReturnFunction clone = new ReturnFunction(this);
            clone.ReturnExpr = new NinaExpression(ReturnExpr, (ISequenceEntity)(object)clone, (Action<NinaExpression>)null);
            return clone;
        }

        /// <summary>Wraps a raw string value as a NCalc string literal, escaping backslashes and double-quotes.</summary>
        internal static string EncodeNCalcString(string value) =>
            '"' + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + '"';
    }
}
