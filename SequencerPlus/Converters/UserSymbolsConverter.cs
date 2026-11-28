using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Linq;
using System.Windows.Data;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;

namespace NINA.Plugin.SequencerPlus {

    public class UserSymbolsConverter : IValueConverter {

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) {
            if (value is ISequenceContainer container
                && UserSymbol.SymbolCache.TryGetValue(container, out var cache)
                && cache is ConcurrentDictionary<string, UserSymbol> dict
                && dict.Count > 0) {
                var values = dict.Values
                    .Select(s => s.Identifier ?? "")
                    .OrderBy(s => s);
                return string.Join(", ", values);
            }
            return string.Empty;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) {
            throw new NotImplementedException();
        }
    }
}
