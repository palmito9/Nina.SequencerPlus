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
using NINA.Sequencer.Logic;
using NINA.Plugin.SequencerPlus.Runtime;
using NINA.Sequencer.Generators;

namespace NINA.Plugin.SequencerPlus {
    [ExportMetadata("Name", "Put into Array")]
    [ExportMetadata("Description", "Puts a value into an Array at the specified index")]
    [ExportMetadata("Icon", "ArraySVG")]
    [ExportMetadata("Category", "Sequencer+ (Fun-ctions)")]
    [Export(typeof(ISequenceItem))]
    [JsonObject(MemberSerialization.OptIn)]
    [UsesExpressions]

    public partial class PutArray : SequenceItem, IValidatable {

        [ImportingConstructor]
        public PutArray() : base() {
            Name = Name;
            Icon = Icon;
            ValueExpression.Type = "Any";
        }

        public PutArray(PutArray copyMe) : base(copyMe) {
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
        public partial double Value { get; set; }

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
        [Obsolete("Use ValueExpression instead.")]
        public Expression VExpr {
            get => ValueExpression;
            set {
                ValueExpression.Definition = value?.Definition ?? string.Empty;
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
            return $"Put Array: {ArrayNameExpression.StringValue} at {IndexExpression.Value}, value {ValueExpression.Value}";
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

            Expression.ValidateExpressions(i, IndexExpression, ValueExpression);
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
            ValueExpression.Evaluate();

            object val = ValueExpression.StringValue ?? (object)ValueExpression.Value;
            try {
                SequenceArrayStore.Shared.Put(ResolveName(), checked((int)IndexExpression.Value), val);
            } catch (Exception ex) {
                throw new SequenceEntityFailedException(ex.Message);
            }
            return Task.CompletedTask;
        }

        private string ResolveName() {
            if (Regex.IsMatch(ArrayNameExpression.Definition ?? string.Empty, VALID_SYMBOL)) return ArrayNameExpression.Definition;
            return ArrayNameExpression.StringValue ?? ArrayNameExpression.ValueString;
        }
    }
}