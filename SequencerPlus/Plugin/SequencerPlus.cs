using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.ComponentModel.Composition;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using Newtonsoft.Json;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Plugin;
using NINA.Plugin.Interfaces;
using NINA.Plugin.SequencerPlus.Properties;
using NINA.Plugin.SequencerPlus.ViewModels;
using NINA.Profile;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.Mediator;
using NINA.Sequencer.SequenceItem;
using NINA.ViewModel.Sequencer;
using NINA.WPF.Base.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.ViewModel;
using Settings = NINA.Plugin.SequencerPlus.Properties.Settings;

namespace NINA.Plugin.SequencerPlus {

    [Export(typeof(IPluginManifest))]
    public class SequencerPlusPlugin : PluginBase, INotifyPropertyChanged {

        private const string ProfileGlobalVariablesSettingKey = "ProfileGlobalConstants";
        public const string SymbolProviderName = "SequencerPlus";

        private static IPluginOptionsAccessor PluginSettings;
        public static IProfileService ProfileService;
        private static ISequenceMediator SequenceMediator;
        public static IFilterWheelMediator FilterWheelMediator;
        protected static ISequenceNavigationVM sequenceNavigationVM;
        private protected static ISequence2VM s2vm;

        private static ISymbolBroker SymbolBrokerVM;
        public static ISymbolBroker SymbolBroker => SymbolBrokerVM;
        private readonly HashSet<string> registeredProfileGlobalSymbols = new HashSet<string>(StringComparer.Ordinal);
        private bool loadingProfileGlobalVariables;
        private static NINA.Sequencer.Conditions.ConditionWatchdog environmentWatchdog;
        private static bool environmentRefreshOnStart;
        private static NINA.Sequencer.Conditions.ConditionWatchdog roofWatchdog;
        private static NINA.Sequencer.Conditions.ConditionWatchdog powerupsWatchdog;
        private readonly IImageSaveMediator imageSaveMediator;

        public ObservableCollection<ProfileVariable> ProfileGlobalVariables { get; } = new ObservableCollection<ProfileVariable>();

        public static SequencerPlusPlugin Plugin { get; private set; }
        public static ISymbolProvider SymbolProvider { get; private set; }

        public ICommand OpenRoofFilePathDiagCommand { get; private set; }
        public ICommand AddProfileGlobalVariableCommand { get; private set; }
        public ICommand RemoveProfileGlobalVariableCommand { get; private set; }

