using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using Reactive.Editor;
using Reactive.Runtime;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;
using UnityEngine;
using UnityEngine.TestTools;

namespace Reactive.Tests
{
    [Serializable] public abstract class TestBuff<T> where T : MonoBehaviour { public int value; }
    [Serializable] public sealed class Ice : TestBuff<MonoBehaviour> { public int duration; }
    [Serializable] public sealed class Fire : TestBuff<MonoBehaviour> { }
    [Serializable] public abstract class InvalidBuff : TestBuff<MonoBehaviour> { }
    [Serializable] public sealed class Manager<T> where T : MonoBehaviour
    {
        public ReactiveReferenceList<TestBuff<T>> buffs = new();
    }

    public sealed class ReferenceCollectionAsset : ScriptableObject
    {
        public Manager<MonoBehaviour> manager = new();
        public ReactiveReferenceHashSet<TestBuff<MonoBehaviour>> tags = new();
        public ReactiveReferenceDictionary<string, TestBuff<MonoBehaviour>> map = new();
        [SerializeReference] public ReactiveList<int> legacy;
    }

    public sealed class ReferenceCollectionTests
    {
        private ReferenceCollectionAsset asset;
        private string path;
        [SetUp]
        public void Setup()
        {
            asset = ScriptableObject.CreateInstance<ReferenceCollectionAsset>();
            path = $"Assets/ReferenceTest-{Guid.NewGuid():N}.asset";
            AssetDatabase.CreateAsset(asset, path);
        }

        [TearDown]
        public void Clean() => AssetDatabase.DeleteAsset(path);

        [Test]
        public void ReloadPreservesDerivedDataAndSharedIdentity()
        {
            var buff = new Ice { duration = 7 };
            asset.manager.buffs.Add(buff);
            asset.manager.buffs.Add(null);
            asset.tags.Add(buff);
            asset.map.Add("ice", buff);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            Resources.UnloadAsset(asset);
            asset = AssetDatabase.LoadAssetAtPath<ReferenceCollectionAsset>(path);
            var item = (Ice)asset.manager.buffs[0];
            Assert.AreEqual(7, item.duration);
            Assert.AreSame(item, asset.map["ice"]);
            Assert.IsTrue(asset.tags.Contains(item));
            Assert.IsNull(asset.manager.buffs[1]);
        }

        [Test]
        public void NullStorageHasSafeFallback()
        {
            using var so = new SerializedObject(asset);
            var p = so.FindProperty("legacy");
            var drawer = new ReactiveCollectionDrawer();
            Assert.Greater(drawer.GetPropertyHeight(p, GUIContent.none), 0);
            Assert.IsInstanceOf<UnityEngine.UIElements.HelpBox>(drawer.CreatePropertyGUI(p));
        }

        private sealed class TestWindow : EditorWindow { }

        [UnityTest]
        public IEnumerator InspectorBindsSelectorInsideCollection()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("The Inspector window requires a graphics device.");
            asset.manager.buffs.Add(new Ice { duration = 7 });
            using var so = new SerializedObject(asset);
            var window = ScriptableObject.CreateInstance<TestWindow>();
            try
            {
                window.ShowUtility();
                var list = so.FindProperty("manager.buffs");
                list.FindPropertyRelative("items").isExpanded = true;
                var field = new PropertyField(list);
                window.rootVisualElement.Add(field);
                field.Bind(so);
                for (int i = 0; i < 30 && field.Q<Button>("reactive-type-selector") == null; i++) yield return null;
                var selector = field.Q<Button>("reactive-type-selector");
                Assert.IsNotNull(selector);
                Assert.AreEqual("Ice", selector.text);
            }
            finally { window.Close(); }
        }

        [UnityTest]
        public IEnumerator SelectReplaceUndoAndClear()
        {
            var list = asset.manager.buffs;
            list.Add(null);
            int changes = 0;
            var listener = ReactiveAPI.Watch(list.changed, _ => changes++);
            using var so = new SerializedObject(asset);
            var element = so.FindProperty("manager.buffs.items").GetArrayElementAtIndex(0);
            Assert.AreEqual(SerializedPropertyType.ManagedReference, element.propertyType);
            var type = ReactiveTypeSelectorDrawer.DeclaredType(element, typeof(TestBuff<MonoBehaviour>));
            Assert.AreEqual(typeof(TestBuff<MonoBehaviour>), type);
            CollectionAssert.AreEquivalent(new[] { typeof(Ice), typeof(Fire) }, ReactiveTypeSelectorDrawer.Choices(type));
            var field = element.propertyPath;
            Undo.IncrementCurrentGroup();
            ReactiveTypeSelectorDrawer.Assign(asset, field, typeof(Ice));
            Undo.FlushUndoRecordObjects();
            for (int i = 0; i < 10 && changes < 1; i++) yield return null;
            Assert.IsInstanceOf<Ice>(list[0]);
            Assert.AreEqual(1, changes);
            Undo.IncrementCurrentGroup();
            ReactiveTypeSelectorDrawer.Assign(asset, field, typeof(Fire));
            Undo.FlushUndoRecordObjects();
            for (int i = 0; i < 10 && changes < 2; i++) yield return null;
            Assert.IsInstanceOf<Fire>(list[0]);
            Assert.AreEqual(2, changes);
            Undo.PerformUndo();
            Assert.IsInstanceOf<Ice>(list[0]);
            ReactiveTypeSelectorDrawer.Assign(asset, field, null);
            Assert.IsNull(list[0]);
            listener.Stop();
        }
    }
}
