using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SPTestHarness {

    public static class VerifyCommand {

        public static List<string> CollectFiles(string[] args) {
            var files = new List<string>();
            for (int i = 0; i < args.Length - 1; i++) {
                if (args[i] == "--dir") {
                    files.AddRange(Directory.GetFiles(args[i + 1], "*.json", SearchOption.AllDirectories)
                        .Where(f => !Path.GetFileName(f).Equals("sptest_manifest.json", StringComparison.OrdinalIgnoreCase))
                        .Where(f => !f.Replace('\\', '/').Contains("/_tools/")));
                }
                if (args[i] == "--file") files.Add(args[i + 1]);
            }
            return files.Distinct().OrderBy(f => f).ToList();
        }

        public static int Run(string[] args) {
            var files = CollectFiles(args);
            var reportPath = Program.GetArg(args, "--report") ?? Path.Combine(Env.AppDataDir, "verify-report.json");
            bool validate = !Program.HasFlag(args, "--no-validate");
            var reports = new List<FileReport>();
            foreach (var f in files) {
                Console.WriteLine("[verify] " + f);
                var r = Verify.Check(f, validate);
                reports.Add(r);
                Console.WriteLine($"   loaded={r.Loaded} entities={r.EntityCount} unknown={r.Unknown.Count} notAvailable={r.NotAvailable.Count} roundTrip={(r.RoundTripIdentical ? "identical" : "DIFFERENT")} checklistIssues={r.ChecklistIssues.Count} allEntityIssues={r.Issues.Count}");
                foreach (var ci in r.ChecklistIssues) Console.WriteLine("   CHECKLIST: " + ci);
                if (r.LoadError != null) Console.WriteLine("   LOAD ERROR: " + r.LoadError);
                foreach (var u in r.Unknown) Console.WriteLine("   UNKNOWN: " + u);
                foreach (var u in r.NotAvailable) Console.WriteLine("   NOT AVAILABLE: " + u);
                if (!r.RoundTripIdentical && r.RoundTripDiff != null) Console.WriteLine("   ROUNDTRIP DIFF: " + r.RoundTripDiff);
            }
            var spTypes = Env.Factory.Exports
                .Where(e => e.Type.Assembly == Env.PluginAssembly && typeof(NINA.Sequencer.ISequenceEntity).IsAssignableFrom(e.Type))
                .Select(e => e.TypeString).Distinct().OrderBy(x => x).ToList();
            var found = new SortedSet<string>(reports.SelectMany(r => r.Types));
            var redirected = spTypes.Where(RedirectedOnLoad).ToList();
            var missing = spTypes.Where(t => !found.Contains(t) && !redirected.Contains(t)).ToList();
            Console.WriteLine($"[coverage] S+ entity types exported={spTypes.Count} present={spTypes.Count(found.Contains)} redirected on load={redirected.Count} missing={missing.Count}");
            foreach (var t in redirected) Console.WriteLine("   REDIRECTED ON LOAD (the upgrader's Stage 1 turns it into another type, so no loaded file holds it): " + t);
            foreach (var m in missing) Console.WriteLine("   MISSING TYPE: " + m);
            var summary = new {
                files = reports,
                spExportedTypes = spTypes,
                spRedirectedOnLoad = redirected,
                spMissingTypes = missing,
                allTypesFound = found
            };
            File.WriteAllText(reportPath, JsonConvert.SerializeObject(summary, Formatting.Indented));
            Console.WriteLine("[report] " + reportPath);
            bool ok = reports.All(r => r.Loaded && r.Unknown.Count == 0 && r.NotAvailable.Count == 0 && r.RoundTripIdentical) && missing.Count == 0;
            Console.WriteLine(ok ? "[verify] OK" : "[verify] PROBLEMS FOUND");
            return ok ? 0 : 1;
        }

        // A type that the upgrader's Stage 1 rewrites to another type on load (TemplateContainer -> IfContainer) can never be in a loaded file.
        internal static bool RedirectedOnLoad(string typeString) {
            var json = new Newtonsoft.Json.Linq.JObject { ["$type"] = typeString };
            var result = NINA.Plugin.SequencerPlus.SequencerPlusUpgrader.Stage1TypeRedirect(typeString, json);
            return result != null && (string)result["$type"] != typeString;
        }
    }
}
