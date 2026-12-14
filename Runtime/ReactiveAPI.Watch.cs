using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using JetBrains.Annotations;

namespace Reactive.Runtime
{
    public static partial class ReactiveAPI
    {
        public static StopFunc Watch([NotNull] WatchHandler func, bool beforeChange = false)
        {
            if (func == null) throw new ArgumentNullException(nameof(func));

            if (beforeChange) return WatchBefore(func);

            // Registering a new watcher inside a callback must not replay the outer signal.
            var outer = Effect.Current;
            Effect.Current = default;
            HashSet<ReactiveDependency> dependencies;
            try { dependencies = CollectDependencies(func, true); }
            finally { Effect.Current = outer; }
            Effect e = null;
            e = new Effect(() =>
            {
                var current = CollectDependencies(func, false);
                // A transient true signal can short-circuit reads such as signal || hp > 0.
                // Keep the idle dependencies until the next ordinary evaluation.
                if (Effect.Current.Any && dependencies != null) current.UnionWith(dependencies);
                UpdateDependencies(e, ref dependencies, current);
            });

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

        public static StopFunc Watch<T>([NotNull] WatchGetter<T> data, [NotNull] WatchHandler effect,
            bool runImmediately = false, bool beforeChange = false)
        {
            if (data is WatchGetter<SignalBase> signal)
            {
                if (beforeChange || runImmediately)
                    throw new ArgumentException("Signal handlers only run on emission.");
                return WatchSignal(signal, effect);
            }
            return WatchValues(data, effect, (_, _) => effect(), runImmediately, beforeChange);
        }

        public static StopFunc Watch<T>([NotNull] WatchGetter<T> data, [NotNull] WatchHandler<T> effect,
            bool runImmediately = false, bool beforeChange = false) =>
            WatchValues(data, effect, (previous, next) => effect(beforeChange ? next : previous),
                runImmediately, beforeChange);

        // The callback receives (oldValue, newValue). The initial run passes the current value for both.
        public static StopFunc Watch<T>([NotNull] WatchGetter<T> data, [NotNull] WatchHandler<T, T> effect,
            bool runImmediately = false, bool beforeChange = false) =>
            WatchValues(data, effect, effect, runImmediately, beforeChange);

        private static class SignalResult<T>
        {
            // Skip tuple boxing entirely for ordinary state selectors.
            internal static readonly bool Supported = ContainsTrackedResult(typeof(T));

            private static bool ContainsTrackedResult(Type type)
            {
                if (typeof(SignalBase).IsAssignableFrom(type) || typeof(ReactiveCollection).IsAssignableFrom(type) ||
                    (type.IsInterface && typeof(System.Collections.IEnumerable).IsAssignableFrom(type))) return true;
                if (!type.IsGenericType || !typeof(ITuple).IsAssignableFrom(type)) return false;
                foreach (var item in type.GetGenericArguments())
                    if (ContainsTrackedResult(item)) return true;
                return false;
            }
        }

        private static void TrackResult(object value)
        {
            if (value is ReactiveCollection collection) collection.TrackAll();
            else if (value is SignalBase signal) _ = signal.IsEmitting;
            else if (value is ITuple tuple)
                for (int i = 0; i < tuple.Length; i++) TrackResult(tuple[i]);
        }

        private static StopFunc WatchValues<T>(WatchGetter<T> data, Delegate effect, WatchHandler<T, T> invoke,
            bool runImmediately, bool beforeChange)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (effect == null) throw new ArgumentNullException(nameof(effect));

            Func<T> read;
            if (!SignalResult<T>.Supported) read = data.Invoke;
            else
                read = () =>
                {
                    var value = data();
                    TrackResult(value);
                    return value;
                };
            if (beforeChange) return WatchBeforeValues(read, effect, invoke, runImmediately);

            var outer = Effect.Current;
            Effect.Current = default;
            HashSet<ReactiveDependency> dependencies;
            T previous;
            try
            {
                (dependencies, previous) = CollectDependencies(read);
                if (runImmediately)
                    InvokeUntracked(invoke, previous, previous);
            }
            finally { Effect.Current = outer; }

            Effect watcher = null;
            watcher = new Effect(() =>
            {
                bool emitted = Effect.Current.Any;
                var (current, value) = CollectDependencies(read);
                UpdateDependencies(watcher, ref dependencies, current);
                if (dependencies == null) return;

                if (!emitted && ReactiveEquality<T>.Same(previous, value)) return;
                var oldValue = previous;
                previous = value;
                InvokeUntracked(invoke, oldValue, value);
            });

            SubscribeWatch(watcher, dependencies, effect);
            return new StopFunc(() =>
            {
                if (dependencies == null) return;
                UnsubscribeWatch(watcher, dependencies);
                watcher = null;
                dependencies = null;
                previous = default;
                read = null;
                invoke = null;
            });
        }

