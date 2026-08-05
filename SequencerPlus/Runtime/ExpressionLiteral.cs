using System;
using System.Globalization;

namespace NINA.Plugin.SequencerPlus.Runtime {
    internal static class ExpressionLiteral {
        public static string Format(object value) => value is string text
            ? Quote(text)
            : Convert.ToString(value, CultureInfo.InvariantCulture);

        public static string Quote(string value) => "\"" + value
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"") + "\"";
    }
}