using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class LoginViewModel : ObservableObject
{
    private readonly IMusicAssistantService _service;
    private readonly Action<string, string> _onAuthenticated;

    public LoginViewModel(IMusicAssistantService service, Action<string, string> onAuthenticated, string? initialServerUrl = null)
    {
        _service = service;
        _onAuthenticated = onAuthenticated;
        _serverUrl = initialServerUrl ?? string.Empty;
    }

    [ObservableProperty]
    private string _serverUrl;

    [ObservableProperty]
    private string _username = string.Empty;

    [ObservableProperty]
    private string _password = string.Empty;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string? _errorMessage;

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasError));
    }

    [RelayCommand]
    private async Task SignInAsync()
    {
        if (IsBusy)
        {
            return;
        }

        ErrorMessage = null;
        if (string.IsNullOrWhiteSpace(ServerUrl))
        {
            ErrorMessage = "Enter your Music Assistant server address (for example 10.0.1.20:8095).";
            return;
        }

        if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrWhiteSpace(Password))
        {
            ErrorMessage = "Enter both your username and password.";
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _service.LoginWithCredentialsAsync(ServerUrl, Username, Password);
            if (!result.Success || string.IsNullOrWhiteSpace(result.Token))
            {
                ErrorMessage = result.ErrorMessage ?? "Sign-in failed.";
                return;
            }

            var server = _service.CurrentServerUrl ?? ImageUrlHelper.NormalizeHost(ServerUrl);
            Password = string.Empty;
            _onAuthenticated(server, result.Token);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
