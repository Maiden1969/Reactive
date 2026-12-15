using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Reactive.Runtime;
using Object = UnityEngine.Object;

namespace Reactive.Tests
{
    [ExecuteAlways]
    public class LifetimeProbe : MonoBehaviour
    {
        public readonly Signal Ping = new();
        public int Calls;
        public StopFunc Direct() => ReactiveAPI.Watch(Ping, () => Calls++);
        public StopFunc FromLambda()
        {
            Func<StopFunc> create = () => ReactiveAPI.Watch(Ping, () => Calls++);
            return create();
        }
        public void Register() { }
        public void Finish() { }
        [Watch, From(nameof(Register))]
        private void Observe() { if (Ping) Calls++; }
        [Watch, From(nameof(Register)), Until(nameof(Finish))]
        private void Bound() { if (Ping) Calls++; }
        private void OnDisable() => Ping.Emit();
    }

    public sealed class DerivedProbe : LifetimeProbe { }
    public sealed class EmptyProbe : MonoBehaviour { }

    public sealed class LifetimeTests
    {
        [Test]
        public void UnwovenComponentRejectsDisableAndSupportsDestroy()
        {
            var go = new GameObject();
            try
            {
                var target = go.AddComponent<UnwovenProbe>();
                var stop = new StopFunc(null);
                Assert.Throws<NotSupportedException>(() => stop.Bind(target, BindStrategy.Disable));
                Assert.IsTrue(stop.IsStopped);
                var scope = new Scope().Bind(target);
                Object.DestroyImmediate(target);
                Assert.IsTrue(scope.IsStopped);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void UntilRegistrationCanRestartAfterScopeEnds()
        {
            var go = new GameObject();
            try
            {
                var owner = go.AddComponent<LifetimeProbe>();
                using (var scope = new Scope()) scope.Run(owner.Register);
                owner.Ping.Emit();
                Assert.AreEqual(0, owner.Calls);
                owner.Register();
                owner.Ping.Emit();
                Assert.AreEqual(2, owner.Calls);
                owner.Finish();
                owner.Ping.Emit();
                Assert.AreEqual(3, owner.Calls);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void GeneratedAndInheritedHooksStopBindings()
        {
            var go = new GameObject();
            try
            {
                var derived = go.AddComponent<DerivedProbe>();
                var empty = go.AddComponent<EmptyProbe>();
                var a = new Scope().Bind(empty, BindStrategy.Disable);
                var b = derived.Direct().Bind(derived, BindStrategy.Disable);
                go.SetActive(false);
                Assert.IsTrue(a.IsStopped && b.IsStopped);
                Assert.AreEqual(0, derived.Calls);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void ComponentDisableRunsBeforeUserCodeAndDoesNotResume()
        {
            var go = new GameObject();
            try
            {
                var target = go.AddComponent<LifetimeProbe>();
                var stop = target.Direct().Bind(target, BindStrategy.Disable);
                target.enabled = false;
                Assert.IsTrue(stop.IsStopped);
                Assert.IsTrue(target.Direct().Bind(target, BindStrategy.Disable).IsStopped);
                target.enabled = true;
                target.Ping.Emit();
                Assert.AreEqual(0, target.Calls);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void AutoOwnerIncludesMethodAttributesButExcludesLambdaBodies()
        {
            var go = new GameObject();
            var owner = go.AddComponent<LifetimeProbe>();
            var signal = owner.Ping;
            var direct = owner.Direct();
            var detached = owner.FromLambda();
            owner.Register();
            signal.Emit();
            Assert.AreEqual(4, owner.Calls);
            Object.DestroyImmediate(go);
            Assert.IsTrue(direct.IsStopped);
            Assert.IsFalse(detached.IsStopped);
            int before = owner.Calls;
            signal.Emit();
            Assert.AreEqual(before + 1, owner.Calls);
            detached.Stop();
        }

        [Test]
        public void GameObjectSharesRelayAndStopsOnDisable()
        {
            var go = new GameObject();
            try
            {
                var a = new Scope().Bind(go, BindStrategy.Disable);
                var b = new StopFunc(null).Bind(go);
                Assert.AreEqual(1, go.GetComponents<MonoBehaviour>().Length);
                go.SetActive(false);
                Assert.IsTrue(a.IsStopped);
                Assert.IsFalse(b.IsStopped);
                Object.DestroyImmediate(go);
                Assert.IsTrue(b.IsStopped);
            }
            finally { if (go) Object.DestroyImmediate(go); }
        }

        [UnityTest]
        public IEnumerator WorkerCancellationSuppressesImmediatelyAndCleansOnMainThread()
        {
            using var source = new CancellationTokenSource();
            var scope = new Scope().Bind(source.Token);
            int main = Thread.CurrentThread.ManagedThreadId, cleaned = 0, calls = 0;
            var ping = new Signal();
            StopFunc stop = null;
            scope.Run(() => stop = ReactiveAPI.Watch(ping, () => calls++));
            scope.OnDispose(() => cleaned = Thread.CurrentThread.ManagedThreadId);
            var worker = new Thread(() => source.Cancel());
            worker.Start();
            Assert.IsTrue(worker.Join(3000));
            Assert.IsTrue(scope.IsStopped && stop.IsStopped);
            ping.Emit();
            Assert.AreEqual(0, calls);
            for (int i = 0; i < 10 && cleaned == 0; i++) yield return null;
            Assert.AreEqual(main, cleaned);
            Assert.IsTrue(new Scope().Bind(source.Token).IsStopped);
        }
    }
}
