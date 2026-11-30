using Newtonsoft.Json;
using NINA.Core.Model;
using NINA.Sequencer.Generators;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus {
    [ExportMetadata("Name", "Put into Array")]
    [ExportMetadata("Description", "Puts a value into an Array at the specified index")]
    [ExportMetadata("Icon", "ArraySVG")]
    [ExportMetadata("Category", "Sequencer+ (Fun-ctions)")]
    [Export(typeof(ISequenceItem))]
    [JsonObject(MemberSerialization.OptIn)]
    [UsesExpressions]
    public partial class PutArray : SequenceItem, IValidatable {

        public static readonly String VALID_SYMBOL = "^[a-zA-Z][a-zA-Z0-9-+_]*$";

        [ImportingConstructor]
        public PutArray() : base() { }

        public PutArray(PutArray copyMe) : this() {
            if (copyMe != null) {
                CopyMetaData(copyMe);
                Identifier = copyMe.Identifier;
                // Index/Value Expression copies handled by the generator-emitted Clone().
            }
        }

        private string _identifier = string.Empty;
        /// <summary>
        /// User-facing array name with optional `{expression}` placeholder substitution
        /// (resolved by ExpressionExpander at Execute time).
        /// </summary>
        [JsonProperty]
        public string Identifier {
            get => _identifier;
            set { _identifier = value ?? string.Empty; RaisePropertyChanged(); }
        }

        [IsExpression(Default = 0)]
        public partial double Index { get; set; }

        [IsExpression(Default = 0)]
        public partial double Value { get; set; }

        public override string ToString() =>
            $"Put Array: {Identifier} at {Index}, value {Value}";

        public IList<string> Issues { get; set; } = new List<string>();

        public bool Validate() {
            var i = new List<string>();

            if (string.IsNullOrEmpty(Identifier)) {
                i.Add("A name for the Array must be specified");
            } else if (!IdentifierContainsPlaceholder(Identifier) && !Regex.IsMatch(Identifier, VALID_SYMBOL)) {
                i.Add("The name of an Array must be alphanumeric");
            }

            Expression.ValidateExpressions(i, IndexExpression, ValueExpression);
            ExpressionHelper.AddPowerupsConflictIssues(i, IndexExpression, ValueExpression);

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
            double number = Value;
            object element = double.IsNegativeInfinity(number) && ValueExpression.StringValue != null ? ValueExpression.StringValue : number;
            try {
                arr[key] = element;
            } catch (Exception ex) {
                throw new SequenceEntityFailedException(ex.Message);
            }
            return Task.CompletedTask;
        }

        private static bool IdentifierContainsPlaceholder(string s) => s != null && s.Contains('{') && s.Contains('}');
    }
}
