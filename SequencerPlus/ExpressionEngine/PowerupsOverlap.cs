using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Sequencer.Container;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace NINA.Plugin.SequencerPlus {

    internal static class PowerupsOverlap {

        internal static readonly string[] SharedFunctions = { "array_length", "array_sum", "array_average", "string_concat", "format" };
        internal static readonly string[] SharedValues = { "RoofStatus", "RoofOpen", "RoofNotOpen", "RoofCannotOpenOrRead" };
        // Everything both plugins define, in the order the warnings name them.
        internal static readonly string[] SharedNames = SharedFunctions.Concat(SharedValues).ToArray();

        private static readonly Regex Placeholder = new Regex(@"\{([^{}]*)\}", RegexOptions.Compiled);

        internal static Func<bool> PowerupsInstalled =
            () => SequencerPlusPlugin.SymbolBroker?.IsProviderRegistered(ExpressionHelper.PowerupsProviderName) == true;

        internal static Action<string> Warn = message => {
            Logger.Warning("Sequencer+: " + message);
            Notification.ShowWarning(message);
        };

        private static readonly object gate = new object();
        private static readonly object Warned = new object();
        private static bool startupWarned;
        private static ConditionalWeakTable<object, object> warnedSequences = new ConditionalWeakTable<object, object>();

        internal static void Check(ISequenceRootContainer sequence) {
            if (!PowerupsInstalled()) return;
            lock (gate) {
                WarnSharedNamesOnce();
                if (sequence == null || warnedSequences.TryGetValue(sequence, out _)) return;
                IList<string> used = FindPlainCalls(new object[] { sequence });
                if (used.Count == 0) return;
                warnedSequences.AddOrUpdate(sequence, Warned);
                string which = string.IsNullOrWhiteSpace(sequence.Name) ? "The open sequence" : $"The sequence '{sequence.Name}'";
                Warn($"{which} uses {Names(used)}. Sequencer Powerups defines {(used.Count == 1 ? "it" : "them")} too, so while both plugins are installed {(used.Count == 1 ? "it works" : "they work")} only written with the SequencerPlus. prefix, as in SequencerPlus.{used[0]}. {Advice(used.Count)}");
            }
        }

        // The warning that names everything both plugins define, once per session: at start-up, or when the upgrader first
        // writes a roof name with the prefix.
        internal static void WarnSharedNamesOnce() {
            lock (gate) {
                if (startupWarned) return;
                startupWarned = true;
                Warn($"Sequencer Powerups is installed next to Sequencer+. Both define {Names(SharedNames)}, so while both are installed these work only written with the SequencerPlus. prefix, as in SequencerPlus.array_length('MyArray') or SequencerPlus.RoofStatus. {Advice(SharedNames.Length)}");
            }
        }

        internal static IList<string> FindPlainCalls(IEnumerable<object> roots) {
            var found = new HashSet<string>(StringComparer.Ordinal);
            EnvironmentSymbols.VisitTexts(roots, (text, isExpression) => {
                if (string.IsNullOrEmpty(text)) return;
                if (isExpression) {
                    found.UnionWith(ExpressionHelper.FindPowerupsSharedFunctions(text));
                    return;
                }
                if (text.IndexOf('{') < 0) return;
                foreach (Match placeholder in Placeholder.Matches(text)) {
                    found.UnionWith(ExpressionHelper.FindPowerupsSharedFunctions(placeholder.Groups[1].Value));
                }
            });
            return SharedNames.Where(found.Contains).ToList();
        }

        internal static void Reset() {
            lock (gate) {
                startupWarned = false;
                warnedSequences = new ConditionalWeakTable<object, object>();
            }
        }

        private static string Advice(int count) =>
            $"To use {(count == 1 ? "it" : "them")} as written, uninstall Sequencer Powerups in NINA's plugin manager, or move its folder out of %LOCALAPPDATA%\\NINA\\Plugins\\3.0.0.";

        private static string Names(IList<string> names) =>
            names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1];
    }
}
