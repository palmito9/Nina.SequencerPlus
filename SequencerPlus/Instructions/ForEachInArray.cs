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
using System.Text;
using NINA.Sequencer.Logic;
using NINA.Plugin.SequencerPlus.Runtime;
using System.Globalization;
using NINA.Sequencer.Generators;

namespace NINA.Plugin.SequencerPlus {
    [ExportMetadata("Name", "For Each in Array")]
    [ExportMetadata("Description", "Iterates over the elements of an Array, executing the embedded instructions for each")]
    [ExportMetadata("Icon", "ArraySVG")]
    [ExportMetadata("Category", "Sequencer+ (Fun-ctions)")]
    [Export(typeof(ISequenceItem))]
    [Export(typeof(ISequenceContainer))]
    [JsonObject(MemberSerialization.OptIn)]
    [UsesExpressions]

    public partial class ForEachInArray : ForEachList, IValidatable {

        [ImportingConstructor]
        public ForEachInArray() : base() {
        }

        public ForEachInArray(ForEachInArray copyMe) : this() {
            if (copyMe != null) {
                CopyMetaData(copyMe);
                ValueVariable = copyMe.ValueVariable;
                IndexVariable = copyMe.IndexVariable;
                Items = new ObservableCollection<ISequenceItem>(copyMe.Items.Select(item => item.Clone() as ISequenceItem));
                foreach (var item in Items) {
                    item.AttachNewParent(this);
                }
                if (Conditions.Count == 0) {
                    Add(new LoopCondition());
                }
            }
        }

        private string indexVariable = "";

        [JsonProperty]
        public string IndexVariable {
            get => indexVariable;
            set {
                indexVariable = value;
                RaisePropertyChanged();
            }
        }

        private string valueVariable = "";

        [JsonProperty]
        public string ValueVariable {
            get => valueVariable;
            set {
                valueVariable = value;
                RaisePropertyChanged();
            }
        }


        [IsExpression]
        public partial string ArrayName { get; set; }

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
        public string Array {
            get { return null; }
            set {
                ArrayNameExpression.Definition = value;
            }
        }
        public bool ShouldSerializeArray() => false;

        public static readonly String VALID_SYMBOL = "^[a-zA-Z][a-zA-Z0-9-+_]*$";

        public new string ValidateArguments () {

            if (IndexVariable == null || IndexVariable.Length == 0) {
                return "There must be an index variable specified";
            }
            if (ValueVariable == null || ValueVariable.Length == 0) {
                return "There must be a value variable specified";
            }

            if (ArrayNameExpression.StringValue != null) {
                if (ArrayNameExpression.StringValue.Length == 0) {
                    return "A name for the Array must be specified";
                } else if (!Regex.IsMatch(ArrayNameExpression.StringValue, VALID_SYMBOL)) {
                    return "The name of an Array must be alphanumeric";
                 }
            }

            return null;
        }

        public override string ToString() {
            return $"Category: {Category}, Item: {nameof(ForEachInArray)}, IndexVariable: {IndexVariable}, ValueVariable: {ValueVariable}, Array: {ArrayNameExpression.Definition}";
        }

        public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            ArrayNameExpression.Evaluate();
            IReadOnlyList<object> values;
            try {
                values = SequenceArrayStore.Shared.Snapshot(ResolveName());
            } catch (Exception ex) {
                throw new SequenceEntityFailedException(ex.Message);
            }

            ETokens = new string[values.Count];
            int i = 0;
            foreach (var value in values) {
                string definition = ExpressionLiteral.Format(value);
                ETokens[i] = i.ToString(CultureInfo.InvariantCulture) + "," + definition;
                i++;
            }

            if (Conditions.Count > 0) {
                LoopCondition lp = Conditions[0] as LoopCondition;
                if (lp != null) {
                    lp.Iterations = ETokens.Length;
                }
            }

            Variable = IndexVariable + "," + ValueVariable;
            StringBuilder sb = new StringBuilder();
            foreach (string e in ETokens) {
                sb.Append(e);
                sb.Append(";");
            }
            ListExpression = sb.ToString();

            return base.Execute(progress, token);
        }

        public new bool Validate() {

            var i = new List<string>();
            if (!IsAttachedToRoot()) return true;

            string e = ValidateArguments();
            if (e != null) {
                i.Add(e);
            }

            if (!Regex.IsMatch(ArrayNameExpression.Definition ?? string.Empty, VALID_SYMBOL)) {
                Expression.ValidateExpressions(i, ArrayNameExpression);
            }

            Issues = i;
            RaisePropertyChanged("Issues");
            return i.Count == 0;
        }

        private string ResolveName() {
            if (Regex.IsMatch(ArrayNameExpression.Definition ?? string.Empty, VALID_SYMBOL)) return ArrayNameExpression.Definition;
            return ArrayNameExpression.StringValue ?? ArrayNameExpression.ValueString;
        }
    }
}