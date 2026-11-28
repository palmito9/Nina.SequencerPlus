#if DEBUG
using System;
using System.Diagnostics;
using System.Linq;

namespace NINA.Plugin.SequencerPlus {

    // NINA 3.3 nightlies are built with DEBUG, so UserSymbol's Debug.WriteLine("SymbolDirty: ...")
    // and Debug.WriteLine("APC: ...") reach the VS Output window once per symbol (re)attach.
    // Installed only while a debugger is attached; never compiled into release builds.
    internal sealed class NinaDebugNoiseFilter : TraceListener {

        private static readonly string[] SuppressedPrefixes = { "SymbolDirty: ", "APC: " };

        private readonly TraceListener inner;

        internal NinaDebugNoiseFilter(TraceListener inner) : base(inner.Name) {
            this.inner = inner;
        }

        public static void Install() {
            if (!Debugger.IsAttached) return;
            // Accessing Trace.Listeners routes Debug.Write* through this collection.
            TraceListenerCollection listeners = Trace.Listeners;
            foreach (DefaultTraceListener listener in listeners.OfType<DefaultTraceListener>().ToList()) {
                listeners.Remove(listener);
                listeners.Add(new NinaDebugNoiseFilter(listener));
            }
        }

        internal static bool IsSuppressed(string message) {
            if (message == null) return false;
            foreach (string prefix in SuppressedPrefixes) {
                if (message.StartsWith(prefix, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        public override bool IsThreadSafe => inner.IsThreadSafe;

        public override void Write(string message) {
            if (!IsSuppressed(message)) inner.Write(message);
        }

        public override void WriteLine(string message) {
            if (!IsSuppressed(message)) inner.WriteLine(message);
        }

        public override void Fail(string message) => inner.Fail(message);

        public override void Fail(string message, string detailMessage) => inner.Fail(message, detailMessage);

        public override void Flush() => inner.Flush();

        public override void Close() => inner.Close();
    }
}
#endif
