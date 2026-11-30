using Newtonsoft.Json;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Validations;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace SPTestHarness {

    public class EntityRef {
        public object Entity;
        public string Path;
    }

    public static class Walker {
        private static readonly HashSet<string> SkipProps = new HashSet<string> { "Parent", "PseudoParent", "Root", "Context" };

        public static List<EntityRef> All(object root) {
            var acc = new List<EntityRef>();
            var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
            Walk(root, "", seen, acc);
            return acc;
        }

        private static string NameOf(object o) {
            try {
                if (o is ISequenceEntity e) return $"{e.Name}<{o.GetType().Name}>";
            } catch { }
            return o.GetType().Name;
        }

        private static void Walk(object o, string path, HashSet<object> seen, List<EntityRef> acc) {
            if (o == null || !seen.Add(o)) return;
            var here = string.IsNullOrEmpty(path) ? NameOf(o) : path + " / " + NameOf(o);
            if (o is ISequenceEntity) acc.Add(new EntityRef { Entity = o, Path = here });
            if (o is IConditionable cc) {
                foreach (var x in cc.GetConditionsSnapshot()) Walk(x, here + " [cond]", seen, acc);
            }
            if (o is ITriggerable tt) {
                foreach (var x in tt.GetTriggersSnapshot()) Walk(x, here + " [trig]", seen, acc);
            }
            if (o is ISequenceContainer c) {
                foreach (var x in c.GetItemsSnapshot()) Walk(x, here, seen, acc);
            }
            foreach (var p in o.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) {
                if (p.GetIndexParameters().Length > 0 || SkipProps.Contains(p.Name)) continue;
                if (p.Name == "Items" || p.Name == "Conditions" || p.Name == "Triggers") continue;
                if (p.GetCustomAttribute<JsonPropertyAttribute>(true) == null) continue;
                bool entityType = typeof(ISequenceEntity).IsAssignableFrom(p.PropertyType);
                bool enumerable = typeof(IEnumerable).IsAssignableFrom(p.PropertyType) && p.PropertyType != typeof(string);
                if (!entityType && !enumerable) continue;
                object v;
                try { v = p.GetValue(o); } catch { continue; }
                if (v is ISequenceEntity se) Walk(se, here + " {" + p.Name + "}", seen, acc);
                else if (v is IEnumerable en && !(v is string)) {
                    foreach (var x in en) if (x is ISequenceEntity) Walk(x, here + " {" + p.Name + "}", seen, acc);
                }
            }
        }
    }

    public class FileReport {
        public string File;
        public string Kind;
        public bool Loaded;
        public string LoadError;
        public int EntityCount;
        public List<string> Unknown = new List<string>();
        public List<string> NotAvailable = new List<string>();
        public bool RoundTripIdentical;
        public string RoundTripDiff;
        public List<string> Issues = new List<string>();
        public SortedSet<string> Types = new SortedSet<string>();
        public List<string> HarnessLogErrors = new List<string>();
        public List<string> ChecklistIssues = new List<string>();
    }

    public static class Checklist {
        // Mirrors NINA.Sequencer.Sequencer.Validate (the pre-sequence checklist) traversal.
        public static List<string> Issues(ISequenceContainer container) {
            var issues = new List<string>();
            if (container is IConditionable conditionable) {
                foreach (var condition in conditionable.GetConditionsSnapshot()) {
                    if (condition.Status != NINA.Core.Enum.SequenceEntityStatus.DISABLED && condition is IValidatable v) {
                        v.Validate();
                        if (v.Issues != null) issues.AddRange(v.Issues.Select(i => $"{Describe(condition)}: {i}"));
                    }
                }
            }
            if (container is ITriggerable triggerable) {
                foreach (var trigger in triggerable.GetTriggersSnapshot()) {
                    if (trigger.Status != NINA.Core.Enum.SequenceEntityStatus.DISABLED && trigger is IValidatable v) {
                        v.Validate();
                        if (v.Issues != null) issues.AddRange(v.Issues.Select(i => $"{Describe(trigger)}: {i}"));
                    }
                }
            }
            foreach (var item in container.GetItemsSnapshot()) {
                if (item.Status != NINA.Core.Enum.SequenceEntityStatus.DISABLED && item is IValidatable v) {
                    v.Validate();
                    if (v.Issues != null) issues.AddRange(v.Issues.Select(i => $"{Describe(item)}: {i}"));
                }
                if (item is ISequenceContainer sc && !(item is IImmutableContainer) && item.Status != NINA.Core.Enum.SequenceEntityStatus.DISABLED) {
                    issues.AddRange(Issues(sc));
                }
            }
            return issues;
        }

        static string Describe(object o) {
            try { return $"{((ISequenceEntity)o).Name}<{o.GetType().Name}>@{((ISequenceEntity)o).Parent?.Name}"; } catch { return o.GetType().Name; }
        }
    }

    public static class Verify {

        public static ISequenceContainer Load(string path) {
            return Env.LoadFile(path);
        }

        public static FileReport Check(string path, bool runValidate) {
            var rep = new FileReport { File = path, Kind = path.EndsWith(".template.json", StringComparison.OrdinalIgnoreCase) ? "template" : "sequence" };
            string original = File.ReadAllText(path);
            ISequenceContainer root;
            try {
                root = Load(path);
                rep.Loaded = root != null;
            } catch (Exception ex) {
                rep.LoadError = ex.ToString();
                return rep;
            }
            if (root == null) { rep.LoadError = "null root"; return rep; }
            var all = Walker.All(root);
            rep.EntityCount = all.Count;
            foreach (var r in all) {
                var t = r.Entity.GetType();
                rep.Types.Add($"{t.FullName}, {t.Assembly.GetName().Name}");
                if (t.Name.StartsWith("Unknown")) rep.Unknown.Add(r.Path);
                try {
                    var n = ((ISequenceEntity)r.Entity).Name ?? string.Empty;
                    if (n.Contains("NOT AVAILABLE", StringComparison.OrdinalIgnoreCase)) rep.NotAvailable.Add(r.Path);
                } catch { }
            }
            try {
                var again = Env.Converter.Serialize(root);
                var a = Normalize(original);
                var b = Normalize(again);
                rep.RoundTripIdentical = a == b;
                if (!rep.RoundTripIdentical) rep.RoundTripDiff = FirstDiff(a, b);
            } catch (Exception ex) {
                rep.RoundTripDiff = "serialize failed: " + ex.Message;
            }
            if (runValidate) {
                try {
                    rep.ChecklistIssues = Checklist.Issues(root);
                } catch (Exception ex) {
                    rep.ChecklistIssues.Add("CHECKLIST THREW " + ex.GetType().Name + ": " + ex.Message);
                }
                foreach (var r in all) {
                    if (r.Entity is IValidatable v) {
                        try {
                            v.Validate();
                            if (v.Issues != null) foreach (var i in v.Issues) rep.Issues.Add($"{r.Path} :: {i}");
                        } catch (Exception ex) {
                            rep.Issues.Add($"{r.Path} :: VALIDATE THREW {ex.GetType().Name}: {ex.Message}");
                        }
                    }
                }
            }
            return rep;
        }

        public static string Normalize(string s) => s.Replace("\r\n", "\n").TrimEnd();

        public static string FirstDiff(string a, string b) {
            var la = a.Split('\n');
            var lb = b.Split('\n');
            int n = Math.Min(la.Length, lb.Length);
            var sb = new StringBuilder();
            int shown = 0;
            if (la.Length != lb.Length) sb.AppendLine($"line counts differ: {la.Length} vs {lb.Length}");
            for (int i = 0; i < n && shown < 40; i++) {
                if (la[i] != lb[i]) {
                    shown++;
                    string ctx = "";
                    for (int k = i - 1; k >= Math.Max(0, i - 40); k--) {
                        if (la[k].Contains("\"$type\"")) { ctx = la[k].Trim(); break; }
                    }
                    sb.AppendLine($"  DIFF line {i + 1} [{ctx}]: orig={la[i].Trim()} | new={lb[i].Trim()}");
                }
            }
            return shown == 0 && la.Length == lb.Length ? "no line differences" : sb.ToString();
        }
    }
}
