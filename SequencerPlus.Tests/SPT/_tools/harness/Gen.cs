using Newtonsoft.Json;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Utility;
using NINA.Sequencer.Trigger;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SPTestHarness {

    public class TestCase {
        public string Id;
        public string Title;
        public string Area;
        public string Kind = "auto";
        public int Passes = 1;
        public List<string> Focus = new List<string>();
        public List<string> Uses = new List<string>();
        public string Expect;
        public string Notes;
        public string MinBuild;
        public List<string> ExpectObs = new List<string>();
        public string KnownIssue;
        public int? KnownMinBuild;
        public int? KnownMaxBuild;
        public string KnownDetailRegex;
        public List<string> ExpectLog = new List<string>();
        public List<string> XerrAllow = new List<string>();
        public List<string> XerrRequire = new List<string>();
        public List<string> InvalidatedBy = new List<string>();
        public bool Canary;
        [JsonIgnore] public ISequenceContainer Container;
    }

    public class Suite {
        public string Id;
        public string File;
        public string Title;
        public string Equipment;
        public string Description;
        public string RunNotes;
        public bool Runnable = true;
        public bool ExpectDone = true;
        public bool Template;
        public string TemplateGroup;
        public List<TestCase> Cases = new List<TestCase>();
        [JsonIgnore] public ISequenceContainer Root;
        [JsonIgnore] public ISequenceContainer Start, Target, End, Body;
    }

    public static partial class G {
        public static readonly List<Suite> Suites = new List<Suite>();
        public static readonly HashSet<string> AllIds = new HashSet<string>();
        public static Suite Cur;

        public const string Prefix = "SPTEST";

        public static Type TAnnotation => typeof(Annotation);

        public static Suite NewSuite(string id, string file, string title, string equipment, string description, bool runnable = true) {
            var s = new Suite { Id = id, File = file, Title = title, Equipment = equipment, Description = description, Runnable = runnable };
            var root = Build.Create<SequenceRootContainer>();
            root.Name = $"{Prefix} {id} - {title}";
            var start = Build.Create<StartAreaContainer>();
            var target = Build.Create<TargetAreaContainer>();
            var end = Build.Create<EndAreaContainer>();
            root.Add(start);
            root.Add(target);
            root.Add(end);
            s.Root = root;
            s.Start = start;
            s.Target = target;
            s.End = end;
            var body = Seq($"{id} tests");
            target.Add(body);
            s.Body = body;
            if (runnable) {
                start.Add(Ann($"{Prefix} BEGIN {id} {title}"));
                end.Add(Ann($"{Prefix} END {id}"));
            }
            Suites.Add(s);
            Cur = s;
            return s;
        }

        public static Suite NewTemplate(string name, string group, ISequenceContainer root) {
            var s = new Suite { Id = name, File = name + ".template.json", Title = name, Template = true, TemplateGroup = group, Runnable = false, Root = root };
            Suites.Add(s);
            return s;
        }

        public static void FinishSuite(Suite s) {
            if (s.Runnable) s.Body.Add(Ann($"{Prefix} DONE {s.Id}"));
        }

        public static SequentialContainer Seq(string name, params object[] children) {
            var c = Build.Create<SequentialContainer>();
            c.Name = name;
            foreach (var ch in children) AddAny(c, ch);
            return c;
        }

        public static void AddAny(ISequenceContainer parent, object child) {
            if (child == null) return;
            if (child is IEnumerable<object> many && !(child is ISequenceEntity)) {
                foreach (var x in many) AddAny(parent, x);
                return;
            }
            Build.Attach(parent, child);
        }

        public static Annotation Ann(string text) {
            var a = Build.Create<Annotation>();
            a.Text = text;
            return a;
        }

        public static Annotation Pass(string id) => Ann($"{Prefix} PASS {id}");
        public static Annotation Fail(string id, string detail) => Ann($"{Prefix} FAIL {id} {detail}");
        public static Annotation Obs(string id, string text) => Ann($"{Prefix} OBS {id} {text}");
        public static Annotation Manual(string id, string text) => Ann($"{Prefix} MANUAL {id} {text}");
        public static Annotation Info(string text) => Ann($"{Prefix} INFO {text}");

        public static ISequenceContainer ITE(string predicate, object[] thenItems, object[] elseItems, string name = null) {
            var ite = (ISequenceContainer)Build.Create(Build.T("NINA.Plugin.SequencerPlus.IfThenElse"));
            Build.Expr(ite, "PredicateExpression", predicate);
            if (name != null) ite.Name = name;
            foreach (var t in thenItems ?? new object[0]) AddAny(ite, t);
            var els = (ISequenceContainer)Build.Get(ite, "ElseInstructions");
            foreach (var e in elseItems ?? new object[0]) AddAny(els, e);
            return ite;
        }

        public static ISequenceContainer Assert(string id, string predicate, string failDetail) {
            return ITE(predicate, new object[] { Pass(id) }, new object[] { Fail(id, failDetail) }, $"assert {id}");
        }

        public static TestCase Case(string id, string title, string area, params string[] focus) {
            if (!AllIds.Add(id)) throw new InvalidOperationException("Duplicate test id " + id);
            var tc = new TestCase { Id = id, Title = title, Area = area, Focus = focus.ToList() };
            tc.Container = Seq($"{id} {title}");
            Cur.Cases.Add(tc);
            Cur.Body.Add(tc.Container);
            return tc;
        }

        public static TestCase With(this TestCase tc, params object[] children) {
            foreach (var ch in children) AddAny(tc.Container, ch);
            return tc;
        }

        public static TestCase Expect(this TestCase tc, string expect) { tc.Expect = expect; return tc; }
        public static TestCase Note(this TestCase tc, string notes) { tc.Notes = notes; return tc; }
        public static TestCase AsObs(this TestCase tc) { tc.Kind = "obs"; return tc; }
        public static TestCase AsManual(this TestCase tc) { tc.Kind = "manual"; return tc; }
        public static TestCase NeedPasses(this TestCase tc, int n) { tc.Passes = n; return tc; }
        public static TestCase Min(this TestCase tc, string build) { tc.MinBuild = build; return tc; }
        public static TestCase AsMatch(this TestCase tc, params string[] regexes) { tc.Kind = "match"; tc.ExpectObs = regexes.ToList(); return tc; }
        public static TestCase AsLog(this TestCase tc, params string[] regexes) { tc.Kind = "log"; tc.ExpectLog.AddRange(regexes); return tc; }
        public static TestCase Known(this TestCase tc, string issue) { tc.KnownIssue = issue; return tc; }
        public static TestCase KnownIn(this TestCase tc, string issue, int? minBuild, int? maxBuild, string detailRegex = null) {
            tc.KnownIssue = issue; tc.KnownMinBuild = minBuild; tc.KnownMaxBuild = maxBuild; tc.KnownDetailRegex = detailRegex; return tc;
        }
        public static TestCase ExpectLogLine(this TestCase tc, params string[] regexes) { tc.ExpectLog.AddRange(regexes); return tc; }
        public static TestCase XAllow(this TestCase tc, params string[] regexes) { tc.XerrAllow.AddRange(regexes); return tc; }
        public static TestCase XRequire(this TestCase tc, params string[] regexes) { tc.XerrRequire.AddRange(regexes); return tc; }
        public static TestCase InvalidBy(this TestCase tc, params string[] ids) { tc.InvalidatedBy.AddRange(ids); return tc; }
        public static TestCase AsCanary(this TestCase tc) { tc.Canary = true; return tc; }

        public static ISequenceItem Wait(double seconds) {
            var w = Build.Create<WaitForTimeSpan>();
            Build.Set(w, "Time", seconds);
            return w;
        }

        public static object Make(string fullName, Action<object> configure = null, string name = null) {
            var o = Build.Create(fullName);
            if (name != null) ((ISequenceEntity)o).Name = name;
            configure?.Invoke(o);
            return o;
        }

        public static string WriteAll(string seqDir, string tplDir) {
            Directory.CreateDirectory(seqDir);
            Directory.CreateDirectory(tplDir);
            var log = new StringBuilder();
            foreach (var s in Suites) {
                foreach (var tc in s.Cases) {
                    if (tc.Container != null) {
                        tc.Uses = Walker.All(tc.Container).Select(r => r.Entity.GetType()).Where(t => t.Assembly == Env.PluginAssembly || t.Assembly == Env.NinaSequencer)
                            .Select(t => t.FullName).Distinct().OrderBy(x => x).ToList();
                    }
                }
                var dir = s.Template ? Path.Combine(tplDir, s.TemplateGroup ?? string.Empty) : seqDir;
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, s.File);
                foreach (var r in Walker.All(s.Root)) {
                    if (r.Entity is NINA.Sequencer.Validations.IValidatable v) {
                        try { v.Validate(); } catch (Exception ex) { log.AppendLine($"validate threw in {r.Path}: {ex.Message}"); }
                    }
                }
                File.WriteAllText(path, Env.Converter.Serialize(s.Root));
                log.AppendLine("wrote " + path);
            }
            return log.ToString();
        }

        public static string Normalize(IEnumerable<string> files) {
            var log = new StringBuilder();
            foreach (var f in files) {
                var c = Env.LoadFile(f);
                var json = Env.Converter.Serialize(c);
                File.WriteAllText(f, json);
                log.AppendLine("normalized " + f);
            }
            return log.ToString();
        }
    }
}
