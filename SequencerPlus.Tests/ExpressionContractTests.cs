using FluentAssertions;
using FluentAssertions.Execution;
using Newtonsoft.Json.Linq;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Serialization;
using NINA.Sequencer.Trigger;
using System.Collections;
using System.Reflection;
using System.Windows.Input;

namespace NINA.Plugin.SequencerPlus.Tests {

    // PR #2's expression contract (review E2, item 9), over every Sequencer+ entity that holds NINA expressions,
    // generated ([UsesExpressions]) or written by hand, found by reflection: a copy carries every definition in
    // expressions of its own, the file carries every definition under its key, and save, upgrade and load give every
    // definition back.
    [TestFixture]
    public class ExpressionContractTests {

        // Every Sequencer+ entity NINA can create that holds an expression, directly or in a list of arguments.
        public static IEnumerable<Type> ExpressionEntities() =>
            typeof(SequencerPlusPlugin).Assembly.GetTypes()
                .Where(t => t.IsClass && !t.IsAbstract && typeof(ISequenceEntity).IsAssignableFrom(t)
                    && t.GetCustomAttributes(false).Any(a => a.GetType().Name == "ExportAttribute"))
                .Where(t => ExpressionProperties(t).Any() || ArgumentLists(t).Any())
                .OrderBy(t => t.Name, StringComparer.Ordinal);

        [SetUp]
        public void SetUp() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        [TearDown]
        public void TearDown() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        private static IEnumerable<PropertyInfo> ExpressionProperties(Type type) =>
            type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(p => p.PropertyType == typeof(Expression) && p.GetIndexParameters().Length == 0
                    && p.GetCustomAttribute<ObsoleteAttribute>() == null);

        // Lists whose entries each hold an expression, as Call Function's arguments.
        private static IEnumerable<PropertyInfo> ArgumentLists(Type type) =>
            type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(p => p.PropertyType != typeof(string) && p.GetIndexParameters().Length == 0
                    && ElementType(p.PropertyType) is Type element && ExpressionPropertyOf(element) != null);

        private static PropertyInfo? ExpressionPropertyOf(Type type) =>
            type.GetProperties(BindingFlags.Instance | BindingFlags.Public).SingleOrDefault(p => p.PropertyType == typeof(Expression));

