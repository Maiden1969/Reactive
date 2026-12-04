using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Reactive.Runtime
{
    internal static class ReactiveEquality<T>
    {
        private static readonly bool listField = typeof(T).IsGenericType &&
            (typeof(T).GetGenericTypeDefinition() == typeof(List<>) ||
             typeof(T).GetGenericTypeDefinition() == typeof(IList<>));

        internal static bool Same(T previous, T current) => listField
            ? ReferenceEquals(previous, current)
            : EqualityComparer<T>.Default.Equals(previous, current);
    }

    // Entry points used by woven collection calls. Keys use object identity, including through aliases.
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class ReactiveLists
    {
        private class State
        {
            internal readonly ReactiveDependency Content = new();
            internal readonly ReactiveDependency Count = new();
            internal long Version;
#if UNITY_EDITOR
            internal virtual bool ReadChanges(out bool resized) { resized = false; return false; }
#endif
        }

        private static ConditionalWeakTable<object, State> lists = new();
        internal static void Reset() => lists = new();

        public static void Register<T>(IList<T> list)
        {
            if (list != null) lists.GetValue(list, _ => new ListState<T>());
        }

        private enum Edit { Add, Insert, Remove, RemoveAt, Set, Clear }

        private sealed class ListState<T> : State
        {
#if UNITY_EDITOR
            private IList<T> source;
            private List<T> snapshot;

            internal void Observe(IList<T> list)
            {
                if (snapshot != null) return;
                source = list;
                snapshot = new List<T>(list);
            }

            internal void Record(Edit edit, int index, T item)
            {
                if (snapshot == null) return;
                // Keep the baseline in sync without copying a List<T> on each gameplay write.
                // A custom IList may transform values or use a different ordering.
                if (source.GetType() == typeof(List<T>))
                {
                    switch (edit)
                    {
                        case Edit.Add: snapshot.Add(item); return;
                        case Edit.Insert when index <= snapshot.Count: snapshot.Insert(index, item); return;
                        case Edit.Remove: snapshot.Remove(item); return;
                        case Edit.RemoveAt when index < snapshot.Count: snapshot.RemoveAt(index); return;
                        case Edit.Set when index < snapshot.Count: snapshot[index] = item; return;
                        case Edit.Clear: snapshot.Clear(); return;
                    }
                }
                Resnapshot();
            }

            private void Resnapshot()
            {
                if (snapshot == null) return;
                snapshot.Clear();
                snapshot.AddRange(source);
            }

            internal override bool ReadChanges(out bool resized)
            {
                resized = snapshot != null && snapshot.Count != source.Count;
                if (snapshot == null) return false;
                if (!resized)
                {
                    int i = 0;
                    while (i < snapshot.Count && EqualityComparer<T>.Default.Equals(snapshot[i], source[i])) i++;
                    if (i == snapshot.Count) return false;
                }
                Resnapshot();
                Version++;
                return true;
            }
#endif
        }

#if UNITY_EDITOR
        public static void RegisterSerialized<T>(IList<T> list)
        {
            Register(list);
            if (list != null && ReactiveAPI.IsCollecting && lists.TryGetValue(list, out var state))
                (state as ListState<T>)?.Observe(list);
        }

        internal static ReactiveDependency CheckSerialized(object list, ref List<ReactiveDependency> changed)
        {
            if (list == null || !lists.TryGetValue(list, out var state) || !state.ReadChanges(out bool resized))
                return null;
            if (resized) (changed ??= new List<ReactiveDependency>()).Add(state.Count);
            return state.Content;
        }
#endif

        internal static long TrackVersion(object list)
        {
            if (list == null || !ReactiveAPI.IsCollecting || !lists.TryGetValue(list, out var state))
                return 0;
            ReactiveAPI.Track(state.Content);
            return state.Version;
        }

        private static void TrackCount(object list)
        {
            if (list != null && ReactiveAPI.IsCollecting && lists.TryGetValue(list, out var state))
                ReactiveAPI.Track(state.Count);
        }

        private static void Changed<T>(object list, Edit edit, int index, T item)
        {
            if (!lists.TryGetValue(list, out var state)) return;
            state.Version++;
#if UNITY_EDITOR
            (state as ListState<T>)?.Record(edit, index, item);
#endif
            ReactiveAPI.BeginComputedInvalidation();
            try
            {
                if (edit != Edit.Set) state.Count.Trigger();
                state.Content.Trigger();
            }
            finally
            {
                ReactiveAPI.EndComputedInvalidation();
            }
        }

        public static int ListCount<T>(List<T> list)
        {
            TrackCount(list);
            return list.Count;
        }

        public static T ListItem<T>(List<T> list, int index)
        {
            TrackVersion(list);
            return list[index];
        }

        public static List<T>.Enumerator ListEnumerate<T>(List<T> list)
        {
            TrackVersion(list);
            return list.GetEnumerator();
        }

        public static void ListAdd<T>(List<T> list, T item)
        {
            list.Add(item);
            Changed(list, Edit.Add, 0, item);
        }

        public static void ListInsert<T>(List<T> list, int index, T item)
        {
            list.Insert(index, item);
            Changed(list, Edit.Insert, index, item);
        }

        public static void ListRemoveAt<T>(List<T> list, int index)
        {
            list.RemoveAt(index);
            Changed(list, Edit.RemoveAt, index, default(T));
        }

        public static bool ListRemove<T>(List<T> list, T item)
        {
            if (!list.Remove(item)) return false;
            Changed(list, Edit.Remove, 0, item);
            return true;
        }

        public static void ListClear<T>(List<T> list)
        {
            bool notify = list != null && lists.TryGetValue(list, out _) && list.Count != 0;
            list.Clear();
            if (notify) Changed(list, Edit.Clear, 0, default(T));
        }

        public static void ListSetItem<T>(List<T> list, int index, T item)
        {
            bool observed = list != null && lists.TryGetValue(list, out _);
            T previous = observed ? list[index] : default;
            list[index] = item;
            if (observed && !EqualityComparer<T>.Default.Equals(previous, item)) Changed(list, Edit.Set, index, item);
        }

        public static int ICollectionCount<T>(ICollection<T> list)
        {
            TrackCount(list);
            return list.Count;
        }

        public static T IListItem<T>(IList<T> list, int index)
        {
            TrackVersion(list);
            return list[index];
        }

        public static IEnumerator<T> IEnumerableEnumerate<T>(IEnumerable<T> list)
        {
            TrackVersion(list);
            return list.GetEnumerator();
        }

        public static void ICollectionAdd<T>(ICollection<T> list, T item)
        {
            list.Add(item);
            Changed(list, Edit.Add, 0, item);
        }

        public static void IListInsert<T>(IList<T> list, int index, T item)
        {
            list.Insert(index, item);
            Changed(list, Edit.Insert, index, item);
        }

        public static void IListRemoveAt<T>(IList<T> list, int index)
        {
            list.RemoveAt(index);
            Changed(list, Edit.RemoveAt, index, default(T));
        }

        public static bool ICollectionRemove<T>(ICollection<T> list, T item)
        {
            if (!list.Remove(item)) return false;
            Changed(list, Edit.Remove, 0, item);
            return true;
        }

        public static void ICollectionClear<T>(ICollection<T> list)
        {
            bool notify = list != null && lists.TryGetValue(list, out _) && list.Count != 0;
            list.Clear();
            if (notify) Changed(list, Edit.Clear, 0, default(T));
        }

        public static void IListSetItem<T>(IList<T> list, int index, T item)
        {
            bool observed = list != null && lists.TryGetValue(list, out _);
            T previous = observed ? list[index] : default;
            list[index] = item;
            if (observed && !EqualityComparer<T>.Default.Equals(previous, item)) Changed(list, Edit.Set, index, item);
        }
    }
}
