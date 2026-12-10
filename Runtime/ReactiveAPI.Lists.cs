using System;
using System.Collections.Generic;

namespace Reactive.Runtime
{
    public static partial class ReactiveAPI
    {
        public static StopFunc WatchList<T>(WatchGetter<IList<T>> data, WatchHandler<IList<T>> effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false) =>
            WatchCollection(data, effect, ReactiveLists.TrackVersion, batched, runImmediately, beforeChange);

        public static StopFunc WatchList<T>(WatchGetter<IList<T>> data, WatchHandler effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false)
        {
            if (effect == null) throw new ArgumentNullException(nameof(effect));
            return WatchList(data, _ => effect(), batched, runImmediately, beforeChange);
        }

        public static StopFunc WatchSet<T>(WatchGetter<ISet<T>> data, WatchHandler<ISet<T>> effect,
            bool batched = false, bool runImmediately = false) =>
            WatchCollection(data, effect, ReactiveKeyedCollections.TrackVersion, batched, runImmediately);

        public static StopFunc WatchSet<T>(WatchGetter<ISet<T>> data, WatchHandler effect,
            bool batched = false, bool runImmediately = false)
        {
            if (effect == null) throw new ArgumentNullException(nameof(effect));
            return WatchSet(data, _ => effect(), batched, runImmediately);
        }

        public static StopFunc WatchDictionary<TKey, TValue>(WatchGetter<IDictionary<TKey, TValue>> data,
            WatchHandler<IDictionary<TKey, TValue>> effect, bool batched = false, bool runImmediately = false) =>
            WatchCollection(data, effect, ReactiveKeyedCollections.TrackVersion, batched, runImmediately);

        public static StopFunc WatchDictionary<TKey, TValue>(WatchGetter<IDictionary<TKey, TValue>> data,
            WatchHandler effect, bool batched = false, bool runImmediately = false)
        {
            if (effect == null) throw new ArgumentNullException(nameof(effect));
            return WatchDictionary(data, _ => effect(), batched, runImmediately);
        }

        private static StopFunc WatchCollection<TCollection>(WatchGetter<TCollection> data, WatchHandler<TCollection> effect,
            Func<object, long> trackVersion, bool batched, bool runImmediately, bool beforeChange = false)
            where TCollection : class
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (effect == null) throw new ArgumentNullException(nameof(effect));

            CollectionValue<TCollection> Read()
            {
                var collection = data();
                return new CollectionValue<TCollection>(collection, trackVersion(collection));
            }

            return WatchValues(Read, effect, (oldValue, newValue) =>
                effect(beforeChange ? oldValue.Collection : newValue.Collection), batched, runImmediately, beforeChange);
        }

        private readonly struct CollectionValue<TCollection> : IEquatable<CollectionValue<TCollection>>
            where TCollection : class
        {
            internal readonly TCollection Collection;
            private readonly long version;

            internal CollectionValue(TCollection collection, long version)
            {
                Collection = collection;
                this.version = version;
            }

            public bool Equals(CollectionValue<TCollection> other) =>
                ReferenceEquals(Collection, other.Collection) && version == other.version;
        }
    }
}
