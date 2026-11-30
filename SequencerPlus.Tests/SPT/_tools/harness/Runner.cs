using NINA.Core.Model;
using NINA.Sequencer.Container;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SPTestHarness {

    public static class Runner {

        public static async Task<int> Run(string[] args) {
            var file = Program.GetArg(args, "--file");
            var timeoutSec = int.Parse(Program.GetArg(args, "--timeout") ?? "300");
            if (file == null || !File.Exists(file)) {
                Console.WriteLine("[run] --file missing or not found: " + file);
                return 2;
            }
            var container = Env.LoadFile(file);
            if (container is not ISequenceRootContainer root) {
                Console.WriteLine("[run] file is not a sequence root container: " + container?.GetType().FullName);
                return 2;
            }
            var sequencer = new NINA.Sequencer.Sequencer(root);
            HarnessNavigation.S2VM.Sequencer = sequencer;
            var settle = int.Parse(Program.GetArg(args, "--settle") ?? "3");
            await Task.Delay(TimeSpan.FromSeconds(settle));
            foreach (var r in Walker.All(root)) {
                if (r.Entity is NINA.Sequencer.Validations.IValidatable v) {
                    try { v.Validate(); } catch { }
                }
            }
            await Task.Delay(500);
            HarnessNavigation.S2VM.IsRunning = true;
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSec));
            var progress = new Progress<ApplicationStatus>(_ => { });
            var sw = Stopwatch.StartNew();
            Console.WriteLine($"[run] starting {Path.GetFileName(file)} (timeout {timeoutSec}s)");
            bool timedOut = false;
            try {
                var runTask = sequencer.Start(progress, cts.Token, true);
                var finished = await Task.WhenAny(runTask, Task.Delay(TimeSpan.FromSeconds(timeoutSec + 30)));
                if (finished != runTask) {
                    timedOut = true;
                    Console.WriteLine("[run] HARD TIMEOUT - sequence did not stop after cancellation");
                } else {
                    await runTask;
                }
            } catch (Exception ex) {
                Console.WriteLine("[run] exception: " + ex);
            }
            HarnessNavigation.S2VM.IsRunning = false;
            if (cts.IsCancellationRequested) timedOut = true;
            Console.WriteLine($"[run] finished in {sw.Elapsed.TotalSeconds:F1}s timedOut={timedOut}");
            await Task.Delay(1500);
            Serilog.Log.CloseAndFlush();
            var logDir = Path.Combine(Env.AppDataDir, "Logs");
            var newest = Directory.GetFiles(logDir, "*.log").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            Console.WriteLine("[run] harness NINA log: " + newest);
            return timedOut ? 3 : 0;
        }
    }
}
