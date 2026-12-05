using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Regimes.Catalog;

namespace SlineBook.Desktop.ViewModels;

/// <summary>
/// "Tạo dữ liệu mới": choose an existing company or enter a new one, then alias, regime and start date.
/// Any regime may be combined with any start date (decision 2026-12-05).
/// </summary>
public sealed partial class CreateDatasetViewModel(
    IQueryHandler<ListCompaniesQuery, Result<IReadOnlyList<CompanyOption>>> listCompanies,
    ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>> createDataset,
    IRegimeCatalog regimes) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNewCompany))]
    private bool _useExistingCompany;

    [ObservableProperty]
    private CompanyOption? _selectedCompany;

    [ObservableProperty]
    private string _companyName = string.Empty;

    [ObservableProperty]
    private string _taxCode = string.Empty;

    [ObservableProperty]
    private string _address = string.Empty;

    [ObservableProperty]
    private string _alias = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SuggestedAccountsAvailable))]
    private RegimeDescriptor? _selectedRegime;

    [ObservableProperty]
    private DateTime _startDate = new(DateTime.Today.Year, 1, 1);

    [ObservableProperty]
    private int _fiscalYearStartMonth = 1;

    [ObservableProperty]
    private bool _includeSuggestedAccounts;

    [ObservableProperty]
    private string? _error;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    private bool _isBusy;

    public ObservableCollection<CompanyOption> Companies { get; } = [];

    public IReadOnlyList<RegimeDescriptor> Regimes { get; } = regimes.GetAvailable();

    public IReadOnlyList<int> Months { get; } = Enumerable.Range(1, 12).ToList();

    public bool IsNewCompany
    {
        get => !UseExistingCompany;
        set => UseExistingCompany = !value;
    }

    /// <summary>Only TT99 has "(Doanh nghiệp tự chi tiết)" suggested detail accounts (decision D10).</summary>
    public bool SuggestedAccountsAvailable => SelectedRegime?.Code == "TT99";

    public CreatedDataset? Created { get; private set; }

    public event EventHandler? Completed;

    public async Task LoadAsync()
    {
        SelectedRegime = Regimes.FirstOrDefault();
        var result = await listCompanies.HandleAsync(new ListCompaniesQuery());
        if (result.IsSuccess)
        {
            foreach (var company in result.Value)
            {
                Companies.Add(company);
            }
        }

        UseExistingCompany = Companies.Count > 0;
        SelectedCompany = Companies.FirstOrDefault();
    }

    private bool CanCreate() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private async Task CreateAsync()
    {
        Error = null;
        IsBusy = true;
        try
        {
            var command = new CreateDatasetCommand(
                UseExistingCompany ? SelectedCompany?.Id : null,
                UseExistingCompany ? null : new NewCompanyInput(CompanyName, NullIfBlank(TaxCode), NullIfBlank(Address)),
                Alias,
                SelectedRegime?.Code ?? string.Empty,
                DateOnly.FromDateTime(StartDate),
                FiscalYearStartMonth,
                SuggestedAccountsAvailable && IncludeSuggestedAccounts);

            var result = await createDataset.HandleAsync(command);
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

    private static string? NullIfBlank(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
