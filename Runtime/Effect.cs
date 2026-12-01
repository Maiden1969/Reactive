using System;

namespace Reactive.Runtime
{
    public sealed class Effect
    {
        private Action m_callable;

        public bool IsDeferred { get; private set; }
        internal bool IsComputedInvalidator { get; }

        public Effect(Action callable, bool isDeferred = true) : this(callable, isDeferred, false) { }

        internal Effect(Action callable, bool isDeferred, bool isComputedInvalidator)
        {
            m_callable = callable;
            IsDeferred = isDeferred;
            IsComputedInvalidator = isComputedInvalidator;
        }

        public void Clear()
        {
            m_callable = null;
        }

        public void Call()
        {
            m_callable?.Invoke();
        }
    }
}
