using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Controls;

public partial class LibraryFilterBar : UserControl
{
    public LibraryFilterBar()
    {
        InitializeComponent();
    }

    private void OnFiltersFlyoutClosed(object? sender, EventArgs e)
    {
        if (DataContext is LibraryPageViewModelBase vm)
        {
            vm.CloseGenreDropdown();
        }
    }

    private void OnGenreDropdownCheckedChanged(object? sender, RoutedEventArgs e)
    {
        if (GenreDropdownToggle.IsChecked == true)
        {
            Dispatcher.UIThread.Post(() => GenreSearchBox.Focus(), DispatcherPriority.Input);
        }
    }
}
