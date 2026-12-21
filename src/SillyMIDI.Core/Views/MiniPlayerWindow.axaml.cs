using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SillyMIDI.Views;

public partial class MiniPlayerWindow : Window
{
    public event Action? RestoreRequested;

    public MiniPlayerWindow()
    {
        InitializeComponent();
    }

    private void OnRestoreClick(object? sender, RoutedEventArgs e)
    {
        RestoreRequested?.Invoke();
    }
}
