using System.Collections.Generic;

namespace Reactive.Runtime
{
    public static partial class ReactiveAPI
    {
        private static readonly Queue<Effect> synchronousQueue = new();
        private static readonly HashSet<Effect> queuedSynchronous = new();
        private static int invalidationDepth;

        internal static bool IsInvalidatingComputed => invalidationDepth != 0;

        internal static void BeginComputedInvalidation() => invalidationDepth++;

        internal static void QueueSynchronous(Effect effect)
        {
            if (queuedSynchronous.Add(effect))
                synchronousQueue.Enqueue(effect);
        }

        internal static void EndComputedInvalidation()
        {
            if (--invalidationDepth != 0)
                return;

            try
            {
                while (synchronousQueue.Count > 0)
                {
                    var effect = synchronousQueue.Dequeue();
                    queuedSynchronous.Remove(effect);
                    effect.Call();
                }
            }
            finally
            {
                synchronousQueue.Clear();
                queuedSynchronous.Clear();
            }
        }
    }
}
