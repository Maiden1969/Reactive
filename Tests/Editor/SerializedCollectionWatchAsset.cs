using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Reactive.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Reactive.Tests
{
    public sealed class SerializedCollectionWatchAsset : ScriptableObject
    {
        [Reactive] public ReactiveDictionary<string, int> Scores = new();
        public ReactiveList<int> Numbers = new();
        public ReactiveHashSet<string> Tags = new();
    }

    public sealed class SerializedCollectionInspectorTests
    {
        [UnityTest]
        public IEnumerator InspectorUpdatesOnlyTheAffectedWatchers()
        {
            var model = ScriptableObject.CreateInstance<SerializedCollectionWatchAsset>();
            string path = $"Assets/ReactiveSerializedCollections-{Guid.NewGuid():N}.asset";
            AssetDatabase.CreateAsset(model, path);
            var operations = new List<string>();
            var tags = ReactiveAPI.Watch(() => model.Tags, () =>
            {
                if (model.Tags.Added(out var item)) operations.Add("+" + item);
                if (model.Tags.Removed(out var old)) operations.Add("-" + old);
            });
            var changes = new List<int>();
            var numbers = ReactiveAPI.Watch(() => model.Numbers, () =>
            {
                if (model.Numbers.Added(out var entry)) changes.Add(entry.value);
                if (model.Numbers.Changed(out var change)) changes.Add(change.newValue);
                if (model.Numbers.Cleared(out var previous)) changes.Add(-previous[0]);
            });
            var events = (dictionary: 0, set: 0, value: 0, key: 0, member: 0, unrelated: 0);
            var dictionary = ReactiveAPI.Watch(() => model.Scores, () => events.dictionary++);
            var set = ReactiveAPI.Watch(() => model.Tags, () => events.set++);
            var value = ReactiveAPI.Watch(() => { model.Scores.TryGetValue("a", out _); events.value++; });
            var key = ReactiveAPI.Watch(() => { _ = model.Scores.ContainsKey("a"); events.key++; });
            var member = ReactiveAPI.Watch(() => { _ = model.Tags.Contains("x"); events.member++; });
            var unrelated = ReactiveAPI.Watch(() =>
            {
                _ = model.Scores.ContainsKey("other");
                _ = model.Tags.Contains("other");
                events.unrelated++;
            });

            try
            {
                using var editor = new SerializedObject(model);
                var entries = editor.FindProperty("Scores.entries");
                var items = editor.FindProperty("Tags.items");
                var list = editor.FindProperty("Numbers.items");
                list.arraySize = 1;
                list.GetArrayElementAtIndex(0).intValue = 7;
                entries.arraySize = 1;
                entries.GetArrayElementAtIndex(0).FindPropertyRelative("key").stringValue = "a";
                entries.GetArrayElementAtIndex(0).FindPropertyRelative("value").intValue = 1;
                items.arraySize = 1;
                items.GetArrayElementAtIndex(0).stringValue = "x";
                Assert.That(editor.ApplyModifiedProperties(), Is.True);
                Undo.FlushUndoRecordObjects();
                for (int i = 0; i < 10 && (events.dictionary == 0 || events.set == 0); i++) yield return null;
                Assert.That(events, Is.EqualTo((1, 1, 2, 2, 2, 1)));

                editor.Update();
                list.GetArrayElementAtIndex(0).intValue = 8;
                entries.GetArrayElementAtIndex(0).FindPropertyRelative("value").intValue = 2;
                items.GetArrayElementAtIndex(0).stringValue = "y";
                Assert.That(editor.ApplyModifiedProperties(), Is.True);
                Undo.FlushUndoRecordObjects();
                for (int i = 0; i < 10 && (events.dictionary < 2 || events.set < 2); i++) yield return null;
                Assert.That(events, Is.EqualTo((2, 3, 3, 2, 3, 1)));
                CollectionAssert.AreEqual(new[] { "+x", "-x", "+y" }, operations);
                editor.Update();
                list.arraySize = 0;
                Assert.IsTrue(editor.ApplyModifiedProperties());
                Undo.FlushUndoRecordObjects();
                for (int i = 0; i < 10 && changes.Count < 3; i++) yield return null;
                CollectionAssert.AreEqual(new[] { 7, 8, -8 }, changes);

                // Script changes already notify. A later Editor change event must not replay them.
                model.Scores["a"] = 3;
                model.Tags.Add("x");
                EditorUtility.SetDirty(model);
                AssetDatabase.SaveAssetIfDirty(model);
                for (int i = 0; i < 3; i++) yield return null;
                Assert.That(events, Is.EqualTo((3, 4, 4, 2, 4, 1)));
            }
            finally
            {
                numbers.Stop(); tags.Stop();
                dictionary.Stop(); set.Stop(); value.Stop(); key.Stop(); member.Stop(); unrelated.Stop();
                AssetDatabase.DeleteAsset(path);
            }
        }
    }
}