        [ImportingConstructor]
        public SequencerPlusPlugin(IProfileService profileService, IOptionsVM options, IImageSaveMediator imageSaveMediator,
            ISwitchMediator switchMediator, IWeatherDataMediator weatherDataMediator, ICameraMediator cameraMediator, IDomeMediator domeMediator,
            IFlatDeviceMediator flatMediator, IFilterWheelMediator filterWheelMediator, IRotatorMediator rotatorMediator, ISafetyMonitorMediator safetyMonitorMediator,
            IFocuserMediator focuserMediator, ITelescopeMediator telescopeMediator, IImagingMediator imagingMediator, ISequenceMediator sequenceMediator, IMessageBroker messageBroker,
            IGuiderMediator guiderMediator, ISymbolBroker symbolBroker) {

#if DEBUG
            NinaDebugNoiseFilter.Install();
#endif

            if (Settings.Default.UpdateSettings) {
                Settings.Default.Upgrade();
                Settings.Default.UpdateSettings = false;
                CoreUtil.SaveSettings(Settings.Default);
            }

            PluginSettings = new PluginOptionsAccessor(profileService, Guid.Parse(this.Identifier));
            ProfileService = profileService;
            profileService.ProfileChanged += ProfileService_ProfileChanged;
            SequenceMediator = sequenceMediator;
            FilterWheelMediator = filterWheelMediator;
            SymbolBrokerVM = symbolBroker;

            this.imageSaveMediator = imageSaveMediator;
            imageSaveMediator.BeforeFinalizeImageSaved += ImageSaveMediator_BeforeFinalizeImageSaved;

            OpenRoofFilePathDiagCommand = new RelayCommand(OpenRoofFilePathDiag);
            AddProfileGlobalVariableCommand = new RelayCommand(AddProfileGlobalVariable);
            RemoveProfileGlobalVariableCommand = new RelayCommand(RemoveProfileGlobalVariable);

            Plugin = this;
            SymbolProvider = symbolBroker.RegisterSymbolProvider(SymbolProviderName);

            SymbolProvider.RegisterFunction(new SymbolFunction(
                "array_length", SymbolProviderName,
                "Returns the length of an Array, or -1 if the Array does not exist",
                "array_length('MyArray')",
                ArrayLengthImpl, 1, 1, false));
            SymbolProvider.RegisterFunction(new SymbolFunction(
                "array_sum", SymbolProviderName,
                "Returns the sum of the values in an Array, or -1 if the Array does not exist",
                "array_sum('MyArray')",
                ArraySumImpl, 1, 1, false));
            SymbolProvider.RegisterFunction(new SymbolFunction(
                "array_average", SymbolProviderName,
                "Returns the average of the values in an Array, or -1 if the Array does not exist",
                "array_average('MyArray')",
                ArrayAverageImpl, 1, 1, false));
            SymbolProvider.RegisterFunction(new SymbolFunction(
                "string_concat", SymbolProviderName,
                "Returns the concatenation of any number of Strings",
                "string_concat('MyArray', ' has a name of ', arrayName)",
                StringConcatImpl, 2, 10, false));
            SymbolProvider.RegisterFunction(new SymbolFunction(
                "format", SymbolProviderName,
                "Formats a numeric value using standard .NET format strings",
                "format(3.14159, 'F2') returns '3.14'",
                FormatImpl, 2, 2, false));
            RegisterV3Functions(SymbolProvider);
            environmentWatchdog?.Cancel();
            environmentWatchdog = new NINA.Sequencer.Conditions.ConditionWatchdog(RefreshEnvironmentSymbols, TimeSpan.FromSeconds(5));
            environmentWatchdog.Start();
            roofWatchdog?.Cancel();
            roofWatchdog = new NINA.Sequencer.Conditions.ConditionWatchdog(RefreshRoofStatus, TimeSpan.FromSeconds(5));
            roofWatchdog.Start();
            MoonSeparationSymbol.Start(symbolBroker, SymbolProvider, () => MoonSeparationSymbol.ObserverOf(ProfileService));
            powerupsWatchdog?.Cancel();
            powerupsWatchdog = new NINA.Sequencer.Conditions.ConditionWatchdog(CheckPowerupsOverlap, TimeSpan.FromSeconds(5));
            powerupsWatchdog.Start();

            Conversion = new ConversionViewModel(profileService);

            ReloadAndSyncProfileGlobalVariables();
            Application.Current?.Dispatcher?.BeginInvoke((Action)delegate {
                ReloadAndSyncProfileGlobalVariables();
            }, DispatcherPriority.Background);
        }

        public override Task Teardown() {
            ProfileService.ProfileChanged -= ProfileService_ProfileChanged;
            imageSaveMediator.BeforeFinalizeImageSaved -= ImageSaveMediator_BeforeFinalizeImageSaved;
            environmentWatchdog?.Cancel();
            if (environmentRefreshOnStart && s2vm != null) {
                s2vm.SequenceStarting -= RefreshEnvironmentSymbolsOnStart;
                environmentRefreshOnStart = false;
            }
            EnvironmentSymbols.Publish(SymbolProvider, System.Array.Empty<string>());
            roofWatchdog?.Cancel();
            RoofStatusSymbol.Unpublish();
            MoonSeparationSymbol.Stop();
            powerupsWatchdog?.Cancel();
            foreach (string item in registeredProfileGlobalSymbols.ToList()) {
                SymbolProvider.RemoveSymbol(item);
            }
            registeredProfileGlobalSymbols.Clear();
            return base.Teardown();
        }