        private static Type? ElementType(Type type) =>
            new[] { type }.Concat(type.GetInterfaces())
                .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))?.GetGenericArguments()[0];

        private static IReadOnlyList<(string Label, Expression Expression)> ExpressionsOf(ISequenceEntity entity) {
            var found = new List<(string, Expression)>();
            foreach (var property in ExpressionProperties(entity.GetType())) {
                if (property.GetValue(entity) is Expression expression) found.Add((property.Name, expression));
            }
            foreach (var property in ArgumentLists(entity.GetType())) {
                var index = 0;
                foreach (var argument in (IEnumerable?)property.GetValue(entity) ?? Enumerable.Empty<object>()) {
                    if (ExpressionPropertyOf(argument.GetType())?.GetValue(argument) is Expression expression) {
                        found.Add(($"{property.Name}[{index}]", expression));
                    }
                    index++;
                }
            }
            return found;
        }

        private static IReadOnlyList<string> Definitions(ISequenceEntity entity) =>
            ExpressionsOf(entity).Select(e => e.Label + " = " + e.Expression.Definition).ToList();

        private static ISequenceEntity Create(MockingSequencerFactory factory, Type type) {
            var method = typeof(ISequenceTrigger).IsAssignableFrom(type) ? nameof(MockingSequencerFactory.GetTrigger)
                : typeof(ISequenceCondition).IsAssignableFrom(type) ? nameof(MockingSequencerFactory.GetCondition)
                : typeof(ISequenceContainer).IsAssignableFrom(type) ? nameof(MockingSequencerFactory.GetContainer)
                : nameof(MockingSequencerFactory.GetItem);
            return (ISequenceEntity)typeof(MockingSequencerFactory).GetMethod(method)!.MakeGenericMethod(type).Invoke(factory, null)!;
        }

        // An entity with a distinct definition in each of its expressions; Call Function gets two arguments first, as
        // its Add Argument button gives them.
        private static ISequenceEntity Prepared(MockingSequencerFactory factory, Type type) {
            var entity = Create(factory, type);
            if (entity is CallFunction call) {
                ((ICommand)call.AddArgumentCommand).Execute(null);
                ((ICommand)call.AddArgumentCommand).Execute(null);
            }
            var expressions = ExpressionsOf(entity);
            for (var i = 0; i < expressions.Count; i++) {
                expressions[i].Expression.Definition = $"{i + 1} + 10";
            }
            return entity;
        }

        private static SequentialContainer RootWith(ISequenceEntity entity) {
            var root = new SequentialContainer { Name = "root" };
            switch (entity) {
                case ISequenceTrigger trigger: root.Add(trigger); break;
                case ISequenceCondition condition: root.Add(condition); break;
                case ISequenceItem item: root.Add(item); break;
            }
            return root;
        }

        private static ISequenceEntity Find(ISequenceContainer root, Type type) =>
            root.GetItemsSnapshot().Cast<ISequenceEntity>()
                .Concat(((IConditionable)root).GetConditionsSnapshot())
                .Concat(((ITriggerable)root).GetTriggersSnapshot())
                .Should().ContainSingle(e => e.GetType() == type).Which;

        private static string TypeToken(Type type) => $"{type.FullName}, {type.Assembly.GetName().Name}";

        [Test]
        public void TheContractCoversTheKnownExpressionEntities() {
            ExpressionEntities().Select(t => t.Name).Should().Contain(new[] {
                "AddImagePattern", "CallFunction", "ConditionalTrigger", "GetArray", "IfThenElse", "PutArray",
                "RepeatUntilAllSucceed", "ReturnFunction", "WhenSwitch" });
        }

        [TestCaseSource(nameof(ExpressionEntities))]
        public void ACopy_CarriesEveryDefinition_InExpressionsOfItsOwn(Type type) {
            var source = Prepared(new MockingSequencerFactory(), type);
            var copy = (ISequenceEntity)((ICloneable)source).Clone();
            var original = ExpressionsOf(source);
            var copied = ExpressionsOf(copy);

            using (new AssertionScope()) {
                original.Should().NotBeEmpty();
                original.Should().OnlyContain(e => ReferenceEquals(e.Expression.Context, source), "an entity's expressions evaluate in the entity");
                Definitions(copy).Should().Equal(Definitions(source), "a copy carries every definition");
                copied.Should().OnlyContain(e => ReferenceEquals(e.Expression.Context, copy), "a copy's expressions evaluate in the copy");
                copied.Should().OnlyContain(e => !original.Any(o => ReferenceEquals(o.Expression, e.Expression)), "a copy has expressions of its own");
            }
        }

        // A generated expression XExpression is saved under XDefinition; one written by hand under a key of its own
        // that ends in Definition.
        [TestCaseSource(nameof(ExpressionEntities))]
        public void TheFile_CarriesEveryDefinition_UnderItsKey(Type type) {
            var factory = new MockingSequencerFactory();
            var entity = Prepared(factory, type);
            var json = JObject.Parse(new SequenceJsonConverter(factory).Serialize(RootWith(entity)));
            var node = json.Descendants().OfType<JObject>().Should().ContainSingle(o => (string?)o["$type"] == TypeToken(type)).Which;

            using (new AssertionScope()) {
                foreach (var (label, expression) in ExpressionsOf(entity)) {
                    if (label.EndsWith("Expression", StringComparison.Ordinal) && !label.Contains('[')) {
                        var key = label[..^"Expression".Length] + "Definition";
                        ((string?)node[key]).Should().Be(expression.Definition, $"{label} is saved under {key}");
                    } else {
                        node.Descendants().OfType<JProperty>()
                            .Where(p => p.Name.EndsWith("Definition", StringComparison.Ordinal) && p.Value.Type == JTokenType.String)
                            .Select(p => (string?)p.Value).Should().Contain(expression.Definition, $"{label} is saved under a key ending in Definition");
                    }
                }
            }
        }

        [TestCaseSource(nameof(ExpressionEntities))]
        public void SaveUpgradeAndLoad_GiveEveryDefinitionBack(Type type) {
            var factory = new MockingSequencerFactory();
            factory.Upgraders.Add(new SequencerPlusUpgrader { Name = "SequencerPlus", AssemblyName = "NINA.Plugin.SequencerPlus" });
            var converter = new SequenceJsonConverter(factory);
            var entity = Prepared(factory, type);
            var expected = Definitions(entity);

            var loaded = converter.Deserialize(converter.Serialize(RootWith(entity)));
            var loadedAgain = converter.Deserialize(converter.Serialize(loaded));

            using (new AssertionScope()) {
                Definitions(Find(loaded, type)).Should().Equal(expected, "a save and a load give every definition back");
                Definitions(Find(loadedAgain, type)).Should().Equal(expected, "so does a second save and load");
            }
        }
    }
}
