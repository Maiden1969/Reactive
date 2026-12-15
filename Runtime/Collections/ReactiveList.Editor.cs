#if UNITY_EDITOR
using System;
using System.Collections.Generic;

namespace Reactive.Runtime
{
    public abstract partial class ReactiveListBase<T>
    {
        [NonSerialized] private List<T> shadow;
        internal override void Capture() => shadow = new List<T>(Storage);
        internal override void ValidateChanges()
        {
            var next = Storage;
            int first = 0;
            while (first < Math.Min(shadow.Count, next.Count) && Equal.Equals(shadow[first], next[first])) first++;
            if (first == next.Count && first == shadow.Count) return;
            Storage = shadow;
            if (next.Count == 0) { Clear(); return; }
            if (next.Count == Storage.Count)
            {
                int last = next.Count - 1;
                while (last > first && Equal.Equals(Storage[last], next[last])) last--;
                if (first != last)
                {
                    foreach (var (from, to) in new[] { (first, last), (last, first) })
                    {
                        var movedCopy = new List<T>(Storage);
                        var item = movedCopy[from];
                        movedCopy.RemoveAt(from);
                        movedCopy.Insert(to, item);
                        if (System.Linq.Enumerable.SequenceEqual(movedCopy, next)) { Move(from, to); return; }
                    }
                    var remaining = new List<T>(Storage);
                    if (next.TrueForAll(item => remaining.Remove(item))) { Reorder(next); return; }
                }
            }
            int suffix = 0;
            while (suffix < Math.Min(Storage.Count, next.Count) - first &&
                Equal.Equals(Storage[Storage.Count-1-suffix], next[next.Count-1-suffix])) suffix++;
            int overlap = Math.Min(Storage.Count, next.Count) - suffix;
            for (int i = first; i < overlap; i++) this[i] = next[i];
            while (Storage.Count > next.Count) RemoveAt(overlap);
            while (Storage.Count < next.Count)
            {
                Insert(overlap, next[overlap]);
                overlap++;
            }
        }
    }
}
#endif
