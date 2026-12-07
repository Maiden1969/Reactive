using System;

namespace Reactive.Runtime
{
    /// <summary>Cancels a watch. The cancellation action runs at most once.</summary>
    public sealed class StopFunc
    {
        private Action stop;

        public StopFunc(Action stop)
        {
            this.stop = stop;
        }

        public void Stop()
        {
            var cancel = stop;
            stop = null;
            cancel?.Invoke();
        }

        public void Call() => Stop();

        public void Kill() => Stop();
    }
}
