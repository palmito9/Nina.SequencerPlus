using NINA.Core.Utility;
using System.Collections.Generic;

namespace NINA.Plugin.SequencerPlus {

    /// <summary>
    /// Plugin-local state that has no equivalent in NINA's native symbol
    /// engine — small key/value stores and a couple of static globals that
    /// used to live on the abstract v3 Symbol class.
    /// </summary>
    public static class PluginGlobals {

        // ─────────────────────────────────────────────────────────────
        // Plugin-managed Arrays (used by Initialize / ForEachIn / Put /
        // Get Array instructions).  NINA has no Array primitive, so this
        // is a plugin-internal Dictionary&lt;string, Array&gt;.
        // ─────────────────────────────────────────────────────────────

        public class Array : Dictionary<object, object> { }

        public static Dictionary<string, Array> Arrays { get; } = new Dictionary<string, Array>();

        // An index is a number, truncated toward zero, or a string used as written (documentation §10, as v3).
        internal static string ArrayKey(double index, string text) =>
            double.IsNegativeInfinity(index) && text != null ? text : ((int)index).ToString();

        // ─────────────────────────────────────────────────────────────
        // Exit code of the last External Script + run.
        // ─────────────────────────────────────────────────────────────

        public static int LastExitCode { get; set; } = 0;

        // ─────────────────────────────────────────────────────────────
        // LogOnce — write a Logger.Info message at most once per message
        // string.  Used by the safety subsystem to avoid log spam.
        // ─────────────────────────────────────────────────────────────

        private static readonly HashSet<string> LoggedOnce = new HashSet<string>();
        private static readonly object LoggedOnceLock = new object();

        public static void LogOnce(string message) {
            if (message == null) return;
            lock (LoggedOnceLock) {
                if (LoggedOnce.Contains(message)) return;
                LoggedOnce.Add(message);
            }
            Logger.Info(message);
        }

        public static void ClearLogOnce() {
            lock (LoggedOnceLock) {
                LoggedOnce.Clear();
            }
        }
    }
}
