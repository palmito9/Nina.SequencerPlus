using Newtonsoft.Json;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.Trigger;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace NINA.Plugin.SequencerPlus {

    internal static class EnvironmentSymbols {

        internal const string Prefix = "__ENV_";

        private static readonly Regex Token = new Regex(@"(?<![A-Za-z0-9_])__ENV_[A-Za-z0-9_]*", RegexOptions.Compiled);

        internal static Func<string, string> ReadUserVariable =
            name => Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);

        private static readonly object gate = new object();
        private static readonly HashSet<string> published = new HashSet<string>(StringComparer.Ordinal);
        private static ISymbolProvider publishedTo;
        private static readonly ConcurrentDictionary<Type, MemberInfo[]> serializedMembers = new ConcurrentDictionary<Type, MemberInfo[]>();

        internal static double ValueOf(string text) {
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && !double.IsNaN(value) && !double.IsInfinity(value)) {
                return value;
            }
            return 0;
        }

        internal static void Publish(ISymbolProvider provider, IEnumerable<string> names) {
            lock (gate) {
                if (publishedTo != null && !ReferenceEquals(publishedTo, provider)) {
                    foreach (string name in published) {
                        publishedTo.RemoveSymbol(name);
                    }
                    published.Clear();
                }
                publishedTo = provider;
                if (provider == null) return;
                var wanted = new HashSet<string>(names, StringComparer.Ordinal);
                foreach (string name in published.Where(n => !wanted.Contains(n)).ToList()) {
                    provider.RemoveSymbol(name);
                    published.Remove(name);
                }
                foreach (string name in wanted) {
                    provider.AddOrUpdateSymbol(name, Read(name));
                    published.Add(name);
                }
            }
        }

        internal static void Refresh() {
            lock (gate) {
                if (publishedTo == null) return;
                foreach (string name in published) {
                    publishedTo.AddOrUpdateSymbol(name, Read(name));
                }
            }
        }

        private static double Read(string name) {
            string variable = name.Substring(Prefix.Length);
            try {
                return ValueOf(ReadUserVariable(variable));
            } catch (Exception ex) {
                Logger.Warning($"Sequencer+: reading user environment variable '{variable}' for {name} failed: {ex.Message}");
                return 0;
            }
        }

        internal static ISet<string> FindReferences(IEnumerable<object> roots) {
            var names = new HashSet<string>(StringComparer.Ordinal);
            VisitTexts(roots, (text, isExpression) => AddTokens(text, names));
            return names;
        }

        internal static void VisitTexts(IEnumerable<object> roots, Action<string, bool> visit) =>
            VisitTexts(roots, (text, isExpression, owner, inTarget) => visit(text, isExpression));

        // Also gives, for each text, the nearest sequence entity that holds it and whether a target container holds it.
        internal static void VisitTexts(IEnumerable<object> roots, Action<string, bool, ISequenceEntity, bool> visit) {
            var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
            var pending = new Stack<(object Node, ISequenceEntity Owner, bool InTarget)>();
            Push(roots, pending, null, false);
            while (pending.Count > 0) {
                (object node, ISequenceEntity owner, bool inTarget) = pending.Pop();
                if (node is string text) {
                    visit(text, false, owner, inTarget);
                    continue;
                }
                if (!seen.Add(node)) continue;
                if (node is Expression expression) {
                    visit(expression.Definition, true, owner, inTarget);
                    continue;
                }
                if (node is ISequenceEntity entity) owner = entity;
                // NINA's own target container: the one that publishes its target while it runs (Sequencer+'s If container
                // passes its parent's target on, but is no target container itself).
                if (node is DeepSkyObjectContainer) inTarget = true;
                if (node is IEnumerable sequence) Push(Snapshot(sequence), pending, owner, inTarget);
                if (node is ISequenceContainer container) Push(container.GetItemsSnapshot(), pending, owner, inTarget);
                if (node is IConditionable conditionable) Push(conditionable.GetConditionsSnapshot(), pending, owner, inTarget);
                if (node is ITriggerable triggerable) Push(triggerable.GetTriggersSnapshot(), pending, owner, inTarget);
                foreach (MemberInfo member in SerializedMembers(node.GetType())) {
                    if (WalkedSeparately(node, member.Name)) continue;
                    object value;
                    try {
                        value = member is PropertyInfo property ? property.GetValue(node) : ((FieldInfo)member).GetValue(node);
                    } catch (Exception) {
                        continue;
                    }
                    if (value != null && !(value is ValueType)) pending.Push((value, owner, inTarget));
                }
            }
        }

        private static void AddTokens(string text, ISet<string> names) {
            if (string.IsNullOrEmpty(text) || text.IndexOf(Prefix, StringComparison.Ordinal) < 0) return;
            foreach (Match match in Token.Matches(text)) {
                names.Add(match.Value);
            }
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
                return System.Array.Empty<object>();
            }
        }

        private static bool WalkedSeparately(object node, string member) {
            switch (member) {
                case "Parent": return true;
                case "Items": return node is ISequenceContainer;
                case "Conditions": return node is IConditionable;
                case "Triggers": return node is ITriggerable;
                default: return false;
            }
        }

        private static MemberInfo[] SerializedMembers(Type type) {
            return serializedMembers.GetOrAdd(type, t => {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                var members = new List<MemberInfo>();
                var memberNames = new HashSet<string>(StringComparer.Ordinal);
                for (Type current = t; current != null && current != typeof(object); current = current.BaseType) {
                    foreach (PropertyInfo property in current.GetProperties(flags)) {
                        if (property.GetIndexParameters().Length == 0 && property.GetMethod != null
                            && property.IsDefined(typeof(JsonPropertyAttribute), false) && memberNames.Add(property.Name)) {
                            members.Add(property);
                        }
                    }
                    foreach (FieldInfo field in current.GetFields(flags)) {
                        if (field.IsDefined(typeof(JsonPropertyAttribute), false) && memberNames.Add(field.Name)) {
                            members.Add(field);
                        }
                    }
                }
                return members.ToArray();
            });
        }
    }
}
