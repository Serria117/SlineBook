using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Regimes.Catalog;

namespace SlineBook.Desktop.ViewModels;

/// <summary>
/// "Thêm dữ liệu": always for an existing company. Any regime may be combined with any start date (decision 2026-12-05).
/// </summary>
public sealed partial class CreateDatasetViewModel(
    IQueryHandler<ListCompaniesQuery, Result<IReadOnlyList<CompanyOption>>> listCompanies,
    ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>> createDataset,
    IRegimeCatalog regimes) : ObservableObject
{
    [ObservableProperty]
    private CompanyOption? _selectedCompany;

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

    /// <summary>Only TT99 has "(Doanh nghiệp tự chi tiết)" suggested detail accounts (decision D10).</summary>
    public bool SuggestedAccountsAvailable => SelectedRegime?.Code == "TT99";

    public CreatedDataset? Created { get; private set; }

    public event EventHandler? Completed;

    public async Task LoadAsync(Guid? preselectedCompanyId)
    {
        SelectedRegime = Regimes.Count > 0 ? Regimes[0] : null;
        var result = await listCompanies.HandleAsync(new ListCompaniesQuery());
        if (result.IsSuccess)
        {
            foreach (var company in result.Value)
            {
                Companies.Add(company);
            }
        }

        SelectedCompany = Companies.FirstOrDefault(c => c.Id == preselectedCompanyId) ?? (Companies.Count > 0 ? Companies[0] : null);
    }

    private bool CanCreate() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private async Task CreateAsync()
    {
        Error = null;
        if (SelectedCompany is null)
        {
            Error = AppMessages.CompanyRequired;
            return;
        }

        IsBusy = true;
        try
        {
            var result = await createDataset.HandleAsync(new CreateDatasetCommand(
                SelectedCompany.Id,
                Alias,
                SelectedRegime?.Code ?? string.Empty,
                DateOnly.FromDateTime(StartDate),
                FiscalYearStartMonth,
                SuggestedAccountsAvailable && IncludeSuggestedAccounts));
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
