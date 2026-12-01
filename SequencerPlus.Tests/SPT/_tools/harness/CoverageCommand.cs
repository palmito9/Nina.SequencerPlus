using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SPTestHarness {

    public static class CoverageCommand {
        static readonly string[] MappingTargets = {
            "NINA.Sequencer.Conditions.LoopWhile", "NINA.Sequencer.Container.ConditionalContainer", "NINA.Sequencer.SequenceItem.Camera.CoolCamera",
            "NINA.Sequencer.SequenceItem.Dome.SlewDomeAzimuth", "NINA.Sequencer.SequenceItem.Expressions.GlobalVariable", "NINA.Sequencer.SequenceItem.Expressions.ResetVariable",
            "NINA.Sequencer.SequenceItem.Expressions.ResetVariableToDate", "NINA.Sequencer.SequenceItem.Expressions.Variable", "NINA.Sequencer.SequenceItem.FlatDevice.TrainedDarkFlatExposure",
            "NINA.Sequencer.SequenceItem.FlatDevice.TrainedFlatExposure", "NINA.Sequencer.SequenceItem.Focuser.MoveFocuserAbsolute", "NINA.Sequencer.SequenceItem.Focuser.MoveFocuserRelative",
            "NINA.Sequencer.SequenceItem.Imaging.SmartExposure", "NINA.Sequencer.SequenceItem.Imaging.TakeExposure", "NINA.Sequencer.SequenceItem.Imaging.TakeManyExposures",
            "NINA.Sequencer.SequenceItem.Platesolving.Center", "NINA.Sequencer.SequenceItem.Rotator.MoveRotatorMechanical",
            "NINA.Sequencer.SequenceItem.Switch.SetSwitchValue", "NINA.Sequencer.SequenceItem.Telescope.SlewScopeToAltAz", "NINA.Sequencer.SequenceItem.Telescope.SlewScopeToRaDec",
            "NINA.Sequencer.SequenceItem.Utility.Annotation", "NINA.Sequencer.SequenceItem.Utility.WaitForTimeSpan",
            "NINA.Sequencer.SequenceItem.Utility.WaitUntil", "NINA.Sequencer.Trigger.Guider.DitherAfterExposures", "NINA.Sequencer.SequenceItem.FilterWheel.SwitchFilter"
        };

        static readonly (string fn, string[] ids)[] Functions = {
            ("array_length", new[] { "LG-A01", "LG-A02", "LG-A05", "LG-A06", "LG-A07", "LG-F07", "LG-Q01" }),
            ("array_sum", new[] { "LG-A01", "LG-A02", "LG-A05", "LG-A06", "LG-F07" }),
            ("array_average", new[] { "LG-A01", "LG-A02", "LG-F07" }),
            ("string_concat", new[] { "LG-F01", "LG-F02", "LG-V04", "FT-06" }),
            ("format", new[] { "LG-F03", "LG-F04", "LG-F05", "LG-F06" }),
            ("CtoF", new[] { "LG-F08" }),
            ("MStoMPH", new[] { "LG-F09" }),
            ("KPHtoMPH", new[] { "LG-F09" }),
            ("altitude", new[] { "LG-F10" }),
            ("length", new[] { "LG-F11", "LG-F12" }),
            ("sumOfValues", new[] { "LG-F11", "LG-F12" }),
            ("averageOfValues", new[] { "LG-F11", "LG-F12" }),
            ("dateTime", new[] { "LG-F13" }),
        };

        public static int Run(string[] args) {
            var gen = Program.GetArg(args, "--gen");
            var outPath = Program.GetArg(args, "--out") ?? Path.Combine(gen, "COVERAGE.md");
            var manifest = JObject.Parse(File.ReadAllText(Path.Combine(gen, "sptest_manifest.json")));
            var files = Directory.GetFiles(gen, "*.json", SearchOption.AllDirectories)
                .Where(f => !f.EndsWith("sptest_manifest.json") && !f.EndsWith("verify-report.json")).OrderBy(f => f).ToList();
            var typeRe = new Regex("\"\\$type\": \"([^\"]+), ([^\"]+)\"");
            var typeFiles = new Dictionary<string, SortedSet<string>>();
            foreach (var f in files) {
                var name = Path.GetFileName(f);
                foreach (Match m in typeRe.Matches(File.ReadAllText(f))) {
                    var t = m.Groups[1].Value;
                    if (!typeFiles.TryGetValue(t, out var set)) typeFiles[t] = set = new SortedSet<string>();
                    set.Add(name);
                }
            }
            var focus = new Dictionary<string, SortedSet<string>>();
            var uses = new Dictionary<string, SortedSet<string>>();
            var runnableSuite = new Dictionary<string, bool>();
            foreach (var s in manifest["suites"]) {
                bool runnable = (bool)s["runnable"];
                var eq = (string)s["equipment"];
                foreach (var c in s["cases"]) {
                    var id = (string)c["id"];
                    runnableSuite[id] = runnable && eq != null && eq.StartsWith("none");
                    foreach (var t in c["focus"]) Add(focus, (string)t, id);
                    foreach (var t in c["uses"]) Add(uses, (string)t, id);
                }
            }
            var sp = Env.Factory.Exports.Where(e => e.Type.Assembly == Env.PluginAssembly && typeof(NINA.Sequencer.ISequenceEntity).IsAssignableFrom(e.Type))
                .GroupBy(e => e.Type).Select(g => (type: g.Key, contracts: string.Join("+", g.Select(x => x.Contract.Name.Replace("ISequence", "")).Distinct()), name: g.First().Metadata.TryGetValue("Name", out var n) ? n?.ToString() : ""))
                .OrderBy(x => x.type.FullName).ToList();

            var sb = new StringBuilder();
            sb.AppendLine("# Sequencer+ v4 test coverage");
            sb.AppendLine();
            sb.AppendLine("Generated by `_tools/harness` (`SPTestHarness coverage`) from the sequence/template JSON and `sptest_manifest.json`.");
            sb.AppendLine("Inventory = every type the S+ assembly exports via MEF as ISequenceItem / ISequenceContainer / ISequenceCondition / ISequenceTrigger (reflection over the built plugin).");
            sb.AppendLine("\"Focus\" = test IDs that assert that type's behaviour; \"Also used by\" = tests that merely use it. \"No-equipment run\" = covered by a suite that runs unattended without devices.");
            sb.AppendLine();
            sb.AppendLine($"## S+ v4 exported sequence entities ({sp.Count})");
            sb.AppendLine();
            sb.AppendLine("| S+ type | Export | Display name | In files | Focus tests | Also used by | No-equipment run |");
            sb.AppendLine("|---|---|---|---|---|---|---|");
            int present = 0, redirected = 0;
            foreach (var (type, contracts, name) in sp) {
                var full = type.FullName;
                typeFiles.TryGetValue(full, out var inFiles);
                bool isRedirected = inFiles == null && VerifyCommand.RedirectedOnLoad(full + ", " + type.Assembly.GetName().Name);
                if (inFiles != null) present++;
                if (isRedirected) redirected++;
                focus.TryGetValue(full, out var f);
                uses.TryGetValue(full, out var u);
                var also = u == null ? new List<string>() : u.Where(x => f == null || !f.Contains(x)).ToList();
                bool run = (f ?? new SortedSet<string>()).Concat(also).Any(id => runnableSuite.TryGetValue(id, out var r) && r);
                sb.AppendLine($"| `{type.Name}` | {contracts} | {name} | {(inFiles != null ? string.Join("<br>", inFiles) : isRedirected ? "redirected on load (upgrader Stage 1)" : "**MISSING**")} | {Join(f)} | {Short(also)} | {(run ? "yes" : "no")} |");
            }
            sb.AppendLine();
            sb.AppendLine($"Present in the files: **{present} / {sp.Count}**; redirected to another type on load, so in no file: {redirected}.");
            sb.AppendLine();
            sb.AppendLine("## NINA 3.3 targets of the S+ v3-to-v4 mapping (SequencerPlusUpgrader.cs)");
            sb.AppendLine();
            sb.AppendLine("| NINA type | In files | Focus tests | Also used by | No-equipment run |");
            sb.AppendLine("|---|---|---|---|---|");
            int mpresent = 0;
            foreach (var full in MappingTargets) {
                typeFiles.TryGetValue(full, out var inFiles);
                if (inFiles != null) mpresent++;
                focus.TryGetValue(full, out var f);
                uses.TryGetValue(full, out var u);
                var also = u == null ? new List<string>() : u.Where(x => f == null || !f.Contains(x)).ToList();
                bool run = (f ?? new SortedSet<string>()).Concat(also).Any(id => runnableSuite.TryGetValue(id, out var r) && r);
                sb.AppendLine($"| `{full.Substring(full.LastIndexOf('.') + 1)}` ({full.Substring(0, full.LastIndexOf('.'))}) | {(inFiles == null ? "**MISSING**" : string.Join("<br>", inFiles))} | {Join(f)} | {Short(also)} | {(run ? "yes" : "no")} |");
            }
            sb.AppendLine();
            sb.AppendLine($"Present in the files: **{mpresent} / {MappingTargets.Length}**.");
            sb.AppendLine();
            sb.AppendLine("## S+ expression functions (registered in Plugin/SequencerPlus.cs)");
            sb.AppendLine();
            sb.AppendLine("| Function | Tests |");
            sb.AppendLine("|---|---|");
            foreach (var (fn, ids) in Functions) sb.AppendLine($"| `{fn}` | {string.Join(", ", ids)} |");
            File.WriteAllText(outPath, sb.ToString());
            Console.WriteLine($"[coverage] S+ {present}/{sp.Count}, mapping targets {mpresent}/{MappingTargets.Length} -> {outPath}");
            return 0;
        }

        static void Add(Dictionary<string, SortedSet<string>> d, string k, string v) {
            if (!d.TryGetValue(k, out var s)) d[k] = s = new SortedSet<string>();
            s.Add(v);
        }

        static string Join(IEnumerable<string> ids) => ids == null || !ids.Any() ? "-" : string.Join(", ", ids);

        static string Short(List<string> ids) {
            if (ids == null || ids.Count == 0) return "-";
            if (ids.Count <= 8) return string.Join(", ", ids);
            return string.Join(", ", ids.Take(8)) + $" (+{ids.Count - 8})";
        }
    }
}
