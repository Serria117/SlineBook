using SlineBook.Application.SlineStore;
using SlineBook.Infrastructure.Connections;
using SlineBook.Infrastructure.SlineStore;

namespace SlineBook.Infrastructure.Tests;

public sealed class SlineConnectionStoreTests : IDisposable
{
    private const string Key = "slb_abcdefgh1234";

    private readonly string _path = Path.Combine(Path.GetTempPath(), "slinebook-tests", Guid.NewGuid() + ".json");

    public void Dispose()
    {
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }

    [Fact]
    public async Task Keeps_the_key_encrypted_and_only_for_the_same_server()
    {
        using var store = new SlineConnectionStore(new DpapiSecretProtector(), _path);
        var ct = TestContext.Current.CancellationToken;

        await store.SaveAsync(new SlineConnection("https://sline.example.com/", Key), ct);
        await store.SaveAsync(new SlineConnection("https://sline.example.com/api2", null), ct);

        (await store.FindAsync(ct)).ShouldBe(new SlineConnection("https://sline.example.com/api2", Key));
        (await File.ReadAllTextAsync(_path, ct)).ShouldNotContain(Key);

        await store.SaveAsync(new SlineConnection("https://other.example.com", null), ct);
        (await store.FindAsync(ct))!.ApiKey.ShouldBeNull();

        await store.RemoveAsync(ct);
        (await store.FindAsync(ct)).ShouldBeNull();
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("{\"ServerUrl\":\"http://sline.example.com\",\"ProtectedApiKey\":null}")]
    public async Task A_damaged_or_disallowed_file_reads_as_no_connection(string content)
    {
        using var store = new SlineConnectionStore(new DpapiSecretProtector(), _path);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        await File.WriteAllTextAsync(_path, content, TestContext.Current.CancellationToken);

        (await store.FindAsync(TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task An_unreadable_ciphertext_reads_as_no_key()
    {
        using var store = new SlineConnectionStore(new DpapiSecretProtector(), _path);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        await File.WriteAllTextAsync(
            _path, "{\"ServerUrl\":\"https://sline.example.com\",\"ProtectedApiKey\":\"AAAA\"}", TestContext.Current.CancellationToken);

        var stored = await store.FindAsync(TestContext.Current.CancellationToken);

        stored.ShouldNotBeNull();
        stored.ApiKey.ShouldBeNull();
    }

    [Theory]
    [InlineData("https://Sline.Example.com/", "https://sline.example.com")]
    [InlineData(" https://sline.example.com:8443/app/ ", "https://sline.example.com:8443/app")]
    [InlineData("http://localhost:5000", "http://localhost:5000")]
    [InlineData("http://127.0.0.1:5000/", "http://127.0.0.1:5000")]
    [InlineData("http://sline.example.com", null)]
    [InlineData("https://user:pass@sline.example.com", null)]
    [InlineData("https://sline.example.com?x=1", null)]
    [InlineData("https://sline.example.com/#a", null)]
    [InlineData("sline.example.com", null)]
    [InlineData("ftp://localhost", null)]
    public void Only_safe_addresses_are_accepted(string typed, string? expected)
    {
        SlineConnectionRules.TryNormalizeUrl(typed, out var url).ShouldBe(expected is not null);

        url.ShouldBe(expected ?? string.Empty);
    }

    [Theory]
    [InlineData("https://sline.example.com/other", null, true)]
    [InlineData("https://sline.example.com:444", null, false)]
    [InlineData("https://other.example.com", null, false)]
    [InlineData("https://other.example.com", "  slb_new  ", true)]
    [InlineData("https://sline.example.com", "abc", false)]
    [InlineData("https://sline.example.com", "slb_a b", false)]
    public void A_stored_key_is_used_for_its_own_server_only(string url, string? typed, bool accepted)
    {
        var stored = new SlineConnection("https://sline.example.com", Key);

        var result = SlineConnectionRules.Resolve(url, typed, stored);

        result.IsSuccess.ShouldBe(accepted);
        if (accepted)
        {
            result.Value.ApiKey.ShouldBe(typed?.Trim() ?? Key);
            result.Value.ToString().ShouldNotContain("slb_");
        }
    }
}
