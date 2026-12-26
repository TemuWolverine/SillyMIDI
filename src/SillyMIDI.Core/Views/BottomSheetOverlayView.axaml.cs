using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class BottomSheetOverlayView : UserControl
{
    public BottomSheetOverlayView()
    {
        InitializeComponent();
    }

    public void Show(IReadOnlyList<BottomSheetMenuItem> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        SheetItems.ItemsSource = items;
        IsVisible = true;
        SheetPanel.Classes.Remove("Open");

        Dispatcher.UIThread.Post(() =>
        {
            SheetPanel.Classes.Add("Open");
        }, DispatcherPriority.Render);
    }

    public void Hide()
    {
        SheetPanel.Classes.Remove("Open");
        IsVisible = false;
        SheetItems.ItemsSource = null;
    }

    private void OnBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        Hide();
        e.Handled = true;
    }

    private void OnItemClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: BottomSheetMenuItem item } && item.IsEnabled)
        {
            Hide();
            if (item.Command is { } command && command.CanExecute(null))
            {
                command.Execute(null);
            }
        }
    }
}
