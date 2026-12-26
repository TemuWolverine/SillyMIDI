using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.Behaviors;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class DesktopShellView : UserControl, IBottomSheetMenuHost
{
    public DesktopShellView()
    {
        InitializeComponent();
    }

    public void ShowBottomSheet(IReadOnlyList<BottomSheetMenuItem> items) =>
        BottomSheetOverlay.Show(items);

    private void OnDrawerSaveQueueClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && sender is Control anchor)
        {
            SaveQueueFlyoutHelper.Open(anchor, vm.NowPlaying);
        }
    }

    private async void OnBannerCopyPairingTokenClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            await SendspinPairingUiHelper.CopyPairingTokenAsync(this, vm.Settings);
        }
    }

    private async void OnBannerOpenMusicAssistantClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            await SendspinPairingUiHelper.OpenMusicAssistantSettingsAsync(this, vm.Settings, msg => vm.PlaybackBar.StatusError = msg);
        }
    }
}
