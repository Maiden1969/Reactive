using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace Reactive.Runtime
{
    public static partial class ReactiveAPI
    {
        private struct BatchedEffectFlush { }

        private static HashSet<ReactiveDependency> collector;
        private static readonly HashSet<Effect> pending = new();
        private static readonly List<Effect> batch = new();
        private static bool flushScheduled;
        private static uint playSession;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            ClearPending();
            collector = null;
            ReactiveFields.Reset();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void InstallPlayerLoop()
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            var systems = loop.subSystemList ?? Array.Empty<PlayerLoopSystem>();
            int index = Array.FindIndex(systems, system => system.type == typeof(PostLateUpdate));
            if (index < 0)
                throw new InvalidOperationException("Reactive requires the PostLateUpdate phase in the Unity PlayerLoop.");

            var postLateUpdate = systems[index].subSystemList ?? Array.Empty<PlayerLoopSystem>();
            if (Array.Exists(postLateUpdate, system => system.type == typeof(BatchedEffectFlush)))
                return;

            Array.Resize(ref postLateUpdate, postLateUpdate.Length + 1);
            postLateUpdate[postLateUpdate.Length - 1] = new PlayerLoopSystem
            {
                type = typeof(BatchedEffectFlush),
                updateDelegate = FlushScheduledEffects
            };
            systems[index].subSystemList = postLateUpdate;
            PlayerLoop.SetPlayerLoop(loop);
        }

        internal static void ClearPending()
        {
            playSession++;
            foreach (var effect in pending) effect.DiscardNotifications();
            pending.Clear();
            batch.Clear();
            flushScheduled = false;
        }

        internal static void Schedule(Effect effect)
        {
            if (!pending.Add(effect) || flushScheduled)
                return;

            flushScheduled = true;
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                uint session = playSession;
                void OnEditorUpdate()
                {
                    UnityEditor.EditorApplication.update -= OnEditorUpdate;
                    Flush(session);
                }

                UnityEditor.EditorApplication.update += OnEditorUpdate;
            }
#endif
        }

        private static void FlushScheduledEffects()
        {
            if (!flushScheduled)
                return;
#if UNITY_EDITOR
            if (!Application.isPlaying)
                return;
#endif
            Flush(playSession);
        }

        private static void Flush(uint session)
        {
            if (session != playSession)
                return;

            flushScheduled = false;
            batch.AddRange(pending);
            try
            {
                foreach (var effect in batch)
                {
                    // A watcher still waiting in this batch already sees the latest writes.
                    pending.Remove(effect);
                    try
                    {
                        effect.Call();
                    }
                    catch (Exception error)
                    {
                        Debug.LogException(error);
                    }
                }
            }
            finally
            {
                batch.Clear();
            }
        }

        internal static bool IsCollecting => collector != null;

        internal static void Track(ReactiveDependency dependency) => collector?.Add(dependency);

        // A set belongs to its active collection until the source returns. Only unpublished
        // scratch sets are recycled, so nested calls cannot mutate an enumerated subscription.
        private static readonly Stack<HashSet<ReactiveDependency>> spareCollections = new();

        private static HashSet<ReactiveDependency> RentCollection() =>
            spareCollections.Count == 0 ? new HashSet<ReactiveDependency>() : spareCollections.Pop();

        private static void RecycleCollection(HashSet<ReactiveDependency> scratch)
        {
            if (scratch.Count > 256 || spareCollections.Count >= 16) return;
            scratch.Clear();
            spareCollections.Push(scratch);
        }

        private static HashSet<ReactiveDependency> CollectDependencies(WatchHandler action, bool logExceptions)
        {
            var dependencies = RentCollection();
            var previous = collector;
            collector = dependencies;
            try
            {
                action();
            }
            catch (Exception error) when (logExceptions)
            {
                Debug.LogException(error);
            }
            catch
            {
                RecycleCollection(dependencies);
                throw;
            }
            finally
            {
                collector = previous;
            }

            return dependencies;
        }

        private static void InvokeUntracked<T>(WatchHandler<T, T> action, T oldValue, T newValue)
        {
            var previous = collector;
            collector = null;
            try
            {
                action(oldValue, newValue);
            }
            finally
            {
                collector = previous;
            }
        }

        internal static (HashSet<ReactiveDependency>, T) CollectDependencies<T>(Func<T> source)
        {
            var dependencies = RentCollection();
            var previous = collector;
            collector = dependencies;
            try
            {
                return (dependencies, source());
            }
            catch
            {
                RecycleCollection(dependencies);
                throw;
            }
            finally
            {
                collector = previous;
            }
        }

        internal static void UpdateDependencies(Effect effect, ref HashSet<ReactiveDependency> subscribed,
            HashSet<ReactiveDependency> current)
        {
            var previous = subscribed;
            if (previous == null || (previous.Count == current.Count && previous.IsSubsetOf(current)))
            {
                RecycleCollection(current);
                return;
            }

            foreach (var dependency in previous)
                if (!current.Contains(dependency))
                    dependency.RemoveEffect(effect);

            foreach (var dependency in current)
                if (!previous.Contains(dependency))
                    dependency.AddEffect(effect);

            subscribed = current;
        }
    }
}
