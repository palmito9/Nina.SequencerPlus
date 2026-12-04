using Moq;
using NINA.Core.Locale;
using NINA.Core.Utility;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Serialization;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Utility.DateTimeProvider;
using NINA.WPF.Base.Interfaces.Mediator;
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.Composition;
using System.IO;
using System.Linq;
using System.Reflection;

namespace SPTestHarness {

    public static class Env {
        public static string AppDataDir;
        public static string TemplatesDir;
        public static string SequencesDir;
        public static readonly Dictionary<Type, object> Mocks = new Dictionary<Type, object>();
        public static Mock<IProfileService> ProfileMock;
        public static SymbolBroker Broker;
        public static HarnessFactory Factory;
        public static SequenceJsonConverter Converter;
        // NINA's own resolver, shared as in NINA (IoCBindings) by the linked templates and the template controller.
        public static TemplateLinkResolver LinkResolver;
        public static Assembly NinaSequencer => typeof(ISequenceItem).Assembly;
        public static Assembly PluginAssembly;
        public static readonly List<string> InitLog = new List<string>();
        public static NINA.Plugin.SequencerPlus.SequencerPlusPlugin Manifest;

        public static void RedirectAppData(string appDataDir) {
            AppDataDir = appDataDir;
            Directory.CreateDirectory(appDataDir);
            var fakeLocalAppData = Path.Combine(appDataDir, "localappdata");
            Directory.CreateDirectory(Path.Combine(fakeLocalAppData, "NINA"));
            Environment.SetEnvironmentVariable("LOCALAPPDATA", fakeLocalAppData);
            Environment.SetEnvironmentVariable("APPDATA", Path.Combine(appDataDir, "roamingappdata"));
            var expanded = Environment.ExpandEnvironmentVariables(@"%localappdata%\NINA\NINA.sqlite");
            if (!expanded.StartsWith(appDataDir, StringComparison.OrdinalIgnoreCase)) {
                throw new InvalidOperationException("LOCALAPPDATA redirect failed: " + expanded);
            }
            CoreUtil.APPLICATIONTEMPPATH = appDataDir;
        }

        public static void Init(string templatesDir, string sequencesDir) {
            TemplatesDir = templatesDir;
            SequencesDir = sequencesDir;
            PluginAssembly = typeof(NINA.Plugin.SequencerPlus.SequencerPlusPlugin).Assembly;

            ProfileMock = new Mock<IProfileService> { DefaultValueProvider = SafeMockProvider.Instance };
            var switchSettings = new Mock<ISwitchSettings>();
            switchSettings.SetupAllProperties();
#if !NINA1037
            switchSettings.Object.KnownReadonlySwitchSymbols = new List<string>();
            switchSettings.Object.KnownWritableSwitchSymbols = new List<string>();
#endif
            ProfileMock.SetupGet(x => x.ActiveProfile.AstrometrySettings.Latitude).Returns(0);
            ProfileMock.SetupGet(x => x.ActiveProfile.AstrometrySettings.Longitude).Returns(0);
            ProfileMock.SetupGet(x => x.ActiveProfile.AstrometrySettings.Elevation).Returns(0);
            ProfileMock.SetupGet(x => x.ActiveProfile.SwitchSettings).Returns(switchSettings.Object);
            ProfileMock.SetupGet(x => x.ActiveProfile.SequenceSettings.SequencerTemplatesFolder).Returns(templatesDir);
            ProfileMock.SetupGet(x => x.ActiveProfile.SequenceSettings.DefaultSequenceFolder).Returns(sequencesDir);
            ProfileMock.SetupGet(x => x.ActiveProfile.SequenceSettings.SequencerTargetsFolder).Returns(Path.Combine(AppDataDir, "Targets"));
            ProfileMock.SetupGet(x => x.ActiveProfile.Name).Returns("HARNESS");
            ProfileMock.SetupGet(x => x.ActiveProfile.Id).Returns(Guid.Parse("11111111-2222-3333-4444-555555555555"));
            Mocks[typeof(IProfileService)] = ProfileMock.Object;

            Broker = new SymbolBroker(ProfileMock.Object, M<ISwitchMediator>(), M<IWeatherDataMediator>(), M<ICameraMediator>(), M<IDomeMediator>(),
                M<IFlatDeviceMediator>(), M<IFilterWheelMediator>(), M<IRotatorMediator>(), M<ISafetyMonitorMediator>(), M<IFocuserMediator>(),
                M<ITelescopeMediator>(), M<IGuiderMediator>(), M<IImagingMediator>());
            Mocks[typeof(ISymbolBroker)] = Broker;
            Mocks[typeof(SymbolBroker)] = Broker;

            HarnessNavigation.Create();
            Mocks[typeof(NINA.Sequencer.Interfaces.Mediator.ISequenceMediator)] = HarnessNavigation.Mediator;
            LinkResolver = new TemplateLinkResolver();
            Mocks[typeof(ITemplateLinkResolver)] = LinkResolver;

            DisablePluginSettingsUpgrade();
            try {
                Manifest = CreatePluginManifest();
                InitLog.Add("Plugin manifest constructed");
            } catch (Exception ex) {
                InitLog.Add("Plugin manifest FAILED: " + (ex.InnerException ?? ex));
            }
            Factory = new HarnessFactory();
            Factory.Populate(new[] { NinaSequencer, PluginAssembly });
            Factory.AddDateTimeProviders(NinaSequencer);
            Converter = new SequenceJsonConverter(Factory);
            HarnessNavigation.S2VM.SequencerFactory = Factory;
        }

