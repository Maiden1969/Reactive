using System;
using System.Collections.Generic;

namespace Reactive.Runtime
{
    // Describes one pending write. Only selector evaluation sees the projected value.
    internal sealed class PendingChange
    {
        private readonly object owner;
        private readonly string field;
        private readonly object next;
        private readonly List<Effect> watchers = new();
        private readonly HashSet<Effect> seen = new();
        private readonly List<Action> subscriptions = new();

        internal PendingChange(object owner, string field, object next)
        {
            this.owner = owner;
            this.field = field;
            this.next = next;
        }

        internal bool TryRead<T>(object target, string key, out T value)
        {
            if (ReferenceEquals(owner, target) && field == key)
            {
                value = (T)next;
                return true;
            }
            value = default;
            return false;
        }

        internal void Add(ReactiveDependency dependency)
        {
            foreach (var watcher in dependency.BeforeWatchers)
                if (seen.Add(watcher)) watchers.Add(watcher);
        }

        internal void OnSuccess(Action apply) => subscriptions.Add(apply);

        internal void Notify()
        {
            ReactiveAPI.ActiveChange = this;
            try
            {
                foreach (var watcher in watchers) watcher.Call();
                foreach (var update in subscriptions) update();
            }
            finally
            {
                ReactiveAPI.ActiveChange = null;
            }
        }
    }

    public static partial class ReactiveAPI
    {
        internal static PendingChange ActiveChange { get; set; }
        internal static PendingChange Projection { get; private set; }
        internal static bool CollectingBeforeWatch { get; private set; }

        internal static void RequireWritable()
        {
            if (ActiveChange != null)
                throw new InvalidOperationException("Reactive state cannot be changed from a beforeChange watcher.");
        }

        private static void ValidateWatchMode(bool batched, bool beforeChange)
        {
            if (batched && beforeChange)
                throw new ArgumentException("A beforeChange watcher runs synchronously and cannot be batched.", nameof(batched));
        }

        private static TResult ReadBefore<TResult>(Func<TResult> read, bool project = false)
        {
            var previousMode = CollectingBeforeWatch;
            var previousProjection = Projection;
            CollectingBeforeWatch = true;
            Projection = project ? ActiveChange : null;
            try { return read(); }
            finally
            {
                Projection = previousProjection;
                CollectingBeforeWatch = previousMode;
            }
        }

        private static StopFunc WatchBefore(WatchHandler callback)
        {
            var dependencies = ReadBefore(() => CollectDependencies(callback, true));
            Effect watcher = null;
            watcher = new Effect(() =>
            {
                var current = ReadBefore(() => CollectDependencies(callback, false));
                ActiveChange.OnSuccess(() => UpdateDependencies(watcher, ref dependencies, current));
            }, batched: false, isComputedInvalidator: false, beforeChange: true);
            SubscribeWatch(watcher, dependencies, callback);
            return new StopFunc(() => StopBefore(watcher, ref dependencies));
        }

        private static StopFunc WatchBeforeValues<T>(Func<T> read, Delegate callback,
            WatchHandler<T, T> invoke, bool runImmediately)
        {
            var (dependencies, initial) = ReadBefore(() => CollectDependencies(read));
            if (runImmediately) InvokeUntracked(invoke, initial, initial);

            Effect watcher = null;
            watcher = new Effect(() =>
            {
                var previous = ReadBefore(read);
                var (current, next) = ReadBefore(() => CollectDependencies(read), project: true);
                if (!ReactiveEquality<T>.Same(previous, next))
                    InvokeUntracked(invoke, previous, next);
                ActiveChange.OnSuccess(() => UpdateDependencies(watcher, ref dependencies, current));
            }, batched: false, isComputedInvalidator: false, beforeChange: true);
            SubscribeWatch(watcher, dependencies, callback);
            return new StopFunc(() => StopBefore(watcher, ref dependencies));
        }

        private static void StopBefore(Effect watcher, ref HashSet<ReactiveDependency> dependencies)
        {
            if (dependencies == null) return;
            UnsubscribeWatch(watcher, dependencies);
            dependencies = null;
        }
    }
}
