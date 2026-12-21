using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class LoginViewModel : ObservableObject
{
    private readonly IMusicAssistantService _service;

    public LoginViewModel(IMusicAssistantService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        _service = service;
        ServerUrl = string.Empty;
    }

    public event Action<string, string>? Authenticated;

    [ObservableProperty]
    public partial string ServerUrl { get; set; }

    [ObservableProperty]
    public partial string Username { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Password { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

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
            Authenticated?.Invoke(server, result.Token);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
