using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SlineBook.Application.Connections;

namespace SlineBook.Desktop.ViewModels;

/// <summary>
/// "Kết nối máy chủ dữ liệu" dialog: connection kind (Máy này / Máy chủ / Qua VPN), host, port, PostgreSQL account,
/// SSL, test. Saved as the last-used profile; the password is stored with DPAPI only when "Lưu mật khẩu" is ticked.
/// </summary>
public sealed partial class ConnectionViewModel(IConnectionProfileStore profiles, IConnectionTester tester) : ObservableObject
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
    private bool _savePassword = true;

    [ObservableProperty]
    private bool _requireSsl;

    [ObservableProperty]
    private string? _status;

    [ObservableProperty]
    private bool _statusOk;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TestCommand), nameof(SaveCommand))]
    private bool _isBusy;

    public string Password { get; set; } = string.Empty;

    public bool IsLocal { get => Kind == ConnectionKind.Local; set { if (value) { ChangeKind(ConnectionKind.Local); } } }

    public bool IsServer { get => Kind == ConnectionKind.Server; set { if (value) { ChangeKind(ConnectionKind.Server); } } }

    public bool IsVpn { get => Kind == ConnectionKind.Vpn; set { if (value) { ChangeKind(ConnectionKind.Vpn); } } }

    public bool HostEditable => Kind != ConnectionKind.Local;

    /// <summary>The saved profile and its password, available after <see cref="Saved"/>.</summary>
    public (ConnectionProfile Profile, string Password)? Result { get; private set; }

    public event EventHandler? Saved;

    public event EventHandler<string>? PasswordLoaded;

    public void Load(ConnectionProfile? profile, string? password)
    {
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
        if (password is not null)
        {
            Password = password;
            PasswordLoaded?.Invoke(this, password);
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
        Status = null;
    }

    private ConnectionProfile? BuildProfile()
    {
        _ = int.TryParse(Port, NumberStyles.None, CultureInfo.InvariantCulture, out var port);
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
            StatusOk = false;
            Status = validation.Errors[0].ErrorMessage;
            return null;
        }

        return profile;
    }

    private bool CanRun() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task TestAsync()
    {
        var profile = BuildProfile();
        if (profile is not null)
        {
            await RunTestAsync(profile);
        }
    }

    private async Task<bool> RunTestAsync(ConnectionProfile profile)
    {
        IsBusy = true;
        Status = UiText.Testing;
        try
        {
            var result = await tester.TestAsync(profile, Password);
            StatusOk = result.Success;
            Status = result.Success
                ? $"Đã kết nối · {result.ServerVersion} · {result.Latency!.Value.TotalMilliseconds:0} ms · " +
                  (result.MasterExists ? $"sline_master v{result.MasterSchemaVersion ?? "?"}" : "chưa có sline_master") +
                  (result.CanCreateDatabases ? string.Empty : " · tài khoản không có quyền CREATEDB")
                : $"Không kết nối được: {result.ErrorMessage}";
            return result.Success;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task SaveAsync()
    {
        var profile = BuildProfile();
        if (profile is null || !await RunTestAsync(profile))
        {
            return;
        }

        if (SavePassword)
        {
            await profiles.SaveAsync(profile, Password);
        }
        else
        {
            await profiles.SaveAsync(profile, password: null);
        }

        await profiles.SetLastUsedAsync(profile.Id);
        Result = (profile, Password);
        Saved?.Invoke(this, EventArgs.Empty);
    }
}
