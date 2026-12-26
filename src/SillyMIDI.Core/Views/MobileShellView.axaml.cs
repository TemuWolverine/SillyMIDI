using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class MobileShellView : UserControl
{
    public MobileShellView()
    {
        InitializeComponent();
    }

    public void ShowBottomSheet(IReadOnlyList<BottomSheetMenuItem> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        BottomSheetItems.ItemsSource = items;
        BottomSheetOverlay.IsVisible = true;
        BottomSheetPanel.Classes.Remove("Open");

        Dispatcher.UIThread.Post(() =>
        {
            BottomSheetPanel.Classes.Add("Open");
        }, DispatcherPriority.Render);
    }

    public void HideBottomSheet()
    {
        BottomSheetPanel.Classes.Remove("Open");
        BottomSheetOverlay.IsVisible = false;
        BottomSheetItems.ItemsSource = null;
    }

    private void OnBottomSheetBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        HideBottomSheet();
        e.Handled = true;
    }

    private void OnBottomSheetItemClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: BottomSheetMenuItem item } && item.IsEnabled)
        {
            HideBottomSheet();
            if (item.Command is { } command && command.CanExecute(null))
            {
                command.Execute(null);
            }
        }
    }
}
