#if UNITY_EDITOR
using System;
using System.Collections.Generic;

namespace Reactive.Runtime
{
    public abstract partial class ReactiveHashSetBase<T>
    {
        [NonSerialized] private HashSet<T> shadow;
        internal override void Capture() => shadow = new HashSet<T>(set, Comparer);
        internal override void ValidateChanges()
        {
            var next = set;
            if (next.SetEquals(shadow)) return;
            set = new HashSet<T>(shadow, Comparer);
            if (next.Count == 0) { Clear(); return; }
            IntersectWith(next);
            UnionWith(next);
        }
    }
}
#endif
