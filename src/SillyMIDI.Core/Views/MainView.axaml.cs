using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class MainView : UserControl
{
    private MainWindowViewModel? _subscribedViewModel;
    private bool? _mountedMobileShell;

    public MainView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += OnSizeChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        AttachViewModel(DataContext as MainWindowViewModel);
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        AttachViewModel(DataContext as MainWindowViewModel);
        if (_subscribedViewModel is not null && Bounds.Width > 0)
        {
            _subscribedViewModel.UpdateViewportWidth(Bounds.Width);
        }

        SyncShellHost();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        DetachViewModel();
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        _subscribedViewModel?.UpdateViewportWidth(e.NewSize.Width);
    }

    private void AttachViewModel(MainWindowViewModel? vm)
    {
        if (ReferenceEquals(_subscribedViewModel, vm))
        {
            SyncShellHost();
            return;
        }

        DetachViewModel();
        if (vm is not null)
        {
            _subscribedViewModel = vm;
            vm.PropertyChanged += OnViewModelPropertyChanged;
            if (Bounds.Width > 0)
            {
                vm.UpdateViewportWidth(Bounds.Width);
            }
        }

        SyncShellHost();
    }

    private void DetachViewModel()
    {
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _subscribedViewModel = null;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainWindowViewModel.ShowDesktopShellInMainView)
            or nameof(MainWindowViewModel.ShowMobileShellInMainView)
            or nameof(MainWindowViewModel.IsAuthenticated)
            or nameof(MainWindowViewModel.IsDesktopMiniPlayerActive)
            or nameof(MainWindowViewModel.IsCompactShellActive))
        {
            SyncShellHost();
        }
    }

    private void SyncShellHost()
    {
        if (_subscribedViewModel is not { } vm)
        {
            ShellHost.Content = null;
            _mountedMobileShell = null;
            return;
        }

        if (vm.ShowMobileShellInMainView)
        {
            if (_mountedMobileShell != true)
            {
                ShellHost.Content = new MobileShellView();
                _mountedMobileShell = true;
            }
        }
        else if (vm.ShowDesktopShellInMainView)
        {
            if (_mountedMobileShell != false)
            {
                ShellHost.Content = new DesktopShellView();
                _mountedMobileShell = false;
            }
        }
        else
        {
            ShellHost.Content = null;
            _mountedMobileShell = null;
        }
    }
}
