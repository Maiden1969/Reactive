using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Reactive.Runtime
{
    [Serializable]
    public sealed class ReactiveList<T> : ReactiveListBase<T>
    {
        [SerializeField] private List<T> items;
        protected override List<T> Storage { get => items; set => items = value; }

        public ReactiveList() : this(0) { }
        public ReactiveList(int capacity) => items = new List<T>(capacity);
        public ReactiveList(IEnumerable<T> source) => items = new List<T>(source);
    }

    [Serializable]
    public abstract class ReactiveListBase<T> : ReactiveCollection, IList<T>, IReadOnlyReactiveList<T>
    {
        protected abstract List<T> Storage { get; set; }
        [NonSerialized] private Dictionary<int, Slot<int>> positions;
        [NonSerialized] private int start, end;
        private static readonly EqualityComparer<T> Equal = EqualityComparer<T>.Default;

        [NonSerialized] private ReadOnlySignal<(int index, T value)> _added;
        public ReadOnlySignal<(int index, T value)> added => Operation(ref _added);
        public bool Added(out (int index, T value) data) => added.TryGet(out data);
        public bool Added(out int index, out T value)
        {
            bool fired = Added(out var data);
            (index, value) = data;
            return fired;
        }

        [NonSerialized] private ReadOnlySignal<(int index, T value)> _removed;
        public ReadOnlySignal<(int index, T value)> removed => Operation(ref _removed);
        public bool Removed(out (int index, T value) data) => removed.TryGet(out data);
        public bool Removed(out int index, out T value)
        {
            bool fired = Removed(out var data);
            (index, value) = data;
            return fired;
        }

        [NonSerialized] private ReadOnlySignal<(int index, T oldValue, T newValue)> _changed;
        public ReadOnlySignal<(int index, T oldValue, T newValue)> changed => Operation(ref _changed);
        public bool Changed(out (int index, T oldValue, T newValue) data) => changed.TryGet(out data);
        public bool Changed(out int index, out T oldValue, out T newValue)
        {
            bool fired = Changed(out var data);
            (index, oldValue, newValue) = data;
            return fired;
        }

        [NonSerialized] private ReadOnlySignal<(int oldIndex, int newIndex, T value)> _moved;
        public ReadOnlySignal<(int oldIndex, int newIndex, T value)> moved => Operation(ref _moved);
        public bool Moved(out (int oldIndex, int newIndex, T value) data) => moved.TryGet(out data);
        public bool Moved(out int oldIndex, out int newIndex, out T value)
        {
            bool fired = Moved(out var data);
            (oldIndex, newIndex, value) = data;
            return fired;
        }

        [NonSerialized] private ReadOnlySignal<IReadOnlyList<T>> _cleared;
        public ReadOnlySignal<IReadOnlyList<T>> cleared => Operation(ref _cleared);
        public bool Cleared(out IReadOnlyList<T> data) => cleared.TryGet(out data);

        [NonSerialized] private ReadOnlySignal<IReadOnlyList<T>> _reordered;
        public ReadOnlySignal<IReadOnlyList<T>> reordered => Operation(ref _reordered);
        public bool Reordered(out IReadOnlyList<T> data) => reordered.TryGet(out data);

        public int Count { get { TrackCount(); return Storage.Count; } }
        public bool IsReadOnly => false;
        public int Capacity { get => Storage.Capacity; set => Storage.Capacity = value; }
        private void Read(int index)
        {
            if (!ReactiveAPI.IsCollecting || ReactiveAPI.CollectingBeforeWatch || index < 0) return;
            Observe();
            Slot<int>.Read(ref positions, index);
        }
        public T this[int index]
        {
            get { Read(index); return Storage[index]; }
            set
            {
                ReactiveAPI.RequireWritable();
                var old = Storage[index];
                Storage[index] = value;
                if (Equal.Equals(old, value)) return;
                start = end = index;
                Notify(HasContent ? changed : _changed, (index, old, value), false);
            }
        }

        public T GetOrDefault(int index, T fallback = default) => TryGet(index, out var item) ? item : fallback;
        public bool TryGet(int index, out T value)
        {
            Read(index);
            bool valid = (uint)index < (uint)Storage.Count;
            value = valid ? Storage[index] : default;
            return valid;
        }

        public int IndexOf(T item) { TrackEnumeration(); return Storage.IndexOf(item); }
        public bool Contains(T item) => IndexOf(item) >= 0;
        public void CopyTo(T[] array, int index) { TrackEnumeration(); Storage.CopyTo(array, index); }
        public List<T> ToList() { TrackEnumeration(); return new List<T>(Storage); }
        public T[] ToArray() { TrackEnumeration(); return Storage.ToArray(); }
        public List<T>.Enumerator GetEnumerator() { TrackEnumeration(); return Storage.GetEnumerator(); }
        IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public void Add(T item) => Insert(Storage.Count, item);
        public void Insert(int index, T item)
        {
            ReactiveAPI.RequireWritable();
            Storage.Insert(index, item);
            start = index;
            end = Storage.Count - 1;
            shift = 1;
            Notify(HasContent ? added : _added, (index, item), true);
        }
        public bool Remove(T item)
        {
            int index = Storage.IndexOf(item);
            if (index < 0) return false;
            RemoveAt(index);
            return true;
        }
        public void RemoveAt(int index)
        {
            ReactiveAPI.RequireWritable();
            var old = Storage[index];
            Storage.RemoveAt(index);
            start = index;
            end = Storage.Count;
            shift = -1;
            removedItem = old;
            Notify(HasContent ? removed : _removed, (index, old), true);
        }
        public void Clear()
        {
            ReactiveAPI.RequireWritable();
            if (Storage.Count == 0) return;
            IReadOnlyList<T> old = HasContent || _cleared?.Observed == true ? Storage.ToArray() : null;
            start = 0;
            end = Storage.Count - 1;
            Storage.Clear();
            Notify(HasContent ? cleared : _cleared, old, true);
        }
        public void AddRange(IEnumerable<T> source) => InsertRange(Storage.Count, source);
        public void InsertRange(int index, IEnumerable<T> source)
        {
            if ((uint)index > Storage.Count) throw new ArgumentOutOfRangeException(nameof(index));
            foreach (var item in new List<T>(source)) Insert(index++, item);
        }
        public void RemoveRange(int index, int count)
        {
            if (index < 0 || count < 0 || index > Storage.Count - count) throw new ArgumentOutOfRangeException();
            while (count-- > 0) RemoveAt(index);
        }
        public int RemoveAll(Predicate<T> match)
        {
            if (match == null) throw new ArgumentNullException(nameof(match));
            int n = 0;
            for (int i = Storage.Count - 1; i >= 0; i--)
                if (match(Storage[i])) { RemoveAt(i); n++; }
            return n;
        }

        public void Move(int oldIndex, int newIndex)
        {
            ReactiveAPI.RequireWritable();
            T item = Storage[oldIndex];
            if ((uint)newIndex >= Storage.Count) throw new ArgumentOutOfRangeException(nameof(newIndex));
            if (oldIndex == newIndex) return;
            if (positions != null) previous = Storage.ToArray();
            Storage.RemoveAt(oldIndex);
            Storage.Insert(newIndex, item);
            start = Math.Min(oldIndex, newIndex);
            end = Math.Max(oldIndex, newIndex);
            Notify(HasContent ? moved : _moved, (oldIndex, newIndex, item), false);
        }
        public void Sort() => Sort(Comparer<T>.Default);
        public void Sort(IComparer<T> comparer) => Sort(0, Storage.Count, comparer);
        public void Sort(Comparison<T> comparison) => Sort(Comparer<T>.Create(comparison));
        public void Sort(int index, int count, IComparer<T> comparer)
        {
            ReactiveAPI.RequireWritable();
            var sorted = new List<T>(Storage);
            sorted.Sort(index, count, comparer);
            Reorder(sorted);
        }
        public void Reverse() => Reverse(0, Storage.Count);
        public void Reverse(int index, int count)
        {
            ReactiveAPI.RequireWritable();
            var reversed = new List<T>(Storage);
            reversed.Reverse(index, count);
            Reorder(reversed);
        }
        private void Reorder(List<T> next)
        {
            int i = 0;
            while (i < Storage.Count && Equal.Equals(Storage[i], next[i])) i++;
            if (i == Storage.Count) return;
            start = i;
            end = Storage.Count - 1;
            var old = Storage;
            Storage = next;
            previous = old;
            Notify(HasContent ? reordered : _reordered, (IReadOnlyList<T>)old.AsReadOnly(), false);
        }

        [NonSerialized] private int shift;
        [NonSerialized] private T removedItem;
        [NonSerialized] private IReadOnlyList<T> previous;
        internal override void NotifyDetails(bool resized)
        {
            try
            {
                if (positions == null) return;
                if (start == end && previous == null)
                {
                    if (positions.TryGetValue(start, out var slot)) slot.Trigger();
                    return;
                }
                foreach (var pair in positions)
                {
                    int i = pair.Key;
                    if (i < start || i > end) continue;
                    if (previous != null && Equal.Equals(previous[i], Storage[i])) continue;
                    if (shift == 1 && i < end && Equal.Equals(Storage[i], Storage[i+1])) continue;
                    if (shift == -1 && i < end && Equal.Equals(Storage[i], i == start ? removedItem : Storage[i-1])) continue;
                    pair.Value.Trigger();
                }
            }
            finally { previous = null; shift = 0; removedItem = default; }
        }
#if UNITY_EDITOR
        [NonSerialized] private List<T> shadow;
        internal override void Capture() => shadow = new List<T>(Storage);
        internal override void ValidateChanges()
        {
            var next = Storage;
            int first = 0;
            while (first < Math.Min(shadow.Count, next.Count) && Equal.Equals(shadow[first], next[first])) first++;
            if (first == next.Count && first == shadow.Count) return;
            Storage = shadow;
            if (next.Count == 0) { Clear(); return; }
            if (next.Count == Storage.Count)
            {
                int last = next.Count - 1;
                while (last > first && Equal.Equals(Storage[last], next[last])) last--;
                if (first != last)
                {
                    foreach (var (from, to) in new[] { (first, last), (last, first) })
                    {
                        var movedCopy = new List<T>(Storage);
                        var item = movedCopy[from];
                        movedCopy.RemoveAt(from);
                        movedCopy.Insert(to, item);
                        if (System.Linq.Enumerable.SequenceEqual(movedCopy, next)) { Move(from, to); return; }
                    }
                    var remaining = new List<T>(Storage);
                    if (next.TrueForAll(item => remaining.Remove(item))) { Reorder(next); return; }
                }
            }
            int suffix = 0;
            while (suffix < Math.Min(Storage.Count, next.Count) - first &&
                Equal.Equals(Storage[Storage.Count-1-suffix], next[next.Count-1-suffix])) suffix++;
            int overlap = Math.Min(Storage.Count, next.Count) - suffix;
            for (int i = first; i < overlap; i++) this[i] = next[i];
            while (Storage.Count > next.Count) RemoveAt(overlap);
            while (Storage.Count < next.Count)
            {
                Insert(overlap, next[overlap]);
                overlap++;
            }
        }
#endif
    }
}
