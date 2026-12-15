using System;

namespace Reactive.Runtime
{
    internal sealed class Effect
    {
        private Action m_callable;
        internal Scope OwnerScope;
        internal Lifetime Lifetime;

        internal readonly struct Notifications
        {
            internal readonly SignalBase Source;
            internal bool Any => Source != null;
            internal Notifications(SignalBase source) => Source = source;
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
            if (Lifetime?.IsStopped == true) return;
            var scope = Scope.Enter(OwnerScope);
            var previous = Current;
            Current = notification;
            try { m_callable?.Invoke(); }
            finally
            {
                Current = previous;
                Scope.Enter(scope);
            }
        }
    }
}
