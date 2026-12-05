using SlineBook.Application.Connections;
using SlineBook.Infrastructure.Connections;

namespace SlineBook.Infrastructure.Tests;

public sealed class ConnectionProfileStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "slinebook-tests", Guid.NewGuid() + ".json");

    public void Dispose()
    {
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }

    [Fact]
    public async Task Password_is_stored_encrypted_and_kept_when_saving_without_password()
    {
        using var store = new ConnectionProfileStore(new DpapiSecretProtector(), _path);
        var ct = TestContext.Current.CancellationToken;
        var profile = ConnectionDefaults.NewProfile(ConnectionKind.Vpn) with { Host = "100.64.0.1", Username = "sline_admin" };

        await store.SaveAsync(profile, "S3cret-pass", ct);
        await store.SaveAsync(profile with { Name = "VPN công ty" }, password: null, ct);
        await store.SetLastUsedAsync(profile.Id, ct);

        (await File.ReadAllTextAsync(_path, ct)).ShouldNotContain("S3cret-pass");
        (await store.GetPasswordAsync(profile.Id, ct)).ShouldBe("S3cret-pass");
        var loaded = (await store.LoadAsync(ct)).ShouldHaveSingleItem();
        loaded.Name.ShouldBe("VPN công ty");
        loaded.Kind.ShouldBe(ConnectionKind.Vpn);
        loaded.EffectiveTimeoutSeconds.ShouldBe(30);
        (await store.GetLastUsedAsync(ct)).ShouldBe(profile.Id);

        await store.DeleteAsync(profile.Id, ct);
        (await store.LoadAsync(ct)).ShouldBeEmpty();
        (await store.GetLastUsedAsync(ct)).ShouldBeNull();
    }

    [Fact]
    public void Connection_string_uses_kind_defaults_and_redaction_removes_password()
    {
        var profile = ConnectionDefaults.NewProfile(ConnectionKind.Server) with { Host = "db.lan", Username = "u", Ssl = SslRequirement.Require };
        var cs = NpgsqlConnectionStrings.Build(profile, "pw", "sline_master");

        cs.ShouldContain("SSL Mode=Require");
        cs.ShouldContain("Timeout=15");
        NpgsqlConnectionStrings.Redact(cs).ShouldNotContain("pw");
    }
}
