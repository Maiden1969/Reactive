using System;
using System.Collections.Generic;

namespace Reactive.Runtime
{
    public sealed class ComputedVar<T>
#if UNITY_EDITOR
        : IComputedGraphEntry
#endif
    {
        private readonly ReactiveDependency dependency = new();
        private readonly Effect invalidator;
        private HashSet<ReactiveDependency> dependencies = new();
        internal readonly Func<T> BoundGetter;
        private T value;
        private bool dirty = true;
        private bool computing;

#if UNITY_EDITOR
        ReactiveDependency IComputedGraphEntry.Dependency => dependency;
        Effect IComputedGraphEntry.Invalidator => invalidator;
#endif

        public ComputedVar(Func<T> boundGetter)
        {
            BoundGetter = boundGetter;
            invalidator = new Effect(Invalidate, batched: false, isComputedInvalidator: true);
        }

        public T Value
        {
            get
            {
                if (BoundGetter == null) throw new InvalidOperationException("A bound getter is required.");
                return ReactiveAPI.CollectingBeforeWatch
                    ? Preview(BoundGetter, nameof(Value))
                    : Read(BoundGetter, nameof(Value));
            }
        }

        internal bool TryRead(out T result)
        {
            result = value;
            if (dirty)
                return false;

            ReactiveAPI.Track(dependency);
            return true;
        }

        internal T Preview(Func<T> compute, string field)
        {
            if (computing)
                throw new InvalidOperationException($"Circular [Computed] dependency while reading '{field}'.");

            computing = true;
            try { return compute(); }
            finally { computing = false; }
        }

        internal T Read(Func<T> compute, string field)
        {
            if (computing)
                throw new InvalidOperationException($"Circular [Computed] dependency while reading '{field}'.");

            if (dirty)
            {
                computing = true;
                try
                {
                    var (current, result) = ReactiveAPI.CollectDependencies(compute);
                    ReactiveAPI.UpdateDependencies(invalidator, ref dependencies, current);
                    value = result;
                    dirty = false;
                }
                finally
                {
                    computing = false;
                }
            }

            ReactiveAPI.Track(dependency);
            return value;
        }

        private void Invalidate()
        {
            if (dirty)
                return;

            dirty = true;
            dependency.Trigger();
        }
    }
}
