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
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        AttachViewModel(DataContext as NowPlayingViewModel);
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        AttachViewModel(DataContext as NowPlayingViewModel);
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        DetachViewModel();
    }

    private void AttachViewModel(NowPlayingViewModel? vm)
    {
        if (ReferenceEquals(_subscribedViewModel, vm))
        {
            return;
        }

        DetachViewModel();
        if (vm is not null)
        {
            _subscribedViewModel = vm;
            vm.ActiveLyricIndexChanged += OnActiveLyricIndexChanged;
        }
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

    private void OnQueueMoveUpClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (DataContext is NowPlayingViewModel vm &&
            sender is Button { DataContext: QueueTrackItemViewModel item })
        {
            _ = vm.MoveQueueItemUpCommand.ExecuteAsync(item);
        }
    }

    private void OnQueueMoveDownClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (DataContext is NowPlayingViewModel vm &&
            sender is Button { DataContext: QueueTrackItemViewModel item })
        {
            _ = vm.MoveQueueItemDownCommand.ExecuteAsync(item);
        }
    }

    private void OnQueueRemoveClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (DataContext is NowPlayingViewModel vm &&
            sender is Button { DataContext: QueueTrackItemViewModel item })
        {
            _ = vm.RemoveQueueItemCommand.ExecuteAsync(item);
        }
    }

    private void OnSaveQueueAsPlaylistClick(object? sender, RoutedEventArgs e)
    {
        SaveQueueButton.Flyout?.Hide();
        if (DataContext is NowPlayingViewModel vm)
        {
            _ = vm.SaveQueueAsPlaylistCommand.ExecuteAsync(null);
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

    private void OnSleepTimerClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is NowPlayingViewModel vm &&
            sender is Button { Tag: string raw } &&
            int.TryParse(raw, out var minutes))
        {
            vm.PlaybackBar.SetSleepTimerMinutesCommand.Execute(minutes);
        }
    }

    private void OnSpeedPresetClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is NowPlayingViewModel vm &&
            sender is Button { Tag: string raw } &&
            double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var speed))
        {
            _ = vm.PlaybackBar.SetPlaybackSpeedCommand.ExecuteAsync(speed);
        }
    }

    private void OnCopyLyricsClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is NowPlayingViewModel vm && vm.HasLyrics)
        {
            _ = SillyMIDI.Services.ClipboardHelper.TryCopyTextAsync(this, vm.GetLyricsPlainText());
        }
    }

    private void OnToggleFullscreenClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is Window window)
        {
            window.WindowState = window.WindowState == WindowState.FullScreen
                ? WindowState.Normal
                : WindowState.FullScreen;
        }
    }
}
