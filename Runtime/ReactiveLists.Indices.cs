using System;
using System.Collections.Generic;

namespace Reactive.Runtime
{
    public static partial class ReactiveLists
    {
        private static void TrackIndex<T>(object list, int index)
        {
            if (!ReactiveAPI.IsCollecting || list == null || !lists.TryGetValue(list, out var state) ||
                state is not ListState<T> typed)
                return;

            typed.TrackIndex(index);
        }

        // Presence is tracked separately: removing an element whose value is default(T)
        // still changes the position. A failed index read retains its normal exception.
        private sealed class IndexSlot<T> : ReactiveDependency
        {
            private readonly Dictionary<int, IndexSlot<T>> subscribed;
            private readonly IList<T> source;
            private readonly int index;
            private bool present;
            private T value;

            internal IndexSlot(Dictionary<int, IndexSlot<T>> subscribed, IList<T> source, int index)
            {
                this.subscribed = subscribed;
                this.source = source;
                this.index = index;
            }

            internal bool WouldChange(IList<T> next)
            {
                bool exists = (uint)index < (uint)next.Count;
                return exists != present || (exists && !EqualityComparer<T>.Default.Equals(value, next[index]));
            }

            internal bool Refresh()
            {
                bool exists = (uint)index < (uint)source.Count;
                T current = exists ? source[index] : default;
                if (exists == present && (!exists || EqualityComparer<T>.Default.Equals(value, current)))
                    return false;

                present = exists;
                value = current;
                return true;
            }

            protected override void OnSubscribed()
            {
                if (subscribed.ContainsKey(index)) return;
                // The initial Watch callback can change the list before registration finishes.
                present = (uint)index < (uint)source.Count;
                value = present ? source[index] : default;
                subscribed.Add(index, this);
            }
            protected override void OnEmpty() => subscribed.Remove(index);
        }

        private sealed partial class ListState<T>
        {
            private Dictionary<int, IndexSlot<T>> indices;

            // A Watch can stop another Watch in its initial callback, between reading
            // and subscribing. Preserve slot identity across that gap without retaining
            // stopped effects or inactive element values for the lifetime of the list.
            private Dictionary<int, WeakReference<IndexSlot<T>>> identities;
            private int pruneAt = 32;

            internal void TrackIndex(int index)
            {
                indices ??= new Dictionary<int, IndexSlot<T>>();
                if (indices.TryGetValue(index, out var slot))
                {
                    ReactiveAPI.Track(slot);
                    return;
                }

                identities ??= new Dictionary<int, WeakReference<IndexSlot<T>>>();
                if (!identities.TryGetValue(index, out var weak) || !weak.TryGetTarget(out slot))
                {
                    if (identities.Count >= pruneAt) PruneIdentities();
                    slot = new IndexSlot<T>(indices, source, index);
                    identities[index] = new WeakReference<IndexSlot<T>>(slot);
                }

                ReactiveAPI.Track(slot);
            }

            private void PruneIdentities()
            {
                List<int> dead = null;
                foreach (var pair in identities)
                    if (!pair.Value.TryGetTarget(out _)) (dead ??= new List<int>()).Add(pair.Key);
                if (dead != null)
                    foreach (int index in dead) identities.Remove(index);
                pruneAt = Math.Max(32, identities.Count * 2);
            }

            internal bool HasBeforeIndexWatchers
            {
                get
                {
                    if (indices == null) return false;
                    foreach (var slot in indices.Values)
                        if (slot.HasBeforeWatchers) return true;
                    return false;
                }
            }

            internal void CollectBeforeIndices(PendingChange change, IList<T> next)
            {
                if (indices == null) return;
                foreach (var slot in indices.Values)
                    if (slot.HasBeforeWatchers && slot.WouldChange(next)) change.Add(slot);
            }

            internal ReactiveDependency CollectEdit(Edit edit, int index, ref List<ReactiveDependency> changes)
            {
                if (indices == null || indices.Count == 0) return null;
                int first = 0;
                if (source.GetType() == typeof(List<T>))
                {
                    if (edit == Edit.Add || edit == Edit.Set)
                    {
                        int position = edit == Edit.Add ? source.Count - 1 : index;
                        return indices.TryGetValue(position, out var slot) && slot.Refresh() ? slot : null;
                    }

                    if (edit == Edit.Insert || edit == Edit.RemoveAt) first = index;
                }

                // Custom lists and Remove(value) may affect any observed position.
                changes = sparePositions ?? new List<ReactiveDependency>();
                sparePositions = null;
                CollectRange(first, ref changes);
                return null;
            }

            private void CollectRange(int first, ref List<ReactiveDependency> changes)
            {
                if (indices == null) return;
                foreach (var pair in indices)
                    if (pair.Key >= first && pair.Value.Refresh())
                        (changes ??= new List<ReactiveDependency>()).Add(pair.Value);
            }
        }
    }
}
