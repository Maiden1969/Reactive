using System;
using System.Collections.Generic;

namespace Reactive.Runtime
{
    public static partial class ReactiveAPI
    {
        public static Action WatchList<T>(Func<IList<T>> data, Action<IList<T>> effect,
            bool isDeferred = true, bool runImmediately = false)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (effect == null) throw new ArgumentNullException(nameof(effect));

            IList<T> current = null;
            long replacements = 0;
            (long identity, long version) Read()
            {
                var list = data();
                if (!ReferenceEquals(current, list))
                {
                    current = list;
                    replacements++;
                }
                return (replacements, ReactiveLists.TrackVersion(list));
            }

            return WatchValues(Read, effect, (_, _) => effect(current), isDeferred, runImmediately);
        }

        public static Action WatchList<T>(Func<IList<T>> data, Action effect,
            bool isDeferred = true, bool runImmediately = false)
        {
            if (effect == null) throw new ArgumentNullException(nameof(effect));
            return WatchList(data, _ => effect(), isDeferred, runImmediately);
        }
    }
}
