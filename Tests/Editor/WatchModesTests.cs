using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Reactive.Runtime.Tests
{
    public sealed class WatchModesTests
    {
        public delegate void BecomeFirstEvent();

        private sealed class Model
        {
            [Reactive] public int A;
            [Reactive] public int B;
            [Reactive] public int C;
            [Reactive] public int D;
            [Reactive] public int E;
            [Reactive] public int F;
            [Reactive] public int G;
            [Reactive] public int H;
            [Reactive] public bool SelectA = true;
            [Reactive] public ReactiveList<int> Items = new() { 1, 2 };
            [Reactive] public event Action Changed;
            public event BecomeFirstEvent OnBecomeFirst;

            public StopFunc WatchForFirstPlace() => ReactiveAPI.Watch(() => A == 1, () => OnBecomeFirst?.Invoke());

            [Computed(nameof(ComputeSum))] public int Sum;
            private int ComputeSum() => A + B;
            [Computed(nameof(ComputeDoubled))] public int Doubled;
            private int ComputeDoubled() => Sum * 2;
            public int ListenerCount => Changed?.GetInvocationList().Length ?? 0;

            public int SyncCalls;
            public List<int> BeforeValues = new();
            public void Start() { }
            public void Stop() { }

            [Watch, From(nameof(Start)), Until(nameof(Stop))]
            private void CountSync() { _ = A; SyncCalls++; }

            [Watch(BeforeChange = true), From(nameof(Start)), Until(nameof(Stop))]
            private void CountBefore() => BeforeValues.Add(A);
        }

        [Test]
        public void LambdaCanInvokeACustomEventWithAllSubscribersInOrder()
        {
            var model = new Model();
            var calls = new List<string>();
            model.OnBecomeFirst += () => calls.Add("first");
            model.OnBecomeFirst += () => calls.Add("second");

            var stop = model.WatchForFirstPlace();
            try
            {
                model.A = 2;
                Assert.That(calls, Is.Empty);
                model.A = 1;
                CollectionAssert.AreEqual(new[] { "first", "second" }, calls);
            }
            finally { stop.Stop(); }

            model.A = 3;
            Assert.That(calls.Count, Is.EqualTo(2));
        }

        [Test]
        public void ReactiveDelegatesWorkForSelectorsAndCallbacks()
        {
            var model = new Model { A = 3 };
            var changes = new List<(int, int)>();
            var upcoming = new List<int>();
            WatchGetter<int> read = () => model.A;
            WatchHandler<int, int> record = (oldValue, newValue) => changes.Add((oldValue, newValue));
            WatchHandler<int> recordUpcoming = upcoming.Add;
            var after = ReactiveAPI.Watch(read, record);
            var before = ReactiveAPI.Watch(() => model.A, recordUpcoming, beforeChange: true);
            var listCalls = 0;
            WatchHandler onListChanged = () => listCalls++;
            var list = ReactiveAPI.Watch(() => model.Items, onListChanged);
            try
            {
                model.A = 5;
                model.Items.Add(3);
                CollectionAssert.AreEqual(new[] { (3, 5) }, changes);
                CollectionAssert.AreEqual(new[] { 5 }, upcoming);
                Assert.That(listCalls, Is.EqualTo(1));
            }
            finally { list.Stop(); before.Stop(); after.Stop(); }
        }

        [Test]
        public void DefaultWatchRunsAfterWriteAndBeforeWatchSeesOldStorage()
        {
            var model = new Model();
            var calls = new List<(string, int, int, int)>();
            var after = ReactiveAPI.Watch(() => model.A, (oldValue, next) =>
                calls.Add(("after", oldValue, next, model.A)));
            var before = ReactiveAPI.Watch(() => model.A, (oldValue, next) =>
                calls.Add(("before", oldValue, next, model.A)), beforeChange: true);
            try
            {
                model.A = 3;
                model.A = 3;
                model.A = 0;
                CollectionAssert.AreEqual(new[] {
                    ("before", 0, 3, 0), ("after", 0, 3, 3),
                    ("before", 3, 0, 3), ("after", 3, 0, 0)
                }, calls);
            }
            finally { before.Stop(); after.Stop(); }
        }

        [Test]
        public void SingleArgumentWatchReceivesValueAcrossTheWrite()
        {
            var model = new Model { A = 3 };
            var beforeValues = new List<(int, int)>();
            var afterValues = new List<(int, int)>();
            var before = ReactiveAPI.Watch(() => model.A, value => beforeValues.Add((value, model.A)),
                beforeChange: true, runImmediately: true);
            var after = ReactiveAPI.Watch(() => model.A, value => afterValues.Add((value, model.A)));
            try
            {
                model.A = 5;
                model.A = 8;
                CollectionAssert.AreEqual(new[] { (3, 3), (5, 3), (8, 5) }, beforeValues);
                CollectionAssert.AreEqual(new[] { (3, 5), (5, 8) }, afterValues);
            }
            finally { before.Stop(); after.Stop(); }
        }

        [Test]
        public void BeforeSelectorUsesProspectiveDependenciesAndFiltersUnchangedResults()
        {
            var model = new Model();
            var calls = new List<(int, int, int)>();
            var stop = ReactiveAPI.Watch(() => (model.SelectA ? model.A : model.B) % 2, (oldValue, next) =>
                calls.Add((oldValue, next, model.SelectA ? model.A : model.B)), beforeChange: true);
            try
            {
                model.A = 2;
                model.SelectA = false;
                model.A = 3;
                model.B = 1;
                CollectionAssert.AreEqual(new[] { (0, 1, 0) }, calls);
            }
            finally { stop.Stop(); }
        }

        [Test]
        public void BeforeComputedAndTupleDoesNotChangeLiveComputedCache()
        {
            var model = new Model();
            Assert.That(model.Doubled, Is.Zero);
            var calls = new List<(int, int, int)>();
            var stop = ReactiveAPI.Watch<int, int>(() => (model.Doubled, model.B), (oldValue, next) =>
                calls.Add((oldValue.Item1, next.Item1, model.Doubled)), beforeChange: true);
            try
            {
                model.B = 2;
                Assert.That(model.Doubled, Is.EqualTo(4));
                CollectionAssert.AreEqual(new[] { (0, 4, 0) }, calls);
            }
            finally { stop.Stop(); }
        }

        [Test]
        public void ActionAndEightItemTupleWatchSupportBeforeChange()
        {
            var model = new Model();
            var reads = new List<int>();
            int upcoming = -1;
            var stopAction = ReactiveAPI.Watch(() => { reads.Add(model.H); }, beforeChange: true);
            var stopTuple = ReactiveAPI.Watch<int, int, int, int, int, int, int, int>(
                () => (model.A, model.B, model.C, model.D, model.E, model.F, model.G, model.H),
                value => upcoming = value.Item8, beforeChange: true);
            try
            {
                model.H = 8;
                stopAction.Stop();
                model.H = 9;
                CollectionAssert.AreEqual(new[] { 0, 0 }, reads);
                Assert.That(upcoming, Is.EqualTo(9));
            }
            finally { stopTuple.Stop(); stopAction.Stop(); }
        }

        [Test]
        public void BeforeListOnlyObservesReplacement()
        {
            var model = new Model();
            int calls = 0;
            var stop = ReactiveAPI.Watch(() => model.Items, () => calls++, beforeChange: true);
            model.Items.Add(5);
            Assert.AreEqual(0, calls);
            model.Items = new ReactiveList<int>();
            Assert.AreEqual(1, calls);
            stop.Stop();
        }

        [Test]
        public void BeforeFieldLikeEventSeesOldListenerCount()
        {
            var model = new Model();
            var calls = new List<(int, int, int)>();
            Action handler = () => { };
            var stop = ReactiveAPI.Watch(() => model.ListenerCount, (oldValue, next) =>
                calls.Add((oldValue, next, model.ListenerCount)), beforeChange: true);
            try
            {
                model.Changed -= handler;
                model.Changed += handler;
                model.Changed -= handler;
                CollectionAssert.AreEqual(new[] { (0, 1, 0), (1, 0, 1) }, calls);
            }
            finally { stop.Stop(); }
        }

        [Test]
        public void BeforeObserverFailureAbortsWriteAndCannotChangeReactiveState()
        {
            var model = new Model();
            var failure = ReactiveAPI.Watch(() => model.A, () => model.B = 2, beforeChange: true);
            try
            {
                Assert.Throws<InvalidOperationException>(() => model.A = 1);
                Assert.That(model.A, Is.Zero);
                Assert.That(model.B, Is.Zero);
            }
            finally { failure.Stop(); }
            model.A = 1;
            Assert.That(model.A, Is.EqualTo(1));
        }

        [Test]
        public void WovenLifetimeRunsSynchronously()
        {
            var model = new Model();
            model.Start();
            model.A++;
            model.Stop();
            model.A++;
            Assert.AreEqual(2, model.SyncCalls);
            CollectionAssert.AreEqual(new[] { 0, 0 }, model.BeforeValues);
        }
    }
}
