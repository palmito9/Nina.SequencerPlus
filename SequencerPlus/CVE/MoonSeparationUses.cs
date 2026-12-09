using Newtonsoft.Json;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Trigger;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace NINA.Plugin.SequencerPlus {

    // MoonSeparation follows the target container that holds the running instruction, so outside any target container it
    // has no target. An instruction, condition or trigger of the open sequence that starts using it there gets a warning,
    // once; one that stops (deleted, moved into a target container, edited) is forgotten, so it warns again if it comes back.
    public static class MoonSeparationUses {

        private const string Name = "MoonSeparation";
        private static readonly Regex Use = new Regex(@"(?<![\w.])MoonSeparation(?![\w(])", RegexOptions.Compiled);
        private static readonly Regex Placeholder = new Regex(@"\{([^{}]*)\}", RegexOptions.Compiled);
        private static readonly ConcurrentDictionary<Type, MemberInfo[]> serializedMembers = new ConcurrentDictionary<Type, MemberInfo[]>();
        private static readonly object gate = new object();
        private static HashSet<ISequenceEntity> warned = new HashSet<ISequenceEntity>(ReferenceEqualityComparer.Instance);

        public static Action<string> Warn = message => {
            Logger.Warning("Sequencer+: " + message);
            Notification.ShowWarning(message);
        };

        public static void Check(ISequenceRootContainer sequence) {
            lock (gate) {
                IList<ISequenceEntity> outside = sequence == null ? new List<ISequenceEntity>() : FindOutsideTargets(new object[] { sequence });
                List<ISequenceEntity> fresh = outside.Where(entity => !warned.Contains(entity)).ToList();
                warned = new HashSet<ISequenceEntity>(outside, ReferenceEqualityComparer.Instance);
                if (fresh.Count == 0) return;
                string which = string.IsNullOrWhiteSpace(sequence.Name) ? "The open sequence" : $"The sequence '{sequence.Name}'";
                Warn($"{which} uses {Name} outside a target container, in {string.Join(", ", fresh.Select(e => "'" + (e.Name ?? "?") + "'"))}. "
                    + $"There {Name} has no target. Move " + (fresh.Count == 1 ? "it" : "them") + " into a target container.");
            }
        }

        public static void Reset() {
            lock (gate) warned = new HashSet<ISequenceEntity>(ReferenceEqualityComparer.Instance);
        }

        // The instructions, conditions and triggers that use MoonSeparation outside any of NINA's target containers.
        public static IList<ISequenceEntity> FindOutsideTargets(IEnumerable<object> roots) {
            var found = new List<ISequenceEntity>();
            var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
            var pending = new Stack<(object Node, ISequenceEntity Owner, bool InTarget)>();
            Push(roots, pending, null, false);
            while (pending.Count > 0) {
                (object node, ISequenceEntity owner, bool inTarget) = pending.Pop();
                if (node is string text) {
                    if (!inTarget && owner != null && Placeholder.Matches(text).Any(m => Use.IsMatch(m.Groups[1].Value)) && !found.Contains(owner)) found.Add(owner);
                    continue;
                }
                if (!seen.Add(node)) continue;
                if (node is Expr expr) {
                    if (!inTarget && owner != null && expr.Expression != null && Use.IsMatch(expr.Expression) && !found.Contains(owner)) found.Add(owner);
                    continue;
                }
                if (node is ISequenceEntity entity) owner = entity;
                // NINA's own target container; Sequencer+'s If container passes its parent's target on, but is no target container.
                if (node is DeepSkyObjectContainer) inTarget = true;
                if (node is IEnumerable sequence) Push(Snapshot(sequence), pending, owner, inTarget);
                if (node is ISequenceContainer container) Push(container.GetItemsSnapshot(), pending, owner, inTarget);
                if (node is IConditionable conditionable) Push(conditionable.GetConditionsSnapshot(), pending, owner, inTarget);
                if (node is ITriggerable triggerable) Push(triggerable.GetTriggersSnapshot(), pending, owner, inTarget);
                foreach (MemberInfo member in SerializedMembers(node.GetType())) {
                    if (member.Name == "Parent" || (member.Name == "Items" && node is ISequenceContainer)
                        || (member.Name == "Conditions" && node is IConditionable) || (member.Name == "Triggers" && node is ITriggerable)) continue;
                    object value;
                    try {
                        value = member is PropertyInfo property ? property.GetValue(node) : ((FieldInfo)member).GetValue(node);
                    } catch (Exception) {
                        continue;
                    }
                    if (value != null && !(value is ValueType)) pending.Push((value, owner, inTarget));
                }
            }
            return found;
        }

        private static void Push(IEnumerable items, Stack<(object, ISequenceEntity, bool)> pending, ISequenceEntity owner, bool inTarget) {
            foreach (object item in items) {
                if (item != null && !(item is ValueType)) pending.Push((item, owner, inTarget));
            }
        }

        private static object[] Snapshot(IEnumerable sequence) {
            try {
                return sequence.Cast<object>().ToArray();
            } catch (Exception) {
                return Array.Empty<object>();
            }
        }

        // The members NINA saves, plus Sequencer+'s expressions, which its instructions keep as Expr properties.
        private static MemberInfo[] SerializedMembers(Type type) {
            return serializedMembers.GetOrAdd(type, t => {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                var members = new List<MemberInfo>();
                var names = new HashSet<string>(StringComparer.Ordinal);
                for (Type current = t; current != null && current != typeof(object); current = current.BaseType) {
                    foreach (PropertyInfo property in current.GetProperties(flags)) {
                        if (property.GetIndexParameters().Length == 0 && property.GetMethod != null
                            && (property.IsDefined(typeof(JsonPropertyAttribute), false) || typeof(Expr).IsAssignableFrom(property.PropertyType))
                            && names.Add(property.Name)) {
                            members.Add(property);
                        }
                    }
                    foreach (FieldInfo field in current.GetFields(flags)) {
                        if (field.IsDefined(typeof(JsonPropertyAttribute), false) && names.Add(field.Name)) {
                            members.Add(field);
                        }
                    }
                }
                return members.ToArray();
            });
        }
    }
}
