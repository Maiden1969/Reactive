using System;

namespace Reactive.Runtime
{
    public static class SignalExtensions
    {
        public static void Emit<T1, T2>(this Signal<(T1, T2)> signal, T1 first, T2 second) =>
            signal.Emit((first, second));
    }

    public static partial class ReactiveAPI
    {
        public static StopFunc Watch(SignalBase signal, WatchHandler handler)
        {
            if (signal == null) throw new ArgumentNullException(nameof(signal));
            return WatchSignal(() => signal, handler);
        }

        public static StopFunc Watch<T>(ReadOnlySignal<T> signal, WatchHandler<T> handler)
        {
            if (signal == null) throw new ArgumentNullException(nameof(signal));
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            return WatchSignal(() => signal, () => handler(signal.Value));
        }

        private static StopFunc WatchSignal(WatchGetter<SignalBase> source, WatchHandler handler)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            return WatchValues<bool>(() => source()?.IsEmitting ?? false, handler,
                (_, fired) => { if (fired) handler(); }, false, false);
        }
    }
}
