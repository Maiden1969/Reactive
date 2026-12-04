using System;

namespace Reactive.Runtime
{
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Event, Inherited = false)]
    public sealed class ReactiveAttribute : Attribute { }
}