        public static async System.Threading.Tasks.Task StartTemplateController() {
            Directory.CreateDirectory(TemplatesDir);
            var tc = new TemplateController(Converter, ProfileMock.Object, LinkResolver);
            HarnessNavigation.S2VM.TemplateController = tc;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            await System.Threading.Tasks.Task.Delay(300);
            while (tc.TemplatesLoading && sw.Elapsed.TotalSeconds < 60) {
                await System.Threading.Tasks.Task.Delay(100);
            }
            InitLog.Add($"TemplateController loaded {tc.Templates.Count} templates from {TemplatesDir} in {sw.Elapsed.TotalSeconds:F1}s (loading={tc.TemplatesLoading})");
            foreach (var t in tc.Templates) InitLog.Add($"  template '{t.Container.Name}' ({t.Container.GetType().Name}) group={t.Group}");
        }

        public static ISequenceContainer LoadFile(string path) {
#if NINA1037
            return Converter.Deserialize(File.ReadAllText(path), path);
#else
            return Converter.DeserializeFromFile(path);
#endif
        }

        public static T M<T>() where T : class => (T)GetMock(typeof(T));

        public static object GetMock(Type t) {
            if (Mocks.TryGetValue(t, out var existing)) return existing;
            object value = null;
            if (t.IsGenericType && (t.GetGenericTypeDefinition() == typeof(IList<>) || t.GetGenericTypeDefinition() == typeof(IEnumerable<>) || t.GetGenericTypeDefinition() == typeof(ICollection<>))) {
                value = Activator.CreateInstance(typeof(List<>).MakeGenericType(t.GetGenericArguments()[0]));
            } else if (t.IsInterface || t.IsAbstract) {
                var mock = (Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(t));
                mock.DefaultValueProvider = SafeMockProvider.Instance;
                value = mock.Object;
            } else if (t.IsValueType) {
                value = Activator.CreateInstance(t);
            } else if (t == typeof(string)) {
                value = string.Empty;
            } else {
                try {
                    value = Activator.CreateInstance(t);
                } catch {
                    var mock = (Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(t));
                    mock.DefaultValueProvider = SafeMockProvider.Instance;
                    value = mock.Object;
                }
            }
            Mocks[t] = value;
            return value;
        }

