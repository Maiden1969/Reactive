using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Reactive.Runtime
{
    public static partial class ReactiveFields
    {
        private static ConditionalWeakTable<object, Dictionary<string, object>> computed = new();

        public static bool TryReadComputed<T>(object owner, string field, out T value)
        {
            if (!ReactiveAPI.CollectingBeforeWatch && computed.TryGetValue(owner, out var fields) && fields.TryGetValue(field, out var entry))
                return ((ComputedVar<T>)entry).TryRead(out value);

            value = default;
            return false;
        }

        // A woven getter always binds the same method for a given owner and field.
        public static bool TryReadBoundComputed<T>(object owner, string field, out T value)
        {
            if (!ReactiveAPI.CollectingBeforeWatch && computed.TryGetValue(owner, out var fields) && fields.TryGetValue(field, out var entry))
            {
                var cached = (ComputedVar<T>)entry;
                if (cached.TryRead(out value)) return true;
                if (cached.BoundGetter != null)
                {
                    value = cached.Read(cached.BoundGetter, field);
                    return true;
                }
            }

            value = default;
            return false;
        }

        public static T ReadBoundComputed<T>(object owner, string field, Func<T> compute) =>
            ReadComputedValue(GetComputed(owner, field, compute), compute, field);

        public static T ReadComputed<T>(object owner, string field, Func<T> compute) =>
            ReadComputedValue(GetComputed<T>(owner, field, null), compute, field);

        private static T ReadComputedValue<T>(ComputedVar<T> entry, Func<T> compute, string field) =>
            ReactiveAPI.CollectingBeforeWatch ? entry.Preview(compute, field) : entry.Read(compute, field);

        private static ComputedVar<T> GetComputed<T>(object owner, string field, Func<T> boundGetter)
        {
            var fields = computed.GetOrCreateValue(owner);
            if (!fields.TryGetValue(field, out var entry))
            {
                entry = new ComputedVar<T>(boundGetter);
                fields.Add(field, entry);
            }

            return (ComputedVar<T>)entry;
        }

        private static void ResetComputed() => computed = new();
    }
}
