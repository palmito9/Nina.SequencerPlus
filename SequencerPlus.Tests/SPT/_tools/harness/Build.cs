using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using System;
using System.Linq;
using System.Reflection;

namespace SPTestHarness {

    public static class Build {

        public static object Create(Type t) {
            var f = Env.Factory;
            string method;
            if (typeof(ISequenceTrigger).IsAssignableFrom(t) && f.Triggers.Any(x => x.GetType() == t)) method = nameof(HarnessFactory.GetTrigger);
            else if (typeof(ISequenceCondition).IsAssignableFrom(t) && f.Conditions.Any(x => x.GetType() == t)) method = nameof(HarnessFactory.GetCondition);
            else if (typeof(ISequenceContainer).IsAssignableFrom(t) && f.Container.Any(x => x.GetType() == t)) method = nameof(HarnessFactory.GetContainer);
            else if (typeof(ISequenceItem).IsAssignableFrom(t) && f.Items.Any(x => x.GetType() == t)) method = nameof(HarnessFactory.GetItem);
            else throw new InvalidOperationException("No prototype for " + t.FullName);
            var m = typeof(HarnessFactory).GetMethod(method).MakeGenericMethod(t);
            var obj = m.Invoke(f, null);
            if (obj == null) throw new InvalidOperationException("Factory returned null for " + t.FullName);
            return obj;
        }

        public static T Create<T>() => (T)Create(typeof(T));

        public static Type T(string fullName) {
            var t = Env.PluginAssembly.GetType(fullName) ?? Env.NinaSequencer.GetType(fullName);
            if (t == null) throw new InvalidOperationException("Type not found: " + fullName);
            return t;
        }

        public static object Create(string fullName) => Create(T(fullName));

        public static void Attach(ISequenceContainer parent, object child) {
            switch (child) {
                case ISequenceTrigger trig:
                    ((ITriggerable)parent).Add(trig);
                    break;
                case ISequenceCondition cond:
                    ((IConditionable)parent).Add(cond);
                    break;
                case ISequenceItem item:
                    parent.Add(item);
                    break;
                default:
                    throw new InvalidOperationException("Cannot attach " + child?.GetType().FullName);
            }
        }

        public static PropertyInfo Prop(object o, string name) {
            var p = o.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy);
            if (p == null) throw new InvalidOperationException($"Property {name} not found on {o.GetType().FullName}");
            return p;
        }

        public static object Get(object o, string name) => Prop(o, name).GetValue(o);

        public static void Set(object o, string name, object value) {
            var p = Prop(o, name);
            if (value != null && !p.PropertyType.IsInstanceOfType(value)) {
                if (p.PropertyType.IsEnum) value = Enum.Parse(p.PropertyType, value.ToString());
                else value = Convert.ChangeType(value, Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType, System.Globalization.CultureInfo.InvariantCulture);
            }
            p.SetValue(o, value);
        }

        public static Expression Expr(object o, string name, string definition) {
            var p = Prop(o, name);
            var e = p.GetValue(o) as Expression;
            if (e == null) throw new InvalidOperationException($"Expression property {name} on {o.GetType().FullName} is null");
            e.Definition = definition;
            return e;
        }
    }
}
