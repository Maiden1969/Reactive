using System;
using System.Collections;
using NUnit.Framework;
using Reactive.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Reactive.Tests
{
    public sealed class SerializedCollectionWatchAsset : ScriptableObject
    {
        [Reactive] public SerializedDictionary<string, int> Scores = new();
        [Reactive] public SerializedHashSet<string> Tags = new();
    }

    public sealed class SerializedCollectionInspectorTests
    {
        [UnityTest]
        public IEnumerator InspectorUpdatesOnlyTheAffectedWatchers()
        {
            var model = ScriptableObject.CreateInstance<SerializedCollectionWatchAsset>();
            string path = $"Assets/ReactiveSerializedCollections-{Guid.NewGuid():N}.asset";
            AssetDatabase.CreateAsset(model, path);
            var events = (dictionary: 0, set: 0, value: 0, key: 0, member: 0, unrelated: 0);
            var dictionary = ReactiveAPI.WatchDictionary(() => model.Scores, () => events.dictionary++);
            var set = ReactiveAPI.WatchSet(() => model.Tags, () => events.set++);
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
                entries.GetArrayElementAtIndex(0).FindPropertyRelative("value").intValue = 2;
                items.GetArrayElementAtIndex(0).stringValue = "y";
                Assert.That(editor.ApplyModifiedProperties(), Is.True);
                Undo.FlushUndoRecordObjects();
                for (int i = 0; i < 10 && (events.dictionary < 2 || events.set < 2); i++) yield return null;
                Assert.That(events, Is.EqualTo((2, 2, 3, 2, 3, 1)));

                // Script changes already notify. A later Editor change event must not replay them.
                model.Scores["a"] = 3;
                model.Tags.Add("x");
                EditorUtility.SetDirty(model);
                AssetDatabase.SaveAssetIfDirty(model);
                for (int i = 0; i < 3; i++) yield return null;
                Assert.That(events, Is.EqualTo((3, 3, 4, 2, 4, 1)));
            }
            finally
            {
                dictionary.Stop(); set.Stop(); value.Stop(); key.Stop(); member.Stop(); unrelated.Stop();
                AssetDatabase.DeleteAsset(path);
            }
        }
    }
}
