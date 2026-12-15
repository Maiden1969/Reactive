using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Reactive.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Reactive.Editor
{
    [CustomPropertyDrawer(typeof(SignalBase), true)]
    internal sealed class SignalDrawer : PropertyDrawer
    {
        private static readonly Color Blue = new Color32(65, 209, 255, 255);
        private static GUIStyle style;
        private static GUIStyle Style => style ??= new GUIStyle(EditorStyles.label)
        {
            normal = { textColor = Blue },
            wordWrap = true
        };

        private static readonly Dictionary<Type, string> aliases = new()
        {
            [typeof(bool)] = "bool", [typeof(string)] = "string", [typeof(object)] = "object",
            [typeof(float)] = "float", [typeof(double)] = "double", [typeof(decimal)] = "decimal",
            [typeof(int)] = "int", [typeof(uint)] = "uint", [typeof(char)] = "char",
            [typeof(byte)] = "byte", [typeof(sbyte)] = "sbyte", [typeof(short)] = "short",
            [typeof(ushort)] = "ushort", [typeof(long)] = "long", [typeof(ulong)] = "ulong"
        };

        private static string TypeName(Type type)
        {
            if (aliases.TryGetValue(type, out var name)) return name;
            if (type.IsArray) return TypeName(type.GetElementType()) + "[]";
            if (Nullable.GetUnderlyingType(type) is Type inner) return TypeName(inner) + "?";
            if (!type.IsGenericType) return type.Name;
            return type.Name.Split('`')[0] + "<" + string.Join(", ", type.GetGenericArguments().Select(TypeName)) + ">";
        }

        internal static string Signature(FieldInfo field)
        {
            var type = field.FieldType;
            var name = char.ToUpperInvariant(field.Name[0]) + field.Name.Substring(1);
            if (type == typeof(Signal)) return name + "()";
            var payload = type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Signal<>)
                ? type.GetGenericArguments()[0] : Nullable.GetUnderlyingType(type) ?? type;
            if (!payload.IsGenericType || !payload.FullName.StartsWith("System.ValueTuple`", StringComparison.Ordinal))
                return $"{name}({TypeName(payload)})";

            var names = field.GetCustomAttribute<TupleElementNamesAttribute>()?.TransformNames;
            var parameters = payload.GetGenericArguments().Select((argument, i) =>
                TypeName(argument) + (names != null && i < names.Count && names[i] != null ? " " + names[i] : ""));
            return name + "(" + string.Join(", ", parameters) + ")";
        }

        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var label = new Label(Signature(fieldInfo)) { name = "signal-label" };
            label.style.color = Blue;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.minHeight = EditorGUIUtility.singleLineHeight;
            return label;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label) =>
            EditorGUI.LabelField(position, Signature(fieldInfo), Style);

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
            EditorGUIUtility.singleLineHeight;
    }
}
