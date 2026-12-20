using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace SillyMIDI.ViewModels;

public sealed class BulkObservableCollection<T> : ObservableCollection<T>
{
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

        var added = false;
        foreach (var item in items)
        {
            Items.Add(item);
            added = true;
        }

        if (added)
        {
            RaiseReset();
        }
    }

    private void RaiseReset()
    {
        OnPropertyChanged(new PropertyChangedEventArgs("Count"));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