        private Task ImageSaveMediator_BeforeFinalizeImageSaved(object sender, BeforeFinalizeImageSavedEventArgs e) {
            foreach (AddImagePattern.ImagePatternExpr pe in AddImagePattern.ImagePatterns) {
                ImagePattern p = pe.Pattern;
                NINA.Sequencer.Logic.Expression expr = pe.Expr;
                if (expr == null || expr.Context == null || expr.Context.Parent == null) continue;
                expr.Evaluate();
                string v = (expr.Error != null) ? "ERROR" : expr.ValueString;
                e.AddImagePattern(new ImagePattern(p.Key, p.Description, p.Category) { Value = v });
            }
            return Task.CompletedTask;
        }

        public static ISequenceItem GetRunningItem() {
            if (SequenceMediator == null) return null;
            if (sequenceNavigationVM == null) {
                FieldInfo fi = SequenceMediator.GetType().GetField("sequenceNavigation", BindingFlags.Instance | BindingFlags.NonPublic);
                if (fi != null) {
                    sequenceNavigationVM = (ISequenceNavigationVM)fi.GetValue(SequenceMediator);
                    s2vm = sequenceNavigationVM.Sequence2VM;
                }
            } else if (s2vm == null) {
                s2vm = sequenceNavigationVM.Sequence2VM;
            }

            try {
                if (SequenceMediator.Initialized && SequenceMediator.IsAdvancedSequenceRunning()) {
                    ISequenceRootContainer root = s2vm.Sequencer.MainContainer;
                    FieldInfo f = typeof(SequenceRootContainer).GetField("runningItems", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (f != null) {
                        try {
                            List<ISequenceItem> runningItems = (List<ISequenceItem>)f.GetValue(root);
                            if (runningItems.Count > 0) return runningItems[0];
                        } catch (Exception) {
                            Logger.Error("Can't get running items!");
                        }
                    }
                }
            } catch (Exception ex) {
                Logger.Warning("Can't get running items: " + ex.Message);
            }
            return null;
        }

        private static Task RefreshEnvironmentSymbols() {
            EnvironmentSymbols.Publish(SymbolProvider, EnvironmentSymbols.FindReferences(EnvironmentSymbolRoots()));
            return Task.CompletedTask;
        }

        private static Task RefreshRoofStatus() {
            RoofStatusSymbol.Refresh(SymbolProvider, Settings.Default.RoofStatus, Settings.Default.RoofOpenString);
            return Task.CompletedTask;
        }

        private static Task CheckPowerupsOverlap() {
            try {
                PowerupsOverlap.Check(OpenSequence());
                MoonSeparationSymbol.CheckUses(OpenSequence());
            } catch (Exception ex) {
                Logger.Error("Sequencer+: checking the open sequence for the functions Sequencer Powerups also defines failed", ex);
            }
            return Task.CompletedTask;
        }

        private static ISequenceRootContainer OpenSequence() {
            if (SequenceMediator == null) return null;
            if (sequenceNavigationVM == null) {
                FieldInfo fi = SequenceMediator.GetType().GetField("sequenceNavigation", BindingFlags.Instance | BindingFlags.NonPublic);
                sequenceNavigationVM = fi?.GetValue(SequenceMediator) as ISequenceNavigationVM;
            }
            if (s2vm == null) {
                s2vm = sequenceNavigationVM?.Sequence2VM;
            }
            return s2vm?.Sequencer?.MainContainer;
        }

        private static Task RefreshEnvironmentSymbolsOnStart(object sender, EventArgs e) {
            try {
                return RefreshEnvironmentSymbols();
            } catch (Exception ex) {
                Logger.Error("Sequencer+: publishing the __ENV_ values before the sequence started failed", ex);
                return Task.CompletedTask;
            }
        }

        private static List<object> EnvironmentSymbolRoots() {
            var roots = new List<object> { SequencerPlusPluginDockable.ExpressionList };
            if (SequenceMediator == null) return roots;
            if (sequenceNavigationVM == null) {
                FieldInfo fi = SequenceMediator.GetType().GetField("sequenceNavigation", BindingFlags.Instance | BindingFlags.NonPublic);
                sequenceNavigationVM = fi?.GetValue(SequenceMediator) as ISequenceNavigationVM;
            }
            if (s2vm == null) {
                s2vm = sequenceNavigationVM?.Sequence2VM;
            }
            if (s2vm == null) return roots;
            if (!environmentRefreshOnStart) {
                environmentRefreshOnStart = true;
                s2vm.SequenceStarting += RefreshEnvironmentSymbolsOnStart;
            }
            roots.Add(s2vm.Sequencer?.MainContainer);
            if (s2vm.GetType().GetRuntimeProperty("TemplateController")?.GetValue(s2vm) is NINA.Sequencer.TemplateController templateController) {
                try {
                    lock (templateController) {
                        roots.AddRange(templateController.Templates.Select(t => t.Container).ToArray());
                    }
                } catch (InvalidOperationException ex) {
                    Logger.Debug("Sequencer+: the template list changed while it was read for __ENV_ names: " + ex.Message);
                }
            }
            return roots;
        }

        private void ProfileService_ProfileChanged(object sender, EventArgs e) {
            ReloadAndSyncProfileGlobalVariables();
            RaisePropertyChanged(nameof(CurrentProfileName));
            RaisePropertyChanged(nameof(ProfileGlobalVariables));
            RaisePropertyChanged(nameof(ProfileSpecificNotificationMessage));
        }

        public static double GetLatitude() {
            return ProfileService.ActiveProfile.AstrometrySettings.Latitude;
        }

        public static double GetLongitude() {
            return ProfileService.ActiveProfile.AstrometrySettings.Longitude;
        }

        private void OpenRoofFilePathDiag(object obj) {
            var dialog = GetFilteredFileDialog(string.Empty, string.Empty, "Text File (*.txt)|*.txt");
            if (dialog.ShowDialog() == true) {
                RoofStatus = dialog.FileName;
            }
        }

        public static OpenFileDialog GetFilteredFileDialog(string path, string filename, string filter) {
            OpenFileDialog dialog = new OpenFileDialog();
            if (File.Exists(path)) {
                dialog.InitialDirectory = Path.GetDirectoryName(path);
            }
            dialog.FileName = filename;
            dialog.Filter = filter;
            return dialog;
        }

        // ── Profile Global Variables ──────────────────────────────────────────

        private void ReloadAndSyncProfileGlobalVariables() {
            LoadProfileGlobalVariables();
            ImportV3GlobalConstants();
            SyncProfileGlobalVariablesToSymbols();
        }

        // Once per profile: v3's Global Constants become Profile Global Variables of this profile.
        private void ImportV3GlobalConstants() {
            try {
                if (PluginSettings.GetValueBoolean(V3GlobalConstantsMigration.MarkerKey, false)) return;
                var settings = Settings.Default;
                var (imported, skipped) = V3GlobalConstantsMigration.Import(
                    key => settings[key],
                    (key, defaultValue) => PluginSettings.GetValueString(key, defaultValue),
                    ProfileGlobalVariables);
                foreach (var pv in imported) {
                    pv.PropertyChanged += ProfileGlobalVariable_PropertyChanged;
                    ProfileGlobalVariables.Add(pv);
                }
                if (imported.Count > 0) {
                    SaveProfileGlobalVariables();
                    Logger.Info($"Sequencer+: imported {imported.Count} v3 Global Constant(s) into profile '{CurrentProfileName}': {string.Join(", ", imported.Select(v => v.Name))}");
                }
                foreach (string name in skipped) {
                    Logger.Warning($"Sequencer+: v3 Global Constant '{name}' was not imported into profile '{CurrentProfileName}': not a valid variable name, or already defined");
                }
                PluginSettings.SetValueBoolean(V3GlobalConstantsMigration.MarkerKey, true);
            } catch (Exception ex) {
                Logger.Error("Sequencer+: importing the v3 Global Constants failed", ex);
            }
        }

        private void AddProfileGlobalVariable(object obj) {
            var pv = new ProfileVariable();
            pv.PropertyChanged += ProfileGlobalVariable_PropertyChanged;
            ProfileGlobalVariables.Add(pv);
            SaveProfileGlobalVariables();
            SyncProfileGlobalVariablesToSymbols();
        }

        private void RemoveProfileGlobalVariable(object obj) {
            if (obj is ProfileVariable pv) {
                pv.PropertyChanged -= ProfileGlobalVariable_PropertyChanged;
                ProfileGlobalVariables.Remove(pv);
                SaveProfileGlobalVariables();
                SyncProfileGlobalVariablesToSymbols();
            }
        }

        private void ProfileGlobalVariable_PropertyChanged(object sender, PropertyChangedEventArgs e) {
            if (!loadingProfileGlobalVariables && (e.PropertyName == "Name" || e.PropertyName == "Value")) {
                SaveProfileGlobalVariables();
                SyncProfileGlobalVariablesToSymbols();
            }
        }

        private void LoadProfileGlobalVariables() {
            loadingProfileGlobalVariables = true;
            try {
                foreach (var pv in ProfileGlobalVariables) {
                    pv.PropertyChanged -= ProfileGlobalVariable_PropertyChanged;
                }
                ProfileGlobalVariables.Clear();
                string json = PluginSettings.GetValueString(ProfileGlobalVariablesSettingKey, string.Empty);
                if (string.IsNullOrWhiteSpace(json)) return;
                foreach (var item in JsonConvert.DeserializeObject<List<ProfileVariable>>(json) ?? new List<ProfileVariable>()) {
                    if (item != null) {
                        item.PropertyChanged += ProfileGlobalVariable_PropertyChanged;
                        ProfileGlobalVariables.Add(item);
                    }
                }
            } catch {
                ProfileGlobalVariables.Clear();
            } finally {
                loadingProfileGlobalVariables = false;
            }
        }

        private void SaveProfileGlobalVariables() {
            if (!loadingProfileGlobalVariables) {
                PluginSettings.SetValueString(ProfileGlobalVariablesSettingKey, JsonConvert.SerializeObject(ProfileGlobalVariables));
            }
        }

        private void SyncProfileGlobalVariablesToSymbols() {
            if (SymbolProvider == null) return;
            var desired = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pv in ProfileGlobalVariables) {
                if (pv != null && pv.IsValid) {
                    desired[pv.Name] = pv.Value ?? string.Empty;
                }
            }
            foreach (string name in registeredProfileGlobalSymbols.ToList()) {
                if (!desired.ContainsKey(name)) {
                    SymbolProvider.RemoveSymbol(name);
                    registeredProfileGlobalSymbols.Remove(name);
                }
            }
            foreach (var kv in desired) {
                SymbolProvider.AddOrUpdateSymbol(kv.Key, SymbolValue(kv.Value));
                registeredProfileGlobalSymbols.Add(kv.Key);
            }
        }

