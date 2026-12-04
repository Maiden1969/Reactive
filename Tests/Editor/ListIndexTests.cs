using System;
using System.Collections.Generic;
using NUnit.Framework;
using Reactive.Runtime;

namespace Reactive.Tests
{
    public sealed class ListIndexTests
    {
        private sealed class Model
        {
            [Reactive] public List<int> Items = new() { 1, 1, 2 };
        }

        [Test]
        public void ActionTracksTheValueAtTheIndex()
        {
            var model = new Model();
            IList<int> alias = model.Items;
            var observations = new List<int>();
            var stop = ReactiveAPI.Watch(() => observations.Add(model.Items[0]), isDeferred: false);
            try
            {
                alias[2] = 9;
                alias.Add(3);
                alias.RemoveAt(0); // A second 1 moves into the first position.
                CollectionAssert.AreEqual(new[] { 1 }, observations);

                alias.Insert(0, 7);
                alias.RemoveAt(0);
                model.Items = new List<int> { 4 };
                alias[0] = 5;
                CollectionAssert.AreEqual(new[] { 1, 7, 1, 4 }, observations);
            }
            finally
            {
                stop();
            }
        }

        [Test]
        public void StoppingPreviousWatcherDuringRegistrationPreservesTheNewSubscription()
        {
            var model = new Model();
            Action previous = ReactiveAPI.Watch(() => model.Items[0], () => { });
            int calls = 0;
            var stop = ReactiveAPI.Watch(() => model.Items[0], () =>
            {
                previous();
                calls++;
            }, isDeferred: false, runImmediately: true);
            try
            {
                model.Items[0] = 2;
                Assert.AreEqual(2, calls);
            }
            finally
            {
                stop();
            }
        }
    }
}