        private static void DisablePluginSettingsUpgrade() {
            var settingsType = PluginAssembly.GetType("NINA.Plugin.SequencerPlus.Properties.Settings");
            if (settingsType == null) { InitLog.Add("Settings type not found"); return; }
            var def = settingsType.GetProperty("Default", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null);
            var prop = settingsType.GetProperty("UpdateSettings", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (def != null && prop != null) {
                prop.SetValue(def, false);
                InitLog.Add("Plugin Settings.UpdateSettings forced to false (in memory only)");
            }
        }

        public static NINA.Plugin.SequencerPlus.SequencerPlusPlugin CreatePluginManifest() {
            var t = typeof(NINA.Plugin.SequencerPlus.SequencerPlusPlugin);
            var ctor = t.GetConstructors().First(c => c.GetCustomAttribute<ImportingConstructorAttribute>() != null);
            var args = ctor.GetParameters().Select(p => GetMock(p.ParameterType)).ToArray();
            return (NINA.Plugin.SequencerPlus.SequencerPlusPlugin)ctor.Invoke(args);
        }
    }

    public class ExportInfo {
        public Type Type;
        public Type Contract;
        public IDictionary<string, object> Metadata = new Dictionary<string, object>();
        public string Assembly => Type.Assembly.GetName().Name;
        public string TypeString => $"{Type.FullName}, {Assembly}";
    }

    public class HarnessFactory : ISequencerFactory {
        public IList<ISequenceCondition> Conditions { get; } = new List<ISequenceCondition>();
        public IList<ISequenceContainer> Container { get; } = new List<ISequenceContainer>();
        public IList<ISequenceItem> Items { get; } = new List<ISequenceItem>();
        public IList<ISequenceTrigger> Triggers { get; } = new List<ISequenceTrigger>();
        public IList<IDateTimeProvider> DateTimeProviders { get; } = new List<IDateTimeProvider>();
        public IList<ISequenceEntityUpgrader> Upgraders { get; } = new List<ISequenceEntityUpgrader>();
        public ICollectionView ItemsView => null;
        public ICollectionView InstructionsView => null;
        public ICollectionView ConditionsView => null;
        public ICollectionView TriggersView => null;
        public string ViewFilter { get; set; } = string.Empty;
        public readonly List<ExportInfo> Exports = new List<ExportInfo>();
        public readonly List<string> Failures = new List<string>();

        public T GetContainer<T>() where T : ISequenceContainer {
            return (T)(Container.FirstOrDefault(x => x.GetType() == typeof(T))?.Clone() ?? default(T));
        }

        public T GetItem<T>() where T : ISequenceItem {
            return (T)(Items.FirstOrDefault(x => x.GetType() == typeof(T))?.Clone() ?? default(T));
        }

        public T GetCondition<T>() where T : ISequenceCondition {
            return (T)(Conditions.FirstOrDefault(x => x.GetType() == typeof(T))?.Clone() ?? default(T));
        }

        public T GetTrigger<T>() where T : ISequenceTrigger {
            return (T)(Triggers.FirstOrDefault(x => x.GetType() == typeof(T))?.Clone() ?? default(T));
        }

        public static IEnumerable<Type> SafeTypes(Assembly a) {
            try { return a.GetTypes(); } catch (ReflectionTypeLoadException e) { return e.Types.Where(t => t != null); }
        }

        public static List<ExportInfo> FindExports(Assembly a) {
            var list = new List<ExportInfo>();
            foreach (var t in SafeTypes(a)) {
                if (t.IsAbstract || t.IsInterface) continue;
                var meta = new Dictionary<string, object>();
                foreach (var md in t.GetCustomAttributes<ExportMetadataAttribute>(false)) {
                    meta[md.Name] = md.Value;
                }
                foreach (var ea in t.GetCustomAttributes<ExportAttribute>(false)) {
                    if (ea.ContractType == null) continue;
                    list.Add(new ExportInfo { Type = t, Contract = ea.ContractType, Metadata = meta });
                }
            }
            return list;
        }

        private static string GrabLabel(string label) {
            if (label.StartsWith("Lbl_")) return Loc.Instance[label];
            return label;
        }

        private readonly Dictionary<Type, object> instances = new Dictionary<Type, object>();

