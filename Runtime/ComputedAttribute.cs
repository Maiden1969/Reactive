using System;

namespace Reactive.Runtime
{
    [AttributeUsage(AttributeTargets.Field, Inherited = false)]
    public sealed class ComputedAttribute : Attribute
    {
        public string FunctionName { get; }
        
        public ComputedAttribute(string functionName)
        {
            FunctionName = functionName;
        }
    }
}
