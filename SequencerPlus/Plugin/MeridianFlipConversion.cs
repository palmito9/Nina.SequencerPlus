using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Sequencer.Container;
using NINA.Sequencer.Container.ExecutionStrategy;
using NINA.Sequencer.Trigger.MeridianFlip;

namespace NINA.Plugin.SequencerPlus {

    // Sequencer+ 4 has no DIY Meridian Flip: NINA 3.3's Programmable Meridian Flip is its counterpart. When a sequence or a
    // template opens, each DIY Meridian Flip becomes one. Its instructions up to Flip Scope run before the flip (Before Flip
    // Actions), the ones after it after the flip (After Flip Actions). Wait to Pass Meridian and Flip Scope are left out:
    // Programmable Meridian Flip waits for the flip window and flips by itself. Without a Flip Scope the instructions after
    // the first Wait to Pass Meridian run after the flip; without either, all of them run before it.
    internal static class MeridianFlipConversion {

        internal const string DIYMeridianFlipType = "NINA.Plugin.SequencerPlus.DIYMeridianFlipTrigger, NINA.Plugin.SequencerPlus";
        private const string PassMeridianType = "NINA.Plugin.SequencerPlus.PassMeridian, NINA.Plugin.SequencerPlus";
        private const string DoFlipType = "NINA.Plugin.SequencerPlus.DoFlip, NINA.Plugin.SequencerPlus";
        private const string TemplateFileExtension = ".template.json";
        private const string ConditionListType = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.Conditions.ISequenceCondition, NINA.Sequencer]], System.ObjectModel";
        private const string ItemListType = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.SequenceItem.ISequenceItem, NINA.Sequencer]], System.ObjectModel";
        private const string TriggerListType = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.Trigger.ISequenceTrigger, NINA.Sequencer]], System.ObjectModel";

        private static readonly string ProgrammableMeridianFlipType = TypeString(typeof(ProgrammableMeridianFlipTrigger));
        private static readonly string SequentialContainerType = TypeString(typeof(SequentialContainer));
        private static readonly string SequentialStrategyType = TypeString(typeof(SequentialStrategy));

        internal static Action<string> ShowWarning = message => Notification.ShowWarning(message);

        private static long splits;
        private static readonly ConcurrentDictionary<string, byte> warnedTemplateFiles = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);

        private static string TypeString(Type type) => type.FullName + ", " + type.Assembly.GetName().Name;

        // Rewrites the trigger's JSON in place into NINA's Programmable Meridian Flip.
        public static JObject Convert(JObject json, string sourcePath) {
            json = SequencerPlusUpgrader.RewritePowerups4TriggerInstructions("DIYMeridianFlipTrigger", json) ?? json;

            JObject before = json["TriggerRunner"] as JObject;
            JArray items = before?["Items"]?["$values"] as JArray;
            if (before == null || items == null) {
                before = NewSet(NewId(json, "before"));
                items = (JArray)before["Items"]["$values"];
            }
            // NINA names its two lists.
            before["$type"] = SequentialContainerType;
            before["Name"] = JValue.CreateNull();
            before["Parent"] = JValue.CreateNull();

            JObject after = NewSet(NewId(json, "after"));
            var afterItems = (JArray)after["Items"]["$values"];
            var types = items.Select(TypeOf).ToList();
            int split = types.IndexOf(DoFlipType);
            if (split < 0) split = types.IndexOf(PassMeridianType);
            if (split >= 0) {
                while (items.Count > split + 1) {
                    JToken item = items[split + 1];
                    items.RemoveAt(split + 1);
                    if (item is JObject moved) moved["Parent"] = new JObject { ["$ref"] = (string)after["$id"] };
                    afterItems.Add(item);
                }
            }
            int left = RemoveFlipSteps(items) + RemoveFlipSteps(afterItems);

            JToken id = json["$id"]?.DeepClone();
            JToken parent = json["Parent"]?.DeepClone() ?? JValue.CreateNull();
            JToken expanded = json["IsExpanded"]?.DeepClone();
            string timing = string.Join(", ", new[] { "MinutesAfterMeridian", "MaxMinutesAfterMeridian", "PauseTimeBeforeMeridian" }
                .Where(name => json[name] != null).Select(name => name + " " + json[name].ToString()));
            before = (JObject)before.DeepClone();

            json.RemoveAll();
            if (id != null) json.Add("$id", id);
            json.Add("$type", ProgrammableMeridianFlipType);
            json.Add("BeforeFlipActions", before);
            json.Add("AfterFlipActions", after);
            if (expanded != null) json.Add("IsExpanded", expanded);
            json.Add("Parent", parent);

            Logger.Info($"DIY Meridian Flip in '{sourcePath}' is now NINA's Programmable Meridian Flip: {items.Count} instruction(s) before the flip, {afterItems.Count} after, "
                + $"{left} Wait to Pass Meridian / Flip Scope left out" + (timing.Length > 0 ? $"; its own timing ({timing}) gives way to the profile's" : ""));
            Warn(sourcePath);
            return json;
        }

        private static string TypeOf(JToken item) =>
            item is JObject o && o["$type"]?.Type == JTokenType.String ? (string)o["$type"] : null;

        private static int RemoveFlipSteps(JArray items) {
            var steps = items.Where(item => TypeOf(item) == PassMeridianType || TypeOf(item) == DoFlipType).ToList();
            foreach (JToken step in steps) step.Remove();
            return steps.Count;
        }

        private static string NewId(JObject json, string part) =>
            (json["$id"]?.Type == JTokenType.String ? (string)json["$id"] : "mf") + "-" + part + Interlocked.Increment(ref splits).ToString(CultureInfo.InvariantCulture);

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
            string template = !string.IsNullOrEmpty(sourcePath) && sourcePath.EndsWith(TemplateFileExtension, StringComparison.OrdinalIgnoreCase)
                ? Path.GetFileName(sourcePath).Substring(0, Path.GetFileName(sourcePath).Length - TemplateFileExtension.Length) : null;
            if (template != null && !warnedTemplateFiles.TryAdd(sourcePath, 0)) return;
            string subject = template != null ? $"In template \"{template}\", DIY Meridian Flip"
                : !string.IsNullOrEmpty(sourcePath) ? $"In \"{Path.GetFileNameWithoutExtension(sourcePath)}\", DIY Meridian Flip"
                : "DIY Meridian Flip";
            ShowWarning(subject + " is now NINA's Programmable Meridian Flip. It uses the profile's meridian flip timing, stops tracking before its "
                + "Before Flip Actions, always flips, and its instructions see only global variables.");
        }

        internal static void ResetForTests() {
            warnedTemplateFiles.Clear();
        }
    }
}
