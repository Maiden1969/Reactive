using System;
using System.Collections.Generic;
using UnityEngine;

namespace Reactive.Runtime
{
    /// <summary>A dictionary with a Unity-serializable list of key/value entries.</summary>
    [Serializable]
    public sealed class SerializedDictionary<TKey, TValue> : Dictionary<TKey, TValue>, ISerializationCallbackReceiver
    {
        [Serializable]
        private struct Entry
        {
            public TKey key;
            public TValue value;

            internal Entry(TKey key, TValue value)
            {
                this.key = key;
                this.value = value;
            }
        }

        [SerializeField] private List<Entry> entries = new();

        public SerializedDictionary() { }
        public SerializedDictionary(IEqualityComparer<TKey> comparer) : base(comparer) { }

        public void OnBeforeSerialize()
        {
            entries ??= new List<Entry>();
            var written = new HashSet<TKey>(Comparer);
            int next = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                // Keep unfinished and duplicate rows editable in the Inspector.
                if (entry.key is not null)
                {
                    if (!TryGetValue(entry.key, out var value)) continue;
                    if (written.Add(entry.key)) entry.value = value;
                }
                entries[next++] = entry;
            }

            entries.RemoveRange(next, entries.Count - next);
            foreach (var pair in this)
                if (written.Add(pair.Key))
                    entries.Add(new Entry(pair.Key, pair.Value));
        }

        public void OnAfterDeserialize()
        {
            Clear();
            if (entries == null) return;
            foreach (var entry in entries)
                if (entry.key is not null)
                    TryAdd(entry.key, entry.value);
        }
    }
}
