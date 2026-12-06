using SlineBook.Application.Common;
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

/// <summary>Information about a business found from its tax code.</summary>
public sealed record TaxCodeInfo(
    string TaxCode,
    string Name,
    string? Address,
    string? Status,
    string? ShortName = null,
    string? TaxDepartment = null);

/// <summary>Looks up a business by tax code.</summary>
public interface ITaxCodeLookupService
{
    bool IsAvailable { get; }

    Task<Result<TaxCodeInfo?>> LookupAsync(string taxCode, CancellationToken cancellationToken = default);
}

public sealed class StubTaxCodeLookupService : ITaxCodeLookupService
{
    public bool IsAvailable => false;

    public Task<Result<TaxCodeInfo?>> LookupAsync(string taxCode, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure<TaxCodeInfo?>(new Error("tax_lookup.unconfigured", AppMessages.TaxLookupNotConfigured)));
}

/// <summary>
/// Format check of a tax code. The check digit (<see cref="TaxCodeChecksum"/>) is deliberately not called here: the
/// owner wants it available but kept out of validation for now (ADR-028).
/// </summary>
public static class TaxCodeCheck
{
    /// <summary>Null when valid; otherwise the error message.</summary>
    public static string? Validate(string? taxCode)
    {
        if (string.IsNullOrWhiteSpace(taxCode))
        {
            return null;
        }

        return TaxCode.TryParse(taxCode, out _) ? null : PartnerTexts.TaxCodeFormat;
    }
}
