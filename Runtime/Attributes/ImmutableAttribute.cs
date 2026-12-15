using System;

namespace Reactive.Runtime
{
    [AttributeUsage(AttributeTargets.Struct, Inherited = false)]
    public sealed class ImmutableAttribute : Attribute { }
}