        // A value that reads as a finite number in the invariant culture is published as a number, so arithmetic and
        // comparisons in expressions work; anything else is published as text.
        internal static object SymbolValue(string value) {
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && !double.IsNaN(number) && !double.IsInfinity(number)) {
                return number;
            }
            return value ?? string.Empty;
        }

        public bool ProfileGlobalVariableExists(string name) {
            if (string.IsNullOrWhiteSpace(name)) return false;
            return ProfileGlobalVariables.Any(c => c.IsValid && string.Equals(c.Name, name, StringComparison.Ordinal));
        }

        public void UpdateProfileGlobalVariable(string name, string value) {
            if (string.IsNullOrWhiteSpace(name)) return;
            var pv = ProfileGlobalVariables.FirstOrDefault(c => c.IsValid && string.Equals(c.Name, name, StringComparison.Ordinal));
            if (pv != null) {
                pv.Value = value;
                SymbolProvider.AddOrUpdateSymbol(name, SymbolValue(value));
                SaveProfileGlobalVariables();
            }
        }

        // ── Symbol function implementations ──────────────────────────────────

        private static object[] EvaluateParameters(ISymbolFunctionArguments args) {
            object[] parameters = new object[args.Count];
            for (int i = 0; i < parameters.Length; i++) {
                parameters[i] = args.Evaluate(i);
            }
            return parameters;
        }

