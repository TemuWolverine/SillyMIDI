using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.Controls;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class AlbumsView : UserControl
{
    private readonly CardRowAdapter _rowAdapter = new(itemWidth: 178, scrollbarReserve: 16);

    public AlbumsView()
    {
        InitializeComponent();
        CardsListBox.ItemsSource = _rowAdapter.Rows;
        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        CardsListBox.SizeChanged += OnListBoxSizeChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        AttachToCurrentDataContext();
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        AttachToCurrentDataContext();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        _rowAdapter.Detach();
    }

    private void OnListBoxSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width > 0)
        {
            AttachToCurrentDataContext(e.NewSize.Width);
        }
    }

    private void AttachToCurrentDataContext(double? viewportWidth = null)
    {
        if (DataContext is not AlbumsViewModel vm)
        {
            _rowAdapter.Detach();
            return;
        }

        var width = viewportWidth ?? CardsListBox.Bounds.Width;
        if (width <= 0)
        {
            return;
        }

        _rowAdapter.UpdateViewportWidth(width);
        _rowAdapter.Attach(vm.Albums);
    }

    private void OnAlbumClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is AlbumsViewModel vm && sender is Button { DataContext: MediaCardViewModel card })
        {
            vm.OpenAlbumCommand.Execute(card);
        }
    }
}
