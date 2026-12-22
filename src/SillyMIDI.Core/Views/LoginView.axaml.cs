using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.Services.Discovery;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class LoginView : UserControl
{
    public LoginView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LoginViewModel vm)
        {
            vm.StartDiscovery();
        }
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LoginViewModel vm)
        {
            vm.StopDiscovery();
        }
    }

    private void OnDiscoveredServerClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LoginViewModel vm && sender is Button { DataContext: DiscoveredServer server })
        {
            vm.SelectServerCommand.Execute(server);
        }
    }
}
