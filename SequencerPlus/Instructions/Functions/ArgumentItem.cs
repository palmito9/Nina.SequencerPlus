using Newtonsoft.Json;
using NINA.Core.Utility;

namespace NINA.Plugin.SequencerPlus {

    [JsonObject(MemberSerialization.OptIn)]
    public class ArgumentItem : BaseINPC {

        private string name;

        [JsonProperty]
        public string Name {
            get => name;
            set {
                name = value;
                RaisePropertyChanged();
            }
        }

        public ArgumentItem(string name) {
            Name = name;
        }
    }
}
