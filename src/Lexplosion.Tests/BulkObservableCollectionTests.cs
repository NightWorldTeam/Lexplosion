using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using Lexplosion.UI.WPF.Core;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    public sealed class BulkObservableCollectionTests
    {
        [Test]
        public void ReplaceAllPublishesOneResetRegardlessOfItemCount()
        {
            var collection = new BulkObservableCollection<int>();
            var events = new List<NotifyCollectionChangedAction>();
            var properties = new List<string>();
            collection.CollectionChanged += (sender, args) => events.Add(args.Action);
            ((INotifyPropertyChanged)collection).PropertyChanged +=
                (sender, args) => properties.Add(args.PropertyName);

            collection.ReplaceAll(Enumerable.Range(0, 100));

            Assert.That(collection.Count, Is.EqualTo(100));
            Assert.That(collection[99], Is.EqualTo(99));
            Assert.That(events, Is.EqualTo(new[] { NotifyCollectionChangedAction.Reset }));
            Assert.That(properties, Is.EquivalentTo(new[] { "Count", "Item[]" }));
        }

        [TestCase(1, 3)]
        [TestCase(3, 0)]
        [TestCase(2, 2)]
        public void ReorderingProjectionPublishesOnlyOneMove(int oldIndex, int newIndex)
        {
            var collection = new BulkObservableCollection<int>();
            collection.ReplaceAll(new[] { 1, 3, 5, 7 });
            var expected = collection.ToList();
            int moved = expected[oldIndex];
            expected.RemoveAt(oldIndex);
            expected.Insert(newIndex, moved);

            var events = new List<NotifyCollectionChangedAction>();
            collection.CollectionChanged += (_, e) => events.Add(e.Action);

            Assert.That(collection.TryMoveTo(expected, moved), Is.True);
            Assert.That(collection, Is.EqualTo(expected));
            Assert.That(events, Is.EqualTo(oldIndex == newIndex
                ? Array.Empty<NotifyCollectionChangedAction>()
                : new[] { NotifyCollectionChangedAction.Move }));
        }

        [Test]
        public void ReorderingExcludedItemDoesNotChangeProjection()
        {
            var collection = new BulkObservableCollection<int>();
            collection.ReplaceAll(new[] { 1, 3, 5 });
            int changes = 0;
            collection.CollectionChanged += (_, e) => changes++;

            Assert.That(collection.TryMoveTo(new[] { 1, 3, 5 }, 2), Is.True);
            Assert.That(changes, Is.Zero);
        }

        [TestCase(2, 3, 4)]
        [TestCase(3, 2, 1)]
        public void InvalidMoveLeavesProjectionUntouched(int first, int second, int third)
        {
            var collection = new BulkObservableCollection<int>();
            collection.ReplaceAll(new[] { 1, 2, 3 });
            int changes = 0;
            collection.CollectionChanged += (_, e) => changes++;

            Assert.That(collection.TryMoveTo(new[] { first, second, third }, 2), Is.False);
            Assert.That(collection, Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(changes, Is.Zero);
        }

        [Test]
        public void ReplaceAllCanReuseCurrentItemsAndClearWithOneReset()
        {
            var collection = new BulkObservableCollection<string>();
            collection.ReplaceAll(new[] { "a", "b" });
            int resets = 0;
            collection.CollectionChanged += (sender, args) =>
            {
                if (args.Action == NotifyCollectionChangedAction.Reset) resets++;
            };

            collection.ReplaceAll(collection);
            collection.ReplaceAll(Array.Empty<string>());

            Assert.That(resets, Is.EqualTo(2));
            Assert.That(collection, Is.Empty);
        }
    }
}
