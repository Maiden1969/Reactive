using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Reactive.Runtime
{
    [Serializable]
    public sealed class ReactiveHashSet<T> : ReactiveHashSetBase<T>
    {
        [SerializeField] private List<T> items = new();
        protected override List<T> Storage { get => items; set => items = value; }

        public ReactiveHashSet() : base() { }
        public ReactiveHashSet(int capacity) : base(capacity) { }
        public ReactiveHashSet(IEqualityComparer<T> comparer) : base(comparer) { }
        public ReactiveHashSet(int capacity, IEqualityComparer<T> comparer) : base(capacity, comparer) { }
        public ReactiveHashSet(IEnumerable<T> source, IEqualityComparer<T> comparer = null) : base(source, comparer) { }
    }

    [Serializable]
    public abstract class ReactiveHashSetBase<T> : ReactiveCollection, ISet<T>, IReadOnlyReactiveHashSet<T>, ISerializationCallbackReceiver
    {
        protected abstract List<T> Storage { get; set; }
        [NonSerialized] private HashSet<T> set;
        [NonSerialized] private Dictionary<T, Slot<T>> members;
        [NonSerialized] private ReactiveDependency nullMember;
        [NonSerialized] private T affected;
        [NonSerialized] private T[] clearing;

        protected ReactiveHashSetBase() : this(0, null) { }
        protected ReactiveHashSetBase(int capacity) : this(capacity, null) { }
        protected ReactiveHashSetBase(IEqualityComparer<T> comparer) : this(0, comparer) { }
        protected ReactiveHashSetBase(int capacity, IEqualityComparer<T> comparer) => set = new HashSet<T>(capacity, comparer);
        protected ReactiveHashSetBase(IEnumerable<T> source, IEqualityComparer<T> comparer = null) => set = new HashSet<T>(source, comparer);

        [NonSerialized] private ReadOnlySignal<T> _added;
        public ReadOnlySignal<T> added => Operation(ref _added);
        public bool Added(out T data) => added.TryGet(out data);

        [NonSerialized] private ReadOnlySignal<T> _removed;
        public ReadOnlySignal<T> removed => Operation(ref _removed);
        public bool Removed(out T data) => removed.TryGet(out data);

        [NonSerialized] private ReadOnlySignal<IReadOnlyCollection<T>> _cleared;
        public ReadOnlySignal<IReadOnlyCollection<T>> cleared => Operation(ref _cleared);
        public bool Cleared(out IReadOnlyCollection<T> data) => cleared.TryGet(out data);

        public IEqualityComparer<T> Comparer => set.Comparer;
        public int Count { get { TrackCount(); return set.Count; } }
        public bool IsReadOnly => false;
        public bool Contains(T item)
        {
            if (ReactiveAPI.IsCollecting && !ReactiveAPI.CollectingBeforeWatch)
            {
                Observe();
                if (item is null) Track(ref nullMember);
                else Slot<T>.Read(ref members, item, Comparer);
            }
            return set.Contains(item);
        }
        public bool Add(T item)
        {
            ReactiveAPI.RequireWritable();
            if (!set.Add(item)) return false;
            affected = item;
            Notify(HasContent ? added : _added, item, true);
            return true;
        }
        void ICollection<T>.Add(T item) => Add(item);
        public bool Remove(T item)
        {
            ReactiveAPI.RequireWritable();
            if (!set.TryGetValue(item, out var old)) return false;
            set.Remove(old);
            affected = old;
            Notify(HasContent ? removed : _removed, old, true);
            return true;
        }
        private T[] Snapshot() { var result = new T[set.Count]; set.CopyTo(result); return result; }
        public void Clear()
        {
            ReactiveAPI.RequireWritable();
            if (set.Count == 0) return;
            if (HasContent || _cleared?.Observed == true || members != null || nullMember != null) clearing = Snapshot();
            set.Clear();
            Notify(HasContent ? cleared : _cleared, (IReadOnlyCollection<T>)clearing, true);
        }
        internal override void NotifyDetails(bool resized)
        {
            void Fire(T item)
            {
                if (item is null) nullMember?.Trigger();
                else if (members != null && members.TryGetValue(item, out var slot)) slot.Trigger();
            }
            if (clearing != null)
            {
                foreach (var item in clearing) Fire(item);
                clearing = null;
            }
            else Fire(affected);
            affected = default;
        }
        public void UnionWith(IEnumerable<T> other)
        {
            foreach (var item in new List<T>(other)) Add(item);
        }
        public void ExceptWith(IEnumerable<T> other)
        {
            foreach (var item in new List<T>(other)) Remove(item);
        }
        public void IntersectWith(IEnumerable<T> other)
        {
            var keep = new HashSet<T>(other, Comparer);
            RemoveWhere(item => !keep.Contains(item));
        }
        public void SymmetricExceptWith(IEnumerable<T> other)
        {
            foreach (var item in new HashSet<T>(other, Comparer))
                if (!Remove(item)) Add(item);
        }
        public int RemoveWhere(Predicate<T> match)
        {
            if (match == null) throw new ArgumentNullException(nameof(match));
            int removed = 0;
            foreach (var item in Snapshot()) if (match(item) && Remove(item)) removed++;
            return removed;
        }
        public bool SetEquals(IEnumerable<T> other) { TrackEnumeration(); return set.SetEquals(other); }
        public bool IsSubsetOf(IEnumerable<T> other) { TrackEnumeration(); return set.IsSubsetOf(other); }
        public bool IsSupersetOf(IEnumerable<T> other) { TrackEnumeration(); return set.IsSupersetOf(other); }
        public bool IsProperSubsetOf(IEnumerable<T> other) { TrackEnumeration(); return set.IsProperSubsetOf(other); }
        public bool IsProperSupersetOf(IEnumerable<T> other) { TrackEnumeration(); return set.IsProperSupersetOf(other); }
        public bool Overlaps(IEnumerable<T> other) { TrackEnumeration(); return set.Overlaps(other); }
        public void CopyTo(T[] array, int index) { TrackEnumeration(); set.CopyTo(array, index); }
        public HashSet<T> ToHashSet() { TrackEnumeration(); return new HashSet<T>(set, Comparer); }
        public HashSet<T>.Enumerator GetEnumerator() { TrackEnumeration(); return set.GetEnumerator(); }
        IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public void OnBeforeSerialize()
        {
            if (set == null) return;
            Storage ??= new List<T>();
            var written = new HashSet<T>(Comparer);
            Storage.RemoveAll(item => !set.Contains(item));
            foreach (var item in Storage) written.Add(item);
            foreach (var item in set) if (written.Add(item)) Storage.Add(item);
        }
        public void OnAfterDeserialize()
        {
            set ??= new HashSet<T>();
            set.Clear();
            if (Storage != null) set.UnionWith(Storage);
        }
#if UNITY_EDITOR
        [NonSerialized] private HashSet<T> shadow;
        internal override void Capture() => shadow = new HashSet<T>(set, Comparer);
        internal override void ValidateChanges()
        {
            var next = set;
            if (next.SetEquals(shadow)) return;
            set = new HashSet<T>(shadow, Comparer);
            if (next.Count == 0) { Clear(); return; }
            IntersectWith(next);
            UnionWith(next);
        }
#endif
    }
}
