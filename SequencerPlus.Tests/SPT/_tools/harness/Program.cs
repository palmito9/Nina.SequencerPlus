using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;

namespace SPTestHarness {

    public static class Program {
        private static int exitCode = 0;

        [STAThread]
        public static int Main(string[] args) {
#if NINA1037
            System.Runtime.Loader.AssemblyLoadContext.Default.Resolving += (ctx, name) => {
                var p = Path.Combine(AppContext.BaseDirectory, name.Name + ".dll");
                return File.Exists(p) ? ctx.LoadFromAssemblyPath(p) : null;
            };
#endif
            return Main2(args);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int Main2(string[] args) {
            var appData = GetArg(args, "--appdata") ?? Path.Combine(AppContext.BaseDirectory, "ninaappdata");
            Env.RedirectAppData(appData);
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            System.Threading.Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (var dict in new[] { "SVGDictionary", "Brushes", "Converters" }) {
                try {
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"/NINA.WPF.Base;component/Resources/StaticResources/{dict}.xaml", UriKind.Relative) });
                } catch (Exception ex) {
                    Console.WriteLine($"[harness] could not merge {dict}: {ex.GetBaseException().Message}");
                }
            }
            var seenUiErrors = new System.Collections.Generic.HashSet<string>();
            app.DispatcherUnhandledException += (s, e) => {
                var msg = e.Exception.GetType().Name + ": " + (e.Exception.InnerException?.Message ?? e.Exception.Message);
                if (seenUiErrors.Add(msg)) Console.WriteLine("[harness-ui-exception] " + msg);
                e.Handled = true;
            };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) => {
                Console.WriteLine("[harness-unobserved-task] " + e.Exception?.GetBaseException().Message);
                e.SetObserved();
            };
            app.Startup += async (s, e) => {
                try {
                    exitCode = await RunAsync(args);
                } catch (Exception ex) {
                    Console.WriteLine("[fatal] " + ex);
                    exitCode = 1;
                } finally {
                    Console.Out.Flush();
                    app.Shutdown(exitCode);
                }
            };
            app.Run();
            return exitCode;
        }

        public static string GetArg(string[] args, string name) {
            for (int i = 0; i < args.Length - 1; i++) {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            }
            return null;
        }

        public static bool HasFlag(string[] args, string name) => args.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static async Task<int> RunAsync(string[] args) {
            if (args.Length == 0) {
                Console.WriteLine("usage: SPTestHarness <inventory|gen|verify|run> [options]");
                return 2;
            }
            var templates = GetArg(args, "--templates") ?? Path.Combine(Env.AppDataDir, "Templates");
            var sequences = GetArg(args, "--sequences") ?? Path.Combine(Env.AppDataDir, "Sequences");
            Env.Init(templates, sequences);
            if (args[0] == "run" || args[0] == "verify") {
                await Env.StartTemplateController();
            }
            foreach (var l in Env.InitLog) Console.WriteLine("[init] " + l);
            foreach (var f in Env.Factory.Failures) Console.WriteLine("[factory-failure] " + f);
            switch (args[0].ToLowerInvariant()) {
                case "inventory":
                    return Inventory.Run(GetArg(args, "--out") ?? Path.Combine(Env.AppDataDir, "inventory"));
                case "verify":
                    return VerifyCommand.Run(args);
                case "run":
                    return await Runner.Run(args);
                case "gen":
                    return GenCommand.Run(args);
                case "coverage":
                    return CoverageCommand.Run(args);
                default:
                    Console.WriteLine("unknown command " + args[0]);
                    await Task.CompletedTask;
                    return 2;
            }
        }
    }

    public static class Inventory {
        public static int Run(string outDir) {
            Directory.CreateDirectory(outDir);
            var protoDir = Path.Combine(outDir, "protos");
            Directory.CreateDirectory(protoDir);
            var sb = new StringBuilder();
            sb.AppendLine("assembly\tcontract\ttype\tname\tcategory");
            foreach (var e in Env.Factory.Exports.OrderBy(x => x.Assembly).ThenBy(x => x.Type.FullName).ThenBy(x => x.Contract.Name)) {
                e.Metadata.TryGetValue("Name", out var n);
                e.Metadata.TryGetValue("Category", out var c);
                sb.AppendLine($"{e.Assembly}\t{e.Contract.Name}\t{e.Type.FullName}\t{n}\t{c}");
            }
            File.WriteAllText(Path.Combine(outDir, "exports.tsv"), sb.ToString());

            var errors = new List<string>();
            foreach (var t in Env.Factory.Exports.Select(x => x.Type).Distinct().OrderBy(x => x.FullName)) {
                if (!typeof(NINA.Sequencer.ISequenceEntity).IsAssignableFrom(t)) continue;
                try {
                    var proto = Build.Create(t);
                    var root = new SequentialContainer { Name = "inventory" };
                    Build.Attach(root, proto);
                    var json = Env.Converter.Serialize(root);
                    File.WriteAllText(Path.Combine(protoDir, t.Assembly.GetName().Name + "__" + t.FullName + ".json"), json);
                } catch (Exception ex) {
                    errors.Add($"{t.FullName}: {ex.GetType().Name}: {ex.Message}");
                }
            }
            File.WriteAllLines(Path.Combine(outDir, "inventory-errors.txt"), errors);
            Console.WriteLine($"exports={Env.Factory.Exports.Count} items={Env.Factory.Items.Count} containers={Env.Factory.Container.Count} conditions={Env.Factory.Conditions.Count} triggers={Env.Factory.Triggers.Count} dtp={Env.Factory.DateTimeProviders.Count} upgraders={Env.Factory.Upgraders.Count} protoErrors={errors.Count}");
            Console.WriteLine("culture=" + System.Globalization.CultureInfo.CurrentCulture.Name + " uiculture=" + System.Globalization.CultureInfo.CurrentUICulture.Name);
            foreach (var e in errors) Console.WriteLine("[proto-error] " + e);
            return 0;
        }
    }
}
