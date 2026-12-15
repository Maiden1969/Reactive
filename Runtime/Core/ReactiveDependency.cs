using System;
using System.Collections.Generic;

namespace Reactive.Runtime
{
    internal partial class ReactiveDependency
    {
        private readonly List<Effect> effects = new();
        private List<WeakReference<Effect>> invalidators;
        private Effect[] snapshot;
        private List<Effect> beforeWatchers;

        internal bool Observed => effects.Count > 0 || invalidators?.Count > 0;
        internal bool HasBeforeWatchers => beforeWatchers?.Count > 0;
        internal List<Effect> BeforeWatchers => beforeWatchers;

        partial void ClearValidation();
        public void AddEffect(Effect effect)
        {
            OnSubscribed();
            if (effect.BeforeChange)
                (beforeWatchers ??= new List<Effect>()).Add(effect);
            else if (effect.IsComputedInvalidator)
                (invalidators ??= new List<WeakReference<Effect>>()).Add(new WeakReference<Effect>(effect));
            else
            {
                effects.Add(effect);
                snapshot = null;
            }
        }

        public void RemoveEffect(Effect effect)
        {
            if (effect.BeforeChange)
                beforeWatchers?.Remove(effect);
            else if (effect.IsComputedInvalidator)
            {
                for (int i = (invalidators?.Count ?? 0) - 1; i >= 0; i--)
                    if (!invalidators[i].TryGetTarget(out var candidate) || candidate == effect)
                        invalidators.RemoveAt(i);
            }
            else if (effects.Remove(effect))
                snapshot = null;
            if (effects.Count == 0 && !HasBeforeWatchers && !(invalidators?.Count > 0))
            {
                ClearValidation();
                OnEmpty();
            }
        }

        protected virtual void OnSubscribed() { }
        protected virtual void OnEmpty() { }

        public void Trigger() => Trigger(null);

        internal void Trigger(SignalBase signal)
        {
            if (invalidators?.Count > 0 || ReactiveAPI.IsInvalidatingComputed)
            {
                TriggerWithComputed(signal);
                return;
            }

            if (effects.Count == 0)
                return;

            if (effects.Count == 1)
            {
                Dispatch(effects[0], signal);
                return;
            }

            // The array survives nested writes; membership changes drop the cached reference.
            foreach (var effect in snapshot ??= effects.ToArray())
                Dispatch(effect, signal);
        }

        private static void Dispatch(Effect effect, SignalBase signal)
        {
            effect.Call(new Effect.Notifications(signal));
        }

        private void TriggerWithComputed(SignalBase signal)
        {
            // Complete the entire invalidation graph before invoking any synchronous Watch callbacks.
            ReactiveAPI.BeginComputedInvalidation();
            try
            {
                if (invalidators != null)
                {
                    for (int i = invalidators.Count - 1; i >= 0; i--)
                    {
                        if (invalidators[i].TryGetTarget(out var effect))
                            effect.Call();
                        else
                            invalidators.RemoveAt(i);
                    }
                }

                foreach (var effect in effects)
                    ReactiveAPI.QueueSynchronous(effect, signal);
            }
            finally
            {
                ReactiveAPI.EndComputedInvalidation();
            }
        }
    }
}
