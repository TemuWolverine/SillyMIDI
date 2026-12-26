using CommunityToolkit.Mvvm.Input;

namespace SillyMIDI.ViewModels;

public sealed partial class LibraryHubViewModel : PageViewModelBase
{
    private readonly Action<SidebarNavDestination> _navigate;

    public LibraryHubViewModel(Action<SidebarNavDestination> navigate)
    {
        ArgumentNullException.ThrowIfNull(navigate);
        _navigate = navigate;
        Title = "Library";
    }

    [RelayCommand]
    private void OpenDestination(SidebarNavDestination destination) => _navigate(destination);
}
