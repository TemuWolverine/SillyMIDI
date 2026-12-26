using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class DesktopShellView : UserControl
{
    public DesktopShellView()
    {
        InitializeComponent();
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
