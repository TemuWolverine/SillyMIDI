using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class SearchView : UserControl
{
    private MainWindowViewModel? _shellVm;

    public SearchView()
    {
        InitializeComponent();
        AttachedToVisualTree += OnAttachedToVisualTree;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
    }

    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.DataContext is MainWindowViewModel shell)
        {
            if (_shellVm is not null)
            {
                _shellVm.SearchFocusRequested -= OnSearchFocusRequested;
            }

            _shellVm = shell;
            _shellVm.SearchFocusRequested += OnSearchFocusRequested;
        }
    }

    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (_shellVm is not null)
        {
            _shellVm.SearchFocusRequested -= OnSearchFocusRequested;
            _shellVm = null;
        }
    }

    private void OnSearchFocusRequested()
    {
        Dispatcher.UIThread.Post(() =>
        {
            SearchInputBox?.Focus();
            SearchInputBox?.SelectAll();
        }, DispatcherPriority.Input);
    }

    private void OnCardClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SearchViewModel vm && sender is Button { DataContext: MediaCardViewModel card })
        {
            vm.OpenCardCommand.Execute(card);
        }
    }

    private void OnPlayTrackClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SearchViewModel vm && sender is Button { DataContext: TrackRowViewModel row })
        {
            _ = vm.PlayTrackCommand.ExecuteAsync(row);
        }
    }

    private void OnAddQueueClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SearchViewModel vm && sender is Button { DataContext: TrackRowViewModel row })
        {
            _ = vm.AddToQueueCommand.ExecuteAsync(row);
        }
    }

    private void OnTrackArtistClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SearchViewModel vm && sender is Button { DataContext: TrackRowViewModel row })
        {
            vm.OpenTrackArtistCommand.Execute(row);
        }
    }

    private void OnMoreClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: TrackRowViewModel row } button)
        {
            SillyMIDI.Behaviors.MediaContextMenuBehavior.ShowTrackMenu(button, row);
        }
    }

    private void OnRecentSearchClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SearchViewModel vm && sender is Button { DataContext: string term })
        {
            vm.RunRecentSearchCommand.Execute(term);
        }
    }

    private void OnRemoveRecentSearchClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SearchViewModel vm && sender is Button { DataContext: string term })
        {
            vm.RemoveRecentSearchCommand.Execute(term);
        }
    }
}
