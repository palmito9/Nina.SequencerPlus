using System.Collections.Generic;

namespace NINA.Plugin.SequencerPlus {

    public class Array : Dictionary<object, object> {
        public static Dictionary<string, Array> Arrays { get; set; } = new Dictionary<string, Array>();
    }
}
