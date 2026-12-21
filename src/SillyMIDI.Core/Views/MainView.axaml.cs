using Avalonia.Controls;
using Avalonia.Input;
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
}
