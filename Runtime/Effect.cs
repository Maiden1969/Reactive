using System;
using System.Collections.Generic;

namespace Reactive.Runtime
{
    public sealed class Effect
    {
        private Action m_callable;

        public bool IsBatched { get; private set; }
        // One synchronous emission needs no dictionary. A batch retains the last payload per source.
        internal struct Notifications
        {
            internal SignalBase Source;
            internal object Payload;
            internal Dictionary<SignalBase, object> Batch;
            internal bool Any => Source != null || Batch != null;

            internal bool TryGet(SignalBase signal, out object payload)
            {
                if (Batch != null) return Batch.TryGetValue(signal, out payload);
                payload = Payload;
                return ReferenceEquals(signal, Source);
            }
        }

        internal static Notifications Current;
        private Notifications pending;

        internal void Receive(SignalBase signal, object payload)
        {
            if (m_callable == null) return;
            if (pending.Batch != null)
                pending.Batch[signal] = payload;
            else if (pending.Source == null || ReferenceEquals(pending.Source, signal))
            {
                pending.Source = signal;
                pending.Payload = payload;
            }
            else
            {
                pending.Batch = new Dictionary<SignalBase, object>
                {
                    [pending.Source] = pending.Payload,
                    [signal] = payload
                };
                pending.Source = null;
                pending.Payload = null;
            }
        }

        internal void DiscardNotifications() => pending = default;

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
            pending = default;
            m_callable = null;
        }

        public void Call()
        {
            if (!Current.Any && !pending.Any)
            {
                m_callable?.Invoke();
                return;
            }

            var previous = Current;
            Current = pending;
            pending = default;
            try { m_callable?.Invoke(); }
            finally { Current = previous; }
        }
    }
}
