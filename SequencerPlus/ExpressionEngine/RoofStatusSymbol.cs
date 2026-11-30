using NINA.Core.Utility;
using NINA.Sequencer.Logic;
using System;
using System.IO;
using System.Linq;

namespace NINA.Plugin.SequencerPlus {

    internal static class RoofStatusSymbol {

        internal const string Name = "RoofStatus";
        internal const int NotOpen = 0;
        internal const int Open = 1;
        internal const int CannotOpenOrRead = 2;

        private static readonly NINA.Sequencer.Logic.Symbol[] Constants = new NINA.Sequencer.Logic.Symbol[] {
            new NINA.Sequencer.Logic.Symbol("RoofNotOpen", NotOpen),
            new NINA.Sequencer.Logic.Symbol("RoofOpen", Open),
            new NINA.Sequencer.Logic.Symbol("RoofCannotOpenOrRead", CannotOpenOrRead)
        };

        internal static Func<string, string> ReadLastLine = file => File.ReadLines(file).Last();

        private static readonly object gate = new object();
        private static int lastValidStatus = -1;
        private static int invalidCount = 0;
        private static ISymbolProvider publishedTo;

        internal static void Refresh(ISymbolProvider provider, string file, string openString) {
            lock (gate) {
                if (provider == null || string.IsNullOrEmpty(file) || string.IsNullOrEmpty(openString)) {
                    Unpublish();
                    return;
                }
                int status;
                try {
                    status = ReadLastLine(file).ToLower().Contains(openString.ToLower()) ? Open : NotOpen;
                    lastValidStatus = status;
                    invalidCount = 0;
                } catch (Exception e) {
                    Logger.Warning("Roof status, error: " + e.Message);
                    if (++invalidCount > 4) {
                        Logger.Warning("Four consecutive roof status errors, reporting status 2");
                        status = CannotOpenOrRead;
                    } else {
                        Logger.Warning("Roof status error #" + invalidCount + ", reporting status " + lastValidStatus + " for now");
                        status = lastValidStatus;
                    }
                }
                if (publishedTo != null && !ReferenceEquals(publishedTo, provider)) {
                    Unpublish();
                }
                provider.AddOrUpdateSymbol(Name, status, Constants);
                publishedTo = provider;
            }
        }

        internal static void Unpublish() {
            lock (gate) {
                if (publishedTo == null) return;
                publishedTo.RemoveSymbol(Name);
                foreach (NINA.Sequencer.Logic.Symbol constant in Constants) {
                    publishedTo.RemoveSymbol(constant.Key);
                }
                publishedTo = null;
            }
        }
    }
}
