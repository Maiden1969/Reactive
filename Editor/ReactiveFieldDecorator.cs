using Reactive.Runtime;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Reactive.Editor
{
    [CustomPropertyDrawer(typeof(ReactiveAttribute))]
    internal sealed class ReactiveFieldDecorator : DecoratorDrawer
    {
        private static readonly Color VueGreen = new Color32(66, 184, 131, 255);
        private const string BadgeText = "Reactive";
        private const float BadgeHeight = 13;
        private static GUIStyle badgeStyle;

        public override float GetHeight() => BadgeHeight;

        public override void OnGUI(Rect position)
        {
            if (badgeStyle == null)
            {
                badgeStyle = new GUIStyle(EditorStyles.miniLabel);
                badgeStyle.normal.textColor = VueGreen;
            }
            EditorGUI.LabelField(EditorGUI.IndentedRect(position), BadgeText, badgeStyle);
        }

        public override VisualElement CreatePropertyGUI()
        {
            var badge = new Label(BadgeText) { pickingMode = PickingMode.Ignore };
            badge.style.color = VueGreen;
            badge.style.fontSize = 10;
            badge.style.height = BadgeHeight;
            badge.style.marginTop = 0;
            badge.style.marginBottom = 0;

            Label fieldLabel = null;
            StyleColor originalColor = default;
            badge.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                badge.schedule.Execute(() =>
                {
                    var propertyField = badge.GetFirstAncestorOfType<PropertyField>();
                    if (propertyField == null) return;

                    foreach (var child in propertyField.Children())
                    {
                        if (child.Contains(badge)) continue;
                        fieldLabel = FindFieldLabel(child);
                        if (fieldLabel == null) continue;
                        originalColor = fieldLabel.style.color;
                        fieldLabel.style.color = VueGreen;
                        badge.style.display = DisplayStyle.None;
                        break;
                    }
                });
            });
            badge.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                if (fieldLabel != null)
                    fieldLabel.style.color = originalColor;
                fieldLabel = null;
                badge.style.display = DisplayStyle.Flex;
            });

            return badge;
        }

        private static Label FindFieldLabel(VisualElement element)
        {
            if (element is PropertyField) return null;
            if (element is Label label &&
                (label.ClassListContains(BaseField<int>.labelUssClassName) ||
                 label.ClassListContains(Foldout.textUssClassName)))
                return label;

            foreach (var child in element.hierarchy.Children())
            {
                var fieldLabel = FindFieldLabel(child);
                if (fieldLabel != null) return fieldLabel;
            }
            return null;
        }
    }
}
