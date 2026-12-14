using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Reactive.Runtime
{
    [Serializable]
    public sealed class ReactiveList<T> : ReactiveCollection, IList<T>, IReadOnlyReactiveList<T>
    {
        [SerializeField] private List<T> items;
        [NonSerialized] private Dictionary<int, Slot<int>> positions;
        [NonSerialized] private int start, end;
        private static readonly EqualityComparer<T> Equal = EqualityComparer<T>.Default;

        public ReactiveList() : this(0) { }
        public ReactiveList(int capacity) => items = new List<T>(capacity);
        public ReactiveList(IEnumerable<T> source) => items = new List<T>(source);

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

        public int Count { get { TrackCount(); return items.Count; } }
        public bool IsReadOnly => false;
        public int Capacity { get => items.Capacity; set => items.Capacity = value; }
        private void Read(int index)
        {
            if (!ReactiveAPI.IsCollecting || ReactiveAPI.CollectingBeforeWatch || index < 0) return;
            Observe();
            Slot<int>.Read(ref positions, index);
        }
        public T this[int index]
        {
            get { Read(index); return items[index]; }
            set
            {
                ReactiveAPI.RequireWritable();
                var old = items[index];
                items[index] = value;
                if (Equal.Equals(old, value)) return;
                start = end = index;
                Notify(HasContent ? changed : _changed, (index, old, value), false);
            }
        }

        public T GetOrDefault(int index, T fallback = default) => TryGet(index, out var item) ? item : fallback;
        public bool TryGet(int index, out T value)
        {
            Read(index);
            bool valid = (uint)index < (uint)items.Count;
            value = valid ? items[index] : default;
            return valid;
        }

        public int IndexOf(T item) { TrackEnumeration(); return items.IndexOf(item); }
        public bool Contains(T item) => IndexOf(item) >= 0;
        public void CopyTo(T[] array, int index) { TrackEnumeration(); items.CopyTo(array, index); }
        public List<T> ToList() { TrackEnumeration(); return new List<T>(items); }
        public T[] ToArray() { TrackEnumeration(); return items.ToArray(); }
        public List<T>.Enumerator GetEnumerator() { TrackEnumeration(); return items.GetEnumerator(); }
        IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public void Add(T item) => Insert(items.Count, item);
        public void Insert(int index, T item)
        {
            ReactiveAPI.RequireWritable();
            items.Insert(index, item);
            start = index;
            end = items.Count - 1;
            shift = 1;
            Notify(HasContent ? added : _added, (index, item), true);
        }
        public bool Remove(T item)
        {
            int index = items.IndexOf(item);
            if (index < 0) return false;
            RemoveAt(index);
            return true;
        }
        public void RemoveAt(int index)
        {
            ReactiveAPI.RequireWritable();
            var old = items[index];
            items.RemoveAt(index);
            start = index;
            end = items.Count;
            shift = -1;
            removedItem = old;
            Notify(HasContent ? removed : _removed, (index, old), true);
        }
        public void Clear()
        {
            ReactiveAPI.RequireWritable();
            if (items.Count == 0) return;
            IReadOnlyList<T> old = HasContent || _cleared?.Observed == true ? items.ToArray() : null;
            start = 0;
            end = items.Count - 1;
            items.Clear();
            Notify(HasContent ? cleared : _cleared, old, true);
        }
        public void AddRange(IEnumerable<T> source) => InsertRange(items.Count, source);
        public void InsertRange(int index, IEnumerable<T> source)
        {
            if ((uint)index > items.Count) throw new ArgumentOutOfRangeException(nameof(index));
            foreach (var item in new List<T>(source)) Insert(index++, item);
        }
        public void RemoveRange(int index, int count)
        {
            if (index < 0 || count < 0 || index > items.Count - count) throw new ArgumentOutOfRangeException();
            while (count-- > 0) RemoveAt(index);
        }
        public int RemoveAll(Predicate<T> match)
        {
            if (match == null) throw new ArgumentNullException(nameof(match));
            int n = 0;
            for (int i = items.Count - 1; i >= 0; i--)
                if (match(items[i])) { RemoveAt(i); n++; }
            return n;
        }

        public void Move(int oldIndex, int newIndex)
        {
            ReactiveAPI.RequireWritable();
            T item = items[oldIndex];
            if ((uint)newIndex >= items.Count) throw new ArgumentOutOfRangeException(nameof(newIndex));
            if (oldIndex == newIndex) return;
            if (positions != null) previous = items.ToArray();
            items.RemoveAt(oldIndex);
            items.Insert(newIndex, item);
            start = Math.Min(oldIndex, newIndex);
            end = Math.Max(oldIndex, newIndex);
            Notify(HasContent ? moved : _moved, (oldIndex, newIndex, item), false);
        }
        public void Sort() => Sort(Comparer<T>.Default);
        public void Sort(IComparer<T> comparer) => Sort(0, items.Count, comparer);
        public void Sort(Comparison<T> comparison) => Sort(Comparer<T>.Create(comparison));
        public void Sort(int index, int count, IComparer<T> comparer)
        {
            ReactiveAPI.RequireWritable();
            var sorted = new List<T>(items);
            sorted.Sort(index, count, comparer);
            Reorder(sorted);
        }
        public void Reverse() => Reverse(0, items.Count);
        public void Reverse(int index, int count)
        {
            ReactiveAPI.RequireWritable();
            var reversed = new List<T>(items);
            reversed.Reverse(index, count);
            Reorder(reversed);
        }
        private void Reorder(List<T> next)
        {
            int i = 0;
            while (i < items.Count && Equal.Equals(items[i], next[i])) i++;
            if (i == items.Count) return;
            start = i;
            end = items.Count - 1;
            var old = items;
            items = next;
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
                    if (previous != null && Equal.Equals(previous[i], items[i])) continue;
                    if (shift == 1 && i < end && Equal.Equals(items[i], items[i+1])) continue;
                    if (shift == -1 && i < end && Equal.Equals(items[i], i == start ? removedItem : items[i-1])) continue;
                    pair.Value.Trigger();
                }
            }
            finally { previous = null; shift = 0; removedItem = default; }
        }
