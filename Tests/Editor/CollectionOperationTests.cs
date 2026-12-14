using System;
using System.Collections.Generic;
using NUnit.Framework;
using Reactive.Runtime;
using UnityEngine;
using static Reactive.Runtime.ReactiveAPI;

namespace Reactive.Tests
{
    public sealed class CollectionOperationTests
    {
        private class Model
        {
            [Reactive] public ReactiveList<int> Items = new();
            [Reactive] public List<int> Plain = new();
        }

        [Test]
        public void WholeListSeesEachOperationAndPreviousSnapshots()
        {
            var list = new ReactiveList<int>();
            IReadOnlyReactiveList<int> view = list;
            var log = new List<string>();
            IReadOnlyList<int> snapshot = null;
            var stop = Watch(() => view, () =>
            {
                if (view.Added(out int index, out int item)) log.Add($"+{index}:{item}");
                if (view.Changed(out var change)) log.Add($"={change.index}:{change.oldValue}>{change.newValue}");
                if (view.Removed(out var removal)) log.Add($"-{removal.index}:{removal.value}");
                if (view.Moved(out var move)) log.Add($"m{move.oldIndex}>{move.newIndex}");
                if (view.Reordered(out var old)) log.Add("r" + string.Join("", old));
                if (view.Cleared(out var previous)) { log.Add("c"); snapshot = previous; }
            });
            list.AddRange(new[] { 1, 2, 3 });
            list[1] = 4;
            list[1] = 4;
            list.Move(0, 2);
            list.Sort();
            list.Sort();
            list.Reverse();
            list.RemoveAt(0);
            list.Clear();
            list.Clear();
            stop.Stop();
            list.Add(8);
            CollectionAssert.AreEqual(new[] { "+0:1", "+1:2", "+2:3", "=1:2>4", "m0>2", "r431", "r134", "-0:4", "c" }, log);
            CollectionAssert.AreEqual(new[] { 3, 1 }, snapshot);
        }

        [Test]
        public void CountIndexSignalAndComputedRunOncePerInsertion()
        {
            var list = new ReactiveList<int>();
            var size = new ComputedVar<int>(() => list.Count);
            var events = new List<(int, int, int)>();
            int calls = 0;
            var stop = Watch(() =>
            {
                calls++;
                int count = list.Count;
                int first = list.GetOrDefault(0);
                if (list.Added(out var data)) events.Add((count, first, data.value));
                Assert.AreEqual(count, size.Value);
            });
            list.AddRange(new[] { 1, 2 });
            list.Insert(0, 3);
            Assert.AreEqual(4, calls);
            CollectionAssert.AreEqual(new[] { (1,1,1), (2,1,2), (3,3,3) }, events);
            stop.Stop();
        }

        [Test]
        public void ReentrantWritesPreserveEachPayload()
        {
            var list = new ReactiveList<int>();
            var seen = new List<int>();
            var a = Watch(list.added, data => { if (data.value == 1) list.Add(2); });
            var b = Watch(list.added, data => seen.Add(data.value));
            list.Add(1);
            CollectionAssert.AreEqual(new[] { 2, 1 }, seen);
            a.Stop(); b.Stop();
        }

        [Test]
        public void FieldReplacementDetachesContentAndDoesNotSynthesizeOperations()
        {
            var m = new Model();
            var old = m.Items;
            int calls = 0, adds = 0, plain = 0;
            var a = Watch(() => m.Items, () => { calls++; if (m.Items.added) adds++; });
            var b = Watch(() => m.Plain, () => plain++);
            old.Add(1);
            m.Items = new ReactiveList<int> { 2 };
            old.Add(3);
            m.Items.Add(4);
            m.Plain.Add(1);
            m.Plain = new List<int>();
            Assert.AreEqual((3,2,1), (calls,adds,plain));
            a.Stop(); b.Stop();
        }

