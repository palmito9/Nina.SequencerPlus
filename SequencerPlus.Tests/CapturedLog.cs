using Serilog;
using Serilog.Core;
using Serilog.Events;
using System.Runtime.CompilerServices;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Collects what NINA's Logger writes (it logs through Serilog's static logger) while it is in use. The upgrader catches
    // its own exceptions and only logs them, so a test has to read the log to see one.
    internal sealed class CapturedLog : ILogEventSink, IDisposable {
        private readonly ILogger previous;
        private readonly List<LogEvent> events = new List<LogEvent>();

        public CapturedLog() {
            // NINA's Logger installs its own Serilog logger the first time it is used; make that happen first.
            RuntimeHelpers.RunClassConstructor(typeof(NINA.Core.Utility.Logger).TypeHandle);
            previous = Log.Logger;
            Log.Logger = new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(this).CreateLogger();
        }

        public void Emit(LogEvent logEvent) {
            lock (events) {
                events.Add(logEvent);
            }
        }

        public IReadOnlyList<string> Errors {
            get {
                lock (events) {
                    return events.Where(e => e.Level >= LogEventLevel.Error)
                        .Select(e => e.RenderMessage() + (e.Exception == null ? "" : " | " + e.Exception.GetType().Name + ": " + e.Exception.Message))
                        .ToList();
                }
            }
        }

        public IReadOnlyList<string> Warnings {
            get {
                lock (events) {
                    return events.Where(e => e.Level == LogEventLevel.Warning).Select(e => e.RenderMessage()).ToList();
                }
            }
        }

        public IReadOnlyList<string> Infos {
            get {
                lock (events) {
                    return events.Where(e => e.Level == LogEventLevel.Information).Select(e => e.RenderMessage()).ToList();
                }
            }
        }

        public void Dispose() {
            Log.Logger = previous;
        }
    }
}
