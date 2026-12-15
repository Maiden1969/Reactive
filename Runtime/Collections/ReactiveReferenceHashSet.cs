using System;
using System.Collections.Generic;
using UnityEngine;

namespace Reactive.Runtime
{
    [Serializable]
    public sealed class ReactiveReferenceHashSet<T> : ReactiveHashSetBase<T> where T : class
    {
        [SerializeReference, ReactiveTypeSelector] private List<T> items = new();
        protected override List<T> Storage { get => items; set => items = value; }

        public ReactiveReferenceHashSet() : base() { }
        public ReactiveReferenceHashSet(int capacity) : base(capacity) { }
        public ReactiveReferenceHashSet(IEqualityComparer<T> comparer) : base(comparer) { }
        public ReactiveReferenceHashSet(int capacity, IEqualityComparer<T> comparer) : base(capacity, comparer) { }
        public ReactiveReferenceHashSet(IEnumerable<T> source, IEqualityComparer<T> comparer = null) : base(source, comparer) { }
    }
}
