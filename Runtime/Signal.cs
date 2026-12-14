using System;

namespace Reactive.Runtime
{
    [Serializable]
    public abstract class SignalBase
    {
        [NonSerialized] private ReactiveDependency dependency;
        internal ReactiveDependency Dependency => dependency ??= new ReactiveDependency();

        internal SignalBase() { }

        internal bool Read(out object value)
        {
            if (ReactiveAPI.CollectingBeforeWatch)
                throw new InvalidOperationException("Signals do not support beforeChange.");
            if (ReactiveAPI.IsCollecting) ReactiveAPI.Track(Dependency);
            return Effect.Current.TryGet(this, out value);
        }

        public bool IsEmitting => Read(out _);
        public static implicit operator bool(SignalBase signal) => signal != null && signal.IsEmitting;

        internal void Publish(object payload)
        {
            ReactiveAPI.RequireWritable();
            dependency?.Trigger(this, payload);
        }
    }

    [Serializable]
    public sealed class Signal : SignalBase
    {
        public void Emit() => Publish(null);
    }

    [Serializable]
    public sealed class Signal<T> : SignalBase
    {
        public void Emit(T value) => Publish(value);

        public T Value => TryGet(out var value) ? value : default;

        public bool TryGet(out T value)
        {
            bool fired = Read(out var payload);
            value = fired ? (T)payload : default;
            return fired;
        }
    }
}
