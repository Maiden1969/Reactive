using System;
using System.Collections.Generic;

namespace Reactive.Runtime
{
    public class ReactiveDependency
    {
        private readonly List<Effect> effects = new();
        private List<WeakReference<Effect>> invalidators;
        private Effect[] snapshot;
        private List<Effect> beforeWatchers;

        internal bool HasBeforeWatchers => beforeWatchers?.Count > 0;
        internal List<Effect> BeforeWatchers => beforeWatchers;

#if UNITY_EDITOR
        internal SerializedFieldValidation Validation { get; set; }

        internal IEnumerable<Effect> DebugSubscribers()
        {
            foreach (var effect in effects)
                yield return effect;
            if (beforeWatchers != null)
                foreach (var effect in beforeWatchers)
                    yield return effect;

            if (invalidators == null)
                yield break;

            foreach (var reference in invalidators)
                if (reference.TryGetTarget(out var effect))
                    yield return effect;
        }
#endif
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
#if UNITY_EDITOR
            ReactiveGraphDebug.Changed();
#endif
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
#if UNITY_EDITOR
            ReactiveGraphDebug.Changed();
#endif
            if (effects.Count == 0 && !HasBeforeWatchers && !(invalidators?.Count > 0))
            {
#if UNITY_EDITOR
                Validation = null;
#endif
                OnEmpty();
            }
        }

        protected virtual void OnSubscribed() { }
        protected virtual void OnEmpty() { }

        public void Trigger() => Trigger(null, null);

        internal void Trigger(SignalBase signal, object payload)
        {
            if (invalidators?.Count > 0 || ReactiveAPI.IsInvalidatingComputed)
            {
                TriggerWithComputed(signal, payload);
                return;
            }

            if (effects.Count == 0)
                return;

            if (effects.Count == 1)
            {
                Dispatch(effects[0], signal, payload);
                return;
            }

            // The array survives nested writes; membership changes drop the cached reference.
            foreach (var effect in snapshot ??= effects.ToArray())
                Dispatch(effect, signal, payload);
        }

        private static void Dispatch(Effect effect, SignalBase signal, object payload)
        {
            if (signal != null) effect.Receive(signal, payload);
            if (effect.IsBatched)
                ReactiveAPI.Schedule(effect);
            else
                effect.Call();
        }

        private void TriggerWithComputed(SignalBase signal, object payload)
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
                {
                    if (signal != null) effect.Receive(signal, payload);
                    if (effect.IsBatched)
                        ReactiveAPI.Schedule(effect);
                    else
                        ReactiveAPI.QueueSynchronous(effect);
                }
            }
            finally
            {
                ReactiveAPI.EndComputedInvalidation();
            }
        }
    }
}
