using System;
using System.Collections.Generic;
using System.Linq;

namespace NINA.Plugin.SequencerPlus {

    // v3 had 10 Global Constants on the Options page. Slot n is Name<n> / Value<n>: with All<n> ("All Profiles") set they live
    // in the shared .NET settings, otherwise in the profile's plugin settings, which fall back to the shared value as v3's
    // getters did. v4 keeps Profile Global Variables per profile; Import turns a profile's v3 slots into them.
    internal static class V3GlobalConstantsMigration {

        public const string MarkerKey = "ProfileGlobalConstantsMigrated";
        public const int SlotCount = 10;

        public static (IList<ProfileVariable> Imported, IList<string> Skipped) Import(
                Func<string, object> shared, Func<string, string, string> profile, IEnumerable<ProfileVariable> existing) {
            var names = new HashSet<string>(existing.Where(v => v?.Name != null).Select(v => v.Name), StringComparer.Ordinal);
            var imported = new List<ProfileVariable>();
            var skipped = new List<string>();
            for (int n = 1; n <= SlotCount; n++) {
                string sharedName = shared("Name" + n) as string;
                string sharedValue = shared("Value" + n) as string;
                bool allProfiles = shared("All" + n) is bool all && all;
                string name = (allProfiles ? sharedName : profile("Name" + n, sharedName))?.Trim();
                if (string.IsNullOrEmpty(name)) continue;
                string value = allProfiles ? sharedValue : profile("Value" + n, sharedValue);
                var variable = new ProfileVariable { Name = name, Value = value ?? string.Empty };
                if (variable.IsValid && names.Add(name)) {
                    imported.Add(variable);
                } else {
                    skipped.Add(name);
                }
            }
            return (imported, skipped);
        }
    }
}