        [Test]
        public void DictionaryAndSetSignalsCarryActualChanges()
        {
            var map = new ReactiveDictionary<string,int>();
            var set = new ReactiveHashSet<string>(StringComparer.OrdinalIgnoreCase);
            var log = new List<string>();
            var a = Watch(() => map, () =>
            {
                if (map.Added(out var add)) log.Add(add.key + add.value);
                if (map.Changed(out var key, out var old, out var next)) log.Add(key + old + next);
                if (map.Removed(out var remove)) log.Add("-" + remove.value);
                if (map.Cleared(out var all)) log.Add("c" + all["b"]);
            });
            var b = Watch(set.removed, value => log.Add(value));
            var c = Watch(set.cleared, previous => log.Add("s" + previous.Count));
            map["a"] = 1;
            map["a"] = 2;
            map["a"] = 2;
            map.Remove("a");
            map.Add("b", 3);
            map.Clear();
            set.UnionWith(new[] { "X", "x", "Y" });
            set.Remove("x");
            set.Clear();
            CollectionAssert.AreEqual(new[] { "a1", "a12", "-2", "b3", "c3", "X", "s1" }, log);
            a.Stop(); b.Stop(); c.Stop();
        }

        [Test]
        public void MissingIndexBecomesAvailableAndTracksRemoval()
        {
            var list = new ReactiveList<int>();
            int reads = 0;
            var stop = Watch(() => { reads++; _ = list.GetOrDefault(2, -1); });
            list.AddRange(new[] { 1, 2, 3, 4 });
            list.RemoveRange(2, 2);
            Assert.AreEqual(4, reads);
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = list[2]);
            stop.Stop();
        }

        [Test]
        public void SignalViewsExposeNoEmitAndTypedSubscribersCanStop()
        {
            var list = new ReactiveList<int>();
            IReadOnlyReactiveList<int> view = list;
            Assert.IsNull(view.added.GetType().GetMethod("Emit"));
            var log = new List<int>();
            var stop = Watch(view.added, data => log.Add(data.value));
            list.Add(1);
            stop.Stop();
            list.Add(2);
            CollectionAssert.AreEqual(new[] { 1 }, log);
        }

        [Test]
        public void NestedCallbacksKeepSignalsLocalAndRecoverFromExceptions()
        {
            var list = new ReactiveList<int>();
            var stop = Watch(list.added, entry => throw new InvalidOperationException());
            Assert.Throws<InvalidOperationException>(() => list.Add(2));
            Assert.IsFalse(list.added.IsEmitting);
            stop.Stop();
            int calls = 0;
            var listener = Watch(() => list, () => calls++);
            list.Add(3);
            Assert.AreEqual(1, calls);
            listener.Stop();
        }

        [Test]
        public void RandomizedListAgreesWithNativeAndIndexNotifications()
        {
            var list = new ReactiveList<int>();
            var oracle = new List<int>();
            var random = new System.Random(3482);
            int reads = 0, expectedReads = 1;
            var stop = Watch(() => { reads++; _ = list.GetOrDefault(3, -1); });
            for (int step = 0; step < 500; ++step)
            {
                int old = oracle.Count > 3 ? oracle[3] : -1;
                int index = random.Next(oracle.Count);
                int item = random.Next(5);
                switch (oracle.Count == 0 ? 0 : random.Next(7))
                {
                    case 0: list.Add(item); oracle.Add(item); break;
                    case 1: list.Insert(index, item); oracle.Insert(index, item); break;
                    case 2: list.RemoveAt(index); oracle.RemoveAt(index); break;
                    case 3: list[index] = item; oracle[index] = item; break;
                    case 4: list.Sort(); oracle.Sort(); break;
                    case 5: list.Reverse(); oracle.Reverse(); break;
                    case 6:
                        int target = random.Next(oracle.Count);
                        list.Move(index, target);
                        var moved = oracle[index];
                        oracle.RemoveAt(index);
                        oracle.Insert(target, moved);
                        break;
                }
                if (old != (oracle.Count > 3 ? oracle[3] : -1)) expectedReads++;
                Assert.AreEqual(expectedReads, reads, "step " + step);
                CollectionAssert.AreEqual(oracle, list);
            }
            stop.Stop();
        }

        [Test]
        public void SerializableCollectionsRoundTrip()
        {
            var map = new ReactiveDictionary<int,string> { [1] = "one" };
            var set = new ReactiveHashSet<int> { 2, 3 };
            var list = new ReactiveList<int> { 4, 5 };
            Assert.AreEqual("one", JsonUtility.FromJson<ReactiveDictionary<int,string>>(JsonUtility.ToJson(map))[1]);
            CollectionAssert.AreEquivalent(set, JsonUtility.FromJson<ReactiveHashSet<int>>(JsonUtility.ToJson(set)));
            CollectionAssert.AreEqual(list, JsonUtility.FromJson<ReactiveList<int>>(JsonUtility.ToJson(list)));
        }
    }
}
