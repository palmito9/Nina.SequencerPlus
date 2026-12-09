using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace NINA.Plugin.SequencerPlus {

    public class ExpressionHelper {

        public const string PowerupsProviderName = "Powerups";

        // Functions Sequencer Powerups registers under the same names.  With both plugins loaded NINA
        // cannot pick one for an unqualified call, so the expression fails to resolve.
        private static readonly Regex PowerupsSharedFunctions =
            new Regex(@"(?<![\w.])(array_length|array_sum|array_average|string_concat|format)\s*\(", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Values Sequencer Powerups publishes under the same names: the roof status and its constants.
        private static readonly Regex PowerupsSharedValues =
            new Regex(@"(?<![\w.])(RoofStatus|RoofNotOpen|RoofOpen|RoofCannotOpenOrRead)(?![\w(])", RegexOptions.Compiled);

        public static Expression Expr(string definition, ISequenceContainer parent, ISymbolBroker broker, int? def) {
            Expression val = new Expression(definition, (ISequenceEntity)(object)parent);
            if (def.HasValue) {
                val.Default = def.Value;
            }
            val.SymbolBroker = broker;
            val.Evaluate();
            return val;
        }

        public static void AddPowerupsConflictIssues(IList<string> issues, params Expression[] expressions) {
            if (!PowerupsOverlap.PowerupsInstalled()) return;
            foreach (var expression in expressions) {
                foreach (string function in FindPowerupsSharedFunctions(expression?.Definition)) {
                    string issue = PowerupsConflictIssue(function);
                    if (!issues.Contains(issue)) issues.Add(issue);
                }
            }
        }

        internal static string PowerupsConflictIssue(string function) =>
            $"{function} is also defined by Sequencer Powerups: while both plugins are installed it works only written as SequencerPlus.{function}. To use it as written, uninstall Sequencer Powerups.";

        internal static IEnumerable<string> FindPowerupsSharedFunctions(string definition) {
            var found = new List<string>();
            if (string.IsNullOrEmpty(definition)) return found;
            foreach (Match match in PowerupsSharedFunctions.Matches(definition)) {
                string function = match.Groups[1].Value.ToLowerInvariant();
                if (!found.Contains(function)) found.Add(function);
            }
            foreach (Match match in PowerupsSharedValues.Matches(definition)) {
                string value = match.Groups[1].Value;
                if (!found.Contains(value)) found.Add(value);
            }
            return found;
        }
    }
}
