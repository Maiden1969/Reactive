using System.Collections.Generic;

namespace Reactive.Runtime
{
    internal static class ReactiveEquality<T>
    {
        private static readonly bool listField = typeof(T).IsGenericType &&
            (typeof(T).GetGenericTypeDefinition() == typeof(List<>) ||
             typeof(T).GetGenericTypeDefinition() == typeof(IList<>));

        internal static bool Same(T previous, T current) => listField
            ? ReferenceEquals(previous, current)
            : EqualityComparer<T>.Default.Equals(previous, current);
    }
}
