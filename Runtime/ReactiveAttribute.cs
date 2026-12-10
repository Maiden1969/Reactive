using System;
using UnityEngine;

namespace Reactive.Runtime
{
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Event, Inherited = false)]
    public sealed class ReactiveAttribute : PropertyAttribute
    {
        public ReactiveAttribute() : base(applyToCollection: true) { }
    }
}
