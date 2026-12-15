using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using NUnit.Framework;
using Reactive.Runtime;

namespace Reactive.Tests
{
    public sealed class DependencyCollectionTests
    {
        private sealed class Model
        {
            [Reactive] public int A;
            [Reactive] public int B;
            [Reactive] public bool UseB;
            [Reactive] public ReactiveList<int> Items = new() { 1, 2, 3 };
            [Computed(nameof(Compute))] public int Derived;
            public int Evaluations;
            public bool Fail;

            private int Compute()
            {
                Evaluations++;
                int result = UseB ? B : A;
                if (Fail) throw new InvalidOperationException();
                return result;
            }
        }

        [Test]
        public void FailedSourceKeepsSubscriptionsAndRestoresOuterCollector()
        {
            var model = new Model();
            var values = new List<int>();
            var stop = ReactiveAPI.Watch(() => model.Derived, (_, next) => values.Add(next), false);
            try
            {
                model.Fail = true;
                Assert.Throws<InvalidOperationException>(() => model.UseB = true);
                model.B = 2;
                model.Fail = false;
                Assert.AreEqual(2, model.Derived);
                Assert.AreEqual(2, model.Derived);
                Assert.AreEqual(3, model.Evaluations);
                model.A = 5;
                model.B = 4;
                CollectionAssert.AreEqual(new[] { 4 }, values);

                var outer = ReactiveAPI.Watch(() =>
                {
                    Assert.Throws<InvalidOperationException>(() =>
                        ReactiveAPI.Watch<int>(() => { _ = model.B; throw new InvalidOperationException(); }, () => { }));
                    values.Add(model.A);
                }, false);
                try
                {
                    model.B = 6;
                    model.A = 7;
                    CollectionAssert.AreEqual(new[] { 4, 5, 6, 7 }, values);
                }
                finally { outer.Stop(); }
            }
            finally { stop.Stop(); }
        }

        [Test]
        public void SameWatchCanReenterAndStopDuringCollection()
        {
            var model = new Model();
            var values = new List<int>();
            StopFunc stop = null;
            stop = ReactiveAPI.Watch(() =>
            {
                int value = model.A;
                values.Add(value);
                if (value == 1) model.A = 2;
                if (value == 2) stop.Stop();
                _ = model.B;
            }, false);
            try
            {
                model.A = 1;
                model.A = 3;
                model.B = 4;
                CollectionAssert.AreEqual(new[] { 0, 1, 2 }, values);
            }
            finally { stop.Stop(); }
        }

        [Test]
        public void StopAndDisposeInvokeCancellationOnlyOnce()
        {
            int calls = 0;
            StopFunc stop = null;
            stop = new StopFunc(() =>
            {
                calls++;
                stop.Dispose();
                throw new InvalidOperationException();
            });

            Assert.Throws<InvalidOperationException>(stop.Stop);
            stop.Stop();
            stop.Dispose();
            Assert.That(calls, Is.EqualTo(1));
        }

        [Test]
        public void DispatchUsesTheSubscribersPresentAtTheStartOfEachWrite()
        {
            var model = new Model();
            StopFunc stopSecond = null;
            StopFunc stopThird = null;
            var order = new List<string>();
            var stopFirst = ReactiveAPI.Watch(() => model.A, () =>
            {
                order.Add("first");
                stopSecond.Stop();
                stopThird ??= ReactiveAPI.Watch(() => model.A, () => order.Add("third"), false);
            }, false);
            stopSecond = ReactiveAPI.Watch(() => model.A, () => order.Add("second"), false);
            try
            {
                model.A = 1;
                model.A = 2;
                CollectionAssert.AreEqual(new[] { "first", "first", "third" }, order);
            }
            finally { stopFirst.Stop(); stopSecond.Stop(); stopThird?.Stop(); }
        }

        [Test]
        public void NestedListEditsPreservePositionsAndOldAndNewValues()
        {
            var model = new Model();
            var values = new List<(int, int)>();
            var stop = ReactiveAPI.Watch(() => model.Items[0], (oldValue, newValue) =>
            {
                values.Add((oldValue, newValue));
                if (newValue == 4) model.Items.Insert(0, 5);
            }, runImmediately: true);
            try
            {
                model.Items.Insert(0, 4);
                model.Items.RemoveAt(0);
                model.Items[2] = 9;
                CollectionAssert.AreEqual(new[] { (1, 1), (1, 4), (4, 5), (5, 4), (4, 5) }, values);
            }
            finally { stop.Stop(); }
        }

        private sealed class CustomListModel
        {
            [Reactive] public IList<int> Items = new UpdatingList { 1, 2, 3 };
        }

        private sealed class UpdatingList : Collection<int>
        {
            protected override void SetItem(int index, int item)
            {
                base.SetItem(index, item);
                if (index != 0) base.SetItem(0, item + 1);
            }
        }

        [Test]
        public void NativeListsOnlyNotifyOnReplacement()
        {
            var model = new CustomListModel();
            var values = new List<int>();
            var stop = ReactiveAPI.Watch(() => model.Items[0], (_, next) => values.Add(next), false);
            try
            {
                model.Items[2] = 9;
                model.Items[1] = 4;
                Assert.IsEmpty(values);
                model.Items = new List<int> { 5 };
                CollectionAssert.AreEqual(new[] { 5 }, values);
            }
            finally { stop.Stop(); }
        }

        [Test]
        public void NamedTuplesInferTypesBeyondEightElements()
        {
            var model = new Model();
            var results = new List<(int, int)>();
            using var stop = ReactiveAPI.Watch(
                () => (hp: model.A, 2, 3, 4, 5, 6, 7, 8, attack: model.B),
                (previous, next) => results.Add((previous.hp, next.attack)));
            model.A = 10;
            model.B = 20;
            CollectionAssert.AreEqual(new[] { (0, 0), (10, 20) }, results);
        }

        [Test]
        public void EightValueWatchUsesGetterDependenciesAndPreservesInitialOldValue()
        {
            var model = new Model { B = 2 };
            var values = new List<(int, int)>();
            var stop = ReactiveAPI.Watch(
                () => (model.A, 0, 0, 0, 0, 0, 0, model.B),
                (oldValue, newValue) =>
                {
                    _ = model.UseB;
                    values.Add((oldValue.Item8, newValue.Item8));
                }, runImmediately: true);
            try
            {
                model.UseB = true;
                model.B = 3;
                CollectionAssert.AreEqual(new[] { (2, 2), (2, 3) }, values);
            }
            finally { stop.Stop(); }
        }

        [Test]
        public void ComputedReusesBoundGetterAfterInvalidation()
        {
            var model = new Model();
            const string key = "test";
            Assert.AreEqual(0, ReactiveFields.ReadComputed(model, key, () => model.A));
            Assert.IsTrue(ReactiveFields.TryReadComputed<int>(model, key, out _));
            model.A++;
            Assert.IsTrue(ReactiveFields.TryReadComputed<int>(model, key, out var updated));
            Assert.AreEqual(1, updated);
            Assert.AreEqual(1, ReactiveFields.ReadComputed(model, key, () => model.A + 1));
        }
    }
}
