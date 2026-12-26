using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class NowPlayingView : UserControl
{
    private NowPlayingViewModel? _subscribedViewModel;
    private bool _isCompactLayout;

    public NowPlayingView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += OnSizeChanged;
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        var compact = e.NewSize.Width > 0 && e.NewSize.Width < 720;
        if (compact == _isCompactLayout)
        {
            return;
        }

        _isCompactLayout = compact;
        ApplyResponsiveLayout(compact);
    }

    private void ApplyResponsiveLayout(bool compact)
    {
        if (compact)
        {
            OuterScrollViewer.VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
            DetailsScrollViewer.VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled;
            NowPlayingRoot.ColumnDefinitions = new ColumnDefinitions("*");
            NowPlayingRoot.RowDefinitions = new RowDefinitions("Auto,Auto");
            NowPlayingRoot.ColumnSpacing = 0;
            NowPlayingRoot.RowSpacing = 12;
            NowPlayingRoot.Margin = new Avalonia.Thickness(12, 6, 12, 16);
            Grid.SetColumn(SidePanel, 0);
            Grid.SetRow(SidePanel, 1);
            ArtworkImage.Width = 200;
            ArtworkImage.Height = 200;
        }
        else
        {
            OuterScrollViewer.VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled;
            DetailsScrollViewer.VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
            NowPlayingRoot.ColumnDefinitions = new ColumnDefinitions("*,1.15*");
            NowPlayingRoot.RowDefinitions = new RowDefinitions("*");
            NowPlayingRoot.ColumnSpacing = 28;
            NowPlayingRoot.RowSpacing = 0;
            NowPlayingRoot.Margin = new Avalonia.Thickness(24, 8, 24, 20);
            Grid.SetColumn(SidePanel, 1);
            Grid.SetRow(SidePanel, 0);
            ArtworkImage.Width = 300;
            ArtworkImage.Height = 300;
        }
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
        _subscribedViewModel?.ActiveLyricIndexChanged -= OnActiveLyricIndexChanged;
        _subscribedViewModel = null;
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

    private void OnSaveQueueAsPlaylistClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is NowPlayingViewModel vm && sender is Control anchor)
        {
            SillyMIDI.Behaviors.SaveQueueFlyoutHelper.Open(anchor, vm);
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
