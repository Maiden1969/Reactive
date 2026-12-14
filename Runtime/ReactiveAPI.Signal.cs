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
        public static void Emit(Signal signal) => signal.Emit();
        public static void Emit<T>(Signal<T> signal, T value) => signal.Emit(value);
        public static void Emit<T1, T2>(Signal<(T1, T2)> signal, T1 first, T2 second) =>
            signal.Emit((first, second));

        public static StopFunc Watch(SignalBase signal, WatchHandler handler, bool batched = false)
        {
            if (signal == null) throw new ArgumentNullException(nameof(signal));
            return WatchSignal(() => signal, handler, batched);
        }

        public static StopFunc Watch<T>(Signal<T> signal, WatchHandler<T> handler, bool batched = false)
        {
            if (signal == null) throw new ArgumentNullException(nameof(signal));
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            return WatchSignal(() => signal, () => handler(signal.Value), batched);
        }

        public static StopFunc WatchSignal<T>(WatchGetter<Signal<T>> source, WatchHandler<T> handler, bool batched = false)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            Signal<T> selected = null;
            return WatchSignal(() => selected = source(), () => handler(selected.Value), batched);
        }

        public static StopFunc WatchSignal(WatchGetter<SignalBase> source, WatchHandler handler, bool batched = false)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            return WatchValues<bool>(() => source()?.IsEmitting ?? false, handler,
                (_, fired) => { if (fired) handler(); }, batched, false, false);
        }
    }
}
