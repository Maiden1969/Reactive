using System.Collections.Generic;

namespace Reactive.Runtime
{
    public static partial class ReactiveAPI
    {
        // Detach each synchronous dispatch before callbacks can start nested mutations.
        private sealed class Dispatch
        {
            internal readonly List<Effect> Order = new();
            internal readonly Dictionary<Effect, Effect.Notifications> Calls = new();
        }

        private static readonly Stack<Dispatch> spare = new();
        private static Dispatch current;
        private static int depth;
        internal static bool IsInvalidatingComputed => depth != 0;
        internal static void BeginComputedInvalidation() => depth++;

        internal static void QueueSynchronous(Effect effect, SignalBase signal, object payload)
        {
            current ??= spare.Count == 0 ? new Dispatch() : spare.Pop();
            if (!current.Calls.ContainsKey(effect)) current.Order.Add(effect);
            else if (signal == null) return;
            current.Calls[effect] = new Effect.Notifications(signal, payload);
        }

        internal static void EndComputedInvalidation()
        {
            if (--depth != 0 || current == null) return;
            var dispatch = current;
            current = null;
            try
            {
                foreach (var effect in dispatch.Order) effect.Call(dispatch.Calls[effect]);
            }
            finally
            {
                dispatch.Order.Clear();
                dispatch.Calls.Clear();
                spare.Push(dispatch);
            }
        }
    }
}
