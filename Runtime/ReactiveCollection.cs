using System;
using System.Collections.Generic;

namespace Reactive.Runtime
{
    [Serializable]
    public abstract class ReactiveCollection
    {
        [NonSerialized] private ReactiveDependency count, content, enumeration;
        internal bool HasContent => content?.Observed == true;

        internal void TrackAll() => Track(ref content);
        internal void TrackCount() => Track(ref count);
        internal void TrackEnumeration() => Track(ref enumeration);

        internal void Track(ref ReactiveDependency slot)
        {
            if (!ReactiveAPI.IsCollecting || ReactiveAPI.CollectingBeforeWatch) return;
            Observe();
            ReactiveAPI.Track(slot ??= new ReactiveDependency());
        }

        internal ReadOnlySignal<T> Operation<T>(ref ReadOnlySignal<T> signal)
        {
            Observe();
            return signal ??= new ReadOnlySignal<T>();
        }

        internal void Notify<T>(ReadOnlySignal<T> signal, T value, bool resized)
        {
#if UNITY_EDITOR
            if (watching) Capture();
#endif
            // All affected dependencies enter one synchronous dispatch. Only content
            // and operation subscribers receive the transient operation context.
            ReactiveAPI.BeginComputedInvalidation();
            try
            {
                if (HasContent || signal?.Observed == true)
                {
                    object payload = value;
                    content?.Trigger(signal, payload);
                    if (signal.Observed) signal.Dependency.Trigger(signal, payload);
                }
                if (resized) count?.Trigger();
                enumeration?.Trigger();
                NotifyDetails(resized);
            }
            finally { ReactiveAPI.EndComputedInvalidation(); }
        }

        internal abstract void NotifyDetails(bool resized);

        internal void Observe()
        {
#if UNITY_EDITOR
            if (watching) return;
            EditorActive = watching = true;
            Capture();
#endif
        }

#if UNITY_EDITOR
        [NonSerialized] private bool watching;
        internal static bool EditorActive;
        internal abstract void Capture();
        internal abstract void ValidateChanges();
        internal void ValidateEditor()
        {
            if (watching) ValidateChanges();
        }
#endif
    }

    // Drop unused keys after a watcher moves to another key or stops.
    internal sealed class Slot<K> : ReactiveDependency
    {
        private readonly Dictionary<K, Slot<K>> owner;
        internal readonly K Key;
        private Slot(Dictionary<K, Slot<K>> owner, K key) { this.owner = owner; Key = key; }
        protected override void OnEmpty() => owner.Remove(Key);
        protected override void OnSubscribed() => owner[Key] = this;

        internal static void Read(ref Dictionary<K, Slot<K>> slots, K key, IEqualityComparer<K> comparer = null)
        {
            slots ??= new Dictionary<K, Slot<K>>(comparer);
            if (!slots.TryGetValue(key, out var slot)) slots.Add(key, slot = new Slot<K>(slots, key));
            ReactiveAPI.Track(slot);
        }
    }

    public interface IReadOnlyReactiveList<T> : IReadOnlyList<T>
    {
        ReadOnlySignal<(int index, T value)> added { get; }
        ReadOnlySignal<(int index, T value)> removed { get; }
        ReadOnlySignal<(int index, T oldValue, T newValue)> changed { get; }
        ReadOnlySignal<(int oldIndex, int newIndex, T value)> moved { get; }
        ReadOnlySignal<IReadOnlyList<T>> cleared { get; }
        ReadOnlySignal<IReadOnlyList<T>> reordered { get; }
        T GetOrDefault(int index, T fallback = default);
        bool TryGet(int index, out T value);
        bool Added(out (int index, T value) data);
        bool Added(out int index, out T value);
        bool Removed(out (int index, T value) data);
        bool Removed(out int index, out T value);
        bool Changed(out (int index, T oldValue, T newValue) data);
        bool Changed(out int index, out T oldValue, out T newValue);
        bool Moved(out (int oldIndex, int newIndex, T value) data);
        bool Moved(out int oldIndex, out int newIndex, out T value);
        bool Cleared(out IReadOnlyList<T> values);
        bool Reordered(out IReadOnlyList<T> values);
    }

    public interface IReadOnlyReactiveDictionary<K,V> : IReadOnlyDictionary<K,V>
    {
        ReadOnlySignal<(K key, V value)> added { get; }
        ReadOnlySignal<(K key, V value)> removed { get; }
        ReadOnlySignal<(K key, V oldValue, V newValue)> changed { get; }
        ReadOnlySignal<IReadOnlyDictionary<K,V>> cleared { get; }
        V GetOrDefault(K key, V fallback = default);
        bool TryGet(K key, out V value);
        bool Added(out (K key, V value) data);
        bool Added(out K key, out V value);
        bool Removed(out (K key, V value) data);
        bool Removed(out K key, out V value);
        bool Changed(out (K key, V oldValue, V newValue) data);
        bool Changed(out K key, out V oldValue, out V newValue);
        bool Cleared(out IReadOnlyDictionary<K,V> values);
    }

    public interface IReadOnlyReactiveHashSet<T> : IReadOnlyCollection<T>
    {
        bool Contains(T item);
        ReadOnlySignal<T> added { get; }
        ReadOnlySignal<T> removed { get; }
        ReadOnlySignal<IReadOnlyCollection<T>> cleared { get; }
        bool Added(out T value);
        bool Removed(out T value);
        bool Cleared(out IReadOnlyCollection<T> values);
    }
}
