using Newtonsoft.Json;
using NINA.Core.Model;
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

    [ExportMetadata("Name", "Initialize Array")]
    [ExportMetadata("Description", "Creates or re-initializes an Array")]
    [ExportMetadata("Icon", "ArraySVG")]
    [ExportMetadata("Category", "Sequencer+ (Fun-ctions)")]
    [Export(typeof(ISequenceItem))]
    [JsonObject(MemberSerialization.OptIn)]
    public class InitializeArray : SequenceItem, IValidatable {

        public static readonly String VALID_SYMBOL = "^[a-zA-Z][a-zA-Z0-9-+_]*$";

        [ImportingConstructor]
        public InitializeArray() { }

        private InitializeArray(InitializeArray copyMe) : this() {
            CopyMetaData(copyMe);
            Identifier = copyMe.Identifier;
        }

        public override object Clone() => new InitializeArray(this);

        private string _identifier = string.Empty;

        /// <summary>
        /// User-facing array name.  Supports `{expression}` placeholder substitution
        /// at Execute time via ExpressionExpander.  Replaces the v3 NameExpr.
        /// </summary>
        [JsonProperty]
        public string Identifier {
            get => _identifier;
            set {
                _identifier = value ?? string.Empty;
                RaisePropertyChanged();
            }
        }

        public override string ToString() => $"Initialize Array: {Identifier}";

        private IList<string> issues = new List<string>();
        public IList<string> Issues {
            get => issues;
            set { issues = value; RaisePropertyChanged(); }
        }

        public bool Validate() {
            var i = new List<string>();
            if (string.IsNullOrEmpty(Identifier)) {
                i.Add("A name for the Array must be specified");
            } else if (!IdentifierContainsPlaceholder(Identifier) && !Regex.IsMatch(Identifier, VALID_SYMBOL)) {
                // Skip the alphanumeric check when the name contains a `{...}`
                // placeholder — it will be resolved at runtime.
                i.Add("The name of an Array must be alphanumeric");
            }
            Issues = i;
            RaisePropertyChanged(nameof(Issues));
            return i.Count == 0;
        }

        public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            string resolved = ExpressionExpander.Expand(Identifier, SymbolBroker ?? SequencerPlusPlugin.SymbolBroker, this);
            if (PluginGlobals.Arrays.TryGetValue(resolved, out PluginGlobals.Array arr)) {
                arr.Clear();
            } else {
                PluginGlobals.Arrays.TryAdd(resolved, new PluginGlobals.Array());
            }
            return Task.CompletedTask;
        }

        private static bool IdentifierContainsPlaceholder(string s) => s != null && s.Contains('{') && s.Contains('}');
    }
}
