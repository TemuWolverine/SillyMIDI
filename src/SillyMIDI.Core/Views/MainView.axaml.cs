using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class MainView : UserControl
{
    public MainView()
    {
        InitializeComponent();
    }

    private void OnNavigationRailPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || !vm.CanGoBack || sender is not ListBox listBox)
        {
            return;
        }

        var item = (e.Source as Avalonia.Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        if (item is null)
        {
            return;
        }

        var index = listBox.IndexFromContainer(item);
        if (index >= 0 && index == vm.SelectedNavIndex)
        {
            vm.SelectNavDestination(index);
        }
    }

    private void OnCloseQueueDrawerClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.CloseQueueDrawerCommand.Execute(null);
        }
    }

    private void OnDrawerQueueItemClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm &&
            sender is Button { DataContext: QueueTrackItemViewModel item })
        {
            _ = vm.NowPlaying.PlayQueueItemCommand.ExecuteAsync(item);
        }
    }

    private void OnDrawerQueueRemoveClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (DataContext is MainWindowViewModel vm &&
            sender is Button { DataContext: QueueTrackItemViewModel item })
        {
            _ = vm.NowPlaying.RemoveQueueItemCommand.ExecuteAsync(item);
        }
    }

    private void OnDrawerSaveQueueClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && sender is Control anchor)
        {
            SillyMIDI.Behaviors.SaveQueueFlyoutHelper.Open(anchor, vm.NowPlaying);
        }
    }

    private async void OnBannerCopyPairingTokenClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (DataContext is not MainWindowViewModel vm)
            {
                return;
            }

            var token = vm.Settings.SendspinPairingToken;
            if (string.IsNullOrWhiteSpace(token))
            {
                return;
            }

            if (await SillyMIDI.Services.ClipboardHelper.TryCopyTextAsync(this, token))
            {
                vm.Settings.MarkPairingTokenCopied();
            }
        }
        catch
        {
            // Never allow clipboard errors to escape an async void UI handler.
        }
    }

    private async void OnBannerOpenMusicAssistantClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (DataContext is not MainWindowViewModel vm)
            {
                return;
            }

            var uri = vm.Settings.GetMusicAssistantPlayersSettingsUri();
            if (uri is null)
            {
                return;
            }

            var launcher = TopLevel.GetTopLevel(this)?.Launcher;
            if (launcher is not null)
            {
                await launcher.LaunchUriAsync(uri);
            }
        }
        catch (Exception ex)
        {
            if (DataContext is MainWindowViewModel vm)
            {
                vm.PlaybackBar.StatusError = $"Could not open Music Assistant: {ex.Message}";
            }
        }
    }
}
