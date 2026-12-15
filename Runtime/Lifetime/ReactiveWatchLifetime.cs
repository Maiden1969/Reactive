using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Reactive.Runtime
{
    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    public sealed class ReactiveDisableHookAttribute : Attribute { }

    // Entry points used by the generated [Watch] registration and cleanup code.
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class ReactiveWatchLifetime
    {
        private static readonly ConditionalWeakTable<MonoBehaviour, HashSet<Lifetime>> disabled = new();

        internal static bool SupportsDisable(MonoBehaviour owner)
        {
            if (owner is ReactiveLifetimeRelay) return true;
            for (var type = owner.GetType(); type != null; type = type.BaseType)
            {
                var method = type.GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic |
                    BindingFlags.Public | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                if (method != null) return method.IsDefined(typeof(ReactiveDisableHookAttribute), false);
            }
            return false;
        }

        internal static Action RegisterDisable(MonoBehaviour owner, Lifetime lifetime)
        {
            var set = disabled.GetOrCreateValue(owner);
            set.Add(lifetime);
            return () => set.Remove(lifetime);
        }

        public static void NotifyDisable(MonoBehaviour owner)
        {
            if (!disabled.TryGetValue(owner, out var set)) return;
            disabled.Remove(owner);
            foreach (var lifetime in new List<Lifetime>(set))
                try { lifetime.Stop(); }
                catch (Exception error) { Debug.LogException(error); }
        }

        public static StopFunc BindOwner(StopFunc stop, MonoBehaviour owner) => stop.Bind(owner);

        public static void StartOwned(ref StopFunc subscription, WatchHandler callback, bool beforeChange, MonoBehaviour owner)
        {
            if (subscription != null && !subscription.IsStopped) return;
            Start(ref subscription, callback, beforeChange);
            if (subscription != null && !ReferenceEquals(subscription, starting)) subscription.Bind(owner);
        }

        private static readonly StopFunc starting = new StopFunc(null);

        public static void Start(ref StopFunc subscription, WatchHandler callback, bool beforeChange)
        {
            if (subscription != null && !subscription.IsStopped)
                return;

            subscription = starting;
            try
            {
                var stop = ReactiveAPI.Watch(callback, beforeChange);
                // Watch invokes the callback immediately, and it can stop this registration.
                if (ReferenceEquals(subscription, starting))
                    subscription = stop;
                else
                    stop.Stop();
            }
            catch
            {
                if (ReferenceEquals(subscription, starting))
                    subscription = null;
                throw;
            }
        }

        public static void Stop(ref StopFunc subscription)
        {
            var stop = subscription;
            subscription = null;
            if (!ReferenceEquals(stop, starting)) stop?.Stop();
        }
    }
}
