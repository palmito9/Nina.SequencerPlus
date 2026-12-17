using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;
using NINA.Core.Locale;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Container.ExecutionStrategy;
using NINA.Sequencer.Trigger.SafetyMonitor;

namespace NINA.Plugin.SequencerPlus {

    // NINA 3.3's Trigger On Unsafe is the counterpart of When Becomes Unsafe, except that it ignores the SAFE variable.
    // When Becomes Unsafe therefore stays where the sequence uses SAFE: the sequence, or a template it references (Template
    // by Reference, Linked Template, Call Function), defines or sets SAFE. A Profile Global Variable named SAFE does not
    // count: the safety check never reads it, as Sequencer+ 3's never read the options page's Global Constants. Anywhere
    // else it becomes Trigger On Unsafe when a sequence or a template opens: its instructions up to the first Wait Until
    // Safe run before NINA waits until safe, the ones after it once safe again. Without the file it was opened from, it
    // stays.
    internal static class WhenUnsafeConversion {

        internal const string WhenUnsafeType = "NINA.Plugin.SequencerPlus.WhenUnsafe, NINA.Plugin.SequencerPlus";
        private const string SequencerPlusNamespace = "NINA.Plugin.SequencerPlus.";
        private const string SafeName = "SAFE";
        private const string TemplateFileExtension = ".template.json";
        private const string SequencerPlusWaitUntilSafeType = "NINA.Plugin.SequencerPlus.WaitUntilSafe, NINA.Plugin.SequencerPlus";
        private const string ConditionListType = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.Conditions.ISequenceCondition, NINA.Sequencer]], System.ObjectModel";
        private const string ItemListType = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.SequenceItem.ISequenceItem, NINA.Sequencer]], System.ObjectModel";
        private const string TriggerListType = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.Trigger.ISequenceTrigger, NINA.Sequencer]], System.ObjectModel";

        private static readonly string TriggerOnUnsafeType = TypeString(typeof(TriggerOnUnsafe));
        private static readonly string WaitUntilSafeType = TypeString(typeof(NINA.Sequencer.SequenceItem.SafetyMonitor.WaitUntilSafe));
        private static readonly string SequentialContainerType = TypeString(typeof(SequentialContainer));
        private static readonly string SequentialStrategyType = TypeString(typeof(SequentialStrategy));
        private static readonly string LinkedTemplateType = TypeString(typeof(LinkedTemplateContainer));

        internal static Action<string> ShowWarning = message => Notification.ShowWarning(message);

        private static long splits;
        private static readonly ConcurrentDictionary<string, FileUse> fileCache = new ConcurrentDictionary<string, FileUse>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, byte> warnedTemplateFiles = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);

        private static string TypeString(Type type) => type.FullName + ", " + type.Assembly.GetName().Name;

        // Rewrites the trigger's JSON in place into NINA's Trigger On Unsafe; null when the trigger stays.
        public static JObject Convert(JObject when, string sourcePath) {
            if (UsesSafe(sourcePath, out string why)) {
                Logger.Debug($"When Becomes Unsafe stays: {why}");
                return null;
            }

            // Once Sequencer+ 3's When Becomes Unsafe has fired, its runner is its instruction list, so a file saved
            // after that holds the list once in full and once as a reference to it. The runner is not carried over:
            // a Trigger On Unsafe whose runner is its own Before list empties that list and adds it to itself when
            // it fires, and NINA crashes (stack overflow, issue #8). Where the runner holds the list in full and
            // Instructions only refers to it, the list comes from the runner.
            JObject before = when["Instructions"] as JObject;
            if (before?["$ref"]?.Type == JTokenType.String && when["TriggerRunner"] is JObject runnerList
                && runnerList["$id"]?.Type == JTokenType.String && (string)runnerList["$id"] == (string)before["$ref"]) {
                before = runnerList;
            }
            JArray items = before?["Items"]?["$values"] as JArray;
            if (before == null || items == null) {
                before = NewSet(NewId(when, "before"));
                items = (JArray)before["Items"]["$values"];
            }
            before["$type"] = SequentialContainerType;
            before["Name"] = Loc.Instance["Lbl_SequenceTrigger_TriggerOnUnsafe_BeforeWaitingUntilSafe_Description"];
            before["Parent"] = JValue.CreateNull();

            JObject after = NewSet(NewId(when, "after"));
            after["Name"] = Loc.Instance["Lbl_SequenceTrigger_TriggerOnUnsafe_AfterWaitingUntilSafe_Description"];
            var afterItems = (JArray)after["Items"]["$values"];
            int wait = items.ToList().FindIndex(IsWaitUntilSafe);
            if (wait >= 0) {
                while (items.Count > wait + 1) {
                    JToken item = items[wait + 1];
                    items.RemoveAt(wait + 1);
                    if (item is JObject moved) moved["Parent"] = new JObject { ["$ref"] = (string)after["$id"] };
                    afterItems.Add(item);
                }
                items.RemoveAt(wait);
            }

            JToken id = when["$id"]?.DeepClone();
            JToken parent = when["Parent"]?.DeepClone() ?? JValue.CreateNull();
            JToken expanded = when["IsExpanded"]?.DeepClone();
            bool interrupted = when["Interrupt"]?.Type != JTokenType.Boolean || (bool)when["Interrupt"];
            before = (JObject)before.DeepClone();

            when.RemoveAll();
            if (id != null) when.Add("$id", id);
            when.Add("$type", TriggerOnUnsafeType);
            when.Add("BeforeWaitForSafe", before);
            when.Add("AfterWaitForSafe", after);
            if (expanded != null) when.Add("IsExpanded", expanded);
            when.Add("Parent", parent);

            Logger.Info($"When Becomes Unsafe in '{sourcePath}' is now NINA's Trigger On Unsafe, as SAFE is not used: {items.Count} instruction(s) before waiting until safe, {afterItems.Count} after"
                + (interrupted ? "" : "; it did not interrupt, Trigger On Unsafe always does"));
            Warn(sourcePath);
            return when;
        }

        private static bool IsWaitUntilSafe(JToken item) {
            string type = item is JObject o && o["$type"]?.Type == JTokenType.String ? (string)o["$type"] : null;
            return type == WaitUntilSafeType || type == SequencerPlusWaitUntilSafeType;
        }

        private static string NewId(JObject when, string part) =>
            (when["$id"]?.Type == JTokenType.String ? (string)when["$id"] : "wbu") + "-" + part + Interlocked.Increment(ref splits);

        private static JObject NewSet(string id) => new JObject {
            ["$id"] = id,
            ["$type"] = SequentialContainerType,
            ["Strategy"] = new JObject { ["$type"] = SequentialStrategyType },
            ["Name"] = JValue.CreateNull(),
            ["Conditions"] = new JObject { ["$id"] = id + "-c", ["$type"] = ConditionListType, ["$values"] = new JArray() },
            ["IsExpanded"] = true,
            ["Items"] = new JObject { ["$id"] = id + "-l", ["$type"] = ItemListType, ["$values"] = new JArray() },
            ["Triggers"] = new JObject { ["$id"] = id + "-t", ["$type"] = TriggerListType, ["$values"] = new JArray() },
            ["Parent"] = JValue.CreateNull(),
            ["ErrorBehavior"] = 0,
            ["Attempts"] = 1
        };

        // A sequence warns each time it opens, until it is saved. A template file warns once per session, as NINA
        // reloads every template whenever the folder changes.
        private static void Warn(string sourcePath) {
            string template = TemplateName(sourcePath);
            if (template != null && !warnedTemplateFiles.TryAdd(sourcePath, 0)) return;
            string subject = template != null ? $"In template \"{template}\", When Becomes Unsafe" : $"In \"{Path.GetFileNameWithoutExtension(sourcePath)}\", When Becomes Unsafe";
            ShowWarning(subject + " is now NINA's Trigger On Unsafe, as SAFE is not used. It always interrupts, runs its instructions once and then waits until safe, and its instructions see only global variables.");
        }

        private static string TemplateName(string path) =>
            !string.IsNullOrEmpty(path) && path.EndsWith(TemplateFileExtension, StringComparison.OrdinalIgnoreCase)
                ? Path.GetFileName(path).Substring(0, Path.GetFileName(path).Length - TemplateFileExtension.Length) : null;

        // True when the sequence or template opened from the file uses SAFE, or when it cannot be told.
        private static bool UsesSafe(string sourcePath, out string why) {
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath)) {
                why = "the file it was opened from is not known";
                return true;
            }
            string source = Path.GetFullPath(sourcePath);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending = new Queue<string>();
            pending.Enqueue(source);
            Func<string, string> findTemplate = null;
            while (pending.Count > 0) {
                string path = pending.Dequeue();
                if (!seen.Add(path)) continue;
                FileUse use = Read(path);
                if (use == null) {
                    if (path == source) {
                        why = $"'{sourcePath}' could not be read";
                        return true;
                    }
                    continue;
                }
                if (use.MentionsSafe) {
                    why = path == source ? $"'{sourcePath}' defines or sets SAFE" : $"its template '{path}' defines or sets SAFE";
                    return true;
                }
                foreach (string name in use.TemplateNames) {
                    findTemplate ??= TemplateReferenceConversion.TemplateFileFinder();
                    string file = findTemplate(name);
                    if (file != null) pending.Enqueue(Path.GetFullPath(file));
                }
                foreach ((TemplateReferenceSourceKind kind, string relativePath) in use.LinkedTemplates) {
                    string root = kind == TemplateReferenceSourceKind.Default ? TemplateReferenceConversion.DefaultTemplatesFolder() : TemplateReferenceConversion.UserTemplatesFolder();
                    if (!string.IsNullOrEmpty(root)) pending.Enqueue(Path.GetFullPath(Path.Combine(root, relativePath)));
                }
            }
            why = null;
            return false;
        }

        private static FileUse Read(string path) {
            try {
                var file = new FileInfo(path);
                if (!file.Exists) return null;
                if (fileCache.TryGetValue(path, out FileUse known) && known.Written == file.LastWriteTimeUtc && known.Length == file.Length) return known;
                JObject json = JObject.Parse(File.ReadAllText(path));
                var use = new FileUse { Written = file.LastWriteTimeUtc, Length = file.Length };
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (JObject o in json.DescendantsAndSelf().OfType<JObject>()) {
                    // A definition names SAFE as its Identifier, an assignment as its Variable.
                    if (IsSafe(o["Identifier"]) || IsSafe(o["Variable"])) use.MentionsSafe = true;
                    string type = o["$type"]?.Type == JTokenType.String ? (string)o["$type"] : null;
                    // Template by Reference and Call Function (Sequencer+ 3's Call too) name the template they run.
                    if (type != null && type.StartsWith(SequencerPlusNamespace, StringComparison.Ordinal) && o["TemplateName"]?.Type == JTokenType.String) {
                        names.Add((string)o["TemplateName"]);
                    } else if (type == LinkedTemplateType && o["TemplateReference"] is JObject reference
                            && reference["RelativePath"]?.Type == JTokenType.String && !string.IsNullOrEmpty((string)reference["RelativePath"])
                            && TryKind(reference["SourceKind"], out TemplateReferenceSourceKind kind)) {
                        use.LinkedTemplates.Add((kind, (string)reference["RelativePath"]));
                    }
                }
                use.TemplateNames = names.ToArray();
                fileCache[path] = use;
                return use;
            } catch (Exception ex) {
                Logger.Warning($"When Becomes Unsafe: '{path}' could not be read to look for SAFE: {ex.Message}");
                return null;
            }
        }

        private static bool IsSafe(JToken token) => token?.Type == JTokenType.String && (string)token == SafeName;

        private static bool TryKind(JToken token, out TemplateReferenceSourceKind kind) {
            if (token?.Type == JTokenType.Integer && Enum.IsDefined(typeof(TemplateReferenceSourceKind), (int)token)) {
                kind = (TemplateReferenceSourceKind)(int)token;
                return true;
            }
            if (token?.Type == JTokenType.String && Enum.TryParse((string)token, out kind)) return true;
            kind = default;
            return false;
        }

        internal static void ResetForTests() {
            fileCache.Clear();
            warnedTemplateFiles.Clear();
        }

        private sealed class FileUse {
            public DateTime Written;
            public long Length;
            public bool MentionsSafe;
            public string[] TemplateNames = System.Array.Empty<string>();
            public List<(TemplateReferenceSourceKind Kind, string RelativePath)> LinkedTemplates = new List<(TemplateReferenceSourceKind, string)>();
        }
    }
}
