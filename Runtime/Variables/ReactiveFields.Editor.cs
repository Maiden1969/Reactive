#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Reactive.Runtime
{
    internal partial class ReactiveDependency
    {
        internal SerializedFieldValidation Validation { get; set; }
        partial void ClearValidation() => Validation = null;
    }

    public static partial class ReactiveFields
    {
        static partial void RecordValidation<T>(ReactiveDependency dependency, T value)
        {
            if (dependency.Validation is SerializedFieldValidation<T> validation)
                validation.Record(value);
        }

        private static readonly Dictionary<Type, FieldInfo[]> serializedContainers = new();
        private static bool hasManagedValidation;

        public static T TrackSerialized<T>(object owner, string field, RuntimeFieldHandle fieldHandle,
            RuntimeTypeHandle declaringType, T value, ref bool observed)
        {
            if (ReactiveAPI.IsCollecting)
            {
                observed = true;
                var dependency = GetDependency(owner, field);
                if (dependency.Validation == null && (owner is Object || owner.GetType().IsSerializable))
                {
                    var member = FieldInfo.GetFieldFromHandle(fieldHandle, declaringType);
                    dependency.Validation = new SerializedFieldValidation<T>(member, value);
                    hasManagedValidation |= owner is not Object;
                }

                ReactiveAPI.Track(dependency);
            }

            return ReadProjected(owner, field, value);
        }

        [InitializeOnLoadMethod]
        private static void RegisterEditorCallbacks()
        {
            // OnValidate can run on the loading thread. Process edits on the editor's main thread.
            ObjectChangeEvents.changesPublished += OnObjectChanges;
        }

        private static void OnObjectChanges(ref ObjectChangeEventStream stream)
        {
            for (int index = 0; index < stream.length; index++)
            {
                int instanceId;
                switch (stream.GetEventType(index))
                {
                    case ObjectChangeKind.ChangeGameObjectOrComponentProperties:
                        stream.GetChangeGameObjectOrComponentPropertiesEvent(index, out var sceneChange);
                        instanceId = sceneChange.instanceId;
                        break;
                    case ObjectChangeKind.ChangeAssetObjectProperties:
                        stream.GetChangeAssetObjectPropertiesEvent(index, out var assetChange);
                        instanceId = assetChange.instanceId;
                        break;
                    default:
                        continue;
                }

                var owner = EditorUtility.InstanceIDToObject(instanceId);
                if (owner)
                    Validate(owner);
            }
        }

        private static void Validate(Object owner)
        {
            try
            {
                List<ReactiveDependency> changed = null;
                CollectChangedFields(owner, ref changed);
                if (hasManagedValidation || ReactiveCollection.EditorActive)
                {
                    var containers = GetSerializedContainers(owner.GetType());
                    if (containers.Length > 0)
                    {
                        var visited = new HashSet<object>(ManagedReferenceComparer.Instance);
                        foreach (var field in containers)
                            CollectManagedChanges(field.GetValue(owner), visited, ref changed);
                    }
                }

                if (changed == null)
                    return;

                // A single Inspector commit can change multiple inputs of the same computed value.
                ReactiveAPI.BeginComputedInvalidation();
                try
                {
                    foreach (var dependency in changed)
                        dependency.Trigger();
                }
                finally
                {
                    ReactiveAPI.EndComputedInvalidation();
                }
            }
            catch (Exception error)
            {
                Debug.LogException(error, owner);
            }
        }

        private static void CollectChangedFields(object owner, ref List<ReactiveDependency> changed)
        {
            if (!fields.TryGetValue(owner, out var dependencies))
                return;

            foreach (var dependency in dependencies.Values)
                if (dependency.Validation?.Read(owner, dependency, ref changed) is ReactiveDependency notification)
                    (changed ??= new List<ReactiveDependency>()).Add(notification);
        }

        private static void CollectManagedChanges(object owner, HashSet<object> visited,
            ref List<ReactiveDependency> changed)
        {
            // Unity objects have their own change events. Managed objects share the host's event.
            if (owner == null || owner is Object || !visited.Add(owner))
                return;

            if (owner is ReactiveCollection collection) collection.ValidateEditor();
            CollectChangedFields(owner, ref changed);
            if (owner is IList list)
            {
                foreach (var item in list)
                    CollectManagedChanges(item, visited, ref changed);
                return;
            }

            foreach (var field in GetSerializedContainers(owner.GetType()))
                CollectManagedChanges(field.GetValue(owner), visited, ref changed);
        }

        private static FieldInfo[] GetSerializedContainers(Type type)
        {
            if (serializedContainers.TryGetValue(type, out var cached))
                return cached;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public |
                                       BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var containers = new List<FieldInfo>();
            for (var current = type; current != null && current != typeof(Object); current = current.BaseType)
            {
                foreach (var field in current.GetFields(flags))
                {
                    if (field.IsInitOnly || field.IsNotSerialized)
                        continue;

                    if (field.IsDefined(typeof(SerializeReference), false) ||
                        ((field.IsPublic || field.IsDefined(typeof(SerializeField), false)) &&
                         CanContainManagedFields(field.FieldType)))
                        containers.Add(field);
                }
            }

            cached = containers.ToArray();
            serializedContainers.Add(type, cached);
            return cached;
        }

        private static bool CanContainManagedFields(Type type)
        {
            if (type.IsArray)
                type = type.GetElementType();
            else if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
                type = type.GetGenericArguments()[0];

            return type.IsSerializable && !type.IsPrimitive && !type.IsEnum && type != typeof(string) &&
                   !typeof(Object).IsAssignableFrom(type);
        }

        private sealed class ManagedReferenceComparer : IEqualityComparer<object>
        {
            internal static readonly ManagedReferenceComparer Instance = new();

            bool IEqualityComparer<object>.Equals(object x, object y) => ReferenceEquals(x, y);

            public int GetHashCode(object value) => RuntimeHelpers.GetHashCode(value);
        }
    }

    internal abstract class SerializedFieldValidation
    {
        internal abstract ReactiveDependency Read(object owner, ReactiveDependency fieldDependency, ref List<ReactiveDependency> notifications);
    }

    internal sealed class SerializedFieldValidation<T> : SerializedFieldValidation
    {
        private readonly FieldInfo field;
        private T lastValue;

        internal SerializedFieldValidation(FieldInfo field, T value)
        {
            this.field = field;
            lastValue = value;
        }

        internal override ReactiveDependency Read(object owner, ReactiveDependency fieldDependency, ref List<ReactiveDependency> notifications)
        {
            var value = (T)field.GetValue(owner);
            bool changed = !ReactiveEquality<T>.Same(lastValue, value);
            lastValue = value;
            if (changed) return fieldDependency;
            return null;
        }

        internal void Record(T value) => lastValue = value;
    }
}
#endif
