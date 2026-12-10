using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Reactive.Runtime;
using UnityEngine.TestTools;

namespace Reactive.Tests
{
    public sealed class KeyedCollectionTests
    {
        private sealed class Model
        {
            [Reactive] public HashSet<string> Tags = new(StringComparer.OrdinalIgnoreCase);
            [Reactive] public ISet<string> SharedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            [Reactive] public Dictionary<string, int> Scores = new(StringComparer.OrdinalIgnoreCase);
            [Reactive] public IDictionary<string, int> SharedScores = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        }

        [Test]
        public void SetTracksMembershipThroughConcreteAndInterfaceCalls()
        {
            var model = new Model();
            ISet<string> alias = model.Tags;
            ICollection<string> collection = model.SharedTags;
            var concrete = new List<bool>();
            var shared = new List<bool>();
            var first = ReactiveAPI.Watch(() => concrete.Add(model.Tags.Contains("vip")));
            var second = ReactiveAPI.Watch(() => shared.Add(model.SharedTags.Contains(null)));
            try
            {
                model.Tags.Add("unrelated");
                model.SharedTags.Add("unrelated");
                Assert.That(alias.Add("VIP"), Is.True);
                Assert.That(model.Tags.Add("vip"), Is.False);
                Assert.That(model.Tags.Remove("missing"), Is.False);

                collection.Add(null);
                collection.Add(null);
                Assert.That(collection.Remove("missing"), Is.False);
                Assert.That(model.Tags.Remove("ViP"), Is.True);
                collection.Clear();

                CollectionAssert.AreEqual(new[] { false, true, false }, concrete);
                CollectionAssert.AreEqual(new[] { false, true, false }, shared);
            }
            finally { first.Stop(); second.Stop(); }
        }

        [Test]
        public void SetBulkEditsNotifyOnlyChangedMembershipsAndCounts()
        {
            var model = new Model();
            model.Tags.Add("a");
            model.SharedTags.Add("a");
            var first = new List<bool>();
            var second = new List<bool>();
            int countReads = 0;
            int iterations = 0;
            var a = ReactiveAPI.Watch(() => first.Add(model.Tags.Contains("a")));
            var b = ReactiveAPI.Watch(() => second.Add(model.SharedTags.Contains("b")));
            var count = ReactiveAPI.Watch(() => { _ = model.Tags.Count; countReads++; });
            var contents = ReactiveAPI.Watch(() =>
            {
                foreach (var tag in model.Tags) _ = tag;
                iterations++;
            });
            try
            {
                model.Tags.SymmetricExceptWith(new[] { "A", "B" });
                model.Tags.IntersectWith(new[] { "b" });
                model.Tags.UnionWith(new[] { "c" });
                Assert.That(model.Tags.RemoveWhere(item => item == "c"), Is.EqualTo(1));
                model.SharedTags.UnionWith(new[] { "B" });
                model.SharedTags.ExceptWith(new[] { "b" });

                CollectionAssert.AreEqual(new[] { true, false }, first);
                CollectionAssert.AreEqual(new[] { false, true, false }, second);
                Assert.That(countReads, Is.EqualTo(3));
                Assert.That(iterations, Is.EqualTo(4));
            }
            finally { a.Stop(); b.Stop(); count.Stop(); contents.Stop(); }
        }

        [Test]
        public void DictionaryTracksMissingKeysAndSeparatesPresenceFromValue()
        {
            var model = new Model();
            var values = new List<(bool, int)>();
            var presence = new List<bool>();
            var first = ReactiveAPI.Watch(() =>
            {
                bool found = model.Scores.TryGetValue("alice", out int score);
                values.Add((found, score));
            });
            var second = ReactiveAPI.Watch(() => presence.Add(model.Scores.ContainsKey("ALICE")));
            try
            {
                model.Scores["Bob"] = 10;
                Assert.That(model.Scores.TryAdd("Alice", 0), Is.True);
                Assert.That(model.Scores.TryAdd("alice", 9), Is.False);
                model.Scores["ALICE"] = 5;
                model.Scores["alice"] = 5;
                Assert.Throws<ArgumentException>(() => model.Scores.Add("Alice", 7));
                Assert.That(model.Scores.Remove("alice", out int score), Is.True);
                Assert.That(score, Is.EqualTo(5));

                CollectionAssert.AreEqual(new[] { (false, 0), (true, 0), (true, 5), (false, 0) }, values);
                CollectionAssert.AreEqual(new[] { false, true, false }, presence);
            }
            finally { first.Stop(); second.Stop(); }
        }

