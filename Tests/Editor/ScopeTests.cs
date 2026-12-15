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
    public sealed class ScopeTests
    {
        [Test]
        public void ScopeInheritsAtCreationAndRejectsCycles()
        {
            using var a = new Scope();
            using var b = new Scope();
            Scope child = null;
            var log = new List<int>();
            var ping = new Signal();
            var inner = new Signal();
            StopFunc handle = null;
            a.Run(() =>
            {
                child = new Scope();
                child.OnDispose(() => log.Add(1));
                handle = ReactiveAPI.Watch(ping, () =>
                {
                    Assert.AreSame(a, Scope.Current);
                    ReactiveAPI.Watch(inner, () => log.Add(0));
                }).Bind(b);
            });
            Assert.Throws<InvalidOperationException>(() => a.Bind(child));
            Assert.Throws<InvalidOperationException>(() => a.Bind(a));
            a.OnDispose(() => log.Add(3));
            a.OnDispose(() => log.Add(2));
            ping.Emit(); ping.Emit(); inner.Emit();
            Assert.IsNull(Scope.Current);
            a.Stop(); a.Stop(); inner.Emit();
            Assert.IsTrue(handle.IsStopped && child.IsStopped);
            Assert.IsFalse(b.IsStopped);
            CollectionAssert.AreEqual(new[] { 0, 0, 1, 2, 3 }, log);
            Assert.Throws<ObjectDisposedException>(() => a.Run(() => {}));
        }

        [Test]
        public void ManualBindingDoesNotOverrideCreationScope()
        {
            using var manual = new Scope();
            var ping = new Signal();
            var seen = new List<Scope>();
            var watch = ReactiveAPI.Watch(ping, () => seen.Add(Scope.Current)).Bind(manual);
            manual.Run(ping.Emit);
            Assert.AreEqual(1, seen.Count);
            Assert.IsNull(seen[0]);
            manual.Dispose();
            Assert.IsTrue(watch.IsStopped);
        }

        [Test]
        public void CleanupContinuesAfterErrorsAndRemovesAllBindings()
        {
            var a = new Scope();
            var b = new Scope();
            var child = new Scope().Bind(a).Bind(b);
            bool cleaned = false;
            child.OnDispose(() => cleaned = true);
            child.OnDispose(() => throw new InvalidOperationException("test cleanup"));
            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("test cleanup"));
            b.Stop();
            Assert.IsTrue(cleaned && child.IsStopped);
            Assert.IsFalse(a.IsStopped);
            a.Stop();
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
            var deadline = UnityEditor.EditorApplication.timeSinceStartup + 3;
            while (cleaned == 0 && UnityEditor.EditorApplication.timeSinceStartup < deadline) yield return null;
            Assert.AreEqual(main, cleaned);
            Assert.IsTrue(new Scope().Bind(source.Token).IsStopped);
        }
    }
}