        private static (string, PluginGlobals.Array)? GetArrayFromFunctionArgs(ISymbolFunctionArguments args) {
            object[] parameters = EvaluateParameters(args);
            if (parameters.Length != 1) throw new ArgumentException("Requires one argument");
            if (!(parameters[0] is string name)) return null;
            if (PluginGlobals.Arrays.TryGetValue(name, out PluginGlobals.Array value)) return (name, value);
            return null;
        }

        private static object ArrayLengthImpl(ISymbolFunctionArguments args) {
            return GetArrayFromFunctionArgs(args)?.Item2.Count ?? -1;
        }

        private static object ArraySumImpl(ISymbolFunctionArguments args) {
            var result = GetArrayFromFunctionArgs(args);
            if (!result.HasValue) return -1;
            double sum = 0.0;
            foreach (var kv in result.Value.Item2) sum += Convert.ToDouble(kv.Value);
            return sum;
        }

        private static object ArrayAverageImpl(ISymbolFunctionArguments args) {
            var result = GetArrayFromFunctionArgs(args);
            if (!result.HasValue) return -1;
            double sum = 0.0;
            int count = 0;
            foreach (var kv in result.Value.Item2) { sum += Convert.ToDouble(kv.Value); count++; }
            return count > 0 ? sum / count : 0.0;
        }

