using Reactive.Runtime;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Reactive.Editor
{
    [CustomPropertyDrawer(typeof(ReactiveCollection), true)]
    internal sealed class ReactiveCollectionDrawer : PropertyDrawer
    {
        private static readonly Color Green = new Color32(66, 184, 131, 255);
        private static SerializedProperty Storage(SerializedProperty property) =>
            property.FindPropertyRelative("items") ?? property.FindPropertyRelative("entries");

        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var field = new PropertyField(Storage(property), property.displayName);
            field.RegisterCallback<AttachToPanelEvent>(_ => field.schedule.Execute(() =>
            {
                var label = field.Q<Label>(className: Foldout.textUssClassName);
                if (label != null) label.style.color = Green;
            }));
            return field;
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
            EditorGUI.GetPropertyHeight(Storage(property), label, true);

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var prior = GUI.contentColor;
            try
            {
                GUI.contentColor = Green;
                EditorGUI.PropertyField(position, Storage(property), label, true);
            }
            finally { GUI.contentColor = prior; }
        }
    }
}
