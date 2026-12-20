using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class NowPlayingView : UserControl
{
    private NowPlayingViewModel? _subscribedViewModel;

    public NowPlayingView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Unloaded += OnUnloaded;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        DetachViewModel();
        if (DataContext is NowPlayingViewModel vm)
        {
            _subscribedViewModel = vm;
            vm.ActiveLyricIndexChanged += OnActiveLyricIndexChanged;
        }
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        DetachViewModel();
    }

    private void DetachViewModel()
    {
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.ActiveLyricIndexChanged -= OnActiveLyricIndexChanged;
            _subscribedViewModel = null;
        }
    }

    private void OnActiveLyricIndexChanged(int index)
    {
        if (_subscribedViewModel is not { ShowLyrics: true } vm || index < 0 || index >= vm.LyricLines.Count)
        {
            return;
        }

        var line = vm.LyricLines[index];
        Dispatcher.UIThread.Post(() =>
        {
            if (_subscribedViewModel is { ShowLyrics: true } && index < _subscribedViewModel.LyricLines.Count)
            {
                LyricsListBox.ScrollIntoView(line);
            }
        }, DispatcherPriority.Background);
    }

    private void OnQueueItemClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is NowPlayingViewModel vm &&
            sender is Button { DataContext: QueueTrackItemViewModel item })
        {
            _ = vm.PlayQueueItemCommand.ExecuteAsync(item);
        }
    }

    private void OnLyricLineClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is NowPlayingViewModel vm &&
            sender is Button { DataContext: LyricLineViewModel line })
        {
            _ = vm.SeekToLyricCommand.ExecuteAsync(line);
        }
    }
}
