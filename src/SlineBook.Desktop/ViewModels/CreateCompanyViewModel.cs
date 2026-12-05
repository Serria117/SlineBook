using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;

namespace SlineBook.Desktop.ViewModels;

public sealed partial class CreateCompanyViewModel(ICommandHandler<CreateCompanyCommand, Result<CompanyOption>> createCompany) : ObservableObject
{
    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _taxCode = string.Empty;

    [ObservableProperty]
    private string _address = string.Empty;

    [ObservableProperty]
    private string? _error;

    public CompanyOption? Created { get; private set; }

    public event EventHandler? Completed;

    [RelayCommand]
    private async Task CreateAsync()
    {
        var result = await createCompany.HandleAsync(new CreateCompanyCommand(
            Name,
            string.IsNullOrWhiteSpace(TaxCode) ? null : TaxCode.Trim(),
            string.IsNullOrWhiteSpace(Address) ? null : Address.Trim()));
        if (result.IsFailure)
        {
            Error = result.Error!.Message;
            return;
        }

        Created = result.Value;
        Completed?.Invoke(this, EventArgs.Empty);
    }
}
