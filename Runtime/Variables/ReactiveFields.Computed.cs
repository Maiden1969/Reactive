using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Reactive.Runtime
{
    public static partial class ReactiveFields
    {
        private static ConditionalWeakTable<object, Dictionary<string, object>> computed = new();

        // A woven getter always binds the same method for a given owner and field.
        public static bool TryReadComputed<T>(object owner, string field, out T value)
        {
            if (!ReactiveAPI.CollectingBeforeWatch && computed.TryGetValue(owner, out var fields) && fields.TryGetValue(field, out var entry))
            {
                var cached = (ComputedVar<T>)entry;
                value = cached.ReadBound(field);
                return true;
            }

            value = default;
            return false;
        }

        public static T ReadComputed<T>(object owner, string field, Func<T> compute) =>
            GetComputed(owner, field, compute).ReadBound(field);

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
