using Newtonsoft.Json;
using NINA.Core.Model;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus {

    [ExportMetadata("Name", "For Each in Array")]
    [ExportMetadata("Description", "Iterates over the elements of an Array, executing the embedded instructions for each")]
    [ExportMetadata("Icon", "ArraySVG")]
    [ExportMetadata("Category", "Sequencer+ (Fun-ctions)")]
    [Export(typeof(ISequenceItem))]
    [Export(typeof(ISequenceContainer))]
    [JsonObject(MemberSerialization.OptIn)]
    public class ForEachInArray : ForEachList, IValidatable {

        public static readonly String VALID_SYMBOL = "^[a-zA-Z][a-zA-Z0-9-+_]*$";

        [ImportingConstructor]
        public ForEachInArray() : base() { }

        private ForEachInArray(ForEachInArray copyMe) : this() {
            CopyMetaData(copyMe);
            ValueVariable = copyMe.ValueVariable;
            IndexVariable = copyMe.IndexVariable;
            Identifier    = copyMe.Identifier;
        }

        private string indexVariable = "";
        [JsonProperty]
        public string IndexVariable {
            get => indexVariable;
            set { indexVariable = value; RaisePropertyChanged(); }
        }

        private string valueVariable = "";
        [JsonProperty]
        public string ValueVariable {
            get => valueVariable;
            set { valueVariable = value; RaisePropertyChanged(); }
        }

        private string _identifier = string.Empty;

        /// <summary>
        /// User-facing array name with optional `{expression}` placeholder substitution
        /// (resolved by ExpressionExpander at Execute time).  Replaces the v3 NameExpr.
        /// </summary>
        [JsonProperty]
        public string Identifier {
            get => _identifier;
            set { _identifier = value ?? string.Empty; RaisePropertyChanged(); }
        }

        public override object Clone() {
            ForEachInArray ic = new ForEachInArray(this);
            ic.Items = new ObservableCollection<ISequenceItem>(Items.Select(i => i.Clone() as ISequenceItem));
            foreach (var item in ic.Items) item.AttachNewParent(ic);
            AttachNewParent(Parent);
            if (ic.Conditions.Count == 0) ic.Add(new LoopCondition());
            return ic;
        }

        protected override bool ItemsAreValues => true;

        public new string ValidateArguments() {
            if (string.IsNullOrEmpty(IndexVariable)) return "There must be an index variable specified";
            if (string.IsNullOrEmpty(ValueVariable)) return "There must be a value variable specified";
            if (string.IsNullOrEmpty(Identifier))    return "A name for the Array must be specified";
            // Skip the alphanumeric check when the name contains a `{…}` placeholder.
            if (!IdentifierContainsPlaceholder(Identifier) && !Regex.IsMatch(Identifier, VALID_SYMBOL)) {
                return "The name of an Array must be alphanumeric";
            }
            return null;
        }

        public override string ToString() =>
            $"Category: {Category}, Item: {nameof(ForEachInArray)}, IndexVariable: {IndexVariable}, ValueVariable: {ValueVariable}, Array: {Identifier}";

        public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            string resolved = ExpressionExpander.Expand(Identifier, SymbolBroker ?? SequencerPlusPlugin.SymbolBroker, this);
            if (string.IsNullOrEmpty(resolved))
                throw new SequenceEntityFailedException("An Array must be specified and must have been initialized");
            if (!PluginGlobals.Arrays.TryGetValue(resolved, out PluginGlobals.Array a))
                throw new SequenceEntityFailedException("The Array specified does not exist");

            ETokens = new string[a.Count];
            int i = 0;
            foreach (var kvp in a) ETokens[i++] = Convert.ToString(kvp.Key, System.Globalization.CultureInfo.InvariantCulture) + ","
                                                  + Convert.ToString(kvp.Value, System.Globalization.CultureInfo.InvariantCulture);

            if (Conditions.Count > 0 && Conditions[0] is LoopCondition lp) {
                lp.Iterations = ETokens.Length;
            }

            Variable = IndexVariable + "," + ValueVariable;
            var sb = new StringBuilder();
            foreach (string e in ETokens) { sb.Append(e); sb.Append(';'); }
            ListExpression = sb.ToString();

            return base.Execute(progress, token);
        }

        public new bool Validate() {
            var i = new List<string>();
            if (!IsAttachedToRoot()) return true;
            string e = ValidateArguments();
            if (e != null) i.Add(e);
            Issues = i;
            RaisePropertyChanged("Issues");
            return i.Count == 0;
        }

        private static bool IdentifierContainsPlaceholder(string s) => s != null && s.Contains('{') && s.Contains('}');
    }
}
