using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Reactive.Runtime
{
    // Woven calls find the state by collection identity, including through interface aliases.
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static partial class ReactiveKeyedCollections
    {
        private static ConditionalWeakTable<object, State> collections = new();

        internal static void Reset() => collections = new();

        public static void RegisterSet<T>(ISet<T> set)
        {
            if (set is HashSet<T> hashSet &&
                (hashSet is SerializedHashSet<T> || hashSet.GetType() == typeof(HashSet<T>)))
                collections.GetValue(hashSet, key => new SetState<T>(((HashSet<T>)key).Comparer));
        }

        public static void RegisterDictionary<TKey, TValue>(IDictionary<TKey, TValue> dictionary)
        {
            if (dictionary is Dictionary<TKey, TValue> map &&
                (map is SerializedDictionary<TKey, TValue> || map.GetType() == typeof(Dictionary<TKey, TValue>)))
                collections.GetValue(map, key => new DictionaryState<TKey, TValue>(((Dictionary<TKey, TValue>)key).Comparer));
        }

#if UNITY_EDITOR
        public static void RegisterSerializedSet<T>(SerializedHashSet<T> set)
        {
            RegisterSet(set);
            if (ReactiveAPI.IsCollecting)
                (Find(set) as SetState<T>)?.ObserveSerialized(set);
        }

        public static void RegisterSerializedDictionary<TKey, TValue>(SerializedDictionary<TKey, TValue> dictionary)
        {
            RegisterDictionary(dictionary);
            if (ReactiveAPI.IsCollecting)
                (Find(dictionary) as DictionaryState<TKey, TValue>)?.ObserveSerialized(dictionary);
        }

        internal static void CheckSerialized(object collection, ref List<ReactiveDependency> affected) =>
            Find(collection)?.CollectSerializedChanges(ref affected);
#endif

        private static State Find(object collection) =>
            collection != null && collections.TryGetValue(collection, out var state) ? state : null;

        private static TState PrepareWrite<TState>(object collection) where TState : State
        {
            var state = Find(collection) as TState;
            if (state != null) ReactiveAPI.RequireWritable();
            return state;
        }

        internal static void TrackCount(object collection)
        {
            if (ReactiveAPI.IsCollecting) Find(collection)?.TrackCount();
        }

        internal static void TrackContents(object collection)
        {
            if (ReactiveAPI.IsCollecting) Find(collection)?.TrackContents();
        }

        internal static long TrackVersion(object collection)
        {
            var state = Find(collection);
            if (state == null) return 0;
            state.TrackContents();
            return state.Version;
        }

        internal static void TrackContains<T>(ICollection<T> collection, T item)
        {
            if (ReactiveAPI.IsCollecting)
                (Find(collection) as ItemState<T>)?.TrackItem(item);
        }

        internal static bool TryAdd<T>(ICollection<T> collection, T item)
        {
            var state = PrepareWrite<ItemState<T>>(collection);
            if (state == null) return false;
            int previousCount = collection.Count;
            collection.Add(item);
            if (collection.Count != previousCount) state.ChangeMembership(item);
            return true;
        }

        internal static bool TryRemove<T>(ICollection<T> collection, T item, out bool removed)
        {
            removed = false;
            var state = PrepareWrite<ItemState<T>>(collection);
            if (state == null) return false;
            removed = collection.Remove(item);
            if (removed) state.ChangeMembership(item);
            return true;
        }

        internal static bool TryClear<T>(ICollection<T> collection)
        {
            var state = PrepareWrite<ItemState<T>>(collection);
            if (state == null) return false;
            state.Clear(collection);
            return true;
        }

        private class State
        {
            private readonly ReactiveDependency count = new();
            private readonly ReactiveDependency contents = new();

            internal long Version { get; private set; }

            internal void TrackCount() => ReactiveAPI.Track(count);
            internal void TrackContents() => ReactiveAPI.Track(contents);

#if UNITY_EDITOR
            internal virtual void CollectSerializedChanges(ref List<ReactiveDependency> affected) { }

            protected void RecordSerializedChange(bool resized, ref List<ReactiveDependency> affected)
            {
                Version++;
                affected ??= new List<ReactiveDependency>();
                if (resized) affected.Add(count);
                affected.Add(contents);
            }
#endif

            protected void Trigger(bool resized, ReactiveDependency first = null, ReactiveDependency second = null,
                ReactiveDependency third = null, List<ReactiveDependency> multiple = null)
            {
                Version++;
                ReactiveAPI.BeginComputedInvalidation();
                try
                {
                    if (resized) count.Trigger();
                    contents.Trigger();
                    first?.Trigger();
                    second?.Trigger();
                    third?.Trigger();
                    if (multiple != null)
                        foreach (var dependency in multiple)
                            dependency.Trigger();
                }
                finally
                {
                    ReactiveAPI.EndComputedInvalidation();
                }
            }
        }

        private abstract class ItemState<T> : State
        {
            internal abstract void TrackItem(T item);
            internal abstract void ChangeMembership(T item);
            internal abstract void Clear(ICollection<T> collection);
        }

        private sealed class KeyDependencies<TKey>
        {
            private readonly Dictionary<Key, Slot> active;
            private readonly Dictionary<Key, WeakReference<Slot>> identities;
            private int pruneAt = 32;

            // Unlike Dictionary, HashSet can contain a null reference.
            private readonly struct Key
            {
                internal readonly TKey Value;
                internal Key(TKey value) => Value = value;
            }

            private sealed class KeyComparer : IEqualityComparer<Key>
            {
                private readonly IEqualityComparer<TKey> comparer;
                internal KeyComparer(IEqualityComparer<TKey> comparer) => this.comparer = comparer;
                public bool Equals(Key x, Key y) => comparer.Equals(x.Value, y.Value);
                public int GetHashCode(Key key) => key.Value is null ? 0 : comparer.GetHashCode(key.Value);
            }

            internal KeyDependencies(IEqualityComparer<TKey> comparer)
            {
                var keys = new KeyComparer(comparer);
                active = new Dictionary<Key, Slot>(keys);
                identities = new Dictionary<Key, WeakReference<Slot>>(keys);
            }

            internal void Track(TKey value)
            {
                var key = new Key(value);
                if (!identities.TryGetValue(key, out var weak) || !weak.TryGetTarget(out var slot))
                {
                    if (identities.Count >= pruneAt) Prune();
                    slot = new Slot(active, key);
                    identities[key] = new WeakReference<Slot>(slot);
                }
                ReactiveAPI.Track(slot);
            }

            internal ReactiveDependency Find(TKey value) =>
                active.TryGetValue(new Key(value), out var slot) ? slot : null;

            internal void Collect(Predicate<TKey> changed, ref List<ReactiveDependency> affected)
            {
                foreach (var pair in active)
                    if (changed(pair.Key.Value))
                        (affected ??= new List<ReactiveDependency>()).Add(pair.Value);
            }

            private void Prune()
            {
                List<Key> dead = null;
                foreach (var pair in identities)
                    if (!pair.Value.TryGetTarget(out _))
                        (dead ??= new List<Key>()).Add(pair.Key);
                if (dead != null)
                    foreach (var key in dead)
                        identities.Remove(key);
                pruneAt = Math.Max(32, identities.Count * 2);
            }

            private sealed class Slot : ReactiveDependency
            {
                private readonly Dictionary<Key, Slot> active;
                private readonly Key key;

                internal Slot(Dictionary<Key, Slot> active, Key key)
                {
                    this.active = active;
                    this.key = key;
                }

                // Preserve identity if another watcher stops during selector evaluation.
                protected override void OnSubscribed() => active[key] = this;
                protected override void OnEmpty() => active.Remove(key);
            }
        }
    }
}
