using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace NINA.Plugin.SequencerPlus.Runtime {
    public sealed class SequenceArrayStore {
        public static SequenceArrayStore Shared { get; } = new SequenceArrayStore();

        private readonly ConcurrentDictionary<string, SortedDictionary<int, object>> arrays = new(StringComparer.OrdinalIgnoreCase);

        public void Initialize(string name) {
            ValidateName(name);
            arrays[name] = new SortedDictionary<int, object>();
        }

        public void Put(string name, int index, object value) {
            ValidateIndex(index);
            var array = GetArray(name);
            lock (array) {
                array[index] = value;
            }
        }

        public object Get(string name, int index) {
            var array = GetArray(name);
            lock (array) {
                if (index < 0 || array.Count == 0 || index > array.Keys.Last()) {
                    throw new ArgumentOutOfRangeException(nameof(index));
                }
                if (!array.TryGetValue(index, out var value)) {
                    throw new KeyNotFoundException($"Array '{name}' has no value at index {index}.");
                }
                return value;
            }
        }

        public IReadOnlyList<object> Snapshot(string name) {
            var array = GetArray(name);
            lock (array) {
                return array.Values.ToArray();
            }
        }

        public bool Exists(string name) {
            return !string.IsNullOrWhiteSpace(name) && arrays.ContainsKey(name);
        }

        private SortedDictionary<int, object> GetArray(string name) {
            ValidateName(name);
            if (!arrays.TryGetValue(name, out var array)) {
                throw new KeyNotFoundException($"Array '{name}' has not been initialized.");
            }
            return array;
        }

        private static void ValidateName(string name) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new ArgumentException("An array name is required.", nameof(name));
            }
        }

        private static void ValidateIndex(int index) {
            if (index < 0) {
                throw new ArgumentOutOfRangeException(nameof(index));
            }
        }
    }
}