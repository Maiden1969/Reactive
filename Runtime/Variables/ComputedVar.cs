using System;
using System.Collections.Generic;

namespace Reactive.Runtime
{
    public sealed class ComputedVar<T>
    {
        private readonly ReactiveDependency dependency = new();
        private readonly Effect invalidator;
        private HashSet<ReactiveDependency> dependencies = new();
        private readonly Func<T> BoundGetter;
        private T value;
        private bool dirty = true;
        private bool computing;

        public ComputedVar(Func<T> boundGetter)
        {
            BoundGetter = boundGetter ?? throw new ArgumentNullException(nameof(boundGetter));
            invalidator = new Effect(Invalidate, isComputedInvalidator: true);
        }

        public T Value => ReadBound(nameof(Value));

        internal T ReadBound(string field) => ReactiveAPI.CollectingBeforeWatch
            ? Preview(BoundGetter, field) : Read(BoundGetter, field);

        private T Preview(Func<T> compute, string field)
        {
            if (computing)
                throw new InvalidOperationException($"Circular [Computed] dependency while reading '{field}'.");

            computing = true;
            try { return compute(); }
            finally { computing = false; }
        }

        private T Read(Func<T> compute, string field)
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