        [Test]
        public void DictionaryAliasesTrackIndexCountAndSeparateKeyAndValueEnumeration()
        {
            var model = new Model();
            model.SharedScores.Add("Alice", 1);
            IDictionary<string, int> alias = model.SharedScores;
            ICollection<KeyValuePair<string, int>> entries = alias;
            IEnumerable<KeyValuePair<string, int>> enumerable = alias;
            var scores = new List<int>();
            int keyReads = 0, valueReads = 0, countReads = 0, entryReads = 0;
            var value = ReactiveAPI.Watch(() => model.SharedScores["alice"], (_, next) => scores.Add(next));
            var keys = ReactiveAPI.Watch(() =>
            {
                foreach (string key in alias.Keys) _ = key;
                keyReads++;
            });
            var values = ReactiveAPI.Watch(() =>
            {
                foreach (int item in alias.Values) _ = item;
                valueReads++;
            });
            var count = ReactiveAPI.Watch(() => { _ = alias.Count; countReads++; });
            var all = ReactiveAPI.Watch(() =>
            {
                foreach (var entry in enumerable) _ = entry;
                entryReads++;
            });
            try
            {
                alias["ALICE"] = 2;
                Assert.That(keyReads, Is.EqualTo(1));
                Assert.That(countReads, Is.EqualTo(1));
                Assert.That(valueReads, Is.EqualTo(2));
                Assert.That(entryReads, Is.EqualTo(2));

                entries.Add(new KeyValuePair<string, int>("Bob", 10));
                Assert.That(entries.Remove(new KeyValuePair<string, int>("BOB", 9)), Is.False);
                Assert.That(entries.Remove(new KeyValuePair<string, int>("BOB", 10)), Is.True);

                CollectionAssert.AreEqual(new[] { 2 }, scores);
                Assert.That(keyReads, Is.EqualTo(3));
                Assert.That(countReads, Is.EqualTo(3));
                Assert.That(valueReads, Is.EqualTo(4));
                Assert.That(entryReads, Is.EqualTo(4));
            }
            finally { value.Stop(); keys.Stop(); values.Stop(); count.Stop(); all.Stop(); }
        }

        [Test]
        public void ClearingAndReplacingCollectionsRefreshOnlyRelevantSubscriptions()
        {
            var model = new Model();
            model.Scores.Add("Alice", 3);
            model.SharedScores.Add("Alice", 3);
            var old = model.Scores;
            var values = new List<bool>();
            int absentReads = 0, interfaceReads = 0;
            var value = ReactiveAPI.Watch(() => values.Add(model.Scores.ContainsKey("Alice")));
            var absent = ReactiveAPI.Watch(() => { _ = model.Scores.TryGetValue("Bob", out _); absentReads++; });
            var fromInterface = ReactiveAPI.Watch(() => { _ = model.SharedScores.ContainsKey("Alice"); interfaceReads++; });
            try
            {
                model.Scores.Clear();
                model.Scores.Clear();
                Assert.That(absentReads, Is.EqualTo(1));

                model.Scores = new Dictionary<string, int> { ["Alice"] = 4 };
                old.Add("Alice", 10);
                model.Scores.Remove("Alice");
                ((ICollection<KeyValuePair<string, int>>)model.SharedScores).Clear();
                CollectionAssert.AreEqual(new[] { true, false, true, false }, values);
                Assert.That(interfaceReads, Is.EqualTo(2));
            }
            finally { value.Stop(); absent.Stop(); fromInterface.Stop(); }
        }

        [Test]
        public void WatchSetReportsContentChangesAndFollowsTheCurrentCollection()
        {
            var model = new Model();
            var original = model.SharedTags;
            var reported = new List<ISet<string>>();
            var stop = ReactiveAPI.WatchSet(() => model.SharedTags, reported.Add, runImmediately: true);
            try
            {
                original.Add("VIP");
                original.Add("vip");
                original.Remove("absent");
                original.SymmetricExceptWith(new[] { "vip", "new" });

                model.SharedTags = null;
                original.Add("old");
                model.SharedTags = new HashSet<string>();
                model.SharedTags.Add("active");

                CollectionAssert.AreEqual(
                    new[] { original, original, original, null, model.SharedTags, model.SharedTags }, reported);
            }
            finally { stop.Stop(); }

            model.SharedTags.Clear();
            Assert.That(reported.Count, Is.EqualTo(6));
        }

        [Test]
        public void WatchDictionaryWithNoArgumentsReportsValueChanges()
        {
            var model = new Model();
            int calls = 0;
            var stop = ReactiveAPI.WatchDictionary(() => model.Scores, () =>
            {
                _ = model.Tags.Count;
                calls++;
            });
            try
            {
                Assert.That(calls, Is.Zero);
                model.Scores.Add("Alice", 1);
                model.Scores["ALICE"] = 2;
                model.Scores["alice"] = 2;
                model.Tags.Add("unrelated");
                Assert.That(model.Scores.Remove("absent"), Is.False);
                model.Scores.Clear();
                model.Scores.Clear();
                Assert.That(calls, Is.EqualTo(3));
            }
            finally { stop.Stop(); }
        }

        [UnityTest]
        public IEnumerator WatchDictionaryBatchesWritesAndDeliversTheCurrentValue()
        {
            var model = new Model();
            var values = new List<int>();
            var stop = ReactiveAPI.WatchDictionary(() => model.SharedScores,
                dictionary => values.Add(dictionary["Alice"]), batched: true);
            try
            {
                model.SharedScores.Add("Alice", 1);
                model.SharedScores["Alice"] = 2;
                Assert.That(values, Is.Empty);
                for (int i = 0; i < 5 && values.Count == 0; i++) yield return null;
                CollectionAssert.AreEqual(new[] { 2 }, values);

                model.SharedScores["Alice"] = 3;
                stop.Stop();
                yield return null;
                CollectionAssert.AreEqual(new[] { 2 }, values);
            }
            finally { stop.Stop(); }
        }
    }
}
