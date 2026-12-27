using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SillyMIDI.Behaviors;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnSettingsKeyDown, RoutingStrategies.Tunnel);
    }

    private async void OnSettingsKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not SettingsViewModel { IsRecordingShortcut: true } vm)
        {
            return;
        }

        // Ignore bare modifier presses so the user can finish pressing a chord.
        if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or
            Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.None)
        {
            e.Handled = true;
            return;
        }

        e.Handled = true;

        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            vm.CancelRecordingShortcut();
            return;
        }

        var parts = new List<string>(4);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) parts.Add("Ctrl");
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        parts.Add(e.Key.ToString());

        await vm.CaptureShortcutKeyAsync(string.Join('+', parts));
    }

    private async void OnCopyPairingTokenClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel vm)
        {
            await SendspinPairingUiHelper.CopyPairingTokenAsync(this, vm);
        }
    }

    private async void OnOpenMusicAssistantClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel vm)
        {
            await SendspinPairingUiHelper.OpenMusicAssistantSettingsAsync(this, vm, msg => vm.SendspinActionMessage = msg);
        }
    }
}
