using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Reactive.Runtime
{
    // Entry points used by the generated field accessors.
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static partial class ReactiveFields
    {
        private static ConditionalWeakTable<object, Dictionary<string, ReactiveDependency>> fields = new();

        internal static void Reset()
        {
            fields = new();
            ResetComputed();
        }

        public static void Track(object owner, string field, ref bool observed)
        {
            if (!ReactiveAPI.IsCollecting) return;
            observed = true;
            ReactiveAPI.Track(GetDependency(owner, field));
        }

        public static void Set<T>(object owner, string field, ref T storage, T value, bool observed)
        {
            T previous = storage;
            if (observed || ReactiveAPI.ActiveChange != null)
                NotifyBeforeWrite(owner, field, previous, value);
            storage = value;
            if (observed)
                NotifyChanged(owner, field, previous, value);
        }

        private static ReactiveDependency GetDependency(object owner, string field)
        {
            var dependencies = fields.GetOrCreateValue(owner);
            if (!dependencies.TryGetValue(field, out var dependency))
            {
                dependency = new ReactiveDependency();
                dependencies.Add(field, dependency);
            }

            return dependency;
        }

        public static T ReadProjected<T>(object owner, string field, T actual) =>
            ReactiveAPI.Projection != null && ReactiveAPI.Projection.TryRead(owner, field, out T next) ? next : actual;

        private static void NotifyBeforeWrite<T>(object owner, string field, T previous, T next)
        {
            ReactiveAPI.RequireWritable();
            if (!fields.TryGetValue(owner, out var dependencies) ||
                !dependencies.TryGetValue(field, out var dependency) || !dependency.HasBeforeWatchers ||
                ReactiveEquality<T>.Same(previous, next)) return;
            var change = new PendingChange(owner, field, next);
            change.Add(dependency);
            change.Notify();
        }

        static partial void RecordValidation<T>(ReactiveDependency dependency, T value);

        private static void NotifyChanged<T>(object owner, string field, T previous, T value)
        {
            if (!fields.TryGetValue(owner, out var dependencies) ||
                !dependencies.TryGetValue(field, out var dependency) ||
                ReactiveEquality<T>.Same(previous, value))
                return;

            RecordValidation(dependency, value);
            dependency.Trigger();
        }
    }
}