        private static object StringConcatImpl(ISymbolFunctionArguments args) {
            object[] parameters = EvaluateParameters(args);
            if (parameters.Length < 2) throw new ArgumentException("Requires at least two arguments");
            var sb = new StringBuilder();
            foreach (var p in parameters) { if (p != null) sb.Append(Convert.ToString(p, CultureInfo.InvariantCulture)); }
            return sb.ToString();
        }

        private static object FormatImpl(ISymbolFunctionArguments args) {
            object[] parameters = EvaluateParameters(args);
            if (parameters.Length != 2) throw new ArgumentException("Requires two arguments: value and format string");
            if (parameters[0] == null || parameters[1] == null) return "ERROR: null argument";
            try {
                string fmt = parameters[1].ToString() ?? "G";
                // NINA reads text that looks like a number back with the invariant culture, so write it with that culture.
                if (parameters[0] is double d) return d.ToString(fmt, CultureInfo.InvariantCulture);
                if (parameters[0] is int i) return i.ToString(fmt, CultureInfo.InvariantCulture);
                if (parameters[0] is long l) return l.ToString(fmt, CultureInfo.InvariantCulture);
                if (parameters[0] is decimal m) return m.ToString(fmt, CultureInfo.InvariantCulture);
                return Convert.ToDouble(parameters[0], CultureInfo.InvariantCulture).ToString(fmt, CultureInfo.InvariantCulture);
            } catch (FormatException) {
                return $"ERROR: Invalid format string '{parameters[1]}'";
            } catch (Exception ex) {
                return "ERROR: " + ex.Message;
            }
        }

        internal static void RegisterV3Functions(ISymbolProvider provider) {
            provider.RegisterFunction(new SymbolFunction(
                "CtoF", SymbolProviderName,
                "Converts a temperature from Celsius to Fahrenheit",
                "CtoF(20)",
                CtoFImpl, 1, 1, false));
            provider.RegisterFunction(new SymbolFunction(
                "MStoMPH", SymbolProviderName,
                "Converts a speed from metres per second to miles per hour",
                "MStoMPH(10)",
                MStoMPHImpl, 1, 1, false));
            provider.RegisterFunction(new SymbolFunction(
                "KPHtoMPH", SymbolProviderName,
                "Converts a speed from kilometres per hour to miles per hour",
                "KPHtoMPH(30)",
                KPHtoMPHImpl, 1, 1, false));
            provider.RegisterFunction(new SymbolFunction(
                "altitude", SymbolProviderName,
                "Returns the current altitude in degrees of an object at RA (hours) and Dec (degrees), seen from the site in NINA's settings",
                "altitude(5.59, -5.39)",
                AltitudeImpl, 2, 2, true));
            provider.RegisterFunction(new SymbolFunction(
                "length", SymbolProviderName,
                "Returns the length of an Array, or -1 if the Array does not exist",
                "length('MyArray')",
                ArrayLengthImpl, 1, 1, false));
            provider.RegisterFunction(new SymbolFunction(
                "sumOfValues", SymbolProviderName,
                "Returns the sum of the values in an Array, or -1 if the Array does not exist",
                "sumOfValues('MyArray')",
                ArraySumImpl, 1, 1, false));
            provider.RegisterFunction(new SymbolFunction(
                "averageOfValues", SymbolProviderName,
                "Returns the average of the values in an Array, or -1 if the Array does not exist",
                "averageOfValues('MyArray')",
                ArrayAverageImpl, 1, 1, false));
            provider.RegisterFunction(new SymbolFunction(
                "dateTime", SymbolProviderName,
                "Returns 0, as in Sequencer+ 3",
                "dateTime()",
                DateTimeImpl, 0, int.MaxValue, false));
        }

