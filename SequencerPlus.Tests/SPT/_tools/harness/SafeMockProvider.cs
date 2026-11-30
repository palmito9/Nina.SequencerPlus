using Moq;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace SPTestHarness {

    public class SafeMockProvider : LookupOrFallbackDefaultValueProvider {
        public static readonly SafeMockProvider Instance = new SafeMockProvider();

        protected override object GetFallbackDefaultValue(Type type, Mock mock) {
            return Make(type);
        }

        public object Make(Type type) {
            if (type == typeof(void) || type == typeof(object) || type == typeof(string)) return null;
            if (type.IsValueType) return Activator.CreateInstance(type);
            if (type.IsArray) return Array.CreateInstance(type.GetElementType(), 0);
            if (type == typeof(Task)) return Task.CompletedTask;
            if (type.IsGenericType) {
                var gd = type.GetGenericTypeDefinition();
                var ga = type.GetGenericArguments();
                if (gd == typeof(Task<>)) {
                    var inner = Make(ga[0]);
                    var fromResult = typeof(Task).GetMethod(nameof(Task.FromResult)).MakeGenericMethod(ga[0]);
                    return fromResult.Invoke(null, new[] { inner });
                }
                if (gd == typeof(IEnumerable<>) || gd == typeof(IList<>) || gd == typeof(ICollection<>) || gd == typeof(IReadOnlyList<>) || gd == typeof(IReadOnlyCollection<>)) {
                    return Activator.CreateInstance(typeof(List<>).MakeGenericType(ga[0]));
                }
                if (gd == typeof(IDictionary<,>) || gd == typeof(IReadOnlyDictionary<,>)) {
                    return Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(ga));
                }
            }
            if (typeof(Delegate).IsAssignableFrom(type)) return null;
            if (type.IsInterface || type.IsAbstract) {
                try {
                    var m = (Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(type));
                    m.DefaultValueProvider = this;
                    return m.Object;
                } catch {
                    return null;
                }
            }
            var ctor = type.GetConstructor(BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
            if (ctor != null) {
                try { return ctor.Invoke(null); } catch { return null; }
            }
            return null;
        }
    }
}
