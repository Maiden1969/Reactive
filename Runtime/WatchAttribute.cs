using System;

namespace Reactive.Runtime
{
    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    public sealed class WatchAttribute : Attribute
    {
        public bool BeforeChange { get; set; }
    }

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
    public sealed class BatchedAttribute : Attribute { }
}
