using System;
using System.Collections.Generic;
using JetBrains.Annotations;

namespace Reactive.Runtime
{
    public static partial class ReactiveAPI
    {
        public static Action Watch([NotNull] Action func, bool isDeferred = true)
        {
            if (func == null) throw new ArgumentNullException(nameof(func));

            var dependencies = CollectDependencies(func, true);
            Effect e = null;
            e = new Effect(() =>
            {
                var current = CollectDependencies(func, false);
                if (dependencies == null) return;
                UpdateDependencies(e, dependencies, current);
                dependencies = current;
            }, isDeferred);

            SubscribeWatch(e, dependencies, func);
            return () =>
            {
                if (dependencies == null) return;
                UnsubscribeWatch(e, dependencies);
                e = null;
                dependencies = null;
                func = null;
            };
        }

        public static Action Watch<T>([NotNull] Func<T> data, [NotNull] Action effect,
            bool isDeferred = true, bool runImmediately = false) =>
            WatchValues(data, effect, (_, _) => effect(), isDeferred, runImmediately);

        public static Action Watch<T>([NotNull] Func<T> data, [NotNull] Action<T> effect,
            bool isDeferred = true, bool runImmediately = false) =>
            WatchValues(data, effect, (_, value) => effect(value), isDeferred, runImmediately);

        // The callback receives (oldValue, newValue). The initial run passes the current value for both.
        public static Action Watch<T>([NotNull] Func<T> data, [NotNull] Action<T, T> effect,
            bool isDeferred = true, bool runImmediately = false) =>
            WatchValues(data, effect, effect, isDeferred, runImmediately);

        private static Action WatchValues<T>(Func<T> data, Delegate effect, Action<T, T> invoke,
            bool isDeferred, bool runImmediately)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (effect == null) throw new ArgumentNullException(nameof(effect));

            var (dependencies, previous) = CollectDependencies(data);
            if (runImmediately)
                InvokeUntracked(invoke, previous, previous);

            Effect watcher = null;
            watcher = new Effect(() =>
            {
                var (current, value) = CollectDependencies(data);
                if (dependencies == null) return;
                UpdateDependencies(watcher, dependencies, current);
                dependencies = current;

                if (EqualityComparer<T>.Default.Equals(previous, value)) return;
                var oldValue = previous;
                previous = value;
                InvokeUntracked(invoke, oldValue, value);
            }, isDeferred);

            SubscribeWatch(watcher, dependencies, effect);
            return () =>
            {
                if (dependencies == null) return;
                UnsubscribeWatch(watcher, dependencies);
                watcher = null;
                dependencies = null;
                previous = default;
                data = null;
                invoke = null;
            };
        }

        public static Action Watch<T1, T2>(Func<(T1, T2)> data, Action effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2>(Func<(T1, T2)> data, Action<(T1, T2)> effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2>(Func<(T1, T2)> data, Action<(T1, T2), (T1, T2)> effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2, T3>(Func<(T1, T2, T3)> data, Action effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2, T3)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2, T3>(Func<(T1, T2, T3)> data, Action<(T1, T2, T3)> effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2, T3)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2, T3>(Func<(T1, T2, T3)> data, Action<(T1, T2, T3), (T1, T2, T3)> effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2, T3)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2, T3, T4>(Func<(T1, T2, T3, T4)> data, Action effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2, T3, T4)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2, T3, T4>(Func<(T1, T2, T3, T4)> data, Action<(T1, T2, T3, T4)> effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2, T3, T4)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2, T3, T4>(Func<(T1, T2, T3, T4)> data, Action<(T1, T2, T3, T4), (T1, T2, T3, T4)> effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2, T3, T4)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2, T3, T4, T5>(Func<(T1, T2, T3, T4, T5)> data, Action effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2, T3, T4, T5)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2, T3, T4, T5>(Func<(T1, T2, T3, T4, T5)> data, Action<(T1, T2, T3, T4, T5)> effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2, T3, T4, T5)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2, T3, T4, T5>(Func<(T1, T2, T3, T4, T5)> data,
            Action<(T1, T2, T3, T4, T5), (T1, T2, T3, T4, T5)> effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2, T3, T4, T5)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2, T3, T4, T5, T6>(Func<(T1, T2, T3, T4, T5, T6)> data, Action effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2, T3, T4, T5, T6)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2, T3, T4, T5, T6>(Func<(T1, T2, T3, T4, T5, T6)> data,
            Action<(T1, T2, T3, T4, T5, T6)> effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2, T3, T4, T5, T6)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2, T3, T4, T5, T6>(Func<(T1, T2, T3, T4, T5, T6)> data,
            Action<(T1, T2, T3, T4, T5, T6), (T1, T2, T3, T4, T5, T6)> effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2, T3, T4, T5, T6)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2, T3, T4, T5, T6, T7>(Func<(T1, T2, T3, T4, T5, T6, T7)> data, Action effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2, T3, T4, T5, T6, T7)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2, T3, T4, T5, T6, T7>(Func<(T1, T2, T3, T4, T5, T6, T7)> data,
            Action<(T1, T2, T3, T4, T5, T6, T7)> effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2, T3, T4, T5, T6, T7)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2, T3, T4, T5, T6, T7>(Func<(T1, T2, T3, T4, T5, T6, T7)> data,
            Action<(T1, T2, T3, T4, T5, T6, T7), (T1, T2, T3, T4, T5, T6, T7)> effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2, T3, T4, T5, T6, T7)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2, T3, T4, T5, T6, T7, T8>(Func<(T1, T2, T3, T4, T5, T6, T7, T8)> data, Action effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2, T3, T4, T5, T6, T7, T8)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2, T3, T4, T5, T6, T7, T8>(Func<(T1, T2, T3, T4, T5, T6, T7, T8)> data,
            Action<(T1, T2, T3, T4, T5, T6, T7, T8)> effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2, T3, T4, T5, T6, T7, T8)>(data, effect, isDeferred, runImmediately);

        public static Action Watch<T1, T2, T3, T4, T5, T6, T7, T8>(Func<(T1, T2, T3, T4, T5, T6, T7, T8)> data,
            Action<(T1, T2, T3, T4, T5, T6, T7, T8), (T1, T2, T3, T4, T5, T6, T7, T8)> effect,
            bool isDeferred = true, bool runImmediately = false) =>
            Watch<(T1, T2, T3, T4, T5, T6, T7, T8)>(data, effect, isDeferred, runImmediately);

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
