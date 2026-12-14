using System;

namespace Reactive.Runtime
{
    public sealed class Effect
    {
        private Action m_callable;

        internal readonly struct Notifications
        {
            internal readonly SignalBase Source;
            private readonly object payload;
            internal bool Any => Source != null;
            internal Notifications(SignalBase source, object value) { Source = source; payload = value; }
            internal bool TryGet(SignalBase signal, out object value)
            {
                value = payload;
                return ReferenceEquals(signal, Source);
            }
        }

        internal static Notifications Current;
        internal bool IsComputedInvalidator { get; }
        public bool BeforeChange { get; }

        public Effect(Action callable) : this(callable, false) { }

        internal Effect(Action callable, bool isComputedInvalidator, bool beforeChange = false)
        {
            m_callable = callable;
            IsComputedInvalidator = isComputedInvalidator;
            BeforeChange = beforeChange;
        }

        public void Clear()
        {
            m_callable = null;
        }

        public void Call() => Call(default);

        internal void Call(Notifications notification)
        {
            if (!Current.Any && !notification.Any)
            {
                m_callable?.Invoke();
                return;
            }

            var previous = Current;
            Current = notification;
            try { m_callable?.Invoke(); }
            finally { Current = previous; }
        }
    }
}
