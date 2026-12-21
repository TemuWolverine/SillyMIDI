using System.Collections.Specialized;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Controls;

public sealed class CardRowAdapter
{
    private readonly double _itemWidth;
    private readonly double _scrollbarReserve;
    private BulkObservableCollection<MediaCardViewModel>? _source;
    private int _lastKnownSourceCount;

    public CardRowAdapter(double itemWidth, int defaultColumns = 4, double scrollbarReserve = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(itemWidth);
        ArgumentOutOfRangeException.ThrowIfLessThan(defaultColumns, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(scrollbarReserve);

        _itemWidth = itemWidth;
        _scrollbarReserve = scrollbarReserve;
        ColumnCount = defaultColumns;
    }

    public BulkObservableCollection<CardRow> Rows { get; } = [];

    public int ColumnCount { get; private set; }

    public void Attach(BulkObservableCollection<MediaCardViewModel>? source)
    {
        if (ReferenceEquals(_source, source))
        {
            return;
        }

        if (_source is not null)
        {
            _source.CollectionChanged -= OnSourceCollectionChanged;
        }

        _source = source;

        if (_source is not null)
        {
            _source.CollectionChanged += OnSourceCollectionChanged;
        }

        RebuildAll();
    }

    public void Detach()
    {
        if (_source is not null)
        {
            _source.CollectionChanged -= OnSourceCollectionChanged;
            _source = null;
        }

        _lastKnownSourceCount = 0;
        if (Rows.Count > 0)
        {
            Rows.Clear();
        }
    }

    public void UpdateViewportWidth(double availableWidth)
    {
        if (!double.IsFinite(availableWidth) || availableWidth <= 0)
        {
            return;
        }

        var effectiveWidth = Math.Max(1, availableWidth - _scrollbarReserve);
        var cols = Math.Max(1, (int)Math.Floor(effectiveWidth / _itemWidth));
        if (cols == ColumnCount)
        {
            return;
        }

        ColumnCount = cols;
        RebuildAll();
    }

    private void OnSourceCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add &&
            e.NewItems is { Count: > 0 } &&
            _source is not null &&
            e.NewStartingIndex == _lastKnownSourceCount)
        {
            var newItems = new List<MediaCardViewModel>(e.NewItems.Count);
            foreach (var item in e.NewItems)
            {
                if (item is MediaCardViewModel card)
                {
                    newItems.Add(card);
                }
            }

            if (newItems.Count > 0)
            {
                var offset = 0;
                if (Rows.Count > 0 && Rows[^1].Items.Count < ColumnCount)
                {
                    var existing = Rows[^1].Items;
                    var take = Math.Min(ColumnCount - existing.Count, newItems.Count);
                    var merged = new List<MediaCardViewModel>(existing.Count + take);
                    for (var i = 0; i < existing.Count; i++)
                    {
                        merged.Add(existing[i]);
                    }

                    for (var i = 0; i < take; i++)
                    {
                        merged.Add(newItems[i]);
                    }

                    Rows[^1] = new CardRow(merged);
                    offset = take;
                }

                if (offset < newItems.Count)
                {
                    var remaining = newItems.Count - offset;
                    var newRowCount = (remaining + ColumnCount - 1) / ColumnCount;
                    var newRows = new List<CardRow>(newRowCount);

                    for (var i = offset; i < newItems.Count; i += ColumnCount)
                    {
                        var take = Math.Min(ColumnCount, newItems.Count - i);
                        var chunk = new List<MediaCardViewModel>(take);
                        for (var j = 0; j < take; j++)
                        {
                            chunk.Add(newItems[i + j]);
                        }

                        newRows.Add(new CardRow(chunk));
                    }

                    Rows.AddRange(newRows);
                }

                _lastKnownSourceCount = _source.Count;
                return;
            }
        }

        RebuildAll();
    }

    private void RebuildAll()
    {
        if (_source is null || _source.Count == 0)
        {
            _lastKnownSourceCount = 0;
            if (Rows.Count > 0)
            {
                Rows.Clear();
            }

            return;
        }

        var count = _source.Count;
        var rowCount = (count + ColumnCount - 1) / ColumnCount;
        var rows = new List<CardRow>(rowCount);

        for (var i = 0; i < count; i += ColumnCount)
        {
            var take = Math.Min(ColumnCount, count - i);
            var chunk = new List<MediaCardViewModel>(take);
            for (var j = 0; j < take; j++)
            {
                chunk.Add(_source[i + j]);
            }

            rows.Add(new CardRow(chunk));
        }

        Rows.ReplaceAll(rows);
        _lastKnownSourceCount = count;
    }
}
