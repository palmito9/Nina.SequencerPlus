using NINA.Astrometry;
using NINA.Core.Utility;
using NINA.Plugin.Interfaces;
using NINA.Sequencer.Logic;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus.Runtime {
    public sealed class SequencerPlusSymbolProvider : ISubscriber, IDisposable {
        public const string ProviderName = "SequencerPlus";

        private static readonly string[] Topics = [
            "TargetScheduler-WaitStart",
            "TargetScheduler-TargetStart",
            "TargetScheduler-NewTargetStart"
        ];

        private readonly ISymbolProvider provider;
        private readonly IMessageBroker messageBroker;
        private readonly HashSet<string> profileTokens = new(StringComparer.OrdinalIgnoreCase);
        private int lastValidRoofStatus = -1;
        private int invalidRoofStatusCount;
        private bool roofSymbolPublished;
        private bool disposed;

        public SequencerPlusSymbolProvider(ISymbolBroker symbolBroker, IMessageBroker messageBroker) {
            ArgumentNullException.ThrowIfNull(symbolBroker);
            this.messageBroker = messageBroker ?? throw new ArgumentNullException(nameof(messageBroker));
            provider = symbolBroker.RegisterSymbolProvider(ProviderName);
            RegisterFunctions();
            foreach (var topic in Topics) {
                messageBroker.Subscribe(topic, this);
            }
        }

        public void RefreshProfileConstants(IEnumerable<(string Name, string Value)> constants) {
            var current = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, rawValue) in constants ?? Enumerable.Empty<(string, string)>()) {
                if (string.IsNullOrWhiteSpace(name)) continue;
                string token = SanitizeToken(name);
                current.Add(token);
                provider.AddOrUpdateSymbol(token, ParseValue(rawValue));
            }

            foreach (var stale in profileTokens.Except(current, StringComparer.OrdinalIgnoreCase).ToArray()) {
                provider.RemoveSymbol(stale);
            }

            profileTokens.Clear();
            profileTokens.UnionWith(current);
        }

        public void UpdateRoofStatus(int status) {
            provider.AddOrUpdateSymbol("RoofStatus", status, [
                new NINA.Sequencer.Logic.Symbol("RoofNotOpen", 0),
                new NINA.Sequencer.Logic.Symbol("RoofOpen", 1),
                new NINA.Sequencer.Logic.Symbol("RoofCannotOpenOrRead", 2)
            ]);
            roofSymbolPublished = true;
        }

        public void RefreshRoofStatus(string path, string openMarker) {
            if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(openMarker)) {
                if (roofSymbolPublished) {
                    provider.RemoveSymbol("RoofStatus");
                    roofSymbolPublished = false;
                }
                lastValidRoofStatus = -1;
                invalidRoofStatusCount = 0;
                return;
            }

            int status;
            try {
                var lastLine = File.ReadLines(path).Last();
                status = lastLine.Contains(openMarker, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                lastValidRoofStatus = status;
                invalidRoofStatusCount = 0;
            } catch (Exception) {
                invalidRoofStatusCount++;
                status = invalidRoofStatusCount > 4 ? 2 : lastValidRoofStatus;
            }

            UpdateRoofStatus(status);
        }

        public Task OnMessageReceived(IMessage message) {
            if (message?.Sender != "Target Scheduler") return Task.CompletedTask;

            if (message.Topic == "TargetScheduler-WaitStart") {
                var timestamp = message.Content switch {
                    DateTimeOffset offset => offset.ToUnixTimeSeconds(),
                    DateTime date => new DateTimeOffset(date).ToUnixTimeSeconds(),
                    _ => throw new ArgumentException("Target Scheduler wait time must be a date.")
                };
                provider.AddOrUpdateSymbol("TS_WaitStart", timestamp);
                return Task.CompletedTask;
            }

            if (message.Topic is not ("TargetScheduler-NewTargetStart" or "TargetScheduler-TargetStart")) {
                return Task.CompletedTask;
            }

            provider.AddOrUpdateSymbol("TS_TargetName", message.Content);
            if (message.CustomHeaders?.TryGetValue("ProjectName", out var project) == true) {
                provider.AddOrUpdateSymbol("TS_ProjectName", project);
            }
            if (message.CustomHeaders?.TryGetValue("Rotation", out var rotation) == true) {
                provider.AddOrUpdateSymbol("TS_Target_Rotation", rotation);
            }
            if (message.CustomHeaders?.TryGetValue("Coordinates", out var coordinateValue) == true && coordinateValue is Coordinates coordinates) {
                provider.AddOrUpdateSymbol("TS_Target_RA", coordinates.RA);
                provider.AddOrUpdateSymbol("TS_Target_Dec", coordinates.Dec);
            }
            return Task.CompletedTask;
        }

        public void Dispose() {
            if (disposed) return;
            disposed = true;
            foreach (var topic in Topics) {
                messageBroker.Unsubscribe(topic, this);
            }
        }

        private static object ParseValue(string value) {
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) {
                return number;
            }
            return value ?? string.Empty;
        }

        private static string SanitizeToken(string value) {
            var token = new string(value.Trim().Select(character => char.IsLetterOrDigit(character) || character == '_' ? character : '_').ToArray());
            return token.Length > 0 && char.IsDigit(token[0]) ? "_" + token : token;
        }

        private void RegisterFunctions() {
            provider.RegisterFunction(new SymbolFunction(
                "Altitude",
                ProviderName,
                "Returns the current altitude for right ascension in hours and declination in degrees.",
                "Altitude(12.5, 45)",
                arguments => {
                    var siderealTime = AstroUtil.GetLocalSiderealTime(DateTime.Now, SequencerPlusPlugin.GetLongitude());
                    var hourAngle = AstroUtil.GetHourAngle(siderealTime, Convert.ToDouble(arguments.Evaluate(0), CultureInfo.InvariantCulture));
                    return AstroUtil.GetAltitude(
                        AstroUtil.HoursToDegrees(hourAngle),
                        SequencerPlusPlugin.GetLatitude(),
                        Convert.ToDouble(arguments.Evaluate(1), CultureInfo.InvariantCulture));
                },
                2,
                2,
                true));
            provider.RegisterFunction(new SymbolFunction(
                "DateTime",
                ProviderName,
                "Legacy compatibility function that returns zero.",
                "DateTime()",
                _ => 0,
                0,
                0));
            provider.RegisterFunction(new SymbolFunction(
                "CtoF",
                ProviderName,
                "Converts degrees Celsius to degrees Fahrenheit.",
                "CtoF(20)",
                arguments => 32d + Convert.ToDouble(arguments.Evaluate(0), CultureInfo.InvariantCulture) * 9d / 5d,
                1,
                1));
            provider.RegisterFunction(new SymbolFunction(
                "MStoMPH",
                ProviderName,
                "Converts metres per second to miles per hour.",
                "MStoMPH(10)",
                arguments => Convert.ToDouble(arguments.Evaluate(0), CultureInfo.InvariantCulture) * 2.237d,
                1,
                1));
            provider.RegisterFunction(new SymbolFunction(
                "KPHtoMPH",
                ProviderName,
                "Converts kilometres per hour to miles per hour.",
                "KPHtoMPH(10)",
                arguments => Convert.ToDouble(arguments.Evaluate(0), CultureInfo.InvariantCulture) * 0.621d,
                1,
                1));
            provider.RegisterFunction(new SymbolFunction(
                "Length",
                ProviderName,
                "Returns the number of values in a Sequencer+ array or -1 when it does not exist.",
                "Length('values')",
                arguments => TryGetArray(arguments, out var values) ? values.Count : -1,
                1,
                1));
            provider.RegisterFunction(new SymbolFunction(
                "SumOfValues",
                ProviderName,
                "Returns the numeric sum of a Sequencer+ array or -1 when it does not exist.",
                "SumOfValues('values')",
                arguments => TryGetArray(arguments, out var values) ? Sum(values) : -1,
                1,
                1));
            provider.RegisterFunction(new SymbolFunction(
                "AverageOfValues",
                ProviderName,
                "Returns the numeric average of a Sequencer+ array or -1 when it does not exist.",
                "AverageOfValues('values')",
                arguments => TryGetArray(arguments, out var values) ? Sum(values) / values.Count : -1,
                1,
                1));
        }

        private static bool TryGetArray(ISymbolFunctionArguments arguments, out IReadOnlyList<object> values) {
            var name = Convert.ToString(arguments.Evaluate(0), CultureInfo.InvariantCulture);
            if (!SequenceArrayStore.Shared.Exists(name)) {
                values = Array.Empty<object>();
                return false;
            }
            values = SequenceArrayStore.Shared.Snapshot(name);
            return true;
        }

        private static double Sum(IReadOnlyList<object> values) {
            var sum = 0d;
            foreach (var value in values) {
                sum += Convert.ToDouble(value, CultureInfo.InvariantCulture);
            }
            return sum;
        }
    }
}