#nullable enable

using System;

namespace Reactive.Runtime
{
    public interface IReactiveVar
    {
        object? UnTypedValue { get; }
        void SetValue(object? value);
        void EnableEffects();
        void DisableEffects();
        void EnableTrack();
        void DisableTrack();
        void AddEffect(Effect effect);
        void RemoveEffect(Effect effect);
        void CallEffects();
    }

    public abstract class ReactiveVarBase : IReactiveVar
    {
        protected bool allowTriggerEffects = true;
        protected bool allowTrack = true;
        internal ReactiveDependency Dependency { get; } = new();

        public abstract object? UnTypedValue { get; }
        public abstract void SetValue(object? value);
        public void EnableEffects() => allowTriggerEffects = true;
        public void DisableEffects() => allowTriggerEffects = false;
        public void EnableTrack() => allowTrack = true;
        public void DisableTrack() => allowTrack = false;
        public void AddEffect(Effect effect) => Dependency.AddEffect(effect);
        public void RemoveEffect(Effect effect) => Dependency.RemoveEffect(effect);

        public void CallEffects()
        {
            if (allowTriggerEffects)
                Dependency.Trigger();
        }
    }

    public class ReactiveVar<T> : ReactiveVarBase
    {
        protected T? m_value;

        public ReactiveVar() { }
        public ReactiveVar(T? value) => m_value = value;

        public virtual T? Value
        {
            get
            {
                if (allowTrack)
                    ReactiveAPI.Track(Dependency);
                return ReactiveFields.ReadProjected(this, nameof(Value), m_value);
            }
            set
            {
                ReactiveAPI.RequireWritable();
                bool changed = !ReactiveEquality<T?>.Same(m_value, value);
                if (changed && allowTriggerEffects && Dependency.HasBeforeWatchers)
                {
                    var change = new PendingChange(this, nameof(Value), value);
                    change.Add(Dependency);
                    change.Notify();
                }
                m_value = value;
                if (changed) CallEffects();
            }
        }

        public override object? UnTypedValue => Value;
        public override void SetValue(object? value) => Value = (T?)value;
        public Type GetValueType() => typeof(T);

        public static T? operator !(ReactiveVar<T> data) => data.Value;
        public static T? operator ~(ReactiveVar<T> data) => data.Value;
    }
}
