using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using NINA.Astrometry;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Serialization;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Utility.DateTimeProvider;
using NUnit.Framework;
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // The SPT suite (SPT\: the Sequencer+ v4 test sequences for NINA 3.3) loads the way NINA loads a sequence
    // or a template, through SequenceJsonConverter.DeserializeFromFile with the S+ upgrader registered, and no
    // entity anywhere in it comes back unknown (Deep Sky Object containers: see NativeAstrometryAvailable).
    //
    // The factory hands out clones of prototypes, as NINA's SequencerFactory does, and builds each prototype as
    // MEF builds NINA's, through its [ImportingConstructor], with mocked services.
    // SequencerPlusUpgraderStage8Tests.FakeSequencerFactory creates fresh instances through parameterless
    // constructors instead: most NINA and S+ instructions have none, and a fresh NINA Variable has no
    // OriginalExpr (only a clone gets one), so all of them would come back unknown. As in NINA, S+ reads the
    // profile through SequencerPlusPlugin.ProfileService, and Interrupt, Autofocus and DIY Meridian Flip
    // Trigger read WPF resources in field initializers, so the fixture provides both, the Application as
    // EditorHistoryInterruptTriggerTests does.
    // ----------------------------------------------------------
    [TestFixture]
    public class SptLoadTests {

        private static readonly FieldInfo AppInstance = typeof(Application).GetField("_appInstance", BindingFlags.Static | BindingFlags.NonPublic)!;
        private static readonly FieldInfo AppCreated = typeof(Application).GetField("_appCreatedInThisAppDomain", BindingFlags.Static | BindingFlags.NonPublic)!;

        private static readonly string[] WpfResources = { "HourglassSVG", "CameraSVG", "GuiderSVG", "MeridianFlipSVG", "PlatesolveSVG" };

        private const string DeepSkyObjectContainerType = "NINA.Sequencer.Container.DeepSkyObjectContainer, NINA.Sequencer";

        private static readonly HashSet<string> UnknownTypes = new(StringComparer.Ordinal) {
            "NINA.Sequencer.SequenceItem.UnknownSequenceItem",
            "NINA.Sequencer.Container.UnknownSequenceContainer",
            "NINA.Sequencer.Conditions.UnknownSequenceCondition",
            "NINA.Sequencer.Trigger.UnknownSequenceTrigger"
        };

        private static readonly HashSet<string> WalkedSeparately = new(StringComparer.Ordinal) {
            "Parent", "PseudoParent", "Root", "Context", "Items", "Conditions", "Triggers"
        };

        private bool createdApplication;
        private IProfileService? savedProfileService;

        [OneTimeSetUp]
        public void ProvideWpfResources() {
            var thread = new Thread(() => {
                if (Application.Current == null) {
                    AppCreated.SetValue(null, false);
                    _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    createdApplication = true;
                }
                foreach (var key in WpfResources) {
                    if (Application.Current!.Resources[key] == null) {
                        var geometry = new GeometryGroup();
                        geometry.Freeze();
                        Application.Current.Resources[key] = geometry;
                    }
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
        }

        [OneTimeTearDown]
        public void RemoveWpfApplication() {
            if (!createdApplication) return;
            AppInstance.SetValue(null, null);
            AppCreated.SetValue(null, false);
        }

        [SetUp]
        public void SetUp() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
            savedProfileService = SequencerPlusPlugin.ProfileService;
        }

        [TearDown]
        public void TearDown() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
            SequencerPlusPlugin.ProfileService = savedProfileService;
        }

        [Test]
        public void SptSequencesAndTemplates_LoadWithoutUnknownEntities() {
            var spt = Path.Combine(FindRepositoryRoot(), "SequencerPlus.Tests", "SPT");
            var sequences = Directory.GetFiles(spt, "SPT-*.json");
            var templates = Directory.GetFiles(Path.Combine(spt, "Templates"), "*.template.json");
            sequences.Should().HaveCount(14);
            templates.Should().HaveCount(10);

            var factory = new SptFactory();
            factory.Upgraders.Add(new SequencerPlusUpgrader { Name = "SequencerPlus", AssemblyName = "NINA.Plugin.SequencerPlus" });
            SequencerPlusPlugin.ProfileService = (IProfileService)factory.Service(typeof(IProfileService))!;
            var converter = new SequenceJsonConverter(factory);
            var astrometry = NativeAstrometryAvailable();
            var unknown = new List<string>();
            int dsoContainers = 0, dsoUnknown = 0;
            foreach (var file in sequences.Concat(templates).OrderBy(f => f, StringComparer.Ordinal)) {
                dsoContainers += Regex.Matches(File.ReadAllText(file), Regex.Escape($"\"$type\": \"{DeepSkyObjectContainerType}\"")).Count;
                var root = converter.DeserializeFromFile(file);
                root.Should().NotBeNull(file);
                foreach (var (entity, path) in Entities(root, string.Empty, new HashSet<object>(ReferenceEqualityComparer.Instance))) {
                    if (!UnknownTypes.Contains(entity.GetType().FullName!)) continue;
                    if (!astrometry && entity.Name == DeepSkyObjectContainerType) {
                        dsoUnknown++;
                    } else {
                        unknown.Add($"{Path.GetFileName(file)}: {path}");
                    }
                }
            }

            unknown.Should().BeEmpty("every SPT entity is a Sequencer+ v4 or NINA 3.3 type; unknown:{0}{1}",
                Environment.NewLine, string.Join(Environment.NewLine, unknown));
            if (!astrometry) {
                dsoUnknown.Should().Be(dsoContainers, "without NINA's native astrometry each Deep Sky Object container, and nothing else, fails to load");
            }
        }

        // Loading a Deep Sky Object container computes its target's moon separation (InputTarget.OnDeserialized),
        // through NINA's native SOFA and NOVAS libraries in External\x64 next to the binaries. NINA's packages do
        // not ship them, so without them (CI, a plain build) those containers, and only those, load as unknown
        // items. Copied from a NINA 3.3 install into the test output, they make the check complete; the SPT
        // harness, which runs with them, loads every SPT file without an unknown entity.
        private static bool NativeAstrometryAvailable() {
            try {
                AstroUtil.GetMoonPosition(DateTime.UtcNow, new ObserverInfo());
                return true;
            } catch (Exception e) when (e is DllNotFoundException || e.InnerException is DllNotFoundException) {
                return false;
            }
        }

        // Items, conditions and triggers, and every entity a serialized property holds (If Fails,
        // trigger runners, Send via Ground Station, ...).
        private static IEnumerable<(ISequenceEntity Entity, string Path)> Entities(object? node, string path, HashSet<object> seen) {
            if (node == null || !seen.Add(node)) yield break;
            if (node is ISequenceEntity entity) {
                var name = $"{entity.Name}<{entity.GetType().Name}>";
                path = path.Length == 0 ? name : path + " / " + name;
                yield return (entity, path);
            }
            if (node is IConditionable conditionable) {
                foreach (var condition in conditionable.GetConditionsSnapshot())
                    foreach (var e in Entities(condition, path, seen)) yield return e;
            }
            if (node is ITriggerable triggerable) {
                foreach (var trigger in triggerable.GetTriggersSnapshot())
                    foreach (var e in Entities(trigger, path, seen)) yield return e;
            }
            if (node is ISequenceContainer container) {
                foreach (var item in container.GetItemsSnapshot())
                    foreach (var e in Entities(item, path, seen)) yield return e;
            }
            foreach (var property in node.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) {
                if (property.GetIndexParameters().Length > 0 || WalkedSeparately.Contains(property.Name)
                        || !Attribute.IsDefined(property, typeof(JsonPropertyAttribute), true)) continue;
                object? value;
                try { value = property.GetValue(node); } catch { continue; }
                if (value is ISequenceEntity) {
                    foreach (var e in Entities(value, path, seen)) yield return e;
                } else if (value is IEnumerable values && value is not string) {
                    foreach (var element in values.OfType<ISequenceEntity>().ToList())
                        foreach (var e in Entities(element, path, seen)) yield return e;
                }
            }
        }

        private static string FindRepositoryRoot() {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SequencerPlus.sln"))) {
                directory = directory.Parent;
            }
            return directory?.FullName ?? throw new DirectoryNotFoundException("SequencerPlus.sln not found above " + AppContext.BaseDirectory);
        }

        private sealed class SptFactory : ISequencerFactory {
            public IList<ISequenceCondition> Conditions { get; } = new List<ISequenceCondition>();
            public IList<ISequenceContainer> Container { get; } = new List<ISequenceContainer>();
            public IList<ISequenceItem> Items { get; } = new List<ISequenceItem>();
            public IList<ISequenceTrigger> Triggers { get; } = new List<ISequenceTrigger>();
            public IList<IDateTimeProvider> DateTimeProviders { get; } = new List<IDateTimeProvider>();
            public IList<ISequenceEntityUpgrader> Upgraders { get; } = new List<ISequenceEntityUpgrader>();
            public System.ComponentModel.ICollectionView ItemsView { get; } = null!;
            public System.ComponentModel.ICollectionView InstructionsView { get; } = null!;
            public System.ComponentModel.ICollectionView ConditionsView { get; } = null!;
            public System.ComponentModel.ICollectionView TriggersView { get; } = null!;
            public string ViewFilter { get; set; } = "";

            private readonly Dictionary<Type, ICloneable> prototypes = new();
            private readonly Dictionary<Type, object?> services = new();

            public SptFactory() {
                foreach (var type in typeof(ISequenceItem).Assembly.GetTypes()
                             .Where(t => !t.IsAbstract && !t.IsInterface && typeof(IDateTimeProvider).IsAssignableFrom(t))) {
                    DateTimeProviders.Add((IDateTimeProvider)Create(type));
                }
            }

            public T GetCondition<T>() where T : ISequenceCondition => (T)Prototype(typeof(T)).Clone();

            public T GetContainer<T>() where T : ISequenceContainer => (T)Prototype(typeof(T)).Clone();

            public T GetItem<T>() where T : ISequenceItem => (T)Prototype(typeof(T)).Clone();

            public T GetTrigger<T>() where T : ISequenceTrigger => (T)Prototype(typeof(T)).Clone();

            public object? Service(Type type) {
                if (!services.TryGetValue(type, out var service)) {
                    service = ServiceDefaults.Instance.Make(type);
                    services.Add(type, service);
                }
                return service;
            }

            private ICloneable Prototype(Type type) {
                if (!prototypes.TryGetValue(type, out var prototype)) {
                    prototype = (ICloneable)Create(type);
                    prototypes.Add(type, prototype);
                }
                return prototype;
            }

            private object Create(Type type) {
                var constructor = type.GetConstructors().FirstOrDefault(c => c.IsDefined(typeof(ImportingConstructorAttribute), false))
                                  ?? type.GetConstructor(Type.EmptyTypes)
                                  ?? type.GetConstructors().OrderBy(c => c.GetParameters().Length).First();
                return constructor.Invoke(constructor.GetParameters().Select(p => Service(p.ParameterType)).ToArray());
            }
        }

        // Moq's DefaultValue.Mock also proxies classes and fails on those without a default constructor (NINA's
        // CustomHorizon, for one). Like the harness's SafeMockProvider, this mocks interfaces only.
        private sealed class ServiceDefaults : LookupOrFallbackDefaultValueProvider {
            public static readonly ServiceDefaults Instance = new();

            protected override object? GetFallbackDefaultValue(Type type, Mock mock) => Make(type);

            public object? Make(Type type) {
                if (type == typeof(void) || type == typeof(object) || type == typeof(string)) return null;
                if (type.IsValueType) return Activator.CreateInstance(type);
                if (type.IsArray) return System.Array.CreateInstance(type.GetElementType()!, 0);
                if (type == typeof(Task)) return Task.CompletedTask;
                if (type.IsGenericType) {
                    var definition = type.GetGenericTypeDefinition();
                    var arguments = type.GetGenericArguments();
                    if (definition == typeof(Task<>)) {
                        return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(arguments[0]).Invoke(null, new[] { Make(arguments[0]) });
                    }
                    if (definition == typeof(IEnumerable<>) || definition == typeof(IList<>) || definition == typeof(ICollection<>)
                            || definition == typeof(IReadOnlyList<>) || definition == typeof(IReadOnlyCollection<>)) {
                        return Activator.CreateInstance(typeof(List<>).MakeGenericType(arguments[0]));
                    }
                    if (definition == typeof(IDictionary<,>) || definition == typeof(IReadOnlyDictionary<,>)) {
                        return Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(arguments));
                    }
                }
                if (typeof(Delegate).IsAssignableFrom(type)) return null;
                if (type.IsInterface || type.IsAbstract) {
                    try {
                        var mock = (Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(type))!;
                        mock.DefaultValueProvider = this;
                        return mock.Object;
                    } catch {
                        return null;
                    }
                }
                var constructor = type.GetConstructor(Type.EmptyTypes);
                if (constructor == null) return null;
                try { return constructor.Invoke(null); } catch { return null; }
            }
        }
    }
}
