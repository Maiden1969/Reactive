using System;
using System.Collections.Generic;
using UnityEngine;

namespace Reactive.Runtime
{
    public static partial class ReactiveAPI
    {
        private static HashSet<ReactiveDependency> collector;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            collector = null;
            ReactiveFields.Reset();
        }

        internal static bool IsCollecting => collector != null;

        internal static void Track(ReactiveDependency dependency) => collector?.Add(dependency);

        // A set belongs to its active collection until the source returns. Only unpublished
        // scratch sets are recycled, so nested calls cannot mutate an enumerated subscription.
        private static readonly Stack<HashSet<ReactiveDependency>> spareCollections = new();

        private static HashSet<ReactiveDependency> RentCollection() =>
            spareCollections.Count == 0 ? new HashSet<ReactiveDependency>() : spareCollections.Pop();

        private static void RecycleCollection(HashSet<ReactiveDependency> scratch)
        {
            if (scratch.Count > 256 || spareCollections.Count >= 16) return;
            scratch.Clear();
            spareCollections.Push(scratch);
        }

        private static HashSet<ReactiveDependency> CollectDependencies(WatchHandler action, bool logExceptions)
        {
            var dependencies = RentCollection();
            var previous = collector;
            collector = dependencies;
            try
            {
                action();
            }
            catch (Exception error) when (logExceptions)
            {
                Debug.LogException(error);
            }
            catch
            {
                RecycleCollection(dependencies);
                throw;
            }
            finally
            {
                collector = previous;
            }

            return dependencies;
        }

        private static void InvokeUntracked<T>(WatchHandler<T, T> action, T oldValue, T newValue)
        {
            var previous = collector;
            collector = null;
            try
            {
                action(oldValue, newValue);
            }
            finally
            {
                collector = previous;
            }
        }

        internal static (HashSet<ReactiveDependency>, T) CollectDependencies<T>(Func<T> source)
        {
            var dependencies = RentCollection();
            var previous = collector;
            collector = dependencies;
            try
            {
                return (dependencies, source());
            }
            catch
            {
                RecycleCollection(dependencies);
                throw;
            }
            finally
            {
                collector = previous;
            }
        }

        internal static void UpdateDependencies(Effect effect, ref HashSet<ReactiveDependency> subscribed,
            HashSet<ReactiveDependency> current)
        {
            var previous = subscribed;
            if (previous == null || (previous.Count == current.Count && previous.IsSubsetOf(current)))
            {
                RecycleCollection(current);
                return;
            }

            foreach (var dependency in previous)
                if (!current.Contains(dependency))
                    dependency.RemoveEffect(effect);

            foreach (var dependency in current)
                if (!previous.Contains(dependency))
                    dependency.AddEffect(effect);

            subscribed = current;
        }
    }
}
