#nullable enable

namespace Reactive.Runtime
{
    public sealed class ReactiveVar<T>
    {
        private readonly ReactiveDependency dependency = new();
        private T? m_value;

        public ReactiveVar() { }
        public ReactiveVar(T? value) => m_value = value;

        public T? Value
        {
            get
            {
                ReactiveAPI.Track(dependency);
                return ReactiveFields.ReadProjected(this, nameof(Value), m_value);
            }
            set
            {
                ReactiveAPI.RequireWritable();
                bool changed = !ReactiveEquality<T?>.Same(m_value, value);
                if (changed && dependency.HasBeforeWatchers)
                {
                    var change = new PendingChange(this, nameof(Value), value);
                    change.Add(dependency);
                    change.Notify();
                }
                m_value = value;
                if (changed) dependency.Trigger();
            }
        }
    }
}
