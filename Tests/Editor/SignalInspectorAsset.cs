using System.Collections;
using NUnit.Framework;
using Reactive.Runtime;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Reactive.Tests
{
    public sealed class SignalInspectorAsset : ScriptableObject
    {
        public Signal<(float rawDamage, float multiplier)> Hit = new();
        [Reactive] public int Hp;
        public ReactiveList<int> Items = new();
        [Reactive] public ReactiveDictionary<string, int> Map = new();
        public ReactiveHashSet<int> Tags = new();
        public Signal onDeath = new();
    }

    public sealed class SignalInspectorTests
    {
        private sealed class TestWindow : EditorWindow { }

        [UnityTest]
        public IEnumerator SerializedLabelsUseDistinctColors()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("The Inspector window requires a graphics device.");
            var model = ScriptableObject.CreateInstance<SignalInspectorAsset>();
            var window = ScriptableObject.CreateInstance<TestWindow>();
            using var serialized = new SerializedObject(model);
            try
            {
                window.ShowUtility();
                var hit = new PropertyField(serialized.FindProperty("Hit"));
                var death = new PropertyField(serialized.FindProperty("onDeath"));
                window.rootVisualElement.Add(death);
                var hp = new PropertyField(serialized.FindProperty("Hp"));
                window.rootVisualElement.Add(hit);
                window.rootVisualElement.Add(hp);
                var fields = new PropertyField[3];
                int index = 0;
                foreach (var name in new[] { "Items", "Map", "Tags" })
                {
                    var field = new PropertyField(serialized.FindProperty(name));
                    fields[index++] = field;
                    window.rootVisualElement.Add(field);
                }
                window.rootVisualElement.Bind(serialized);
                for (int i = 0; i < 10; i++)
                {
                    if (hit.Q<Label>("signal-label")?.style.color.value.a > 0 &&
                        hp.Q<IntegerField>()?.labelElement.style.color.value.a > 0) break;
                    yield return null;
                }
                for (int i = 0; i < 5; i++) yield return null;
                foreach (var field in fields)
                {
                    var label = field.Q<Label>(className: Foldout.textUssClassName);
                    Assert.IsNotNull(label, field.bindingPath);
                    Assert.AreEqual(new Color32(66, 184, 131, 255), (Color32)label.style.color.value, field.bindingPath);
                }
                Assert.AreEqual("Hit(float rawDamage, float multiplier)", hit.Q<Label>("signal-label").text);
                Assert.AreEqual("OnDeath()", death.Q<Label>("signal-label").text);
                Assert.AreEqual(new Color32(65, 209, 255, 255), (Color32)hit.Q<Label>("signal-label").style.color.value);
                Assert.AreEqual(new Color32(66, 184, 131, 255), (Color32)hp.Q<IntegerField>().labelElement.style.color.value);
            }
            finally
            {
                window.Close();
                Object.DestroyImmediate(model);
            }
        }
    }
}
