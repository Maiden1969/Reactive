using System;
using System.Threading;
using UnityEngine;

namespace Reactive.Runtime
{
    public sealed class StopFunc : IDisposable
    {
        internal readonly Lifetime Lifetime;
        public bool IsStopped => Lifetime.IsStopped;

        public StopFunc(Action stop) => Lifetime = new Lifetime(stop);

        internal StopFunc(Effect watcher, Action stop) : this(stop)
        {
            watcher.Lifetime = Lifetime;
            watcher.OwnerScope = Scope.Current;
            if (Scope.Current != null) Bind(Scope.Current);
        }

        public StopFunc Bind(MonoBehaviour owner, BindStrategy strategy = BindStrategy.Destroy)
        {
            Lifetime.Bind(owner, strategy);
            return this;
        }

        public StopFunc Bind(GameObject owner, BindStrategy strategy = BindStrategy.Destroy)
        {
            Lifetime.Bind(owner, strategy);
            return this;
        }

        public StopFunc Bind(CancellationToken token) { Lifetime.Bind(token); return this; }
        public StopFunc Bind(Scope scope) { Lifetime.Attach(scope, false); return this; }
        public void Stop() => Lifetime.Stop();
        public void Dispose() => Stop();
    }
}
