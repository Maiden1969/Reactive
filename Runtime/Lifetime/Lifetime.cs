using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace Reactive.Runtime
{
    public enum BindStrategy { Destroy, Disable }

    internal sealed partial class Lifetime
    {
        // Only graph links and the stopped flag cross threads. No user code runs under this lock.
        private static readonly object gate = new();
        private volatile bool stopped;
        private Action cleanup;
        private Action unlink;
        private List<Lifetime> watches, children;
        internal bool IsStopped => stopped;
        internal Lifetime(Action cleanup) => this.cleanup = cleanup;

        private bool Includes(Lifetime target, HashSet<Lifetime> visited)
        {
            if (this == target) return true;
            if (children != null && visited.Add(this))
                foreach (var child in children)
                    if (child.Includes(target, visited)) return true;
            return false;
        }

        internal void Attach(Scope scope, bool child)
        {
            if (scope == null) throw new ArgumentNullException(nameof(scope));
            var parent = scope.Lifetime;
            lock (gate)
            {
                if (stopped) return;
                if (!parent.stopped)
                {
                    if (child && Includes(parent, new HashSet<Lifetime>()))
                        throw new InvalidOperationException("Cyclic Scope binding.");
                    var list = child ? (parent.children ??= new List<Lifetime>()) : (parent.watches ??= new List<Lifetime>());
                    if (list.Contains(this)) return;
                    list.Add(this);
                    unlink += () => { lock (gate) list.Remove(this); };
                    return;
                }
            }
            Stop();
        }

        internal void Bind(GameObject owner, BindStrategy strategy)
        {
            if (stopped) return;
            if (!owner || (strategy == BindStrategy.Disable && !owner.activeInHierarchy)) { Stop(); return; }
            if (!owner.TryGetComponent<ReactiveLifetimeRelay>(out var relay))
            {
                relay = owner.AddComponent<ReactiveLifetimeRelay>();
                relay.hideFlags = HideFlags.HideInInspector | HideFlags.DontSave;
            }
            Bind(relay, strategy);
        }

        internal void Bind(MonoBehaviour owner, BindStrategy strategy)
        {
            if (stopped) return;
            if (!owner) { Stop(); return; }
            if (strategy == BindStrategy.Disable)
            {
                if (!owner.isActiveAndEnabled) { Stop(); return; }
                if (!ReactiveWatchLifetime.SupportsDisable(owner))
                {
                    Stop();
                    throw new NotSupportedException($"Cannot observe OnDisable on {owner.GetType()}. Enable Reactive weaving or use Destroy.");
                }
                unlink += ReactiveWatchLifetime.RegisterDisable(owner, this);
            }
            else if (strategy != BindStrategy.Destroy) throw new ArgumentOutOfRangeException(nameof(strategy));
            Bind(owner.destroyCancellationToken);
        }

        partial void ConfigureEditorDispatch(ref Action dispatch);

        internal void Bind(CancellationToken token)
        {
            if (stopped || !token.CanBeCanceled) return;
            if (token.IsCancellationRequested) { Stop(); return; }
            var thread = Thread.CurrentThread.ManagedThreadId;
            var context = SynchronizationContext.Current;
            Action editorDispatch = null;
            ConfigureEditorDispatch(ref editorDispatch);
            var registration = token.Register(() =>
            {
                if (!MarkStopped()) return;
                if (thread == Thread.CurrentThread.ManagedThreadId) { Release(); return; }
                if (editorDispatch != null) { editorDispatch(); return; }
                if (context != null) context.Post(_ => Release(), null);
                else ReleaseOnMainThread();
            });
            if (stopped) registration.Dispose();
            else unlink += registration.Dispose;
        }

        private async void ReleaseOnMainThread()
        {
            await Awaitable.MainThreadAsync();
            Release();
        }

        private bool MarkStopped()
        {
            lock (gate)
            {
                if (stopped) return false;
                stopped = true;
                if (watches != null) foreach (var watch in watches) watch.MarkStopped();
                if (children != null) foreach (var child in children) child.MarkStopped();
                return true;
            }
        }

        internal void Stop()
        {
            MarkStopped();
            Release();
        }

        private void Release()
        {
            var action = unlink;
            unlink = null;
            action?.Invoke();
            ReleaseAll(watches);
            ReleaseAll(children);
            var cancel = cleanup;
            cleanup = null;
            cancel?.Invoke();
        }

        private static void ReleaseAll(List<Lifetime> list)
        {
            if (list == null) return;
            Lifetime[] snapshot;
            lock (gate) { snapshot = list.ToArray(); list.Clear(); }
            foreach (var item in snapshot)
                try { item.Release(); }
                catch (Exception error) { Debug.LogException(error); }
        }
    }
}
