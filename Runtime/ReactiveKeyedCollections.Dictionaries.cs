using System.Collections.Generic;

namespace Reactive.Runtime
{
    public static partial class ReactiveKeyedCollections
    {
        public static int DictionaryCount<TKey, TValue>(Dictionary<TKey, TValue> dictionary)
        {
            TrackCount(dictionary);
            return dictionary.Count;
        }

        public static Dictionary<TKey, TValue>.Enumerator DictionaryEnumerate<TKey, TValue>(Dictionary<TKey, TValue> dictionary)
        {
            TrackContents(dictionary);
            return dictionary.GetEnumerator();
        }

        public static Dictionary<TKey, TValue>.KeyCollection DictionaryKeys<TKey, TValue>(Dictionary<TKey, TValue> dictionary)
        {
            TrackKeys(dictionary);
            return dictionary.Keys;
        }

        public static Dictionary<TKey, TValue>.ValueCollection DictionaryValues<TKey, TValue>(Dictionary<TKey, TValue> dictionary)
        {
            TrackContents(dictionary);
            return dictionary.Values;
        }

        public static ICollection<TKey> IDictionaryKeys<TKey, TValue>(IDictionary<TKey, TValue> dictionary)
        {
            TrackKeys(dictionary);
            return dictionary.Keys;
        }

        public static ICollection<TValue> IDictionaryValues<TKey, TValue>(IDictionary<TKey, TValue> dictionary)
        {
            TrackContents(dictionary);
            return dictionary.Values;
        }

        private static void TrackKeys<TKey, TValue>(IDictionary<TKey, TValue> dictionary)
        {
            if (ReactiveAPI.IsCollecting)
                (Find(dictionary) as DictionaryState<TKey, TValue>)?.TrackKeys();
        }

        public static TValue IDictionaryItem<TKey, TValue>(IDictionary<TKey, TValue> dictionary, TKey key)
        {
            TValue value = dictionary[key];
            TrackValue(dictionary, key);
            return value;
        }

        public static TValue DictionaryItem<TKey, TValue>(Dictionary<TKey, TValue> dictionary, TKey key)
        {
            TValue value = dictionary[key];
            TrackValue(dictionary, key);
            return value;
        }

        public static bool IDictionaryTryGetValue<TKey, TValue>(IDictionary<TKey, TValue> dictionary, TKey key, out TValue value)
        {
            bool found = dictionary.TryGetValue(key, out value);
            TrackValue(dictionary, key);
            return found;
        }

        public static bool DictionaryTryGetValue<TKey, TValue>(Dictionary<TKey, TValue> dictionary, TKey key, out TValue value)
        {
            bool found = dictionary.TryGetValue(key, out value);
            TrackValue(dictionary, key);
            return found;
        }

        private static void TrackValue<TKey, TValue>(IDictionary<TKey, TValue> dictionary, TKey key)
        {
            if (ReactiveAPI.IsCollecting)
                (Find(dictionary) as DictionaryState<TKey, TValue>)?.TrackValue(key);
        }

        public static bool IDictionaryContainsKey<TKey, TValue>(IDictionary<TKey, TValue> dictionary, TKey key)
        {
            bool found = dictionary.ContainsKey(key);
            TrackPresence(dictionary, key);
            return found;
        }

        public static bool DictionaryContainsKey<TKey, TValue>(Dictionary<TKey, TValue> dictionary, TKey key)
        {
            bool found = dictionary.ContainsKey(key);
            TrackPresence(dictionary, key);
            return found;
        }

        private static void TrackPresence<TKey, TValue>(IDictionary<TKey, TValue> dictionary, TKey key)
        {
            if (ReactiveAPI.IsCollecting)
                (Find(dictionary) as DictionaryState<TKey, TValue>)?.TrackPresence(key);
        }

        public static bool DictionaryContainsValue<TKey, TValue>(Dictionary<TKey, TValue> dictionary, TValue value)
        {
            TrackContents(dictionary);
            return dictionary.ContainsValue(value);
        }

        public static void IDictionarySetItem<TKey, TValue>(IDictionary<TKey, TValue> dictionary, TKey key, TValue value)
        {
            var state = PrepareWrite<DictionaryState<TKey, TValue>>(dictionary);
            if (state == null)
            {
                dictionary[key] = value;
                return;
            }

            bool present = dictionary.TryGetValue(key, out var previous);
            dictionary[key] = value;
            state.ChangeAssignment(key, present, previous, value);
        }

        public static void DictionarySetItem<TKey, TValue>(Dictionary<TKey, TValue> dictionary, TKey key, TValue value)
        {
            var state = PrepareWrite<DictionaryState<TKey, TValue>>(dictionary);
            if (state == null)
            {
                dictionary[key] = value;
                return;
            }

            bool present = dictionary.TryGetValue(key, out var previous);
            dictionary[key] = value;
            state.ChangeAssignment(key, present, previous, value);
        }

        public static void IDictionaryAdd<TKey, TValue>(IDictionary<TKey, TValue> dictionary, TKey key, TValue value)
        {
            var state = PrepareWrite<DictionaryState<TKey, TValue>>(dictionary);
            dictionary.Add(key, value);
            state?.ChangeMembership(key);
        }

        public static void DictionaryAdd<TKey, TValue>(Dictionary<TKey, TValue> dictionary, TKey key, TValue value)
        {
            var state = PrepareWrite<DictionaryState<TKey, TValue>>(dictionary);
            dictionary.Add(key, value);
            state?.ChangeMembership(key);
        }

