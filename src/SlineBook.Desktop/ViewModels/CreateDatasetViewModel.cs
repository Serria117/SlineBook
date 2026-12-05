using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Policies;
using SlineBook.Domain.Policies;
using SlineBook.Regimes.Catalog;

namespace SlineBook.Desktop.ViewModels;

/// <summary>
/// "Thêm dữ liệu": always for an existing company. Any regime may be combined with any start date (decision 2026-12-05).
/// Step 1: company, alias, regime, dates. Step 2: "Thiết lập nghiệp vụ" (sectors, inventory, VAT… — decisions Q1–Q5).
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
    [NotifyPropertyChangedFor(nameof(SuggestedAccountsAvailable), nameof(InventorySystems))]
    private RegimeDescriptor? _selectedRegime;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStep1), nameof(IsStep2))]
    private int _step = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CostingVisible))]
    private bool _sectorTrade = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CostingVisible))]
    private bool _sectorService;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CostingVisible))]
    private bool _sectorManufacturing;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CostingVisible))]
    private bool _sectorConstruction;

    [ObservableProperty]
    private InventorySystem _inventorySystem = InventorySystem.Perpetual;

    [ObservableProperty]
    private InventoryCostingMethod _inventoryCosting = InventoryCostingMethod.PeriodAverage;

    [ObservableProperty]
    private InventoryCostingScope _inventoryCostingScope = InventoryCostingScope.Uniform;

    [ObservableProperty]
    private VatMethod _vatMethod = VatMethod.Deduction;

    [ObservableProperty]
    private VatFilingPeriod _vatFilingPeriod = VatFilingPeriod.Quarterly;

    [ObservableProperty]
    private FxOutflowRate _fxOutflowRate = FxOutflowRate.MovingAverage;

    [ObservableProperty]
    private DepreciationMethod _depreciation = DepreciationMethod.StraightLine;

    [ObservableProperty]
    private CostingPeriod _costingPeriod = CostingPeriod.Month;

    [ObservableProperty]
    private CostingMethod _costingMethod = CostingMethod.Simple;

    [ObservableProperty]
    private int _quantityDecimals = 2;

    [ObservableProperty]
    private int _unitPriceDecimals;

    [ObservableProperty]
    private int _foreignAmountDecimals = 2;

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

    public IReadOnlyList<int> DecimalChoices { get; } = Enumerable.Range(0, 7).ToList();

    public bool IsStep1 => Step == 1;

    public bool IsStep2 => Step == 2;

    /// <summary>TT99: periodic inventory is not offered (accounts 611/631 abolished in the v2 workbook; DECISION NEEDED in PolicyRules).</summary>
    public IReadOnlyList<PolicyOption<InventorySystem>> InventorySystems =>
        PolicyTexts.InventorySystems.Where(o => PolicyRules.IsInventorySystemAllowed(SelectedRegime?.Code ?? string.Empty, o.Value)).ToList();

    public IReadOnlyList<PolicyOption<InventoryCostingMethod>> InventoryCostingMethods { get; } = PolicyTexts.InventoryCostingMethods;

    public IReadOnlyList<PolicyOption<InventoryCostingScope>> InventoryCostingScopes { get; } = PolicyTexts.InventoryCostingScopes;

    public IReadOnlyList<PolicyOption<VatMethod>> VatMethods { get; } = PolicyTexts.VatMethods;

    public IReadOnlyList<PolicyOption<VatFilingPeriod>> VatFilingPeriods { get; } = PolicyTexts.VatFilingPeriods;

    public IReadOnlyList<PolicyOption<FxOutflowRate>> FxOutflowRates { get; } = PolicyTexts.FxOutflowRates;

    public IReadOnlyList<PolicyOption<DepreciationMethod>> DepreciationMethods { get; } = PolicyTexts.DepreciationMethods;

    public IReadOnlyList<PolicyOption<CostingPeriod>> CostingPeriods { get; } = PolicyTexts.CostingPeriods;

    public IReadOnlyList<PolicyOption<CostingMethod>> CostingMethods { get; } = PolicyTexts.CostingMethods;

    /// <summary>Giá thành settings only matter for manufacturing and construction.</summary>
    public bool CostingVisible => SectorManufacturing || SectorConstruction;

    public BusinessSector Sectors =>
        (SectorTrade ? BusinessSector.Trade : 0) | (SectorService ? BusinessSector.Service : 0)
        | (SectorManufacturing ? BusinessSector.Manufacturing : 0) | (SectorConstruction ? BusinessSector.Construction : 0);

    partial void OnSelectedRegimeChanged(RegimeDescriptor? value)
    {
        if (!PolicyRules.IsInventorySystemAllowed(value?.Code ?? string.Empty, InventorySystem))
        {
            InventorySystem = InventorySystem.Perpetual;
        }
    }

    [RelayCommand]
    private void Next()
    {
        Error = null;
        if (SelectedCompany is null)
        {
            Error = AppMessages.CompanyRequired;
            return;
        }

        if (string.IsNullOrWhiteSpace(Alias))
        {
            Error = AppMessages.AliasRequired;
            return;
        }

        Step = 2;
    }

    [RelayCommand]
    private void Back()
    {
        Error = null;
        Step = 1;
    }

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
                SuggestedAccountsAvailable && IncludeSuggestedAccounts,
                new InitialPolicies(
                    Sectors,
                    InventorySystem,
                    InventoryCosting,
                    InventoryCostingScope,
                    VatMethod,
                    VatFilingPeriod,
                    FxOutflowRate,
                    Depreciation,
                    CostingPeriod,
                    CostingMethod,
                    QuantityDecimals,
                    UnitPriceDecimals,
                    ForeignAmountDecimals)));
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
