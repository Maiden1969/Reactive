using System;
using System.Collections.Generic;

namespace Reactive.Runtime
{
    public static partial class ReactiveKeyedCollections
    {
        public static int HashSetCount<T>(HashSet<T> set)
        {
            TrackCount(set);
            return set.Count;
        }

        public static HashSet<T>.Enumerator HashSetEnumerate<T>(HashSet<T> set)
        {
            TrackContents(set);
            return set.GetEnumerator();
        }

        public static bool HashSetTryGetValue<T>(HashSet<T> set, T equalValue, out T actualValue)
        {
            bool found = set.TryGetValue(equalValue, out actualValue);
            TrackContains(set, equalValue);
            return found;
        }

        public static bool HashSetContains<T>(HashSet<T> set, T item)
        {
            bool found = set.Contains(item);
            TrackContains(set, item);
            return found;
        }

        public static bool HashSetAdd<T>(HashSet<T> set, T item)
        {
            var state = PrepareWrite<SetState<T>>(set);
            bool added = set.Add(item);
            if (added) state?.ChangeMembership(item);
            return added;
        }

        public static bool HashSetRemove<T>(HashSet<T> set, T item)
        {
            var state = PrepareWrite<SetState<T>>(set);
            bool removed = set.Remove(item);
            if (removed) state?.ChangeMembership(item);
            return removed;
        }

        public static void HashSetClear<T>(HashSet<T> set)
        {
            if (!TryClear(set)) set.Clear();
        }

        public static bool ISetAdd<T>(ISet<T> set, T item)
        {
            var state = PrepareWrite<SetState<T>>(set);
            bool added = set.Add(item);
            if (added) state?.ChangeMembership(item);
            return added;
        }

        public static void ISetUnionWith<T>(ISet<T> set, IEnumerable<T> other) =>
            EditSet(set, other, static (target, values) => target.UnionWith(values));

        public static void ISetIntersectWith<T>(ISet<T> set, IEnumerable<T> other) =>
            EditSet(set, other, static (target, values) => target.IntersectWith(values));

        public static void ISetExceptWith<T>(ISet<T> set, IEnumerable<T> other) =>
            EditSet(set, other, static (target, values) => target.ExceptWith(values));

        public static void ISetSymmetricExceptWith<T>(ISet<T> set, IEnumerable<T> other) =>
            EditSet(set, other, static (target, values) => target.SymmetricExceptWith(values));

        public static void HashSetUnionWith<T>(HashSet<T> set, IEnumerable<T> other) =>
            EditSet(set, other, static (target, values) => target.UnionWith(values));

        public static void HashSetIntersectWith<T>(HashSet<T> set, IEnumerable<T> other) =>
            EditSet(set, other, static (target, values) => target.IntersectWith(values));

        public static void HashSetExceptWith<T>(HashSet<T> set, IEnumerable<T> other) =>
            EditSet(set, other, static (target, values) => target.ExceptWith(values));

        public static void HashSetSymmetricExceptWith<T>(HashSet<T> set, IEnumerable<T> other) =>
            EditSet(set, other, static (target, values) => target.SymmetricExceptWith(values));

        private static void EditSet<T, TSet>(TSet set, IEnumerable<T> other, Action<TSet, IEnumerable<T>> edit)
            where TSet : ISet<T>
        {
            var state = PrepareWrite<SetState<T>>(set);
            if (state == null)
            {
                edit(set, other);
                return;
            }

            var hashSet = (HashSet<T>)(ISet<T>)set;
            var previous = new HashSet<T>(hashSet, hashSet.Comparer);
            try
            {
                edit(set, other);
            }
            finally
            {
                state.AfterBulkEdit(hashSet, previous);
            }
        }

        public static int HashSetRemoveWhere<T>(HashSet<T> set, Predicate<T> match)
        {
            var state = PrepareWrite<SetState<T>>(set);
            if (state == null) return set.RemoveWhere(match);
            var previous = new HashSet<T>(set, set.Comparer);
            try
            {
                return set.RemoveWhere(match);
            }
            finally
            {
                state.AfterBulkEdit(set, previous);
            }
        }

        private sealed class SetState<T> : ItemState<T>
        {
            private readonly IEqualityComparer<T> comparer;
            private KeyDependencies<T> members;

            internal SetState(IEqualityComparer<T> comparer) => this.comparer = comparer;
            internal override void TrackItem(T item) => (members ??= new KeyDependencies<T>(comparer)).Track(item);
            internal override void ChangeMembership(T item)
            {
#if UNITY_EDITOR
                if (snapshot != null)
                {
                    if (serialized.Contains(item)) snapshot.Add(item);
                    else snapshot.Remove(item);
                }
#endif
                Trigger(true, members?.Find(item));
            }

            internal override void Clear(ICollection<T> collection)
            {
                if (collection.Count == 0) return;
                List<ReactiveDependency> affected = null;
                members?.Collect(collection.Contains, ref affected);
                collection.Clear();
#if UNITY_EDITOR
                snapshot?.Clear();
#endif
                Trigger(true, multiple: affected);
            }

            internal void AfterBulkEdit(HashSet<T> set, HashSet<T> previous)
            {
                if (previous.SetEquals(set)) return;
                List<ReactiveDependency> affected = null;
                members?.Collect(item => previous.Contains(item) != set.Contains(item), ref affected);
#if UNITY_EDITOR
                if (snapshot != null)
                {
                    // Apply only this script edit so unrelated Inspector changes stay pending.
                    foreach (var item in previous)
                        if (!set.Contains(item)) snapshot.Remove(item);
                    foreach (var item in set)
                        if (!previous.Contains(item)) snapshot.Add(item);
                }
#endif
                Trigger(previous.Count != set.Count, multiple: affected);
            }

#if UNITY_EDITOR
            private SerializedHashSet<T> serialized;
            private HashSet<T> snapshot;

            internal void ObserveSerialized(SerializedHashSet<T> set)
            {
                if (snapshot != null) return;
                serialized = set;
                snapshot = new HashSet<T>(set, comparer);
            }

            internal override void CollectSerializedChanges(ref List<ReactiveDependency> affected)
            {
                if (snapshot == null || snapshot.SetEquals(serialized)) return;
                bool resized = serialized.Count != snapshot.Count;
                members?.Collect(item => serialized.Contains(item) != snapshot.Contains(item), ref affected);
                snapshot.Clear();
                snapshot.UnionWith(serialized);
                RecordSerializedChange(resized, ref affected);
            }
#endif
        }
    }
}
