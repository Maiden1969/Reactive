using System;
using System.Collections.Generic;

namespace Reactive.Runtime
{
    internal class ReactiveDependency
    {
        private readonly List<Effect> effects = new();
        private List<WeakReference<Effect>> invalidators;

#if UNITY_EDITOR
        internal SerializedFieldValidation Validation { get; set; }

        internal IEnumerable<Effect> DebugSubscribers()
        {
            foreach (var effect in effects)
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
            if (effect.IsComputedInvalidator)
                (invalidators ??= new List<WeakReference<Effect>>()).Add(new WeakReference<Effect>(effect));
            else
                effects.Add(effect);
#if UNITY_EDITOR
            ReactiveGraphDebug.Changed();
#endif
        }

        public void RemoveEffect(Effect effect)
        {
            if (effect.IsComputedInvalidator)
                invalidators?.RemoveAll(reference => !reference.TryGetTarget(out var candidate) || candidate == effect);
            else
                effects.Remove(effect);
#if UNITY_EDITOR
            ReactiveGraphDebug.Changed();
#endif
            if (effects.Count == 0 && !(invalidators?.Count > 0))
            {
#if UNITY_EDITOR
                Validation = null;
#endif
                OnEmpty();
            }
        }

        protected virtual void OnSubscribed() { }
        protected virtual void OnEmpty() { }

        public void Trigger()
        {
            if (invalidators?.Count > 0 || ReactiveAPI.IsInvalidatingComputed)
            {
                TriggerWithComputed();
                return;
            }

            if (effects.Count == 0)
                return;

            // Synchronous effects may unsubscribe or collect new dependencies.
            foreach (var effect in effects.ToArray())
            {
                if (effect.IsDeferred)
                    ReactiveAPI.Schedule(effect);
                else
                    effect.Call();
            }
        }

        private void TriggerWithComputed()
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
                    if (effect.IsDeferred)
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
