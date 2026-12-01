using Newtonsoft.Json;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;

namespace NINA.Plugin.SequencerPlus {

    [JsonObject(MemberSerialization.OptIn)]
    public class ExpressionArg : BaseINPC {

        private Expression expression;
        private string label;

        [JsonProperty]
        public Expression Expression {
            get => expression;
            set {
                if (!ReferenceEquals(expression, value)) expression?.ReleaseConsumers();
                expression = value;
                RaisePropertyChanged();
            }
        }

        [JsonProperty]
        public string Label {
            get => label;
            set { label = value; RaisePropertyChanged(); }
        }

        public ExpressionArg() {
            Label = string.Empty;
            Expression = new Expression();
        }

        public ExpressionArg(string label, ISequenceContainer context) {
            Label = label;
            var expr = new Expression((string)null, (ISequenceEntity)(object)context);
            expr.Default = 0;
            expr.Type = "Double";
            expr.SymbolBroker = SequencerPlusPlugin.SymbolBroker;
            Expression = expr;
        }
    }
}
