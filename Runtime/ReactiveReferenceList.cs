using System;
using System.Collections.Generic;
using UnityEngine;

namespace Reactive.Runtime
{
    [Serializable]
    public sealed class ReactiveReferenceList<T> : ReactiveListBase<T> where T : class
    {
        [SerializeReference, ReactiveTypeSelector] private List<T> items;
        protected override List<T> Storage { get => items; set => items = value; }

        public ReactiveReferenceList() : this(0) { }
        public ReactiveReferenceList(int capacity) => items = new List<T>(capacity);
        public ReactiveReferenceList(IEnumerable<T> source) => items = new List<T>(source);
    }
}
