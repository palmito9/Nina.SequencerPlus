using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SPTestHarness {

    public static class GenCommand {
        public const string TemplateGroup = "SequencerPlus Tests";

        public static int Run(string[] args) {
            var outRoot = Program.GetArg(args, "--out") ?? Path.Combine(Env.AppDataDir, "gen");
            var set = Program.GetArg(args, "--set") ?? "all";
            G.ScriptPath = Program.GetArg(args, "--exit-script") ?? G.DefaultScriptPath;
            Console.WriteLine("[gen] exit script " + G.ScriptPath);
            var seqDir = Path.Combine(outRoot, "Sequences");
            var tplDir = Path.Combine(outRoot, "Templates");
            switch (set) {
                case "smoke":
                    SmokeSuite.Build();
                    break;
                case "all":
                    AllSuites.Build();
                    break;
                default:
                    Console.WriteLine("unknown set " + set);
                    return 2;
            }
            Console.Write(G.WriteAll(seqDir, tplDir));
            var manifest = new {
                generator = "SPTestHarness",
                suites = G.Suites.Where(s => !s.Template).Select(s => new {
                    id = s.Id, file = s.File, title = s.Title, equipment = s.Equipment, runnable = s.Runnable, expectDone = s.ExpectDone, description = s.Description, runNotes = s.RunNotes,
                    cases = s.Cases.Select(c => new {
                        id = c.Id, title = c.Title, area = c.Area, kind = c.Kind, passes = c.Passes, canary = c.Canary,
                        expectObs = c.ExpectObs, expectLog = c.ExpectLog, xerrAllow = c.XerrAllow, xerrRequire = c.XerrRequire, invalidatedBy = c.InvalidatedBy,
                        knownIssue = c.KnownIssue == null ? null : (object)new { text = c.KnownIssue, minBuild = c.KnownMinBuild, maxBuild = c.KnownMaxBuild, detailRegex = c.KnownDetailRegex },
                        focus = c.Focus, uses = c.Uses, expect = c.Expect, notes = c.Notes, minBuild = c.MinBuild
                    })
                }),
                knownLogErrors = new[] {
                    new { regex = @"SequencerPlusUpgrader\.cs\|UpgradeInstruction\|.*NullReferenceException", note = "S+ upgrader Stage 8 NullReferenceException, one per Interrupt Trigger on every load (known defect, no data change)" },
                    new { regex = @"SequencerPlusUpgrader\.cs\|UpgradeInstruction\|", note = "S+ upgrader Stage 8 error on load (known Interrupt Trigger defect)" },
                    new { regex = @"SequenceContainerCreationConverter\.cs\|Create\|Encountered unknown sequence container: NINA\.Sequencer\.Container\.UnknownSequenceContainer,", note = "a saved target or template that already contains an unknown container (not an SPT file: the SPT files were verified to contain none)" }
                },
                templates = G.Suites.Where(s => s.Template).Select(s => new { name = s.Id, file = s.File, group = s.TemplateGroup, description = s.Description })
            };
            File.WriteAllText(Path.Combine(outRoot, "sptest_manifest.json"), JsonConvert.SerializeObject(manifest, Formatting.Indented));
            Console.WriteLine("[gen] manifest " + Path.Combine(outRoot, "sptest_manifest.json"));
            return 0;
        }
    }

    public static partial class AllSuites {
        public static void Build() {
            SuiteLogic.Build();
            SuiteFunctions.Build();
            SuiteTriggers.Build();
            SuiteEnd.Build();
            SuiteSafetyLogic.Build();
            SuiteDevices.Generate();
            SuiteCatalogue.Generate();
        }
    }

    public static class SmokeSuite {
        public static void Build() {
            var s = G.NewSuite("SMOKE", "SPT-99 Smoke.json", "Harness smoke test", "none", "Pipeline self-test");
            G.Case("SM-01", "true predicate runs Then", "canary", "NINA.Plugin.SequencerPlus.IfThenElse")
                .With(G.ITE("1 == 1", new object[] { G.Pass("SM-01") }, new object[] { G.Fail("SM-01", "Else ran for a true predicate") }));
            G.Case("SM-02", "false predicate runs Else", "canary", "NINA.Plugin.SequencerPlus.IfThenElse")
                .With(G.ITE("1 == 2", new object[] { G.Fail("SM-02", "Then ran for a false predicate") }, new object[] { G.Pass("SM-02") }));
            G.Case("SM-03", "expander", "canary").AsObs()
                .With(G.Obs("SM-03", "two={1+1} pi={3.14159}"));
            G.FinishSuite(s);
        }
    }
}
