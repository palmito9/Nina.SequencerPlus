using Newtonsoft.Json;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer.Generators;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus {
    [ExportMetadata("Name", "Get from Array")]
    [ExportMetadata("Description", "Gets a value from an Array at the specified index into a Variable")]
    [ExportMetadata("Icon", "ArraySVG")]
    [ExportMetadata("Category", "Sequencer+ (Fun-ctions)")]
    [Export(typeof(ISequenceItem))]
    [JsonObject(MemberSerialization.OptIn)]
    [UsesExpressions]
    public partial class GetArray : SequenceItem, IValidatable {

        public static readonly String VALID_SYMBOL = "^[a-zA-Z][a-zA-Z0-9-+_]*$";

        [ImportingConstructor]
        public GetArray() : base() { }

        public GetArray(GetArray copyMe) : this() {
            if (copyMe != null) {
                CopyMetaData(copyMe);
                Identifier = copyMe.Identifier;
                // IndexExpression copy handled by the generator-emitted Clone().
                ResultVariable = copyMe.ResultVariable;
            }
        }

        private string _identifier = string.Empty;
        [JsonProperty]
        public string Identifier {
            get => _identifier;
            set { _identifier = value ?? string.Empty; RaisePropertyChanged(); }
        }

        [IsExpression(Default = 0)]
        public partial double Index { get; set; }

        private string _resultVariable = string.Empty;
        /// <summary>
        /// Name of the variable that will receive the retrieved value.
        /// This is a variable identifier, not an expression.
        /// </summary>
        [JsonProperty]
        public string ResultVariable {
            get => _resultVariable;
            set { _resultVariable = value ?? string.Empty; RaisePropertyChanged(); }
        }

        public override string ToString() =>
            $"Get Array: {Identifier} at {Index}, into Variable {ResultVariable}";

        public IList<string> Issues { get; set; } = new List<string>();

        public bool Validate() {
            var i = new List<string>();

            if (string.IsNullOrEmpty(Identifier)) {
                i.Add("A name for the Array must be specified");
            } else if (!IdentifierContainsPlaceholder(Identifier) && !Regex.IsMatch(Identifier, VALID_SYMBOL)) {
                i.Add("The name of an Array must be alphanumeric");
            }
            if (string.IsNullOrEmpty(ResultVariable)) {
                i.Add("A result Variable must be specified");
            } else if (NINA.Sequencer.Logic.UserSymbol.FindSymbol(ResultVariable, Parent) is NINA.Sequencer.SequenceItem.Expressions.Constant) {
                i.Add(ConstantResultIssue(ResultVariable));
            }

            Expression.ValidateExpressions(i, IndexExpression);
            ExpressionHelper.AddPowerupsConflictIssues(i, IndexExpression);

            Issues = i;
            RaisePropertyChanged("Issues");
            return i.Count == 0;
        }

        public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            string resolved = ExpressionExpander.Expand(Identifier, SymbolBroker ?? SequencerPlusPlugin.SymbolBroker, this);
            if (string.IsNullOrEmpty(resolved))
                throw new SequenceEntityFailedException("An Array must be specified");
            if (!PluginGlobals.Arrays.TryGetValue(resolved, out PluginGlobals.Array arr))
                throw new SequenceEntityFailedException("The Array named '" + resolved + "' has not been initialized");

            string key = PluginGlobals.ArrayKey(Index, IndexExpression.StringValue);
            if (!arr.TryGetValue(key, out object value)) {
                Logger.Warning("There is no value at index " + key + " in Array " + resolved + "; returning -1");
                value = -1;
            }

            if (string.IsNullOrEmpty(ResultVariable))
                throw new SequenceEntityFailedException("There must be a result Variable specified in order to use the Get from Array instruction");

            NINA.Sequencer.Logic.UserSymbol sym = NINA.Sequencer.Logic.UserSymbol.FindSymbol(ResultVariable, Parent);
            if (sym is NINA.Sequencer.SequenceItem.Expressions.Constant)
                throw new SequenceEntityFailedException(ConstantResultIssue(ResultVariable));
            if (sym is NINA.Sequencer.SequenceItem.Expressions.Variable && sym.Expr != null) {
                if (value is string vs) value = ReturnFunction.EncodeNCalcString(vs);
                sym.Expr.Definition = Convert.ToString(value, CultureInfo.InvariantCulture);
                Logger.Info("Setting Variable " + sym.Identifier + " to " + sym.Expr.Definition);
            } else {
                throw new SequenceEntityFailedException("Result Variable is not defined: " + ResultVariable);
            }

            return Task.CompletedTask;
        }

        private static string ConstantResultIssue(string name) => "'" + name + "' is a Constant; Get from Array can only write into a Variable";

        private static bool IdentifierContainsPlaceholder(string s) => s != null && s.Contains('{') && s.Contains('}');
    }
}
