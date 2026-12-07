namespace Reactive.Runtime
{
    public delegate T WatchGetter<out T>();
    public delegate void WatchHandler();
    public delegate void WatchHandler<in T>(T value);
    public delegate void WatchHandler<in T1, in T2>(T1 arg1, T2 arg2);
}
