using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Reactive.Runtime
{
    [Serializable]
    public sealed class ReactiveDictionary<K,V> : ReactiveDictionaryBase<K,V>
    {
        [Serializable]
        private struct Entry : IEntry
        {
            public K key;
            public V value;
            public K Key { get => key; set => key = value; }
            public V Value { get => value; set => this.value = value; }
        }
        [SerializeField] private List<Entry> entries = new();

        public override void OnBeforeSerialize() => WriteEntries(entries ??= new List<Entry>());
        public override void OnAfterDeserialize() => ReadEntries(entries);

        public ReactiveDictionary() : base() { }
        public ReactiveDictionary(int capacity) : base(capacity) { }
        public ReactiveDictionary(IEqualityComparer<K> comparer) : base(comparer) { }
        public ReactiveDictionary(int capacity, IEqualityComparer<K> comparer) : base(capacity, comparer) { }
        public ReactiveDictionary(IEnumerable<KeyValuePair<K,V>> source, IEqualityComparer<K> comparer = null) : base(source, comparer) { }
    }

    [Serializable]
    public abstract class ReactiveDictionaryBase<K,V> : ReactiveCollection, IDictionary<K,V>, IReadOnlyReactiveDictionary<K,V>, ISerializationCallbackReceiver
    {
        [NonSerialized] private Dictionary<K,V> map;
        [NonSerialized] private Dictionary<K, Slot<K>> presence, values;
        [NonSerialized] private ReactiveDependency keys;
        [NonSerialized] private K affected;
        [NonSerialized] private List<K> clearing;

        protected ReactiveDictionaryBase() : this(0, null) { }
        protected ReactiveDictionaryBase(int capacity) : this(capacity, null) { }
        protected ReactiveDictionaryBase(IEqualityComparer<K> comparer) : this(0, comparer) { }
        protected ReactiveDictionaryBase(int capacity, IEqualityComparer<K> comparer) => map = new Dictionary<K,V>(capacity, comparer);
        protected ReactiveDictionaryBase(IEnumerable<KeyValuePair<K,V>> source, IEqualityComparer<K> comparer = null) : this(comparer)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            foreach (var pair in source) map.Add(pair.Key, pair.Value);
        }

        [NonSerialized] private ReadOnlySignal<(K key, V value)> _added;
        public ReadOnlySignal<(K key, V value)> added => Operation(ref _added);
        public bool Added(out (K key, V value) data) => added.TryGet(out data);
        public bool Added(out K key, out V value)
        {
            bool fired = Added(out var data);
            (key, value) = data;
            return fired;
        }

        [NonSerialized] private ReadOnlySignal<(K key, V value)> _removed;
        public ReadOnlySignal<(K key, V value)> removed => Operation(ref _removed);
        public bool Removed(out (K key, V value) data) => removed.TryGet(out data);
        public bool Removed(out K key, out V value)
        {
            bool fired = Removed(out var data);
            (key, value) = data;
            return fired;
        }

        [NonSerialized] private ReadOnlySignal<(K key, V oldValue, V newValue)> _changed;
        public ReadOnlySignal<(K key, V oldValue, V newValue)> changed => Operation(ref _changed);
        public bool Changed(out (K key, V oldValue, V newValue) data) => changed.TryGet(out data);
        public bool Changed(out K key, out V oldValue, out V newValue)
        {
            bool fired = Changed(out var data);
            (key, oldValue, newValue) = data;
            return fired;
        }

        [NonSerialized] private ReadOnlySignal<IReadOnlyDictionary<K,V>> _cleared;
        public ReadOnlySignal<IReadOnlyDictionary<K,V>> cleared => Operation(ref _cleared);
        public bool Cleared(out IReadOnlyDictionary<K,V> data) => cleared.TryGet(out data);

        public int Count { get { TrackCount(); return map.Count; } }
        public ICollection<K> Keys { get { Track(ref keys); return map.Keys; } }
        public ICollection<V> Values { get { TrackEnumeration(); return map.Values; } }
        IEnumerable<K> IReadOnlyDictionary<K,V>.Keys => Keys;
        IEnumerable<V> IReadOnlyDictionary<K,V>.Values => Values;
        public bool IsReadOnly => false;
        public IEqualityComparer<K> Comparer => map.Comparer;
        private void Read(K key, ref Dictionary<K, Slot<K>> slots)
        {
            if (!ReactiveAPI.IsCollecting || ReactiveAPI.CollectingBeforeWatch) return;
            Observe();
            Slot<K>.Read(ref slots, key, Comparer);
        }
        public V this[K key]
        {
            get { Read(key, ref values); return map[key]; }
            set
            {
                ReactiveAPI.RequireWritable();
                if (!map.TryGetValue(key, out var old)) { Add(key, value); return; }
                map[key] = value;
                if (EqualityComparer<V>.Default.Equals(old, value)) return;
                affected = key;
                Notify(HasContent ? changed : _changed, (key, old, value), false);
            }
        }

        public bool ContainsKey(K key) { Read(key, ref presence); return map.ContainsKey(key); }
        public bool ContainsValue(V value) { TrackEnumeration(); return map.ContainsValue(value); }
        public bool TryGetValue(K key, out V value) { Read(key, ref values); return map.TryGetValue(key, out value); }
        public bool TryGet(K key, out V value) => TryGetValue(key, out value);
        public V GetOrDefault(K key, V fallback = default) => TryGetValue(key, out var v) ? v : fallback;
        public bool Contains(KeyValuePair<K,V> pair) => TryGetValue(pair.Key, out var v) && EqualityComparer<V>.Default.Equals(v, pair.Value);
        public void Add(KeyValuePair<K,V> pair) => Add(pair.Key, pair.Value);
        public void Add(K key, V value)
        {
            ReactiveAPI.RequireWritable();
            map.Add(key, value);
            affected = key;
            Notify(HasContent ? added : _added, (key, value), true);
        }
        public bool TryAdd(K key, V value)
        {
            if (map.ContainsKey(key)) return false;
            Add(key, value);
            return true;
        }
        public bool Remove(KeyValuePair<K,V> pair) =>
            ((ICollection<KeyValuePair<K,V>>)map).Contains(pair) && Remove(pair.Key);
        public bool Remove(K key) => Remove(key, out _);
        public bool Remove(K key, out V value)
        {
            ReactiveAPI.RequireWritable();
            if (!map.Remove(key, out value)) return false;
            affected = key;
            Notify(HasContent ? removed : _removed, (key, value), true);
            return true;
        }
        public void Clear()
        {
            ReactiveAPI.RequireWritable();
            if (map.Count == 0) return;
            IReadOnlyDictionary<K,V> old = HasContent || _cleared?.Observed == true
                ? new System.Collections.ObjectModel.ReadOnlyDictionary<K,V>(new Dictionary<K,V>(map, Comparer)) : null;
            if (values != null || presence != null) clearing = new List<K>(map.Keys);
            map.Clear();
            Notify(HasContent ? cleared : _cleared, old, true);
        }
        internal override void NotifyDetails(bool resized)
        {
            void Fire(K key)
            {
                if (values != null && values.TryGetValue(key, out var v)) v.Trigger();
                if (resized && presence != null && presence.TryGetValue(key, out var p)) p.Trigger();
            }
            if (resized) keys?.Trigger();
            if (clearing != null)
            {
                foreach (var k in clearing) Fire(k);
                clearing = null;
            }
            else if (values != null || presence != null) Fire(affected);
            affected = default;
        }
        public void CopyTo(KeyValuePair<K,V>[] array, int index)
        {
            TrackEnumeration();
            ((ICollection<KeyValuePair<K,V>>)map).CopyTo(array, index);
        }
        public Dictionary<K,V> ToDictionary() { TrackEnumeration(); return new Dictionary<K,V>(map, Comparer); }
        public Dictionary<K,V>.Enumerator GetEnumerator() { TrackEnumeration(); return map.GetEnumerator(); }
        IEnumerator<KeyValuePair<K,V>> IEnumerable<KeyValuePair<K,V>>.GetEnumerator() => GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        protected interface IEntry
        {
            K Key { get; set; }
            V Value { get; set; }
        }

        public abstract void OnBeforeSerialize();
        public abstract void OnAfterDeserialize();

        protected void WriteEntries<E>(List<E> entries) where E : struct, IEntry
        {
            if (map == null) return;
            var written = new HashSet<K>(Comparer);
            int next = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry.Key is not null)
                {
                    if (!map.TryGetValue(entry.Key, out var value)) continue;
                    if (written.Add(entry.Key)) entry.Value = value;
                }
                entries[next++] = entry;
            }
            entries.RemoveRange(next, entries.Count - next);
            foreach (var pair in map)
                if (written.Add(pair.Key)) entries.Add(new E { Key = pair.Key, Value = pair.Value });
        }
        protected void ReadEntries<E>(List<E> entries) where E : struct, IEntry
        {
            map ??= new Dictionary<K,V>();
            map.Clear();
            if (entries != null)
                foreach (var row in entries)
                    if (row.Key is not null) map.TryAdd(row.Key, row.Value);
        }
#if UNITY_EDITOR
        [NonSerialized] private Dictionary<K,V> shadow;
        internal override void Capture() => shadow = new Dictionary<K,V>(map, Comparer);
        internal override void ValidateChanges()
        {
            var next = map;
            if (next.Count == shadow.Count && System.Linq.Enumerable.All(next,
                p => shadow.TryGetValue(p.Key, out var old) && EqualityComparer<V>.Default.Equals(p.Value, old))) return;
            map = new Dictionary<K,V>(shadow, Comparer);
            if (next.Count == 0) { Clear(); return; }
            foreach (var key in new List<K>(map.Keys))
                if (!next.ContainsKey(key)) Remove(key);
            foreach (var pair in next) this[pair.Key] = pair.Value;
        }
#endif
    }
}
