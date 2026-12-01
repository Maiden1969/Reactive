#nullable enable

using System;
using System.Collections.Generic;

namespace Reactive.Runtime
{
    internal interface IReactiveVar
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

    internal abstract class ReactiveVarBase : IReactiveVar
    {
        private bool allowTriggerEffects = true;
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

    internal abstract class ReactiveVar<T> : ReactiveVarBase
    {
        protected T? m_value;

        public virtual T? Value
        {
            get
            {
                if (allowTrack)
                    ReactiveAPI.Track(Dependency);
                return m_value;
            }
            set
            {
                if (EqualityComparer<T?>.Default.Equals(m_value, value))
                    return;

                m_value = value;
                CallEffects();
            }
        }

        public override object? UnTypedValue => Value;
        public override void SetValue(object? value) => Value = (T?)value;
        public Type GetValueType() => typeof(T);

        public static T? operator !(ReactiveVar<T> data) => data.Value;
        public static T? operator ~(ReactiveVar<T> data) => data.Value;
    }
}
