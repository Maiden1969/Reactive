#if UNITY_EDITOR
using System;
using System.Collections.Generic;

namespace Reactive.Runtime
{
    public abstract partial class ReactiveDictionaryBase<K,V>
    {
        [NonSerialized] private Dictionary<K,V> shadow;
        internal override void Capture() => shadow = new Dictionary<K,V>(map, Comparer);
        internal override void ValidateChanges()
        {
            var next = map;
            if (next.Count == shadow.Count && System.Linq.Enumerable.All(next,
                p => shadow.TryGetValue(p.Key, out var old) && EqualityComparer<V>.Default.Equals(p.Value, old))) return;
            map = new Dictionary<K,V>(shadow, Comparer);
            if (next.Count == 0) { Clear(); return; }
            foreach (var key in new List<K>(map.Keys))
                if (!next.ContainsKey(key)) Remove(key);
            foreach (var pair in next) this[pair.Key] = pair.Value;
        }
    }
}
#endif
