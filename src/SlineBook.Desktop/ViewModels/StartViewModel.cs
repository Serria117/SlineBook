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

/// <summary>One row of the dataset list (grouped by company in the view).</summary>
public sealed record DatasetRow(
    Guid Id,
    string Alias,
    string CompanyName,
    string? TaxCode,
    string DatabaseName,
    string RegimeCode,
    string StartDate,
    string Updated)
{
    public string CompanyHeader => TaxCode is null ? CompanyName : $"{CompanyName} · MST {TaxCode}";
}

/// <summary>
/// Start window (mockup 01). Step 1: choose connection kind, test the PostgreSQL connection, sign in
/// (creating/upgrading sline_master and the first administrator when needed). Step 2: pick or create a dataset.
/// </summary>
public sealed partial class StartViewModel(
    IConnectionProfileStore profiles,
    IConnectionTester tester,
    IServerConnection serverConnection,
    IMasterDatabaseManager master,
    ICommandHandler<LoginCommand, Result<SignedInUser>> login,
    IQueryHandler<ListDatasetsQuery, Result<IReadOnlyList<CompanyDatasets>>> listDatasets,
    IQueryHandler<CheckDatasetUpgradeQuery, Result<DatasetUpgradeInfo>> checkUpgrade,
    ICommandHandler<UpgradeDatasetCommand, Result> upgrade,
    IQueryHandler<OpenDatasetQuery, Result<DatasetSession>> openDataset,
    ICurrentSession session,
    IDialogService dialogs,
    ILogger<StartViewModel> logger) : ObservableObject
{
    private Guid? _profileId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLocal), nameof(IsServer), nameof(IsVpn), nameof(HostEditable))]
    private ConnectionKind _kind = ConnectionKind.Local;

    [ObservableProperty]
    private string _host = ConnectionDefaults.LocalHost;

    [ObservableProperty]
    private string _port = ConnectionDefaults.Port.ToString(CultureInfo.InvariantCulture);

    [ObservableProperty]
    private string _dbUser = string.Empty;

    [ObservableProperty]
    private bool _saveProfile = true;

    [ObservableProperty]
    private bool _requireSsl;

    [ObservableProperty]
    private string _appUserName = string.Empty;

    [ObservableProperty]
    private string? _connectionStatus;

    [ObservableProperty]
    private bool _connectionOk;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TestConnectionCommand), nameof(SignInCommand), nameof(OpenCommand), nameof(CreateDatasetCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateDatasetCommand))]
    private bool _isSignedIn;

    [ObservableProperty]
    private string _datasetListMessage = UiText.NotSignedInYet;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand))]
    private DatasetRow? _selectedDataset;

    /// <summary>Set by the view from the PasswordBox (passwords are not bindable in WPF).</summary>
    public string DbPassword { get; set; } = string.Empty;

    public string AppPassword { get; set; } = string.Empty;

    public ObservableCollection<DatasetRow> Datasets { get; } = [];

    public bool IsLocal { get => Kind == ConnectionKind.Local; set { if (value) { ChangeKind(ConnectionKind.Local); } } }

    public bool IsServer { get => Kind == ConnectionKind.Server; set { if (value) { ChangeKind(ConnectionKind.Server); } } }

    public bool IsVpn { get => Kind == ConnectionKind.Vpn; set { if (value) { ChangeKind(ConnectionKind.Vpn); } } }

    public bool HostEditable => Kind != ConnectionKind.Local;

    /// <summary>Raised when the password loaded from a saved profile should be shown (masked) in the view.</summary>
    public event EventHandler<string>? SavedPasswordLoaded;

    /// <summary>Asks the view to show the "create first administrator" dialog; returns true when created.</summary>
    public Func<bool>? RequestFirstAdmin { get; set; }

    /// <summary>Asks the view to show the "create dataset" dialog; returns true when created.</summary>
    public Func<bool>? RequestCreateDataset { get; set; }

    /// <summary>Raised when a dataset is open and the shell should be shown.</summary>
    public event EventHandler<DatasetSession>? DatasetOpened;

    public async Task LoadAsync()
    {
        var saved = await profiles.LoadAsync();
        var lastId = await profiles.GetLastUsedAsync();
        var profile = saved.FirstOrDefault(p => p.Id == lastId) ?? saved.FirstOrDefault();
        if (profile is null)
        {
            return;
        }

        _profileId = profile.Id;
        Kind = profile.Kind;
        Host = profile.Host;
        Port = profile.Port.ToString(CultureInfo.InvariantCulture);
        DbUser = profile.Username;
        RequireSsl = profile.Ssl == SslRequirement.Require;
        var password = await profiles.GetPasswordAsync(profile.Id);
        if (password is not null)
        {
            DbPassword = password;
            SavedPasswordLoaded?.Invoke(this, password);
        }
    }

    private void ChangeKind(ConnectionKind kind)
    {
        if (Kind == kind)
        {
            return;
        }

        Kind = kind;
        _profileId = null;
        Host = kind == ConnectionKind.Local ? ConnectionDefaults.LocalHost : string.Empty;
        ConnectionOk = false;
        ConnectionStatus = null;
    }

    private ConnectionProfile? BuildProfile()
    {
        if (!int.TryParse(Port, NumberStyles.None, CultureInfo.InvariantCulture, out var port))
        {
            port = 0;
        }

        var profile = ConnectionDefaults.NewProfile(Kind) with
        {
            Id = _profileId ?? Guid.CreateVersion7(),
            Host = Host.Trim(),
            Port = port,
            Username = DbUser.Trim(),
            Ssl = RequireSsl ? SslRequirement.Require : SslRequirement.Prefer,
        };
        profile = profile with { Name = Kind == ConnectionKind.Local ? profile.Name : $"{profile.Name} · {profile.Host}" };

        var validation = new ConnectionProfileValidator().Validate(profile);
        if (!validation.IsValid)
        {
            dialogs.Error(validation.Errors[0].ErrorMessage);
            return null;
        }

        return profile;
    }

    private bool CanRun() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task TestConnectionAsync()
    {
        var profile = BuildProfile();
        if (profile is null)
        {
            return;
        }

        IsBusy = true;
        ConnectionStatus = UiText.Testing;
        try
        {
            var result = await tester.TestAsync(profile, DbPassword);
            ConnectionOk = result.Success;
            ConnectionStatus = result.Success
                ? $"Đã kết nối · {result.ServerVersion} · độ trễ {result.Latency!.Value.TotalMilliseconds:0} ms · " +
                  (result.MasterExists ? $"sline_master v{result.MasterSchemaVersion ?? "?"}" : "chưa có sline_master") +
                  (result.CanCreateDatabases ? string.Empty : " · tài khoản không có quyền CREATEDB")
                : $"Không kết nối được: {result.ErrorMessage}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task SignInAsync()
    {
        var profile = BuildProfile();
        if (profile is null)
        {
            return;
        }

        IsBusy = true;
        ConnectionStatus = UiText.Connecting;
        try
        {
            var test = await tester.TestAsync(profile, DbPassword);
            ConnectionOk = test.Success;
            if (!test.Success)
            {
                ConnectionStatus = $"Không kết nối được: {test.ErrorMessage}";
                return;
            }

            serverConnection.Configure(profile, DbPassword);
            if (SaveProfile)
            {
                await profiles.SaveAsync(profile, DbPassword);
                await profiles.SetLastUsedAsync(profile.Id);
                _profileId = profile.Id;
            }

            if (!await EnsureMasterReadyAsync())
            {
                return;
            }

            var result = await login.HandleAsync(new LoginCommand(AppUserName, AppPassword));
            if (result.IsFailure)
            {
                ConnectionStatus = result.Error!.Message;
                return;
            }

            IsSignedIn = true;
            ConnectionStatus = $"Đã đăng nhập: {result.Value.DisplayName} · {test.ServerVersion}";
            await ReloadDatasetsAsync();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Sign-in failed");
            dialogs.Error(ex.Message);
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

        if (!status.HasAdministrator)
        {
            return RequestFirstAdmin?.Invoke() ?? false;
        }

        return true;
    }

    public async Task ReloadDatasetsAsync()
    {
        var result = await listDatasets.HandleAsync(new ListDatasetsQuery());
        Datasets.Clear();
        if (result.IsFailure)
        {
            DatasetListMessage = result.Error!.Message;
            return;
        }

        foreach (var company in result.Value)
        {
            foreach (var d in company.Datasets)
            {
                Datasets.Add(new DatasetRow(
                    d.Id,
                    d.Alias,
                    company.CompanyName,
                    company.TaxCode,
                    d.DatabaseName,
                    d.RegimeCode,
                    d.AccountingStartDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                    d.LastChangedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)));
            }
        }

        DatasetListMessage = Datasets.Count == 0
            ? (session.User?.IsSystemAdmin == true ? UiText.NoDatasets : "Bạn chưa được cấp quyền vào bộ dữ liệu nào.")
            : $"{Datasets.Count} bộ dữ liệu · {result.Value.Count} doanh nghiệp";
        SelectedDataset ??= Datasets.FirstOrDefault();
    }

    private bool CanCreate() => !IsBusy && IsSignedIn;

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private async Task CreateDatasetAsync()
    {
        if (RequestCreateDataset?.Invoke() == true)
        {
            await ReloadDatasetsAsync();
        }
    }

    private bool CanOpen() => !IsBusy && SelectedDataset is not null;

    [RelayCommand(CanExecute = nameof(CanOpen))]
    private async Task OpenAsync()
    {
        var row = SelectedDataset!;
        IsBusy = true;
        try
        {
            var info = await checkUpgrade.HandleAsync(new CheckDatasetUpgradeQuery(row.Id));
            if (info.IsFailure)
            {
                dialogs.Error(info.Error!.Message);
                return;
            }

            if (info.Value.UpgradeRequired)
            {
                var message = string.Format(CultureInfo.CurrentCulture, UiText.DatasetUpgrade, row.Alias, info.Value.PendingMigrations.Count);
                if (!dialogs.Confirm(message, UiText.MasterUpgradeTitle))
                {
                    return;
                }

                var upgraded = await upgrade.HandleAsync(new UpgradeDatasetCommand(row.Id));
                if (upgraded.IsFailure)
                {
                    dialogs.Error(upgraded.Error!.Message);
                    return;
                }
            }

            var opened = await openDataset.HandleAsync(new OpenDatasetQuery(row.Id));
            if (opened.IsFailure)
            {
                dialogs.Error(opened.Error!.Message);
                return;
            }

            DatasetOpened?.Invoke(this, opened.Value);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Opening dataset {DatasetId} failed", row.Id);
            dialogs.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
