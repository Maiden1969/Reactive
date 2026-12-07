using System;
using System.Collections.Generic;

namespace Reactive.Runtime
{
    public static partial class ReactiveAPI
    {
        public static StopFunc WatchList<T>(WatchGetter<IList<T>> data, WatchHandler<IList<T>> effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (effect == null) throw new ArgumentNullException(nameof(effect));

            ListValue<T> Read()
            {
                var list = data();
                return new ListValue<T>(list, ReactiveLists.TrackVersion(list));
            }

            return WatchValues(Read, effect, (oldValue, newValue) =>
                effect(beforeChange ? oldValue.List : newValue.List), batched, runImmediately, beforeChange);
        }

        public static StopFunc WatchList<T>(WatchGetter<IList<T>> data, WatchHandler effect,
            bool batched = false, bool runImmediately = false, bool beforeChange = false)
        {
            if (effect == null) throw new ArgumentNullException(nameof(effect));
            return WatchList(data, _ => effect(), batched, runImmediately, beforeChange);
        }

        private readonly struct ListValue<T> : IEquatable<ListValue<T>>
        {
            internal readonly IList<T> List;
            private readonly long version;

            internal ListValue(IList<T> list, long version)
            {
                List = list;
                this.version = version;
            }

            public bool Equals(ListValue<T> other) => ReferenceEquals(List, other.List) && version == other.version;
        }
    }
}
