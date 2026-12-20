using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.Controls;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class PlaylistsView : UserControl
{
    private readonly CardRowAdapter _rowAdapter = new(itemWidth: 178);

    public PlaylistsView()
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
            _rowAdapter.UpdateViewportWidth(e.NewSize.Width);
            AttachToCurrentDataContext();
        }
    }

    private void AttachToCurrentDataContext()
    {
        if (DataContext is not PlaylistsViewModel vm)
        {
            _rowAdapter.Detach();
            return;
        }

        if (CardsListBox.Bounds.Width <= 0)
        {
            return;
        }

        _rowAdapter.UpdateViewportWidth(CardsListBox.Bounds.Width);
        _rowAdapter.Attach(vm.Playlists);
    }

    private void OnPlaylistClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlaylistsViewModel vm && sender is Button { DataContext: MediaCardViewModel card })
        {
            vm.OpenPlaylistCommand.Execute(card);
        }
    }
}
