using System.Collections.ObjectModel;
using System.Globalization;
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

namespace SlineBook.Desktop.ViewModels;

/// <summary>A dataset of the selected company, as listed on the login screen.</summary>
public sealed record DatasetItem(Guid Id, string Alias, string RegimeCode, string DatabaseName, string StartDate)
{
    public string Detail => $"Bắt đầu {StartDate} · {DatabaseName}";
}

/// <summary>
/// Compact login screen (redesign 2026-12-05): sign in with user name and password → choose the company
/// ("đơn vị làm việc") → choose one of its datasets → open. Buttons add a company or a dataset (a dataset always
/// belongs to an existing company). The PostgreSQL connection is configured in a separate dialog.
/// </summary>
public sealed partial class LoginViewModel(
    IConnectionProfileStore profiles,
    IConnectionTester tester,
    IServerConnection serverConnection,
    IMasterDatabaseManager master,
    ICommandHandler<LoginCommand, Result<SignedInUser>> login,
    IQueryHandler<ListCompaniesQuery, Result<IReadOnlyList<CompanyOption>>> listCompanies,
    IQueryHandler<ListDatasetsQuery, Result<IReadOnlyList<CompanyDatasets>>> listDatasets,
    IQueryHandler<CheckDatasetUpgradeQuery, Result<DatasetUpgradeInfo>> checkUpgrade,
    ICommandHandler<UpgradeDatasetCommand, Result> upgrade,
    IQueryHandler<OpenDatasetQuery, Result<DatasetSession>> openDataset,
    ICurrentSession session,
    IDialogService dialogs,
    ILogger<LoginViewModel> logger) : ObservableObject
{
    private ConnectionProfile? _profile;
    private string _dbPassword = string.Empty;
    private Guid? _preferredDatasetId;

    [ObservableProperty]
    private string _connectionSummary = UiText.NoConnection;

    [ObservableProperty]
    private string _userName = string.Empty;

    [ObservableProperty]
    private string? _message;

    [ObservableProperty]
    private bool _messageIsError;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand), nameof(OpenCommand), nameof(AddCompanyCommand), nameof(AddDatasetCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSignedOut), nameof(Greeting))]
    [NotifyCanExecuteChangedFor(nameof(AddCompanyCommand), nameof(AddDatasetCommand))]
    private SignedInUser? _user;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddDatasetCommand))]
    private CompanyOption? _selectedCompany;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand))]
    private DatasetItem? _selectedDataset;

    [ObservableProperty]
    private string? _datasetHint;

    public string Password { get; set; } = string.Empty;

    public bool IsSignedIn => User is not null;

    public bool IsSignedOut => User is null;

    public bool IsAdmin => User?.IsSystemAdmin == true;

    public string Greeting => User is null ? string.Empty : $"{UiText.Hello} {User.DisplayName}";

    public ObservableCollection<CompanyOption> Companies { get; } = [];

    public ObservableCollection<DatasetItem> Datasets { get; } = [];

    /// <summary>Opens the connection dialog; returns the saved profile and password, or null when cancelled.</summary>
    public Func<ConnectionProfile?, string?, (ConnectionProfile Profile, string Password)?>? RequestConnection { get; set; }

    public Func<bool>? RequestFirstAdmin { get; set; }

    public Func<CompanyOption?>? RequestAddCompany { get; set; }

    public Func<Guid?, CreatedDataset?>? RequestAddDataset { get; set; }

    public event EventHandler<DatasetSession>? DatasetOpened;

    partial void OnUserChanged(SignedInUser? value)
    {
        OnPropertyChanged(nameof(IsSignedIn));
        OnPropertyChanged(nameof(IsAdmin));
    }

    partial void OnSelectedCompanyChanged(CompanyOption? value) => _ = LoadDatasetsAsync();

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

    private void UpdateConnectionSummary() =>
        ConnectionSummary = _profile is null
            ? UiText.NoConnection
            : $"{_profile.Host}:{_profile.Port.ToString(CultureInfo.InvariantCulture)} · {_profile.Username}";

    private void ShowMessage(string? text, bool isError = true)
    {
        Message = text;
        MessageIsError = isError;
    }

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

            var result = await login.HandleAsync(new LoginCommand(UserName, Password));
            if (result.IsFailure)
            {
                ShowMessage(result.Error!.Message);
                return;
            }

            ShowMessage(null);
            User = result.Value;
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
        Companies.Clear();
        Datasets.Clear();
        SelectedCompany = null;
        Password = string.Empty;
    }

    private async Task LoadCompaniesAsync(Guid? selectId)
    {
        var result = await listCompanies.HandleAsync(new ListCompaniesQuery());
        Companies.Clear();
        if (result.IsFailure)
        {
            ShowMessage(result.Error!.Message);
            return;
        }

        foreach (var company in result.Value)
        {
            Companies.Add(company);
        }

        SelectedCompany = Companies.FirstOrDefault(c => c.Id == selectId) ?? (Companies.Count > 0 ? Companies[0] : null);
        if (Companies.Count == 0)
        {
            DatasetHint = IsAdmin ? UiText.NoCompanyAdmin : UiText.NoCompanyUser;
        }
    }

    private async Task LoadDatasetsAsync(Guid? selectId = null)
    {
        Datasets.Clear();
        SelectedDataset = null;
        if (SelectedCompany is null || User is null)
        {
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
            Datasets.Add(new DatasetItem(d.Id, d.Alias, d.RegimeCode, d.DatabaseName,
                d.AccountingStartDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)));
        }

        SelectedDataset = Datasets.FirstOrDefault(d => d.Id == selectId) ?? (Datasets.Count > 0 ? Datasets[0] : null);
        DatasetHint = Datasets.Count == 0 ? (IsAdmin ? UiText.NoDatasetAdmin : UiText.NoDatasetUser) : null;
    }

    private bool CanAddCompany() => !IsBusy && IsAdmin;

    [RelayCommand(CanExecute = nameof(CanAddCompany))]
    private async Task AddCompanyAsync()
    {
        if (RequestAddCompany?.Invoke() is { } created)
        {
            await LoadCompaniesAsync(created.Id);
        }
    }

    private bool CanAddDataset() => !IsBusy && IsAdmin && SelectedCompany is not null;

    [RelayCommand(CanExecute = nameof(CanAddDataset))]
    private async Task AddDatasetAsync()
    {
        if (RequestAddDataset?.Invoke(SelectedCompany?.Id) is { } created)
        {
            if (created.CompanyId != SelectedCompany?.Id)
            {
                await LoadCompaniesAsync(created.CompanyId);
            }

            await LoadDatasetsAsync(created.DatasetId);
        }
    }

    private bool CanOpen() => !IsBusy && SelectedDataset is not null;

    [RelayCommand(CanExecute = nameof(CanOpen))]
    private async Task OpenAsync()
    {
        var item = SelectedDataset!;
        IsBusy = true;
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
