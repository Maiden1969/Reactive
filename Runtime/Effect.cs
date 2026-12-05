using System;

namespace Reactive.Runtime
{
    public sealed class Effect
    {
        private Action m_callable;

        public bool IsBatched { get; private set; }
        internal bool IsComputedInvalidator { get; }
        public bool BeforeChange { get; }

        public Effect(Action callable, bool batched = false) : this(callable, batched, false) { }

        internal Effect(Action callable, bool batched, bool isComputedInvalidator, bool beforeChange = false)
        {
            m_callable = callable;
            IsBatched = batched;
            IsComputedInvalidator = isComputedInvalidator;
            BeforeChange = beforeChange;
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
