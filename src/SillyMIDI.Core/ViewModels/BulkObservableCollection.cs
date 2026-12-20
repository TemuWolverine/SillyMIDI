using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace SillyMIDI.ViewModels;

public sealed class BulkObservableCollection<T> : ObservableCollection<T>
{
    private static readonly PropertyChangedEventArgs CountChangedEventArgs = new(nameof(Count));
    private static readonly PropertyChangedEventArgs IndexerChangedEventArgs = new("Item[]");
    private static readonly NotifyCollectionChangedEventArgs ResetChangedEventArgs = new(NotifyCollectionChangedAction.Reset);

    public void ReplaceAll(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        CheckReentrancy();

        Items.Clear();
        if (items is ICollection<T> collection && collection.Count > 0 && Items is List<T> list)
        {
            list.EnsureCapacity(collection.Count);
        }

        foreach (var item in items)
        {
            Items.Add(item);
        }

        RaiseReset();
    }

    public void AddRange(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        CheckReentrancy();

        var startIndex = Items.Count;
        List<T> addedItems;

        if (items is ICollection<T> collection)
        {
            if (collection.Count == 0)
            {
                return;
            }

            if (Items is List<T> list)
            {
                list.EnsureCapacity(startIndex + collection.Count);
            }

            addedItems = new List<T>(collection.Count);
            foreach (var item in collection)
            {
                Items.Add(item);
                addedItems.Add(item);
            }
        }
        else
        {
            addedItems = [];
            foreach (var item in items)
            {
                Items.Add(item);
                addedItems.Add(item);
            }

            if (addedItems.Count == 0)
            {
                return;
            }
        }

        OnPropertyChanged(CountChangedEventArgs);
        OnPropertyChanged(IndexerChangedEventArgs);
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, addedItems, startIndex));
    }

    private void RaiseReset()
    {
        OnPropertyChanged(CountChangedEventArgs);
        OnPropertyChanged(IndexerChangedEventArgs);
        OnCollectionChanged(ResetChangedEventArgs);
    }
}