        internal static Func<DateTime, double, double> LocalSiderealTime =
            (date, longitude) => NINA.Astrometry.AstroUtil.GetLocalSiderealTime(date, longitude);

        private static double NumberArgument(ISymbolFunctionArguments args, int index) {
            return Convert.ToDouble(args.Evaluate(index), CultureInfo.InvariantCulture);
        }

        private static object CtoFImpl(ISymbolFunctionArguments args) {
            return 32 + (NumberArgument(args, 0) * 9 / 5);
        }

        private static object MStoMPHImpl(ISymbolFunctionArguments args) {
            return NumberArgument(args, 0) * 2.237;
        }

        private static object KPHtoMPHImpl(ISymbolFunctionArguments args) {
            return NumberArgument(args, 0) * .621;
        }

        private static object AltitudeImpl(ISymbolFunctionArguments args) {
            double siderealTime = LocalSiderealTime(DateTime.Now, GetLongitude());
            double hourAngle = NINA.Astrometry.AstroUtil.GetHourAngle(siderealTime, NumberArgument(args, 0));
            return NINA.Astrometry.AstroUtil.GetAltitude(NINA.Astrometry.AstroUtil.HoursToDegrees(hourAngle), GetLatitude(), NumberArgument(args, 1));
        }

        private static object DateTimeImpl(ISymbolFunctionArguments args) {
            return 0;
        }

        // ── Properties ────────────────────────────────────────────────────────

        public string CurrentProfileName {
            get { return ProfileService?.ActiveProfile?.Name ?? string.Empty; }
        }

        public static string DockableExpressions {
            get { return PluginSettings?.GetValueString("DockableExpressions", Settings.Default.DockableExprs) ?? string.Empty; }
            set { PluginSettings?.SetValueString("DockableExpressions", value); }
        }

        public string RoofStatus {
            get { return Settings.Default.RoofStatus; }
            set {
                Settings.Default.RoofStatus = value;
                CoreUtil.SaveSettings(Settings.Default);
                RaisePropertyChanged();
            }
        }

        public string RoofOpenString {
            get { return Settings.Default.RoofOpenString; }
            set {
                Settings.Default.RoofOpenString = value;
                CoreUtil.SaveSettings(Settings.Default);
                RaisePropertyChanged();
            }
        }

        private bool logMode = false;

        // Debug Logging on the Options page, as in v3: in memory only, it lets SPLogger.Debug messages reach NINA's log.
        public bool LogMode {
            get { return logMode; }
            set {
                logMode = value;
                SPLogger.LogLevel = value ? SPLogger.Level.DEBUG : SPLogger.Level.INFO;
                RaisePropertyChanged();
            }
        }

        public string ProfileSpecificNotificationMessage {
            get { return PluginSettings.GetValueString(nameof(ProfileSpecificNotificationMessage), string.Empty); }
            set {
                PluginSettings.SetValueString(nameof(ProfileSpecificNotificationMessage), value);
                RaisePropertyChanged();
            }
        }

        public ConversionViewModel Conversion { get; private set; }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void RaisePropertyChanged([CallerMemberName] string propertyName = null) {
            this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