        public static bool DictionaryTryAdd<TKey, TValue>(Dictionary<TKey, TValue> dictionary, TKey key, TValue value)
        {
            var state = PrepareWrite<DictionaryState<TKey, TValue>>(dictionary);
            bool added = dictionary.TryAdd(key, value);
            if (added) state?.ChangeMembership(key);
            return added;
        }

        public static bool IDictionaryRemove<TKey, TValue>(IDictionary<TKey, TValue> dictionary, TKey key)
        {
            var state = PrepareWrite<DictionaryState<TKey, TValue>>(dictionary);
            bool removed = dictionary.Remove(key);
            if (removed) state?.ChangeMembership(key);
            return removed;
        }

        public static bool DictionaryRemove<TKey, TValue>(Dictionary<TKey, TValue> dictionary, TKey key)
        {
            var state = PrepareWrite<DictionaryState<TKey, TValue>>(dictionary);
            bool removed = dictionary.Remove(key);
            if (removed) state?.ChangeMembership(key);
            return removed;
        }

        public static bool DictionaryRemoveValue<TKey, TValue>(Dictionary<TKey, TValue> dictionary, TKey key, out TValue value)
        {
            var state = PrepareWrite<DictionaryState<TKey, TValue>>(dictionary);
            bool removed = dictionary.Remove(key, out value);
            if (removed) state?.ChangeMembership(key);
            return removed;
        }

        public static void DictionaryClear<TKey, TValue>(Dictionary<TKey, TValue> dictionary)
        {
            if (!TryClear<KeyValuePair<TKey, TValue>>(dictionary)) dictionary.Clear();
        }

        private sealed class DictionaryState<TKey, TValue> : ItemState<KeyValuePair<TKey, TValue>>
        {
            private readonly ReactiveDependency keys = new();
            private readonly IEqualityComparer<TKey> comparer;
            private KeyDependencies<TKey> presence;
            private KeyDependencies<TKey> values;

            internal DictionaryState(IEqualityComparer<TKey> comparer) => this.comparer = comparer;

            internal void TrackKeys() => ReactiveAPI.Track(keys);
            internal void TrackPresence(TKey key) => (presence ??= new KeyDependencies<TKey>(comparer)).Track(key);
            internal void TrackValue(TKey key) => (values ??= new KeyDependencies<TKey>(comparer)).Track(key);
            internal override void TrackItem(KeyValuePair<TKey, TValue> item) => TrackValue(item.Key);

            internal void ChangeAssignment(TKey key, bool present, TValue previous, TValue value)
            {
                if (!present) ChangeMembership(key);
                else if (!EqualityComparer<TValue>.Default.Equals(previous, value))
                {
#if UNITY_EDITOR
                    RecordScriptEdit(key);
#endif
                    Trigger(false, values?.Find(key));
                }
            }

            internal void ChangeMembership(TKey key)
            {
#if UNITY_EDITOR
                RecordScriptEdit(key);
#endif
                Trigger(true, presence?.Find(key), values?.Find(key), keys);
            }
            internal override void ChangeMembership(KeyValuePair<TKey, TValue> item) => ChangeMembership(item.Key);

            internal override void Clear(ICollection<KeyValuePair<TKey, TValue>> collection)
            {
                if (collection.Count == 0) return;
                var dictionary = (IDictionary<TKey, TValue>)collection;
                List<ReactiveDependency> affected = null;
                presence?.Collect(dictionary.ContainsKey, ref affected);
                values?.Collect(dictionary.ContainsKey, ref affected);
                dictionary.Clear();
#if UNITY_EDITOR
                snapshot?.Clear();
#endif
                Trigger(true, keys, multiple: affected);
            }

#if UNITY_EDITOR
            private SerializedDictionary<TKey, TValue> serialized;
            private Dictionary<TKey, TValue> snapshot;

            internal void ObserveSerialized(SerializedDictionary<TKey, TValue> dictionary)
            {
                if (snapshot != null) return;
                serialized = dictionary;
                snapshot = new Dictionary<TKey, TValue>(dictionary, comparer);
            }

            private void RecordScriptEdit(TKey key)
            {
                if (snapshot == null) return;
                if (serialized.TryGetValue(key, out var value)) snapshot[key] = value;
                else snapshot.Remove(key);
            }

            internal override void CollectSerializedChanges(ref List<ReactiveDependency> affected)
            {
                if (snapshot == null) return;

                bool resized = serialized.Count != snapshot.Count;
                bool keysChanged = resized;
                bool valuesChanged = false;
                foreach (var pair in snapshot)
                {
                    if (!serialized.TryGetValue(pair.Key, out var value)) keysChanged = true;
                    else if (!EqualityComparer<TValue>.Default.Equals(pair.Value, value)) valuesChanged = true;
                }
                if (!keysChanged && !valuesChanged) return;

                if (keysChanged)
                {
                    (affected ??= new List<ReactiveDependency>()).Add(keys);
                    presence?.Collect(key => serialized.ContainsKey(key) != snapshot.ContainsKey(key), ref affected);
                }
                values?.Collect(SerializedValueChanged, ref affected);
                snapshot.Clear();
                foreach (var pair in serialized)
                    snapshot.Add(pair.Key, pair.Value);
                RecordSerializedChange(resized, ref affected);
            }

            private bool SerializedValueChanged(TKey key)
            {
                bool wasPresent = snapshot.TryGetValue(key, out var before);
                bool isPresent = serialized.TryGetValue(key, out var after);
                return wasPresent != isPresent || (isPresent && !EqualityComparer<TValue>.Default.Equals(before, after));
            }
#endif
        }
    }
}
