using System;

namespace Reactive.Runtime
{
    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    public sealed class WatchAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    public sealed class FromAttribute : Attribute
    {
        public FromAttribute(string methodName) => MethodName = methodName;

        public string MethodName { get; }
    }

    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    public sealed class UntilAttribute : Attribute
    {
        public UntilAttribute(string methodName) => MethodName = methodName;

        public string MethodName { get; }
    }

    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    public sealed class DeferredAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    public sealed class ImmediateAttribute : Attribute { }
}
