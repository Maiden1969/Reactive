#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Reactive.Editor")]

namespace Reactive.Runtime
{
    internal static class ReactiveGraphDebug
    {
        private static ConditionalWeakTable<Effect, Delegate> watches = new();

        internal static IEnumerable<KeyValuePair<Effect, Delegate>> Watches => watches;
        internal static ulong Revision { get; private set; }

        internal static void Changed() => Revision++;

        internal static void Register(Effect effect, Delegate callback)
        {
            watches.Add(effect, callback);
            Changed();
        }

        internal static void Unregister(Effect effect)
        {
            watches.Remove(effect);
            Changed();
        }

        internal static void Reset()
        {
            watches = new();
            Changed();
        }
    }

    internal interface IComputedGraphEntry
    {
        ReactiveDependency Dependency { get; }
        Effect Invalidator { get; }
    }

    public static partial class ReactiveFields
    {
        internal static IEnumerable<KeyValuePair<object, Dictionary<string, ReactiveDependency>>> TrackedFields => fields;
        internal static IEnumerable<KeyValuePair<object, Dictionary<string, object>>> ComputedEntries => computed;
    }
}
#endif
