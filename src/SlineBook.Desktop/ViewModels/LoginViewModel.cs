using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Auth;
using SlineBook.Application.Common;
using SlineBook.Application.Connections;
using SlineBook.Application.Datasets;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Desktop.Services;
using SlineBook.Domain.Common;
using SlineBook.Domain.Master;
using SlineBook.Domain.Policies;

namespace SlineBook.Desktop.ViewModels;

/// <summary>A company ("đơn vị làm việc") displayed in the left workspace pane.</summary>
public sealed record CompanyItem(
    Guid Id,
    string Name,
    string? TaxCode,
    string? Address,
    int DatasetCount)
{
    public string Initials { get; } = ComputeInitials(Name);

    public string TaxCodeDisplay => string.IsNullOrWhiteSpace(TaxCode) ? UiText.NoTaxCode : $"MST: {TaxCode}";

    public string DatasetCountDisplay => string.Format(CultureInfo.CurrentCulture, UiText.DatasetCountFormat, DatasetCount);

    public bool HasAddress => !string.IsNullOrWhiteSpace(Address);

    public string SearchIndex { get; } = SearchText.Normalize($"{Name} {TaxCode} {Address}");

    private static string ComputeInitials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return "DN";
        }

        if (parts.Length == 1)
        {
            return parts[0].Length >= 2
                ? parts[0][..2].ToUpperInvariant()
                : parts[0].ToUpperInvariant();
        }

        return string.Concat(char.ToUpperInvariant(parts[0][0]), char.ToUpperInvariant(parts[^1][0]));
    }
}

/// <summary>A dataset of the selected company, as listed in the right workspace pane.</summary>
public sealed record DatasetItem(
    Guid Id,
    string Alias,
    string RegimeCode,
    string DatabaseName,
    string StartDate,
    string SectorsDisplay,
    string VatMethodDisplay,
    string LastChangedDate,
    bool IsProvisioning)
{
    public string Detail => $"Bắt đầu {StartDate} · {DatabaseName}";

    public string SearchIndex { get; } = SearchText.Normalize($"{Alias} {DatabaseName} {RegimeCode} {SectorsDisplay}");
}

