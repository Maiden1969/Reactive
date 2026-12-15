namespace Reactive.Runtime
{
    public static partial class ReactiveFields
    {
        // Match field-like event accessors: compare the delegate references atomically,
        // notify only after a successful change, and never track the accessor's own reads.
        public static void UpdateEvent<T>(object owner, string field, ref T storage, T handler, bool add)
            where T : System.Delegate
        {
            T previous;
            T next;
            do
            {
                previous = System.Threading.Volatile.Read(ref storage);
                next = (T)(add ? System.Delegate.Combine(previous, handler) : System.Delegate.Remove(previous, handler));
                NotifyBeforeWrite(owner, field, previous, next);
            }
            while (!ReferenceEquals(System.Threading.Interlocked.CompareExchange(ref storage, next, previous), previous));

            NotifyChanged(owner, field, previous, next);
        }
    }
}
