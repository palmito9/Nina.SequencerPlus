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
    [ExportMetadata("Name", "Initialize Array")]
    [ExportMetadata("Description", "Creates or re-initializes an Array")]
    [ExportMetadata("Icon", "ArraySVG")]
    [ExportMetadata("Category", "Sequencer+ (Fun-ctions)")]
    [Export(typeof(ISequenceItem))]
    [JsonObject(MemberSerialization.OptIn)]
    [UsesExpressions]

    public partial class InitializeArray : SequenceItem, IValidatable {

        [ImportingConstructor]
        public InitializeArray() : base() {
            Name = Name;
            Icon = Icon;
        }
        public InitializeArray(InitializeArray copyMe) : base(copyMe) {
            if (copyMe != null) {
                CopyMetaData(copyMe);
                Name = copyMe.Name;
                Icon = copyMe.Icon;
            }
        }

        public static readonly String VALID_SYMBOL = "^[a-zA-Z][a-zA-Z0-9-+_]*$";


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
        public string Identifier {
            get { return null;  }
            set {
                ArrayNameExpression.Definition = value;
            }
        }
        public bool ShouldSerializeIdentifier() => false;

        public override string ToString() {
                return $"Initialize Array: {ArrayNameExpression.StringValue}";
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
                }
            }

            if (!Regex.IsMatch(ArrayNameExpression.Definition ?? string.Empty, VALID_SYMBOL)) {
                Expression.ValidateExpressions(i, ArrayNameExpression);
            }

            Issues = i;
            RaisePropertyChanged("Issues");
            return i.Count == 0;
        }

        public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            SequenceArrayStore.Shared.Initialize(ResolveName());
            return Task.CompletedTask;
        }

        private string ResolveName() {
            if (Regex.IsMatch(ArrayNameExpression.Definition ?? string.Empty, VALID_SYMBOL)) {
                return ArrayNameExpression.Definition;
            }
            ArrayNameExpression.Evaluate();
            return ArrayNameExpression.StringValue ?? ArrayNameExpression.ValueString;
        }
    }
}