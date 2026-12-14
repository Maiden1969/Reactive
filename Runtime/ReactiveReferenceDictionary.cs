using System;
using System.Collections.Generic;
using UnityEngine;

namespace Reactive.Runtime
{
    [Serializable]
    public sealed class ReactiveReferenceDictionary<K,V> : ReactiveDictionaryBase<K,V> where V : class
    {
        [Serializable]
        private struct Entry : IEntry
        {
            public K key;
            [SerializeReference, ReactiveTypeSelector] public V value;
            public K Key { get => key; set => key = value; }
            public V Value { get => value; set => this.value = value; }
        }
        [SerializeField] private List<Entry> entries = new();

        public override void OnBeforeSerialize() => WriteEntries(entries ??= new List<Entry>());
        public override void OnAfterDeserialize() => ReadEntries(entries);

        public ReactiveReferenceDictionary() : base() { }
        public ReactiveReferenceDictionary(int capacity) : base(capacity) { }
        public ReactiveReferenceDictionary(IEqualityComparer<K> comparer) : base(comparer) { }
        public ReactiveReferenceDictionary(int capacity, IEqualityComparer<K> comparer) : base(capacity, comparer) { }
        public ReactiveReferenceDictionary(IEnumerable<KeyValuePair<K,V>> source, IEqualityComparer<K> comparer = null) : base(source, comparer) { }
    }
}