/// <summary>
/// Resizable 2-stage login and company/dataset workspace selector:
/// Stage 1: sign in with user name and password (with PostgreSQL connection card).
/// Stage 2: searchable master-detail selector for companies ("đơn vị làm việc") and their datasets.
/// </summary>
public sealed partial class LoginViewModel(
    IConnectionProfileStore profiles,
    ILoginCredentialStore loginCredentials,
    IConnectionTester tester,
    IServerConnection serverConnection,
    IMasterDatabaseManager master,
    ICommandHandler<LoginCommand, Result<SignedInUser>> login,
    IQueryHandler<ListCompaniesQuery, Result<IReadOnlyList<CompanyOption>>> listCompanies,
    IQueryHandler<ListDatasetsQuery, Result<IReadOnlyList<CompanyDatasets>>> listDatasets,
    IQueryHandler<CheckDatasetUpgradeQuery, Result<DatasetUpgradeInfo>> checkUpgrade,
    ICommandHandler<UpgradeDatasetCommand, Result> upgrade,
    ICommandHandler<BackupDatasetCommand, Result<BackupDatasetResult>> backupDataset,
    IQueryHandler<OpenDatasetQuery, Result<DatasetSession>> openDataset,
    ICurrentSession session,
    IDialogService dialogs,
    ILogger<LoginViewModel> logger) : ObservableObject
{
    private readonly List<CompanyItem> _allCompanies = [];
    private readonly List<DatasetItem> _allDatasets = [];
    private ConnectionProfile? _profile;
    private string _dbPassword = string.Empty;
    private Guid? _preferredDatasetId;

    [ObservableProperty]
    private string _connectionSummary = UiText.NoConnection;

    [ObservableProperty]
    private bool _hasConnection;

    [ObservableProperty]
    private string _userName = string.Empty;

    [ObservableProperty]
    private string? _message;

    [ObservableProperty]
    private bool _messageIsError;

    [ObservableProperty]
    private bool _isPasswordVisible;

    [ObservableProperty]
    private bool _rememberLogin;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(
        nameof(SignInCommand),
        nameof(OpenCommand),
        nameof(AddCompanyCommand),
        nameof(AddDatasetCommand),
        nameof(RefreshCommand),
        nameof(RestoreDatasetCommand),
        nameof(BackupDatasetCommand),
        nameof(DeleteDatasetCommand),
        nameof(BackupAllDatasetsCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSignedOut), nameof(Greeting), nameof(UserInitials))]
    [NotifyCanExecuteChangedFor(nameof(AddCompanyCommand), nameof(AddDatasetCommand), nameof(RestoreDatasetCommand), nameof(BackupAllDatasetsCommand))]
    private SignedInUser? _user;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionSummary), nameof(HasSelectedCompany))]
    [NotifyCanExecuteChangedFor(nameof(AddDatasetCommand), nameof(RestoreDatasetCommand))]
    private CompanyItem? _selectedCompany;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionSummary))]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand))]
    private DatasetItem? _selectedDataset;

    [ObservableProperty]
    private string _companySearchText = string.Empty;

    [ObservableProperty]
    private string _datasetSearchText = string.Empty;

    [ObservableProperty]
    private string _selectedRegimeFilter = string.Empty;

    [ObservableProperty]
    private string? _datasetHint;

    [ObservableProperty]
    private string? _companyEmptyMessage;

    [ObservableProperty]
    private int _totalCompanyCount;

    [ObservableProperty]
    private int _totalDatasetCount;

    public string Password { get; set; } = string.Empty;

    public bool IsSignedIn => User is not null;

    public bool IsSignedOut => User is null;

    public bool IsAdmin => User?.IsSystemAdmin == true;

    public bool HasSelectedCompany => SelectedCompany is not null;

    public bool HasCompanies => Companies.Count > 0;

    public bool HasDatasets => Datasets.Count > 0;

    public bool HasCompanySearch => !string.IsNullOrWhiteSpace(CompanySearchText);

    public bool HasDatasetSearch => !string.IsNullOrWhiteSpace(DatasetSearchText);

    public bool CanQuickAddCompany => IsAdmin && _allCompanies.Count == 0;

    public bool CanQuickAddDataset => IsAdmin && SelectedCompany is not null && _allDatasets.Count == 0;

    public string Greeting => User is null ? string.Empty : $"{UiText.Hello} {User.DisplayName}";

    public string UserInitials
    {
        get
        {
            if (User is null || string.IsNullOrWhiteSpace(User.DisplayName))
            {
                return "?";
            }

            var parts = User.DisplayName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length == 1
                ? parts[0][..1].ToUpperInvariant()
                : string.Concat(char.ToUpperInvariant(parts[0][0]), char.ToUpperInvariant(parts[^1][0]));
        }
    }

    public string SelectionSummary => SelectedCompany is not null && SelectedDataset is not null
        ? $"{UiText.CurrentSelectionPrefix} {SelectedCompany.Name} › {SelectedDataset.Alias} ({SelectedDataset.RegimeCode})"
        : UiText.NoDatasetSelected;

    public ObservableCollection<CompanyItem> Companies { get; } = [];

    public ObservableCollection<DatasetItem> Datasets { get; } = [];

    /// <summary>Opens the connection dialog; returns the saved profile and password, or null when cancelled.</summary>
    public Func<ConnectionProfile?, string?, (ConnectionProfile Profile, string Password)?>? RequestConnection { get; set; }

    public Func<bool>? RequestFirstAdmin { get; set; }

    public Func<CompanyOption?>? RequestAddCompany { get; set; }

    public Func<Guid?, CreatedDataset?>? RequestAddDataset { get; set; }

    public Func<DatasetItem, CompanyItem?, string?>? RequestBackupFilePath { get; set; }

    public Func<CompanyItem, IReadOnlyList<DatasetItem>, RestoredDataset?>? RequestRestoreDataset { get; set; }

    public Func<CompanyItem, DatasetItem, bool>? RequestDeleteDataset { get; set; }

    public Action? RequestBackupAll { get; set; }

    public event EventHandler<DatasetSession>? DatasetOpened;

    public event EventHandler? SignedIn;

    public event EventHandler? SignedOut;

    public event EventHandler<string>? PasswordLoaded;

    partial void OnUserChanged(SignedInUser? value)
    {
        OnPropertyChanged(nameof(IsSignedIn));
        OnPropertyChanged(nameof(IsAdmin));
        OnPropertyChanged(nameof(CanQuickAddCompany));
        OnPropertyChanged(nameof(CanQuickAddDataset));
    }

    partial void OnSelectedCompanyChanged(CompanyItem? value)
    {
        OnPropertyChanged(nameof(CanQuickAddDataset));
        _ = LoadDatasetsAsync();
    }

    partial void OnCompanySearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasCompanySearch));
        ApplyCompanyFilter();
    }

    partial void OnDatasetSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasDatasetSearch));
        ApplyDatasetFilter();
    }

    partial void OnSelectedRegimeFilterChanged(string value) => ApplyDatasetFilter();

    public async Task LoadAsync()
    {
        var saved = await profiles.LoadAsync();
        var lastId = await profiles.GetLastUsedAsync();
        _profile = saved.FirstOrDefault(p => p.Id == lastId) ?? saved.FirstOrDefault();
        if (_profile is not null)
        {
            _dbPassword = await profiles.GetPasswordAsync(_profile.Id) ?? string.Empty;
        }

        UpdateConnectionSummary();

        if (await loginCredentials.LoadAsync() is { } credentials)
        {
            UserName = credentials.UserName;
            Password = credentials.Password;
            RememberLogin = true;
            PasswordLoaded?.Invoke(this, credentials.Password);
        }
    }

    /// <summary>
    /// Returns to the company/dataset step for the user already signed in (switching dataset from the shell).
    /// </summary>
    public async Task ResumeSignedInAsync(Guid? companyId, Guid? datasetId)
    {
        if (session.User is not { } user)
        {
            return;
        }

        UserName = user.UserName;
        User = user;
        _preferredDatasetId = datasetId;
        await LoadCompaniesAsync(companyId);
    }

    private void UpdateConnectionSummary()
    {
        HasConnection = _profile is not null;
        ConnectionSummary = _profile is null
            ? UiText.NoConnection
            : $"{_profile.Host}:{_profile.Port.ToString(CultureInfo.InvariantCulture)} · {_profile.Username}";
    }

    private void ShowMessage(string? text, bool isError = true)
    {
        Message = text;
        MessageIsError = isError;
    }

    [RelayCommand]
    private void TogglePasswordVisibility() => IsPasswordVisible = !IsPasswordVisible;

    [RelayCommand]
    private void ClearCompanySearch() => CompanySearchText = string.Empty;

    [RelayCommand]
    private void ClearDatasetSearch() => DatasetSearchText = string.Empty;

    [RelayCommand]
    private void SetRegimeFilter(string? regime) => SelectedRegimeFilter = regime ?? string.Empty;

    [RelayCommand]
    private void ChangeConnection()
    {
        var result = RequestConnection?.Invoke(_profile, _dbPassword);
        if (result is { } r)
        {
            _profile = r.Profile;
            _dbPassword = r.Password;
            UpdateConnectionSummary();
            ShowMessage(null);
        }
    }

    private bool CanRun() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task SignInAsync()
    {
        if (_profile is null)
        {
            ChangeConnection();
            if (_profile is null)
            {
                return;
            }
        }

        IsBusy = true;
        ShowMessage(UiText.Connecting, isError: false);
        try
        {
            var test = await tester.TestAsync(_profile, _dbPassword);
            if (!test.Success)
            {
                ShowMessage($"{UiText.CannotConnect} {test.ErrorMessage}");
                return;
            }

            serverConnection.Configure(_profile, _dbPassword);
            if (!await EnsureMasterReadyAsync())
            {
                ShowMessage(null);
                return;
            }

            ShowMessage(UiText.SigningIn, isError: false);
            var result = await login.HandleAsync(new LoginCommand(UserName, Password));
            if (result.IsFailure)
            {
                ShowMessage(result.Error!.Message);
                return;
            }

            if (RememberLogin)
            {
                await loginCredentials.SaveAsync(UserName, Password);
            }
            else
            {
                await loginCredentials.ClearAsync();
            }

            ShowMessage(null);
            User = result.Value;
            SignedIn?.Invoke(this, EventArgs.Empty);
            await LoadCompaniesAsync(selectId: null);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Sign-in failed");
            ShowMessage(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Creates or upgrades sline_master after confirmation, and creates the first admin when none exists.</summary>
    private async Task<bool> EnsureMasterReadyAsync()
    {
        var status = await master.GetStatusAsync();
        if (!status.Exists && !dialogs.Confirm(UiText.MasterMissing, UiText.MasterMissingTitle))
        {
            return false;
        }

        if (status.Exists && status.PendingMigrations.Count > 0
            && !dialogs.Confirm(string.Format(CultureInfo.CurrentCulture, UiText.MasterUpgrade, status.PendingMigrations.Count), UiText.MasterUpgradeTitle))
        {
            return false;
        }

        if (!status.Exists || status.PendingMigrations.Count > 0)
        {
            await master.InitializeAsync();
            status = await master.GetStatusAsync();
        }

        return status.HasAdministrator || (RequestFirstAdmin?.Invoke() ?? false);
    }

    [RelayCommand]
    private void SignOut()
    {
        session.SignOut();
        User = null;
        _allCompanies.Clear();
        _allDatasets.Clear();
        Companies.Clear();
        Datasets.Clear();
        TotalCompanyCount = 0;
        TotalDatasetCount = 0;
        SelectedCompany = null;
        SelectedDataset = null;
        CompanySearchText = string.Empty;
        DatasetSearchText = string.Empty;
        SelectedRegimeFilter = string.Empty;
        DatasetHint = null;
        CompanyEmptyMessage = null;
        IsPasswordVisible = false;
        Password = string.Empty;
        ShowMessage(null);
        OnPropertyChanged(nameof(HasCompanies));
        OnPropertyChanged(nameof(HasDatasets));
        SignedOut?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RefreshAsync()
    {
        var companyId = SelectedCompany?.Id;
        _preferredDatasetId = SelectedDataset?.Id;
        ShowMessage(null);
        await LoadCompaniesAsync(companyId);
    }

    private async Task LoadCompaniesAsync(Guid? selectId)
    {
        var result = await listCompanies.HandleAsync(new ListCompaniesQuery());
        _allCompanies.Clear();
        Companies.Clear();
        if (result.IsFailure)
        {
            ShowMessage(result.Error!.Message);
            TotalCompanyCount = 0;
            OnPropertyChanged(nameof(HasCompanies));
            OnPropertyChanged(nameof(CanQuickAddCompany));
            return;
        }

        foreach (var company in result.Value)
        {
            _allCompanies.Add(new CompanyItem(
                company.Id,
                company.Name,
                company.TaxCode,
                company.Address,
                company.DatasetCount));
        }

        TotalCompanyCount = _allCompanies.Count;
        OnPropertyChanged(nameof(CanQuickAddCompany));
        BackupAllDatasetsCommand.NotifyCanExecuteChanged();
        ApplyCompanyFilter(selectId);
    }

    private void ApplyCompanyFilter(Guid? preferredSelectId = null)
    {
        var keepId = preferredSelectId ?? SelectedCompany?.Id;
        var terms = SearchText.Terms(CompanySearchText);

        var filtered = terms.Length == 0
            ? _allCompanies
            : _allCompanies.Where(c => terms.All(t => c.SearchIndex.Contains(t, StringComparison.Ordinal))).ToList();

        Companies.Clear();
        foreach (var company in filtered)
        {
            Companies.Add(company);
        }

        OnPropertyChanged(nameof(HasCompanies));
        CompanyEmptyMessage = _allCompanies.Count == 0
            ? (IsAdmin ? UiText.NoCompanyAdmin : UiText.NoCompanyUser)
            : (Companies.Count == 0 ? UiText.NoCompanyMatch : null);

        SelectedCompany = Companies.FirstOrDefault(c => c.Id == keepId)
            ?? (Companies.Count > 0 ? Companies[0] : null);

        if (SelectedCompany is null)
        {
            _allDatasets.Clear();
            Datasets.Clear();
            TotalDatasetCount = 0;
            SelectedDataset = null;
            OnPropertyChanged(nameof(HasDatasets));
            OnPropertyChanged(nameof(CanQuickAddDataset));
            DatasetHint = _allCompanies.Count == 0
                ? (IsAdmin ? UiText.NoCompanyAdmin : UiText.NoCompanyUser)
                : UiText.SelectCompanyPrompt;
        }
    }

    private async Task LoadDatasetsAsync(Guid? selectId = null)
    {
        _allDatasets.Clear();
        Datasets.Clear();
        SelectedDataset = null;
        TotalDatasetCount = 0;
        OnPropertyChanged(nameof(HasDatasets));
        OnPropertyChanged(nameof(CanQuickAddDataset));

        if (SelectedCompany is null || User is null)
        {
            DatasetHint = _allCompanies.Count == 0
                ? (IsAdmin ? UiText.NoCompanyAdmin : UiText.NoCompanyUser)
                : UiText.SelectCompanyPrompt;
            return;
        }

        selectId ??= _preferredDatasetId;
        _preferredDatasetId = null;
        var result = await listDatasets.HandleAsync(new ListDatasetsQuery(SelectedCompany.Id));
        if (result.IsFailure)
        {
            ShowMessage(result.Error!.Message);
            return;
        }

        foreach (var d in result.Value.SelectMany(c => c.Datasets))
        {
            _allDatasets.Add(new DatasetItem(
                d.Id,
                d.Alias,
                d.RegimeCode,
                d.DatabaseName,
                d.AccountingStartDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                FormatSectors(d.Sectors),
                d.VatMethod == VatMethod.DirectOnRevenue ? UiText.VatDirect : UiText.VatDeduction,
                d.LastChangedAt.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                d.Status == DatasetStatus.Provisioning));
        }

        TotalDatasetCount = _allDatasets.Count;
        OnPropertyChanged(nameof(CanQuickAddDataset));
        ApplyDatasetFilter(selectId);
    }

    private void ApplyDatasetFilter(Guid? preferredSelectId = null)
    {
        var keepId = preferredSelectId ?? SelectedDataset?.Id;
        var terms = SearchText.Terms(DatasetSearchText);
        var regime = SelectedRegimeFilter;

        var filtered = _allDatasets.Where(d =>
            (string.IsNullOrEmpty(regime) || string.Equals(d.RegimeCode, regime, StringComparison.OrdinalIgnoreCase))
            && (terms.Length == 0 || terms.All(t => d.SearchIndex.Contains(t, StringComparison.Ordinal))))
            .ToList();

        Datasets.Clear();
        foreach (var dataset in filtered)
        {
            Datasets.Add(dataset);
        }

        OnPropertyChanged(nameof(HasDatasets));
        DatasetHint = _allDatasets.Count == 0
            ? (IsAdmin ? UiText.NoDatasetAdmin : UiText.NoDatasetUser)
            : (Datasets.Count == 0 ? UiText.NoDatasetMatch : null);

        SelectedDataset = Datasets.FirstOrDefault(d => d.Id == keepId)
            ?? (Datasets.Count > 0 ? Datasets[0] : null);
    }

    private static string FormatSectors(BusinessSector sectors)
    {
        var names = new List<string>(4);
        if (sectors.HasFlag(BusinessSector.Trade))
        {
            names.Add(UiText.SectorTrade);
        }

        if (sectors.HasFlag(BusinessSector.Service))
        {
            names.Add(UiText.SectorService);
        }

        if (sectors.HasFlag(BusinessSector.Manufacturing))
        {
            names.Add(UiText.SectorManufacturing);
        }

        if (sectors.HasFlag(BusinessSector.Construction))
        {
            names.Add(UiText.SectorConstruction);
        }

        return names.Count == 0 ? UiText.SectorTrade : string.Join(", ", names);
    }

    private bool CanAddCompany() => !IsBusy && IsAdmin;

    [RelayCommand(CanExecute = nameof(CanAddCompany))]
    private async Task AddCompanyAsync()
    {
        if (RequestAddCompany?.Invoke() is { } created)
        {
            CompanySearchText = string.Empty;
            await LoadCompaniesAsync(created.Id);
        }
    }

    private bool CanAddDataset() => !IsBusy && IsAdmin && SelectedCompany is not null;

    [RelayCommand(CanExecute = nameof(CanAddDataset))]
    private async Task AddDatasetAsync()
    {
        if (RequestAddDataset?.Invoke(SelectedCompany?.Id) is { } created)
        {
            DatasetSearchText = string.Empty;
            SelectedRegimeFilter = string.Empty;
            _preferredDatasetId = created.DatasetId;
            await LoadCompaniesAsync(created.CompanyId);
        }
    }

    private bool CanRestoreDataset() => !IsBusy && IsAdmin && SelectedCompany is not null;

    [RelayCommand(CanExecute = nameof(CanRestoreDataset))]
    private async Task RestoreDatasetAsync()
    {
        if (SelectedCompany is not { } company)
        {
            return;
        }

        if (RequestRestoreDataset?.Invoke(company, _allDatasets.ToList()) is { } restored)
        {
            DatasetSearchText = string.Empty;
            SelectedRegimeFilter = string.Empty;
            _preferredDatasetId = restored.DatasetId;
            await LoadCompaniesAsync(restored.CompanyId);
            ShowMessage(string.Format(CultureInfo.CurrentCulture, UiText.RestoreSuccess, restored.Alias), isError: false);
            dialogs.Info(string.Format(CultureInfo.CurrentCulture, UiText.RestoreSuccess, restored.Alias), UiText.RestoreDialogTitle);
        }
    }

    private bool CanBackupDataset(DatasetItem? item) => !IsBusy && IsAdmin && item is not null && !item.IsProvisioning;

    [RelayCommand(CanExecute = nameof(CanBackupDataset))]
    private async Task BackupDatasetAsync(DatasetItem? item)
    {
        if (item is null)
        {
            return;
        }

        var path = RequestBackupFilePath?.Invoke(item, SelectedCompany);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        IsBusy = true;
        ShowMessage(UiText.BackingUpDataset, isError: false);
        try
        {
            var result = await backupDataset.HandleAsync(new BackupDatasetCommand(item.Id, path));
            if (result.IsFailure)
            {
                ShowMessage(result.Error!.Message);
                dialogs.Error(result.Error.Message);
                return;
            }

            var successMessage = string.Format(CultureInfo.CurrentCulture, UiText.BackupSuccess, result.Value.Alias, result.Value.FilePath);
            ShowMessage(string.Format(CultureInfo.CurrentCulture, UiText.BackupSuccess, result.Value.Alias, Path.GetFileName(result.Value.FilePath)), isError: false);
            dialogs.Info(successMessage, UiText.BackupDataset);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Backup of dataset {DatasetId} failed", item.Id);
            ShowMessage(ex.Message);
            dialogs.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanDeleteDataset(DatasetItem? item) => !IsBusy && IsAdmin && item is not null;

    [RelayCommand(CanExecute = nameof(CanDeleteDataset))]
    private async Task DeleteDatasetAsync(DatasetItem? item)
    {
        if (item is null || SelectedCompany is not { } company)
        {
            return;
        }

        if (RequestDeleteDataset?.Invoke(company, item) == true)
        {
            await LoadCompaniesAsync(company.Id);
            ShowMessage(string.Format(CultureInfo.CurrentCulture, UiText.DeleteSuccess, item.Alias), isError: false);
        }
    }

    private bool CanBackupAllDatasets() => !IsBusy && IsAdmin && _allCompanies.Count > 0;

    [RelayCommand(CanExecute = nameof(CanBackupAllDatasets))]
    private void BackupAllDatasets() => RequestBackupAll?.Invoke();

    private bool CanOpen() => !IsBusy && SelectedDataset is not null;

    [RelayCommand(CanExecute = nameof(CanOpen))]
    private async Task OpenAsync()
    {
        var item = SelectedDataset!;
        IsBusy = true;
        ShowMessage(UiText.OpeningDataset, isError: false);
        try
        {
            var info = await checkUpgrade.HandleAsync(new CheckDatasetUpgradeQuery(item.Id));
            if (info.IsFailure)
            {
                ShowMessage(info.Error!.Message);
                return;
            }

            if (info.Value.UpgradeRequired)
            {
                var parts = new List<string>();
                if (info.Value.PendingMigrations.Count > 0)
                {
                    parts.Add(string.Format(CultureInfo.CurrentCulture, UiText.UpgradeSteps, info.Value.PendingMigrations.Count));
                }

                if (info.Value.NewPackageVersion is { } version)
                {
                    parts.Add(string.Format(CultureInfo.CurrentCulture, UiText.UpgradePackage, version));
                }

                var question = string.Format(CultureInfo.CurrentCulture, UiText.DatasetUpgrade, item.Alias, string.Join(", ", parts));
                if (!dialogs.Confirm(question, UiText.MasterUpgradeTitle))
                {
                    ShowMessage(null);
                    return;
                }

                var upgraded = await upgrade.HandleAsync(new UpgradeDatasetCommand(item.Id));
                if (upgraded.IsFailure)
                {
                    ShowMessage(upgraded.Error!.Message);
                    return;
                }
            }

            var opened = await openDataset.HandleAsync(new OpenDatasetQuery(item.Id));
            if (opened.IsFailure)
            {
                ShowMessage(opened.Error!.Message);
                return;
            }

            ShowMessage(null);
            DatasetOpened?.Invoke(this, opened.Value);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Opening dataset {DatasetId} failed", item.Id);
            ShowMessage(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
