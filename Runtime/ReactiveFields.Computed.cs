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
            if (computed.TryGetValue(owner, out var fields) && fields.TryGetValue(field, out var entry))
                return ((ComputedVar<T>)entry).TryRead(out value);

            value = default;
            return false;
        }

        public static T ReadComputed<T>(object owner, string field, Func<T> compute)
        {
            var fields = computed.GetOrCreateValue(owner);
            if (!fields.TryGetValue(field, out var entry))
            {
                entry = new ComputedVar<T>();
                fields.Add(field, entry);
            }

            return ((ComputedVar<T>)entry).Read(compute, field);
        }

        private static void ResetComputed() => computed = new();
    }
}