#if UNITY_EDITOR
        [NonSerialized] private List<T> shadow;
        internal override void Capture() => shadow = new List<T>(items);
        internal override void ValidateChanges()
        {
            var next = items;
            int first = 0;
            while (first < Math.Min(shadow.Count, next.Count) && Equal.Equals(shadow[first], next[first])) first++;
            if (first == next.Count && first == shadow.Count) return;
            items = shadow;
            if (next.Count == 0) { Clear(); return; }
            if (next.Count == items.Count)
            {
                int last = next.Count - 1;
                while (last > first && Equal.Equals(items[last], next[last])) last--;
                if (first != last)
                {
                    foreach (var (from, to) in new[] { (first, last), (last, first) })
                    {
                        var movedCopy = new List<T>(items);
                        var item = movedCopy[from];
                        movedCopy.RemoveAt(from);
                        movedCopy.Insert(to, item);
                        if (System.Linq.Enumerable.SequenceEqual(movedCopy, next)) { Move(from, to); return; }
                    }
                    var remaining = new List<T>(items);
                    if (next.TrueForAll(item => remaining.Remove(item))) { Reorder(next); return; }
                }
            }
            int suffix = 0;
            while (suffix < Math.Min(items.Count, next.Count) - first &&
                Equal.Equals(items[items.Count-1-suffix], next[next.Count-1-suffix])) suffix++;
            int overlap = Math.Min(items.Count, next.Count) - suffix;
            for (int i = first; i < overlap; i++) this[i] = next[i];
            while (items.Count > next.Count) RemoveAt(overlap);
            while (items.Count < next.Count)
            {
                Insert(overlap, next[overlap]);
                overlap++;
            }
        }
#endif
    }
}
