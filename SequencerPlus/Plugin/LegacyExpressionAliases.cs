using System.Collections.Generic;
using System.Text;

namespace NINA.Plugin.SequencerPlus {

    internal static class LegacyExpressionAliases {

        internal static string Rewrite(string source, IReadOnlyDictionary<string, string> aliases) {
            if (string.IsNullOrEmpty(source)) {
                return source;
            }

            var result = new StringBuilder(source.Length);
            for (var index = 0; index < source.Length;) {
                var current = source[index];
                if (current is '\'' or '"') {
                    index = AppendQuoted(source, index, result, aliases);
                    continue;
                }
                if (char.IsLetter(current) || current == '_') {
                    var start = index++;
                    while (index < source.Length && (char.IsLetterOrDigit(source[index]) || source[index] == '_')) {
                        index++;
                    }
                    var token = source.Substring(start, index - start);
                    result.Append(IsSymbol(source, start, index) && aliases.TryGetValue(token, out var replacement) ? replacement : token);
                    continue;
                }
                result.Append(current);
                index++;
            }
            return result.ToString();
        }

        private static bool IsSymbol(string source, int start, int end) {
            if (start > 0 && source[start - 1] == '.') {
                return false;
            }
            var next = end;
            while (next < source.Length && char.IsWhiteSpace(source[next])) {
                next++;
            }
            return next == source.Length || source[next] != '(';
        }

        private static int AppendQuoted(string source, int index, StringBuilder result, IReadOnlyDictionary<string, string> aliases) {
            var quote = source[index];
            result.Append(quote);
            index++;
            while (index < source.Length) {
                var current = source[index];
                if (current == '{') {
                    var close = source.IndexOf('}', index + 1);
                    if (close > index) {
                        var placeholder = source.Substring(index + 1, close - index - 1);
                        if (placeholder.IndexOf(quote) < 0 && placeholder.IndexOf('\\') < 0) {
                            result.Append('{').Append(Rewrite(placeholder, aliases)).Append('}');
                            index = close + 1;
                            continue;
                        }
                    }
                }
                result.Append(current);
                index++;
                if (current == '\\' && index < source.Length) {
                    result.Append(source[index]);
                    index++;
                } else if (current == quote) {
                    if (index < source.Length && source[index] == quote) {
                        result.Append(source[index]);
                        index++;
                    } else {
                        break;
                    }
                }
            }
            return index;
        }
    }
}
