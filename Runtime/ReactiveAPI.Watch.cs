using System;
using System.Collections.Generic;
using JetBrains.Annotations;

namespace Reactive.Runtime
{
    public static partial class ReactiveAPI
    {
        public static StopFunc Watch([NotNull] Action func, bool batched = false, bool beforeChange = false)
        {
            if (func == null) throw new ArgumentNullException(nameof(func));

            ValidateWatchMode(batched, beforeChange);
            if (beforeChange) return WatchBefore(func);

            var dependencies = CollectDependencies(func, true);
            Effect e = null;
            e = new Effect(() =>
            {
                var current = CollectDependencies(func, false);
                UpdateDependencies(e, ref dependencies, current);
            }, batched);

            SubscribeWatch(e, dependencies, func);
            return new StopFunc(() =>
            {
                if (dependencies == null) return;
                UnsubscribeWatch(e, dependencies);
                e = null;
                dependencies = null;
                func = null;
            });
        }

        public static StopFunc Watch<T>([NotNull] Func<T> data, [NotNull] Action effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            WatchValues(data, effect, (_, _) => effect(), batched, runImmediately, beforeChange);

        public static StopFunc Watch<T>([NotNull] Func<T> data, [NotNull] Action<T> effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            WatchValues(data, effect, (previous, next) => effect(beforeChange ? next : previous),
                batched, runImmediately, beforeChange);

        // The callback receives (oldValue, newValue). The initial run passes the current value for both.
        public static StopFunc Watch<T>([NotNull] Func<T> data, [NotNull] Action<T, T> effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            WatchValues(data, effect, effect, batched, runImmediately, beforeChange);

        private static StopFunc WatchValues<T>(Func<T> data, Delegate effect, Action<T, T> invoke,
            bool batched, bool runImmediately, bool beforeChange)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (effect == null) throw new ArgumentNullException(nameof(effect));

            ValidateWatchMode(batched, beforeChange);
            if (beforeChange) return WatchBeforeValues(data, effect, invoke, runImmediately);

            var (dependencies, previous) = CollectDependencies(data);
            if (runImmediately)
                InvokeUntracked(invoke, previous, previous);

            Effect watcher = null;
            watcher = new Effect(() =>
            {
                var (current, value) = CollectDependencies(data);
                UpdateDependencies(watcher, ref dependencies, current);
                if (dependencies == null) return;

                if (ReactiveEquality<T>.Same(previous, value)) return;
                var oldValue = previous;
                previous = value;
                InvokeUntracked(invoke, oldValue, value);
            }, batched);

            SubscribeWatch(watcher, dependencies, effect);
            return new StopFunc(() =>
            {
                if (dependencies == null) return;
                UnsubscribeWatch(watcher, dependencies);
                watcher = null;
                dependencies = null;
                previous = default;
                data = null;
                invoke = null;
            });
        }

        public static StopFunc Watch<T1, T2>(Func<(T1, T2)> data, Action effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2>(Func<(T1, T2)> data, Action<(T1, T2)> effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2>(Func<(T1, T2)> data, Action<(T1, T2), (T1, T2)> effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3>(Func<(T1, T2, T3)> data, Action effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3>(Func<(T1, T2, T3)> data, Action<(T1, T2, T3)> effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3>(Func<(T1, T2, T3)> data, Action<(T1, T2, T3), (T1, T2, T3)> effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4>(Func<(T1, T2, T3, T4)> data, Action effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4>(Func<(T1, T2, T3, T4)> data, Action<(T1, T2, T3, T4)> effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4>(Func<(T1, T2, T3, T4)> data, Action<(T1, T2, T3, T4), (T1, T2, T3, T4)> effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5>(Func<(T1, T2, T3, T4, T5)> data, Action effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5>(Func<(T1, T2, T3, T4, T5)> data, Action<(T1, T2, T3, T4, T5)> effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5>(Func<(T1, T2, T3, T4, T5)> data,
            Action<(T1, T2, T3, T4, T5), (T1, T2, T3, T4, T5)> effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5, T6>(Func<(T1, T2, T3, T4, T5, T6)> data, Action effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5, T6)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5, T6>(Func<(T1, T2, T3, T4, T5, T6)> data,
            Action<(T1, T2, T3, T4, T5, T6)> effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5, T6)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5, T6>(Func<(T1, T2, T3, T4, T5, T6)> data,
            Action<(T1, T2, T3, T4, T5, T6), (T1, T2, T3, T4, T5, T6)> effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5, T6)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5, T6, T7>(Func<(T1, T2, T3, T4, T5, T6, T7)> data, Action effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5, T6, T7)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5, T6, T7>(Func<(T1, T2, T3, T4, T5, T6, T7)> data,
            Action<(T1, T2, T3, T4, T5, T6, T7)> effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5, T6, T7)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5, T6, T7>(Func<(T1, T2, T3, T4, T5, T6, T7)> data,
            Action<(T1, T2, T3, T4, T5, T6, T7), (T1, T2, T3, T4, T5, T6, T7)> effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5, T6, T7)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5, T6, T7, T8>(Func<(T1, T2, T3, T4, T5, T6, T7, T8)> data, Action effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5, T6, T7, T8)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5, T6, T7, T8>(Func<(T1, T2, T3, T4, T5, T6, T7, T8)> data,
            Action<(T1, T2, T3, T4, T5, T6, T7, T8)> effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5, T6, T7, T8)>(data, effect, batched, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5, T6, T7, T8>(Func<(T1, T2, T3, T4, T5, T6, T7, T8)> data,
            Action<(T1, T2, T3, T4, T5, T6, T7, T8), (T1, T2, T3, T4, T5, T6, T7, T8)> effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5, T6, T7, T8)>(data, effect, batched, runImmediately, beforeChange);

        private static void SubscribeWatch(Effect watcher, HashSet<ReactiveDependency> dependencies, Delegate callback)
        {
            foreach (var dependency in dependencies)
                dependency.AddEffect(watcher);
#if UNITY_EDITOR
            ReactiveGraphDebug.Register(watcher, callback);
#endif
        }

        private static void UnsubscribeWatch(Effect watcher, HashSet<ReactiveDependency> dependencies)
        {
            foreach (var dependency in dependencies)
                dependency.RemoveEffect(watcher);
#if UNITY_EDITOR
            ReactiveGraphDebug.Unregister(watcher);
#endif
            watcher.Clear();
        }
    }
}
