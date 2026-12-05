using System;
using System.ComponentModel;

namespace Reactive.Runtime
{
    // Entry points used by the generated [Watch] registration and cleanup code.
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class ReactiveWatchLifetime
    {
        private static readonly Action starting = () => { };

        public static void Start(ref Action subscription, Action callback, bool batched, bool beforeChange)
        {
            if (subscription != null)
                return;

            subscription = starting;
            try
            {
                var stop = ReactiveAPI.Watch(callback, batched, beforeChange);
                // Watch invokes the callback immediately, and it can stop this registration.
                if (ReferenceEquals(subscription, starting))
                    subscription = stop;
                else
                    stop();
            }
            catch
            {
                if (ReferenceEquals(subscription, starting))
                    subscription = null;
                throw;
            }
        }

        public static void Stop(ref Action subscription)
        {
            var stop = subscription;
            subscription = null;
            stop?.Invoke();
        }
    }
}
