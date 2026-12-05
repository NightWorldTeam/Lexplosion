using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace Lexplosion.UI.WPF.Core
{
    /// <summary>
    /// Replaces a bound collection with one Reset notification instead of one
    /// notification per item. Call from the owning UI thread.
    /// </summary>
    public sealed class BulkObservableCollection<T> : ObservableCollection<T>
    {
        /// <summary>
        /// Updates the order of a filtered projection with one Move notification
        /// when the supplied snapshot differs only by the position of one item.
        /// </summary>
        public bool TryMoveTo(IReadOnlyList<T> items, T movedItem)
        {
            if (items.Count != Count)
                return false;

            int oldIndex = IndexOf(movedItem);
            int newIndex = -1;
            var comparer = EqualityComparer<T>.Default;

            for (int i = 0; i < items.Count; i++)
            {
                if (comparer.Equals(items[i], movedItem))
                {
                    newIndex = i;
                    break;
                }
            }

            if ((oldIndex < 0) != (newIndex < 0))
                return false;

            // Validate the complete projection before publishing a Move.
            // Duplicates or changed filter membership can require a Reset.
            for (int i = 0; i < Count; i++)
            {
                int index = i;
                if (oldIndex >= 0 && i == newIndex)
                    index = oldIndex;
                else if (oldIndex < newIndex && i >= oldIndex && i < newIndex)
                    index++;
                else if (newIndex < oldIndex && i > newIndex && i <= oldIndex)
                    index--;

                if (!comparer.Equals(this[index], items[i]))
                    return false;
            }

            if (oldIndex >= 0 && oldIndex != newIndex)
                Move(oldIndex, newIndex);

            return true;
        }

        public void ReplaceAll(IEnumerable<T> items)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));

            // Materialize before clearing so callers may pass the current items.
            var snapshot = new List<T>(items);
            CheckReentrancy();
            Items.Clear();
            foreach (var item in snapshot)
                Items.Add(item);

            OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
            OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            OnCollectionChanged(
                new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }
    }
}
