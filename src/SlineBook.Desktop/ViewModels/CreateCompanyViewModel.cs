using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Partners;

namespace SlineBook.Desktop.ViewModels;

public sealed partial class CreateCompanyViewModel(
    ICommandHandler<CreateCompanyCommand, Result<CompanyOption>> createCompany,
    IQueryHandler<LookupTaxCodeQuery, Result<TaxCodeInfo?>> lookupTaxCode) : ObservableObject
{
    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanLookup))]
    [NotifyCanExecuteChangedFor(nameof(LookupTaxCodeCommand))]
    private string _taxCode = string.Empty;

    [ObservableProperty]
    private string _address = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanLookup))]
    [NotifyPropertyChangedFor(nameof(LookupButtonText))]
    [NotifyCanExecuteChangedFor(nameof(LookupTaxCodeCommand))]
    private bool _isLookingUp;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLookupNotice))]
    private string? _lookupNotice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _error;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    private bool _isBusy;

    public bool HasLookupNotice => !string.IsNullOrWhiteSpace(LookupNotice);

    public bool HasError => !string.IsNullOrWhiteSpace(Error);

    public bool CanLookup => !IsLookingUp && !string.IsNullOrWhiteSpace(TaxCode);

    public string LookupButtonText => IsLookingUp ? UiText.LookingUpTaxCode : UiText.LookupTaxCode;

    public Func<string, string, bool>? ConfirmOverwrite { get; set; }

    public CompanyOption? Created { get; private set; }

    public event EventHandler? Completed;

    [RelayCommand(CanExecute = nameof(CanLookup))]
    private async Task LookupTaxCodeAsync()
    {
        Error = null;
        LookupNotice = null;
        IsLookingUp = true;
        try
        {
            var result = await lookupTaxCode.HandleAsync(new LookupTaxCodeQuery(TaxCode));
            if (result.IsFailure)
            {
                Error = result.Error!.Message;
                return;
            }

            var info = result.Value;
            if (info is null)
            {
                Error = UiText.TaxLookupNotFound;
                return;
            }

            var wouldOverwrite =
                (!string.IsNullOrWhiteSpace(Name) && !string.Equals(Name.Trim(), info.Name.Trim(), StringComparison.Ordinal)) ||
                (!string.IsNullOrWhiteSpace(Address) && !string.IsNullOrWhiteSpace(info.Address) && !string.Equals(Address.Trim(), info.Address.Trim(), StringComparison.Ordinal));

            if (wouldOverwrite && ConfirmOverwrite?.Invoke(UiText.ConfirmOverwriteFromTaxCode, UiText.LookupTaxCode) != true)
            {
                return;
            }

            Name = info.Name;
            if (!string.IsNullOrWhiteSpace(info.Address))
            {
                Address = info.Address;
            }

            LookupNotice = !string.IsNullOrWhiteSpace(info.Status) && !info.Status.Contains("đang hoạt động", StringComparison.OrdinalIgnoreCase)
                ? string.Format(CultureInfo.CurrentCulture, UiText.TaxLookupInactiveWarning, info.Status)
                : UiText.TaxLookupApplied;
        }
        finally
        {
            IsLookingUp = false;
        }
    }

    private bool CanCreate() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private async Task CreateAsync()
    {
        Error = null;
        IsBusy = true;
        try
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
        finally
        {
            IsBusy = false;
        }
    }
}
