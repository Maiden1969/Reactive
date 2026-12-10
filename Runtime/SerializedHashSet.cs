using System;
using System.Collections.Generic;
using UnityEngine;

namespace Reactive.Runtime
{
    /// <summary>A hash set with a Unity-serializable list of members.</summary>
    [Serializable]
    public sealed class SerializedHashSet<T> : HashSet<T>, ISerializationCallbackReceiver
    {
        [SerializeField] private List<T> items = new();

        public SerializedHashSet() { }
        public SerializedHashSet(IEqualityComparer<T> comparer) : base(comparer) { }

        public void OnBeforeSerialize()
        {
            items ??= new List<T>();
            var written = new HashSet<T>(Comparer);
            int next = 0;
            for (int i = 0; i < items.Count; i++)
            {
                // Use the member currently held by the set, even if an equal member replaced it.
                if (!TryGetValue(items[i], out var member)) continue;
                written.Add(member);
                items[next++] = member;
            }

            items.RemoveRange(next, items.Count - next);
            foreach (var member in this)
                if (written.Add(member))
                    items.Add(member);
        }

        public void OnAfterDeserialize()
        {
            Clear();
            if (items == null) return;
            foreach (var member in items)
                Add(member);
        }
    }
}