        public static StopFunc Watch<T1, T2>(WatchGetter<(T1, T2)> data, WatchHandler effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2>(WatchGetter<(T1, T2)> data, WatchHandler<(T1, T2)> effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2>(WatchGetter<(T1, T2)> data, WatchHandler<(T1, T2), (T1, T2)> effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3>(WatchGetter<(T1, T2, T3)> data, WatchHandler effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3>(WatchGetter<(T1, T2, T3)> data, WatchHandler<(T1, T2, T3)> effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3>(WatchGetter<(T1, T2, T3)> data, WatchHandler<(T1, T2, T3), (T1, T2, T3)> effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4>(WatchGetter<(T1, T2, T3, T4)> data, WatchHandler effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4>(WatchGetter<(T1, T2, T3, T4)> data, WatchHandler<(T1, T2, T3, T4)> effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4>(WatchGetter<(T1, T2, T3, T4)> data, WatchHandler<(T1, T2, T3, T4), (T1, T2, T3, T4)> effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5>(WatchGetter<(T1, T2, T3, T4, T5)> data, WatchHandler effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5>(WatchGetter<(T1, T2, T3, T4, T5)> data, WatchHandler<(T1, T2, T3, T4, T5)> effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5>(WatchGetter<(T1, T2, T3, T4, T5)> data,
            WatchHandler<(T1, T2, T3, T4, T5), (T1, T2, T3, T4, T5)> effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5, T6>(WatchGetter<(T1, T2, T3, T4, T5, T6)> data, WatchHandler effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5, T6)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5, T6>(WatchGetter<(T1, T2, T3, T4, T5, T6)> data,
            WatchHandler<(T1, T2, T3, T4, T5, T6)> effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5, T6)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5, T6>(WatchGetter<(T1, T2, T3, T4, T5, T6)> data,
            WatchHandler<(T1, T2, T3, T4, T5, T6), (T1, T2, T3, T4, T5, T6)> effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5, T6)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5, T6, T7>(WatchGetter<(T1, T2, T3, T4, T5, T6, T7)> data, WatchHandler effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5, T6, T7)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5, T6, T7>(WatchGetter<(T1, T2, T3, T4, T5, T6, T7)> data,
            WatchHandler<(T1, T2, T3, T4, T5, T6, T7)> effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5, T6, T7)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5, T6, T7>(WatchGetter<(T1, T2, T3, T4, T5, T6, T7)> data,
            WatchHandler<(T1, T2, T3, T4, T5, T6, T7), (T1, T2, T3, T4, T5, T6, T7)> effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5, T6, T7)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5, T6, T7, T8>(WatchGetter<(T1, T2, T3, T4, T5, T6, T7, T8)> data, WatchHandler effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5, T6, T7, T8)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5, T6, T7, T8>(WatchGetter<(T1, T2, T3, T4, T5, T6, T7, T8)> data,
            WatchHandler<(T1, T2, T3, T4, T5, T6, T7, T8)> effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5, T6, T7, T8)>(data, effect, runImmediately, beforeChange);

        public static StopFunc Watch<T1, T2, T3, T4, T5, T6, T7, T8>(WatchGetter<(T1, T2, T3, T4, T5, T6, T7, T8)> data,
            WatchHandler<(T1, T2, T3, T4, T5, T6, T7, T8), (T1, T2, T3, T4, T5, T6, T7, T8)> effect,
            bool runImmediately = false, bool beforeChange = false) =>
            Watch<(T1, T2, T3, T4, T5, T6, T7, T8)>(data, effect, runImmediately, beforeChange);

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
