using SlineBook.Application.Persistence;
using SlineBook.Domain.TaxCodes;

namespace SlineBook.Application.Partners;

/// <summary>
/// A table that references partners (vouchers, invoices…). Each module registers its own source in DI
/// (<c>services.AddScoped&lt;IPartnerReferenceSource, …&gt;()</c>); P4 has none yet, so every partner is unused.
/// </summary>
public interface IPartnerReferenceSource
{
    /// <summary>Short Vietnamese name of the source, e.g. "Phiếu thu".</summary>
    string Name { get; }

    Task<int> CountAsync(IDatasetDbContext db, Guid partnerId, CancellationToken cancellationToken);

    /// <summary>Moves every reference from one partner to another (used when merging partners).</summary>
    Task ReassignAsync(IDatasetDbContext db, Guid fromPartnerId, Guid toPartnerId, CancellationToken cancellationToken);
}

/// <summary>Counts references to a partner (brief §7.3): a referenced partner keeps its code and cannot be deleted.</summary>
public interface IPartnerUsageChecker
{
    Task<int> CountAsync(IDatasetDbContext db, Guid partnerId, CancellationToken cancellationToken = default);
}

public sealed class PartnerUsageChecker(IEnumerable<IPartnerReferenceSource> sources) : IPartnerUsageChecker
{
    public async Task<int> CountAsync(IDatasetDbContext db, Guid partnerId, CancellationToken cancellationToken = default)
    {
        var total = 0;
        foreach (var source in sources)
        {
            total += await source.CountAsync(db, partnerId, cancellationToken);
        }

        return total;
    }
}

/// <summary>Tax-code options (brief §7.3: the checksum check stays off until the owner confirms the algorithm).</summary>
public sealed class TaxCodeOptions
{
    public bool ChecksumEnabled { get; set; }
}

/// <summary>Information about a business found from its tax code.</summary>
public sealed record TaxCodeInfo(string TaxCode, string Name, string? Address, string? Status);

/// <summary>Looks up a business by tax code. P4 ships a stub only (no external service is called).</summary>
public interface ITaxCodeLookupService
{
    bool IsAvailable { get; }

    Task<TaxCodeInfo?> LookupAsync(string taxCode, CancellationToken cancellationToken = default);
}

public sealed class StubTaxCodeLookupService : ITaxCodeLookupService
{
    public bool IsAvailable => false;

    public Task<TaxCodeInfo?> LookupAsync(string taxCode, CancellationToken cancellationToken = default) =>
        Task.FromResult<TaxCodeInfo?>(null);
}

/// <summary>Format and (optional) checksum checks of a tax code.</summary>
public static class TaxCodeCheck
{
    /// <summary>Null when valid; otherwise the error message.</summary>
    public static string? Validate(string? taxCode, TaxCodeOptions options)
    {
        if (string.IsNullOrWhiteSpace(taxCode))
        {
            return null;
        }

        if (!TaxCode.TryParse(taxCode, out var parsed))
        {
            return PartnerTexts.TaxCodeFormat;
        }

        return options.ChecksumEnabled && !TaxCodeChecksum.IsValid(parsed!) ? PartnerTexts.TaxCodeChecksum : null;
    }
}
