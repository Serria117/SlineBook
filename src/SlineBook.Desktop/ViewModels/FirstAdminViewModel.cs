using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Auth;
using SlineBook.Application.Common;

namespace SlineBook.Desktop.ViewModels;

public sealed partial class FirstAdminViewModel(ICommandHandler<CreateFirstAdminCommand, Result<Guid>> createAdmin) : ObservableObject
{
    [ObservableProperty]
    private string _userName = "admin";

    [ObservableProperty]
    private string _displayName = "Quản trị hệ thống";

    [ObservableProperty]
    private string? _error;

    public string Password { get; set; } = string.Empty;

    public string ConfirmPassword { get; set; } = string.Empty;

    /// <summary>Set after a successful save so the dialog can pre-fill the login form.</summary>
    public string? CreatedUserName { get; private set; }

    public event EventHandler? Completed;

    [RelayCommand]
    private async Task CreateAsync()
    {
        var result = await createAdmin.HandleAsync(new CreateFirstAdminCommand(UserName, DisplayName, Password, ConfirmPassword));
        if (result.IsFailure)
        {
            Error = result.Error!.Message;
            return;
        }

        CreatedUserName = UserName.Trim().ToLowerInvariant();
        Completed?.Invoke(this, EventArgs.Empty);
    }
}
