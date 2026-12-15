using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace Reactive.Runtime
{
    public sealed class Scope : IDisposable
    {
        [ThreadStatic] private static Scope current;
        public static Scope Current => current;
        internal readonly Lifetime Lifetime;
        private List<Action> cleanup;
        public bool IsStopped => Lifetime.IsStopped;

        public Scope()
        {
            Lifetime = new Lifetime(Cleanup);
            if (Current != null) Bind(Current);
        }

        internal static Scope Enter(Scope scope)
        {
            var previous = current;
            current = scope;
            return previous;
        }

        public void Run(Action action)
        {
            if (IsStopped) throw new ObjectDisposedException(nameof(Scope));
            if (action == null) throw new ArgumentNullException(nameof(action));
            var previous = Enter(this);
            try { action(); }
            finally { Enter(previous); }
        }

        public void OnDispose(Action action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            if (IsStopped) throw new ObjectDisposedException(nameof(Scope));
            (cleanup ??= new List<Action>()).Add(action);
        }

        private void Cleanup()
        {
            if (cleanup == null) return;
            var previous = Enter(null);
            try
            {
                for (int i = cleanup.Count - 1; i >= 0; i--)
                    try { cleanup[i](); }
                    catch (Exception error) { Debug.LogException(error); }
            }
            finally { cleanup = null; Enter(previous); }
        }

        public Scope Bind(MonoBehaviour owner, BindStrategy strategy = BindStrategy.Destroy)
        {
            Lifetime.Bind(owner, strategy);
            return this;
        }

        public Scope Bind(GameObject owner, BindStrategy strategy = BindStrategy.Destroy)
        {
            Lifetime.Bind(owner, strategy);
            return this;
        }

        public Scope Bind(CancellationToken token) { Lifetime.Bind(token); return this; }
        public Scope Bind(Scope parent) { Lifetime.Attach(parent, true); return this; }
        public void Stop() => Lifetime.Stop();
        public void Dispose() => Stop();
    }
}
