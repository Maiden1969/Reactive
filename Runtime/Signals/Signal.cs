using System;

namespace Reactive.Runtime
{
    [Serializable]
    public abstract class SignalBase
    {
        [NonSerialized] private ReactiveDependency dependency;
        internal ReactiveDependency Dependency => dependency ??= new ReactiveDependency();

        internal SignalBase() { }

        internal bool Observed => dependency?.Observed == true;
        public bool IsEmitting
        {
            get
            {
                if (ReactiveAPI.CollectingBeforeWatch)
                    throw new InvalidOperationException("Signals do not support beforeChange.");
                if (ReactiveAPI.IsCollecting) ReactiveAPI.Track(Dependency);
                return ReferenceEquals(Effect.Current.Source, this);
            }
        }

        public static implicit operator bool(SignalBase signal) => signal != null && signal.IsEmitting;

        internal void Publish()
        {
            ReactiveAPI.RequireWritable();
            dependency?.Trigger(this);
        }
    }

    [Serializable]
    public class ReadOnlySignal : SignalBase { }

    [Serializable]
    public sealed class Signal : ReadOnlySignal
    {
        public void Emit() => Publish();
    }

    [Serializable]
    public sealed class Signal<T> : ReadOnlySignal<T>
    {
        public void Emit(T value)
        {
            // Nested emissions restore the outer payload even if a listener throws.
            var previous = CurrentValue;
            CurrentValue = value;
            try { Publish(); }
            finally { CurrentValue = previous; }
        }
    }

    [Serializable]
    public class ReadOnlySignal<T> : SignalBase
    {
        [NonSerialized] internal T CurrentValue;
        public T Value => IsEmitting ? CurrentValue : default;

        public bool TryGet(out T value)
        {
            bool fired = IsEmitting;
            value = fired ? CurrentValue : default;
            return fired;
        }
    }
}
