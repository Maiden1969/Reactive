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
        private const string Missing = "Collection storage unavailable. Use [SerializeField] and a ReactiveReference collection for polymorphic elements.";

        private static SerializedProperty Storage(SerializedProperty property)
        {
            if (property.propertyType == SerializedPropertyType.ManagedReference && property.managedReferenceValue == null)
                return null;
            return property.FindPropertyRelative("items") ?? property.FindPropertyRelative("entries");
        }

        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var storage = Storage(property);
            if (storage == null) return new HelpBox(Missing, HelpBoxMessageType.Warning);
            var field = new PropertyField(storage, property.displayName);
            field.RegisterCallback<AttachToPanelEvent>(_ => field.schedule.Execute(() =>
            {
                var label = field.Q<Label>(className: Foldout.textUssClassName);
                if (label != null) label.style.color = Green;
            }));
            return field;
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
            Storage(property) is SerializedProperty storage
                ? EditorGUI.GetPropertyHeight(storage, label, true)
                : EditorGUIUtility.singleLineHeight * 3;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var storage = Storage(property);
            if (storage == null)
            {
                EditorGUI.HelpBox(position, Missing, MessageType.Warning);
                return;
            }
            var prior = GUI.contentColor;
            try
            {
                GUI.contentColor = Green;
                EditorGUI.PropertyField(position, storage, label, true);
            }
            finally { GUI.contentColor = prior; }
        }
    }
}
