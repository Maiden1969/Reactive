using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Reactive.Runtime;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;
using UnityEngine;
using Object = UnityEngine.Object;

[assembly: InternalsVisibleTo("Reactive.List.Tests")]

namespace Reactive.Editor
{
    [CustomPropertyDrawer(typeof(ReactiveTypeSelectorAttribute))]
    internal sealed class ReactiveTypeSelectorDrawer : PropertyDrawer
    {
        private static readonly Dictionary<Type, Type[]> candidates = new();

        internal static Type[] Choices(Type baseType)
        {
            if (candidates.TryGetValue(baseType, out var cached)) return cached;
            // Closed generic bases can have concrete descendants in any user assembly.
            var root = baseType.IsGenericType ? baseType.GetGenericTypeDefinition() : baseType;
            return candidates[baseType] = TypeCache.GetTypesDerivedFrom(root).Concat(new[] { baseType })
                .Where(t => t.IsSerializable && t.IsClass && !t.IsAbstract && !t.IsGenericType && !t.ContainsGenericParameters &&
                    !typeof(Object).IsAssignableFrom(t) && !typeof(Delegate).IsAssignableFrom(t) &&
                    baseType.IsAssignableFrom(t) &&
                    t.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                        null, Type.EmptyTypes, null) != null)
                .OrderBy(t => t.FullName, StringComparer.Ordinal).ToArray();
        }

        internal static Type DeclaredType(SerializedProperty property, Type fallback)
        {
            string name = property.managedReferenceFieldTypename;
            int split = name.IndexOf(' ');
            if (split > 0)
            {
                var resolved = Type.GetType(name.Substring(split + 1).Replace('/', '+') + ", " + name.Substring(0, split));
                if (resolved != null) return resolved;
            }
            return fallback.IsGenericType && fallback.GetGenericTypeDefinition() == typeof(List<>)
                ? fallback.GetGenericArguments()[0] : fallback;
        }

        internal static void Assign(Object target, string path, Type type)
        {
            if (!target) return;
            using var serialized = new SerializedObject(target);
            using var property = serialized.FindProperty(path);
            if (property == null || property.propertyType != SerializedPropertyType.ManagedReference) return;
            property.managedReferenceValue = type == null ? null : Activator.CreateInstance(type, true);
            serialized.ApplyModifiedProperties();
            property.isExpanded = type != null;
        }

        private void ShowMenu(SerializedProperty property)
        {
            var target = property.serializedObject.targetObject;
            var path = property.propertyPath;
            var current = property.managedReferenceValue?.GetType();
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("None"), current == null, () => Assign(target, path, null));
            var types = Choices(DeclaredType(property, fieldInfo.FieldType));
            if (types.Length == 0) menu.AddDisabledItem(new GUIContent("No serializable subtypes"));
            foreach (var type in types)
            {
                var choice = type;
                menu.AddItem(new GUIContent(type.FullName.Replace('+', '.')), current == type, () =>
                {
                    if (choice != current) Assign(target, path, choice);
                });
            }
            menu.ShowAsContext();
        }

        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var root = new VisualElement();
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            var toggle = new Foldout { text = property.displayName, value = property.isExpanded };
            toggle.style.flexGrow = 1;
            var button = new Button { name = "reactive-type-selector" };
            button.style.minWidth = 110;
            button.SetEnabled(!property.serializedObject.isEditingMultipleObjects);
            var children = new VisualElement { style = { marginLeft = 15 } };
            row.Add(toggle);
            row.Add(button);
            root.Add(row);
            root.Add(children);

            var serialized = property.serializedObject;
            var path = property.propertyPath;
            long lastId = long.MinValue;
            void Refresh(SerializedProperty current)
            {
                if (current == null || current.propertyType != SerializedPropertyType.ManagedReference) return;
                lastId = current.managedReferenceId;
                var value = current.managedReferenceValue;
                button.text = value?.GetType().Name ?? "None";
                toggle.SetEnabled(value != null);
                toggle.SetValueWithoutNotify(current.isExpanded);
                children.Clear();
                foreach (var child in Children(current))
                {
                    var field = new PropertyField(child.Copy());
                    children.Add(field);
                    field.Bind(serialized);
                }
            }

            button.clicked += () =>
            {
                using var current = serialized.FindProperty(path);
                if (current != null) ShowMenu(current);
            };
            toggle.RegisterValueChangedCallback(evt =>
            {
                using var current = serialized.FindProperty(path);
                if (current == null) return;
                current.isExpanded = evt.newValue;
                Refresh(current);
            });
            root.TrackPropertyValue(property, current =>
            {
                if (current.managedReferenceId != lastId) Refresh(current);
            });
            Refresh(property);
            return root;
        }

        private static IEnumerable<SerializedProperty> Children(SerializedProperty property)
        {
            if (!property.isExpanded || property.managedReferenceValue == null) yield break;
            using var child = property.Copy();
            if (!child.NextVisible(true)) yield break;
            while (child.depth == property.depth + 1)
            {
                yield return child;
                if (!child.NextVisible(false)) break;
            }
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            float height = EditorGUIUtility.singleLineHeight;
            foreach (var child in Children(property))
                height += EditorGUIUtility.standardVerticalSpacing + EditorGUI.GetPropertyHeight(child, true);
            return height;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            using var scope = new EditorGUI.PropertyScope(position, label, property);
            position.height = EditorGUIUtility.singleLineHeight;
            var left = position;
            left.width = Mathf.Min(EditorGUIUtility.labelWidth, position.width * 0.55f);
            var value = property.managedReferenceValue;
            if (value != null)
                property.isExpanded = EditorGUI.Foldout(left, property.isExpanded, label, true);
            else EditorGUI.LabelField(left, label);
            var right = position;
            right.xMin = left.xMax;
            using (new EditorGUI.DisabledScope(property.serializedObject.isEditingMultipleObjects))
                if (EditorGUI.DropdownButton(right, new GUIContent(value?.GetType().Name ?? "None"), FocusType.Keyboard))
                    ShowMenu(property);
            using (new EditorGUI.IndentLevelScope())
            {
                foreach (var child in Children(property))
                {
                    position.y += position.height + EditorGUIUtility.standardVerticalSpacing;
                    position.height = EditorGUI.GetPropertyHeight(child, true);
                    EditorGUI.PropertyField(position, child, true);
                }
            }
        }
    }
}
