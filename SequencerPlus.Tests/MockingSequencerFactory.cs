using Moq;
using NINA.Astrometry;
using NINA.Astrometry.Interfaces;
using NINA.Astrometry.RiseAndSet;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Utility.DateTimeProvider;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NINA.Plugin.SequencerPlus.Tests {

    // A factory for NINA's sequence converter that builds every entity as NINA does, through its importing constructor,
    // with a Moq mock for each interface the constructor takes. Lets a test load files whose items need NINA's mediators;
    // the upgrader tests' FakeSequencerFactory builds only parameterless types.
    // NINA's time providers are its own, on a night calculator with fixed times: NINA's Wait for Time recalculates
    // without end when its provider throws. The meridian provider is left out (it needs NINA's native sidereal time).
    internal sealed class MockingSequencerFactory : ISequencerFactory {
        public IList<ISequenceCondition> Conditions { get; } = new List<ISequenceCondition>();
        public IList<ISequenceContainer> Container { get; } = new List<ISequenceContainer>();
        public IList<ISequenceItem> Items { get; } = new List<ISequenceItem>();
        public IList<ISequenceTrigger> Triggers { get; } = new List<ISequenceTrigger>();
        public IList<IDateTimeProvider> DateTimeProviders { get; } = new List<IDateTimeProvider>();
        public IList<ISequenceEntityUpgrader> Upgraders { get; } = new List<ISequenceEntityUpgrader>();
        public ICollectionView ItemsView { get; } = null!;
        public ICollectionView InstructionsView { get; } = null!;
        public ICollectionView ConditionsView { get; } = null!;
        public ICollectionView TriggersView { get; } = null!;
        public string ViewFilter { get; set; } = "";

        private static readonly DefaultValueProvider MockOrNull = new MockOrNullProvider();

        private readonly Dictionary<Type, object?> mocks = new Dictionary<Type, object?>();

        public MockingSequencerFactory() {
            var today = DateTime.Today;
            var night = (NighttimeData)RuntimeHelpers.GetUninitializedObject(typeof(NighttimeData));
            night.SunRiseAndSet = new CustomRiseAndSet(today.AddHours(6), today.AddHours(18));
            night.CivilTwilightRiseAndSet = new CustomRiseAndSet(today.AddHours(5.5), today.AddHours(18.5));
            night.NauticalTwilightRiseAndSet = new CustomRiseAndSet(today.AddHours(5), today.AddHours(19));
            night.TwilightRiseAndSet = new CustomRiseAndSet(today.AddHours(4.5), today.AddHours(19.5));
            night.MoonRiseAndSet = new CustomRiseAndSet(today.AddHours(10), today.AddHours(22));
            var calculator = new Mock<INighttimeCalculator>();
            calculator.Setup(c => c.Calculate(It.IsAny<DateTime?>())).Returns(night);
            mocks[typeof(INighttimeCalculator)] = calculator.Object;
            // NINA's Trigger On Unsafe casts the icons it looks up to a GeometryGroup; a plain mock gives null.
            mocks[typeof(IApplicationResourceDictionary)] = new Mock<IApplicationResourceDictionary>().Object;
            foreach (var type in typeof(SunsetProvider).Assembly.GetTypes()
                    .Where(t => typeof(IDateTimeProvider).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface && t != typeof(MeridianProvider))) {
                DateTimeProviders.Add((IDateTimeProvider)Build(type));
            }
        }

        public T GetCondition<T>() where T : ISequenceCondition => (T)Build(typeof(T));

        public T GetContainer<T>() where T : ISequenceContainer => (T)Build(typeof(T));

        // As in NINA's SequencerFactory, a registered prototype is cloned: NINA's Variable sets up its original expression
        // only in Clone, and a Variable built here could not be loaded.
        public T GetItem<T>() where T : ISequenceItem => (T)(Items.FirstOrDefault(x => x.GetType() == typeof(T))?.Clone() ?? Build(typeof(T)));

        public T GetTrigger<T>() where T : ISequenceTrigger => (T)Build(typeof(T));

        // The mock this factory gives every constructor that takes a T.
        public T Service<T>() where T : class => (T)Argument(typeof(T))!;

        private object Build(Type type) {
            var constructors = type.GetConstructors();
            var constructor = constructors.FirstOrDefault(c => c.GetCustomAttributes(true).Any(a => a.GetType().Name == "ImportingConstructorAttribute"))
                ?? constructors.FirstOrDefault(c => c.GetParameters().Length == 0)
                ?? constructors.Where(c => !c.GetParameters().Any(p => p.ParameterType.IsAssignableFrom(type)))
                    .OrderByDescending(c => c.GetParameters().Length).First();
            return constructor.Invoke(constructor.GetParameters().Select(p => Argument(p.ParameterType)).ToArray());
        }

        private object? Argument(Type type) {
            if (type.IsValueType) return Activator.CreateInstance(type);
            if (!type.IsInterface) return null;
            if (!mocks.TryGetValue(type, out var value)) {
                var mock = (Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(type))!;
                mock.DefaultValueProvider = MockOrNull;
                value = mock.Object;
                mocks[type] = value;
            }
            return value;
        }

        // Moq's DefaultValue.Mock, except for a class Moq cannot derive from (NINA's CustomHorizon has no parameterless
        // constructor): it gives null where DefaultValue.Mock throws.
        private sealed class MockOrNullProvider : LookupOrFallbackDefaultValueProvider {
            protected override object GetFallbackDefaultValue(Type type, Mock mock) {
                if (type.IsValueType) return Activator.CreateInstance(type)!;
                if (!CanDerive(type)) return null!;
                var inner = (Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(type), mock.Behavior)!;
                inner.DefaultValueProvider = this;
                return inner.Object;
            }

            private static bool CanDerive(Type type) {
                if (type.IsInterface) return true;
                if (!type.IsClass || type.IsSealed || typeof(Delegate).IsAssignableFrom(type)) return false;
                var constructor = type.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                return constructor != null && (constructor.IsPublic || constructor.IsFamily || constructor.IsFamilyOrAssembly);
            }
        }
    }
}
