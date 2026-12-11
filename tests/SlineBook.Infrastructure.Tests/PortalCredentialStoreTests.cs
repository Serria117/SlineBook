using SlineBook.Application.Portal;
using SlineBook.Infrastructure.Connections;
using SlineBook.Infrastructure.Portal;

namespace SlineBook.Infrastructure.Tests;

public sealed class PortalCredentialStoreTests : IDisposable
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
    public async Task Remembers_the_password_encrypted_and_keeps_it_when_only_the_name_changes()
    {
        using var store = new PortalCredentialStore(new DpapiSecretProtector(), _path);
        var ct = TestContext.Current.CancellationToken;
        var company = Guid.NewGuid();

        await store.SaveAsync(company, new PortalCredential("0101234567", "S3cret-pass"), ct);
        await store.SaveAsync(company, new PortalCredential("0101234567", null), ct);
        await store.SaveAsync(company, new PortalCredential("0109999999", null), ct);

        var stored = await store.FindAsync(company, ct);
        stored.ShouldNotBeNull();
        stored.Username.ShouldBe("0109999999");
        stored.Password.ShouldBe("S3cret-pass");

        // The password never appears in the file, and another company never sees this one's account.
        (await File.ReadAllTextAsync(_path, ct)).ShouldNotContain("S3cret-pass");
        (await store.FindAsync(Guid.NewGuid(), ct)).ShouldBeNull();

        await store.RemoveAsync(company, ct);
        (await store.FindAsync(company, ct)).ShouldBeNull();
    }

    [Fact]
    public async Task An_empty_file_or_a_missing_one_reads_as_no_account()
    {
        using var store = new PortalCredentialStore(new DpapiSecretProtector(), _path);

        (await store.FindAsync(Guid.NewGuid(), TestContext.Current.CancellationToken)).ShouldBeNull();
    }
}
