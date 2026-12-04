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
            ReactiveLists.Reset();
#if UNITY_EDITOR
            ReactiveGraphDebug.Reset();
#endif
        }

        public static void Track(object owner, string field)
        {
            if (!ReactiveAPI.IsCollecting)
                return;

            ReactiveAPI.Track(GetDependency(owner, field));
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

        public static void Set<T>(object owner, string field, ref T storage, T value)
        {
            T previous = storage;
            storage = value;

            NotifyChanged(owner, field, previous, value);
        }

        // Match field-like event accessors: compare the delegate references atomically,
        // notify only after a successful change, and never track the accessor's own reads.
        public static void UpdateEvent<T>(object owner, string field, ref T storage, T handler, bool add)
            where T : System.Delegate
        {
            T previous;
            T next;
            do
            {
                previous = System.Threading.Volatile.Read(ref storage);
                next = (T)(add ? System.Delegate.Combine(previous, handler) : System.Delegate.Remove(previous, handler));
            }
            while (!ReferenceEquals(System.Threading.Interlocked.CompareExchange(ref storage, next, previous), previous));

            NotifyChanged(owner, field, previous, next);
        }

        private static void NotifyChanged<T>(object owner, string field, T previous, T value)
        {
            if (!fields.TryGetValue(owner, out var dependencies) ||
                !dependencies.TryGetValue(field, out var dependency) ||
                ReactiveEquality<T>.Same(previous, value))
                return;

#if UNITY_EDITOR
            if (dependency.Validation is SerializedFieldValidation<T> validation)
                validation.Record(value);
#endif
            dependency.Trigger();
        }
    }
}
