using NINA.Astrometry;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus {

    // MoonSeparation: the angular distance in degrees between the running target and the Moon, now.  The target is the one
    // NINA publishes while a target container runs (NINA_TargetRAJ2000, NINA_TargetDecJ2000), so a slew does not change it.
    // The Moon is where the profile's observer sees it (NINA's GetMoonPosition, equinox of date); the target is taken to that
    // epoch before NINA's separation (SOFA), as NINA's Sky Atlas does.  Empty while no target container runs, as NINA's own
    // target values are.  Refreshed when NINA's target values change and every 5 seconds.
    internal static class MoonSeparationSymbol {

        internal const string Name = "MoonSeparation";
        private const string TargetProvider = "NINA";
        private const string TargetRA = "TargetRAJ2000";
        private const string TargetDec = "TargetDecJ2000";

        internal static Func<DateTime> UtcNow = () => DateTime.UtcNow;
        // Degrees through NINA's native SOFA and NOVAS libraries, which unit tests without them replace.
        internal static Func<double, double, DateTime, ObserverInfo, double> Separation = Degrees;

        private static readonly object gate = new object();
        private static ISymbolBroker broker;
        private static ISymbolProvider provider;
        private static Func<ObserverInfo> observer;
        private static ConditionWatchdog watchdog;

        internal static void Start(ISymbolBroker symbolBroker, ISymbolProvider symbolProvider, Func<ObserverInfo> observerInfo, bool watch = true) {
            Stop();
            if (symbolBroker == null || symbolProvider == null) return;
            lock (gate) {
                broker = symbolBroker;
                provider = symbolProvider;
                observer = observerInfo;
            }
            symbolBroker.SymbolAdded += TargetChanged;
            symbolBroker.SymbolUpdated += TargetChanged;
            symbolBroker.SymbolRemoved += TargetChanged;
            Refresh();
            if (watch) {
                lock (gate) {
                    watchdog = new ConditionWatchdog(() => { Refresh(); return Task.CompletedTask; }, TimeSpan.FromSeconds(5));
                    watchdog.Start();
                }
            }
        }

        internal static void Stop() {
            ISymbolBroker stoppedBroker;
            ISymbolProvider stoppedProvider;
            lock (gate) {
                watchdog?.Cancel();
                watchdog = null;
                stoppedBroker = broker;
                stoppedProvider = provider;
                broker = null;
                provider = null;
                observer = null;
            }
            if (stoppedBroker != null) {
                stoppedBroker.SymbolAdded -= TargetChanged;
                stoppedBroker.SymbolUpdated -= TargetChanged;
                stoppedBroker.SymbolRemoved -= TargetChanged;
            }
            stoppedProvider?.RemoveSymbol(Name);
        }

        internal static void Refresh() {
            lock (gate) {
                if (broker == null || provider == null) return;
                provider.AddOrUpdateSymbol(Name, Current(broker, observer?.Invoke(), UtcNow()));
            }
        }

        // The separation of the target NINA publishes, or null without one.
        internal static object Current(ISymbolBroker symbolBroker, ObserverInfo observerInfo, DateTime utc) {
            if (observerInfo == null || Number(symbolBroker, TargetRA) is not double ra || Number(symbolBroker, TargetDec) is not double dec) return null;
            try {
                return Separation(ra, dec, utc, observerInfo);
            } catch (Exception ex) {
                Logger.Warning($"Sequencer+: {Name} could not be computed: {ex.Message}");
                return null;
            }
        }

        // The angular distance in degrees between a J2000 target (RA in hours, Dec in degrees) and the Moon at a given time.
        internal static double Degrees(double raHours, double decDegrees, DateTime utc, ObserverInfo observerInfo) {
            NOVAS.SkyPosition moon = AstroUtil.GetMoonPosition(utc, observerInfo);
            var moonOfDate = new Coordinates(moon.RA, moon.Dec, Epoch.JNOW, Coordinates.RAType.Hours);
            Coordinates targetOfDate = new Coordinates(raHours, decDegrees, Epoch.J2000, Coordinates.RAType.Hours).Transform(Epoch.JNOW, utc);
            return (moonOfDate - targetOfDate).Distance.Degree;
        }

        internal static ObserverInfo ObserverOf(IProfileService profileService) {
            var settings = profileService?.ActiveProfile?.AstrometrySettings;
            return settings == null ? null : new ObserverInfo {
                Latitude = settings.Latitude,
                Longitude = settings.Longitude,
                Elevation = settings.Elevation
            };
        }

        // ── Uses outside a target container ──────────────────────────
        // There MoonSeparation is always empty. An instruction, condition or trigger that starts using it outside a target
        // container gets a warning once; one that stops (deleted, moved into a target container, edited) is forgotten, so
        // it warns again if it comes back.

        private static readonly Regex Use = new Regex(@"(?<![\w.])(?:SequencerPlus[._])?MoonSeparation(?![\w(])", RegexOptions.Compiled);
        private static readonly Regex Placeholder = new Regex(@"\{([^{}]*)\}", RegexOptions.Compiled);
        private static HashSet<ISequenceEntity> warned = new HashSet<ISequenceEntity>(ReferenceEqualityComparer.Instance);

        internal static Action<string> Warn = message => {
            Logger.Warning("Sequencer+: " + message);
            Notification.ShowWarning(message);
        };

        internal static void CheckUses(ISequenceRootContainer sequence) {
            lock (gate) {
                IList<ISequenceEntity> outside = sequence == null ? new List<ISequenceEntity>() : FindUsesOutsideTargets(new object[] { sequence });
                List<ISequenceEntity> fresh = outside.Where(entity => !warned.Contains(entity)).ToList();
                warned = new HashSet<ISequenceEntity>(outside, ReferenceEqualityComparer.Instance);
                if (fresh.Count == 0) return;
                string which = string.IsNullOrWhiteSpace(sequence.Name) ? "The open sequence" : $"The sequence '{sequence.Name}'";
                Warn($"{which} uses {Name} outside a target container, in {string.Join(", ", fresh.Select(e => "'" + (e.Name ?? "?") + "'"))}. "
                    + $"{Name} has a value only while a target container runs, so there it is always empty. Move "
                    + (fresh.Count == 1 ? "it" : "them") + " into a target container.");
            }
        }

        // The instructions, conditions and triggers that use MoonSeparation outside any target container.
        internal static IList<ISequenceEntity> FindUsesOutsideTargets(IEnumerable<object> roots) {
            var found = new List<ISequenceEntity>();
            EnvironmentSymbols.VisitTexts(roots, (text, isExpression, owner, inTarget) => {
                if (owner == null || inTarget || string.IsNullOrEmpty(text) || text.IndexOf(Name, StringComparison.Ordinal) < 0) return;
                bool used = isExpression ? Use.IsMatch(text) : Placeholder.Matches(text).Any(m => Use.IsMatch(m.Groups[1].Value));
                if (used && !found.Contains(owner)) found.Add(owner);
            });
            return found;
        }

        internal static void ResetWarnings() {
            lock (gate) warned = new HashSet<ISequenceEntity>(ReferenceEqualityComparer.Instance);
        }

        // NINA's target values change when a target container starts or ends.
        internal static bool IsTargetChange(SymbolChangedEventArgs e) =>
            e?.Symbol != null && e.ProviderName == TargetProvider && (e.Key == TargetRA || e.Key == TargetDec);

        private static void TargetChanged(object sender, SymbolChangedEventArgs e) {
            if (IsTargetChange(e)) Refresh();
        }

        private static double? Number(ISymbolBroker symbolBroker, string key) {
            if (!symbolBroker.TryGetValue(TargetProvider + "_" + key, out object value) || value == null) return null;
            try {
                double number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                return double.IsFinite(number) ? number : null;
            } catch (Exception) {
                return null;
            }
        }
    }
}