        private object Instantiate(Type t) {
            if (instances.TryGetValue(t, out var existing)) return existing;
            var ctor = t.GetConstructors().FirstOrDefault(c => c.GetCustomAttribute<ImportingConstructorAttribute>() != null)
                       ?? t.GetConstructor(Type.EmptyTypes)
                       ?? t.GetConstructors().OrderBy(c => c.GetParameters().Length).First();
            var args = ctor.GetParameters().Select(p => Env.GetMock(p.ParameterType)).ToArray();
            var obj = ctor.Invoke(args);
            instances[t] = obj;
            return obj;
        }

        public void AddDateTimeProviders(Assembly a) {
            foreach (var t in SafeTypes(a)) {
                if (t.IsAbstract || t.IsInterface || !typeof(IDateTimeProvider).IsAssignableFrom(t)) continue;
                if (DateTimeProviders.Any(x => x.GetType() == t)) continue;
                try {
                    var ctor = t.GetConstructors().OrderBy(c => c.GetParameters().Length).FirstOrDefault();
                    if (ctor == null) continue;
                    var args = ctor.GetParameters().Select(p => Env.GetMock(p.ParameterType)).ToArray();
                    DateTimeProviders.Add((IDateTimeProvider)ctor.Invoke(args));
                } catch (Exception ex) {
                    Failures.Add($"DateTimeProvider {t.FullName}: {(ex.InnerException ?? ex).Message}");
                }
            }
        }

        public void Populate(IEnumerable<Assembly> assemblies) {
            var wanted = new[] { typeof(ISequenceItem), typeof(ISequenceContainer), typeof(ISequenceCondition), typeof(ISequenceTrigger), typeof(IDateTimeProvider), typeof(ISequenceEntityUpgrader) };
            foreach (var a in assemblies) {
                foreach (var e in FindExports(a)) {
                    if (!wanted.Contains(e.Contract)) continue;
                    Exports.Add(e);
                    object obj;
                    try {
                        obj = Instantiate(e.Type);
                    } catch (Exception ex) {
                        Failures.Add($"{e.TypeString} as {e.Contract.Name}: {(ex.InnerException ?? ex).GetType().Name}: {(ex.InnerException ?? ex).Message}");
                        continue;
                    }
                    if (obj is ISequenceEntityUpgrader upg && string.IsNullOrEmpty(upg.Name) && e.Metadata.TryGetValue("Name", out var upName)) {
                        upg.Name = upName.ToString();
                    }
                    if (obj is ISequenceEntity entity && e.Contract != typeof(IDateTimeProvider)) {
                        try {
                            if (e.Metadata.TryGetValue("Name", out var n)) entity.Name = GrabLabel(n.ToString());
                            if (e.Metadata.TryGetValue("Description", out var d)) entity.Description = GrabLabel(d.ToString());
                            if (e.Metadata.TryGetValue("Category", out var c)) entity.Category = GrabLabel(c.ToString());
                            entity.SymbolBroker = Env.Broker;
                        } catch (Exception ex) {
                            Failures.Add($"{e.TypeString} metadata: {ex.Message}");
                        }
                    }
                    if (e.Contract == typeof(ISequenceItem) && obj is ISequenceItem si && !Items.Contains(si)) Items.Add(si);
                    else if (e.Contract == typeof(ISequenceContainer) && obj is ISequenceContainer sc && !Container.Contains(sc)) Container.Add(sc);
                    else if (e.Contract == typeof(ISequenceCondition) && obj is ISequenceCondition cond && !Conditions.Contains(cond)) Conditions.Add(cond);
                    else if (e.Contract == typeof(ISequenceTrigger) && obj is ISequenceTrigger trig && !Triggers.Contains(trig)) Triggers.Add(trig);
                    else if (e.Contract == typeof(IDateTimeProvider) && obj is IDateTimeProvider dtp && !DateTimeProviders.Contains(dtp)) DateTimeProviders.Add(dtp);
                    else if (e.Contract == typeof(ISequenceEntityUpgrader) && obj is ISequenceEntityUpgrader up && !Upgraders.Contains(up)) Upgraders.Add(up);
                }
            }
        }
    }
}
