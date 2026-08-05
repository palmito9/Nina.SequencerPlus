using Newtonsoft.Json;
using NINA.Core.Model;
using NINA.Sequencer.SequenceItem;
using System;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using NINA.Sequencer.Validations;
using System.Collections.Generic;
using System.Reflection;
using NINA.Core.Utility;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem.Expressions;
using NINA.Plugin.SequencerPlus.Runtime;
using NINA.Sequencer.Generators;

namespace NINA.Plugin.SequencerPlus {
    [ExportMetadata("Name", "Get from Array")]
    [ExportMetadata("Description", "Gets a value from an Array at the specified index into a Variable")]
    [ExportMetadata("Icon", "ArraySVG")]
    [ExportMetadata("Category", "Sequencer+ (Fun-ctions)")]
    [Export(typeof(ISequenceItem))]
    [JsonObject(MemberSerialization.OptIn)]
    [UsesExpressions]

    public partial class GetArray : SequenceItem, IValidatable {

        [ImportingConstructor]
        public GetArray() : base() {
            Name = Name;
            Icon = Icon;
        }

        public GetArray(GetArray copyMe) : base(copyMe) {
            if (copyMe != null) {
                CopyMetaData(copyMe);
                Name = copyMe.Name;
                Icon = copyMe.Icon;
            }
        }

        [IsExpression]
        public partial string ArrayName { get; set; }

        [IsExpression(Range = [0, ExpressionRange.NO_MAXIMUM])]
        public partial int Index { get; set; }

        [IsExpression]
        public partial string ResultVariable { get; set; }

        [JsonProperty]
        [Obsolete("Use ArrayNameExpression instead.")]
        public Expression NameExpr {
            get => ArrayNameExpression;
            set {
                ArrayNameExpression.Definition = value?.Definition ?? string.Empty;
                RaisePropertyChanged(nameof(NameExpr));
            }
        }
        public bool ShouldSerializeNameExpr() => false;

        [JsonProperty]
        [Obsolete("Use IndexExpression instead.")]
        public Expression IExpr {
            get => IndexExpression;
            set {
                IndexExpression.Definition = value?.Definition ?? string.Empty;
                RaisePropertyChanged(nameof(IExpr));
            }
        }
        public bool ShouldSerializeIExpr() => false;

        [JsonProperty]
        [Obsolete("Use ResultVariableExpression instead.")]
        public Expression VExpr {
            get => ResultVariableExpression;
            set {
                ResultVariableExpression.Definition = value?.Definition ?? string.Empty;
                RaisePropertyChanged(nameof(VExpr));
            }
        }
        public bool ShouldSerializeVExpr() => false;

        public static readonly String VALID_SYMBOL = "^[a-zA-Z][a-zA-Z0-9-+_]*$";

        [JsonProperty]
        public string Identifier {
            get { return null; }
            set {
                ArrayNameExpression.Definition = value;
            }
        }
        public bool ShouldSerializeIdentifier() => false;
        public override string ToString() {
            return $"Get Array: {ArrayNameExpression.StringValue} at {IndexExpression.Value}, into Variable {ResultVariableExpression.Definition}";
        }

        private IList<string> issues = new List<string>();
        public IList<string> Issues {
            get => issues;
            set {
                issues = value;
                RaisePropertyChanged();
            }
        }

        public bool Validate() {
            IList<string> i = new List<string>();

            if (ArrayNameExpression.StringValue != null) {
                if (ArrayNameExpression.StringValue.Length == 0) {
                    i.Add("A name for the Array must be specified");
                } else if (!Regex.IsMatch(ArrayNameExpression.StringValue, VALID_SYMBOL)) {
                    i.Add("The name of an Array must be alphanumeric");
                    //} else if (!Symbol.Arrays.ContainsKey(Identifier)) {
                    //    i.Add("The Array named '" + Identifier + "' has not been initialized");
                } else if (string.IsNullOrEmpty(IndexExpression.Definition)) {
                    i.Add("The Array index must be specified");
                }
            }

            Expression.ValidateExpressions(i, IndexExpression);
            if (!Regex.IsMatch(ArrayNameExpression.Definition ?? string.Empty, VALID_SYMBOL)) {
                Expression.ValidateExpressions(i, ArrayNameExpression);
            }

            Issues = i;
            RaisePropertyChanged("Issues");
            return i.Count == 0;
        }

        public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            ArrayNameExpression.Evaluate();
            IndexExpression.Evaluate();
            object value;
            try {
                value = SequenceArrayStore.Shared.Get(ResolveName(), checked((int)IndexExpression.Value));
            } catch (Exception ex) {
                throw new SequenceEntityFailedException(ex.Message);
            }

            string resultName = ResultVariableExpression.Definition;
            if (resultName == null || resultName.Length == 0) {
                throw new SequenceEntityFailedException("There must be a result Variable specified in order to use the Get from Array instruction");
            }
            UserSymbol sym = UserSymbol.FindSymbol(resultName, Parent);
            if (sym is Variable sv && sv.Executed) {
                sv.Expr.Definition = ExpressionLiteral.Format(value);
                sv.Expr.Evaluate();
                UserSymbol.SymbolDirty(sv);
                Logger.Info("Setting Variable " + sv + " to " + value);
            } else {
                throw new SequenceEntityFailedException("Result Variable is not defined or has not executed: " + ResultVariableExpression.Definition);
            }

            return Task.CompletedTask;
        }

        private string ResolveName() {
            if (Regex.IsMatch(ArrayNameExpression.Definition ?? string.Empty, VALID_SYMBOL)) return ArrayNameExpression.Definition;
            return ArrayNameExpression.StringValue ?? ArrayNameExpression.ValueString;
        }
    }
}