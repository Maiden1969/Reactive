using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Reactive.Runtime.Tests
{
    public sealed class SignalTests
    {
        private sealed class Model
        {
            public Signal<(float rawDamage, float multiplier)> Damage = new();
            [Reactive] public float Hp = 100;
        }

        [Test]
        public void SignalAndStateStaySubscribedAfterShortCircuit()
        {
            var model = new Model();
            var damage = new Signal();
            int tuple = 0, automatic = 0, direct = 0;
            var a = ReactiveAPI.Watch(() => (damage, model.Hp), () => tuple++);
            var b = ReactiveAPI.Watch(() =>
            {
                if (damage || model.Hp > 0) automatic++;
            });
            var c = ReactiveAPI.Watch(() => damage, (previous, next) =>
            {
                Assert.AreSame(damage, previous);
                Assert.AreSame(damage, next);
                direct++;
            });
            Assert.AreEqual((0, 1, 0), (tuple, automatic, direct));
            damage.Emit();
            damage.Emit();
            model.Hp++;
            Assert.AreEqual((3, 4, 2), (tuple, automatic, direct));
            a.Stop(); b.Stop(); c.Stop();
        }

        [Test]
        public void TupleCallbacksKeepSignalIdentityAndStateHistory()
        {
            var model = new Model();
            var history = new List<(float, float)>();
            var stop = ReactiveAPI.Watch(() => (model.Damage, model.Hp), (oldValue, newValue) =>
            {
                Assert.AreSame(model.Damage, oldValue.Item1);
                Assert.AreSame(model.Damage, newValue.Item1);
                history.Add((oldValue.Item2, newValue.Item2));
            });
            model.Damage.Emit(10f, 2f);
            model.Hp = 80;
            model.Damage.Emit(10f, 2f);
            stop.Stop();
            model.Damage.Emit(10f, 2f);
            CollectionAssert.AreEqual(new[] { (100f, 100f), (100f, 80f), (80f, 80f) }, history);
        }

        [Test]
        public void DamageIsConsumedOnceEvenWhenHpTriggersTheSameWatcher()
        {
            var model = new Model();
            var damage = model.Damage;
            int hits = 0;
            var stop = ReactiveAPI.Watch(() =>
            {
                if (damage)
                {
                    hits++;
                    model.Hp -= damage.Value.rawDamage * damage.Value.multiplier;
                }
            });
            Assert.AreEqual(100, model.Hp);
            ReactiveAPI.Emit(damage, 10f, 2f);
            damage.Emit(10f, 2f);
            damage.Emit((10f, 2f));
            Assert.AreEqual(40, model.Hp);
            Assert.AreEqual(3, hits);
            Assert.IsFalse(damage.IsEmitting);
            Assert.AreEqual(default((float, float)), damage.Value);
            stop.Stop();
            damage.Emit((1, 2));
            Assert.AreEqual(40, model.Hp);
        }

        [Test]
        public void NestedSignalsAndNewWatchersHaveIndependentContexts()
        {
            var signal = new Signal<int>();
            var other = new Signal();
            var values = new List<int>();
            int nested = 0;
            var listener = ReactiveAPI.Watch(other, () => Assert.IsFalse(signal.IsEmitting));
            var stop = ReactiveAPI.Watch(signal, value =>
            {
                values.Add(value);
                if (value == 1)
                {
                    var temp = ReactiveAPI.Watch(() => { if (signal) nested++; });
                    temp.Stop();
                    var initial = ReactiveAPI.Watch(() => signal.IsEmitting, (_, current) =>
                    {
                        if (current || signal.IsEmitting) nested++;
                    }, runImmediately: true);
                    initial.Stop();
                    other.Emit();
                    signal.Emit(2);
                    values.Add(signal.Value);
                }
            });
            signal.Emit(1);
            Assert.AreEqual(0, nested);
            CollectionAssert.AreEqual(new[] { 1, 2, 1 }, values);
            listener.Stop();
            stop.Stop();
        }

        [Test]
        public void SelectorsFollowDynamicSignalsAndDeliverDefaultPayloads()
        {
            var a = new Signal<string>();
            var b = new Signal<string>();
            var chooseA = new ReactiveVar<bool>(true);
            var results = new List<string>();
            var stop = ReactiveAPI.WatchSignal(() => chooseA.Value ? a : b, value => results.Add(value));
            int count = 0;
            var listener = ReactiveAPI.Watch(() => b, () => count++);
            ReactiveAPI.Emit(a, null);
            chooseA.Value = false;
            a.Emit("ignored");
            b.Emit("ok");
            b.Emit("ok");
            CollectionAssert.AreEqual(new string[] { null, "ok", "ok" }, results);
            Assert.AreEqual(2, count);
            stop.Stop();
            listener.Stop();
        }

        [Test]
        public void ExceptionsRestoreTheOuterContext()
        {
            var signal = new Signal();
            var stop = ReactiveAPI.Watch(() => signal, () => throw new InvalidOperationException());
            Assert.Throws<InvalidOperationException>(() => ReactiveAPI.Emit(signal));
            Assert.IsFalse(signal.IsEmitting);
            stop.Stop();
        }

        [UnityTest]
        public IEnumerator BatchedSignalsKeepTheLastPayloadPerSignalAndRespectStop()
        {
            var first = new Signal<int>();
            var second = new Signal<string>();
            int calls = 0;
            var stop = ReactiveAPI.Watch(() =>
            {
                bool a = first.TryGet(out var number);
                bool b = second.TryGet(out var text);
                if (!a && !b) return;
                Assert.IsTrue(a && b);
                Assert.AreEqual(0, number);
                Assert.IsNull(text);
                calls++;
            }, batched: true);
            first.Emit(3);
            second.Emit(null);
            first.Emit(0);
            Assert.AreEqual(0, calls);
            for (int i = 0; i < 5 && calls == 0; i++) yield return null;
            Assert.AreEqual(1, calls);
            int flushed = 0;
            var observer = ReactiveAPI.Watch(first, _ => flushed++, batched: true);
            first.Emit(4);
            stop.Stop();
            for (int i = 0; i < 5 && flushed == 0; i++) yield return null;
            observer.Stop();
            Assert.AreEqual(1, flushed);
            Assert.AreEqual(1, calls);
        }

        [Test]
        public void ExplicitVariablesWorkWithoutWovenFields()
        {
            var hp = new ReactiveVar<int>(2);
            var doubled = new ComputedVar<int>(() => hp.Value * 2);
            var hit = new Signal<string>();
            int calls = 0, projected = 0;
            var before = ReactiveAPI.Watch(() => doubled.Value, value => projected = value, beforeChange: true);
            var stop = ReactiveAPI.Watch(() => (doubled.Value, hit.IsEmitting), () => calls++);
            hp.Value++;
            Assert.AreEqual(6, projected);
            Assert.AreEqual(6, doubled.Value);
            hit.Emit("hit");
            hit.Emit("hit");
            Assert.AreEqual(3, calls);
            before.Stop();
            stop.Stop();
        }
    }
}
