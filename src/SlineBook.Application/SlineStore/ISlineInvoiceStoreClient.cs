namespace SlineBook.Application.SlineStore;

public sealed record SlineOrganization(string TaxId, string Name);

public sealed record SlineStoreAccount(
    string KeyName, DateTimeOffset ExpiresAtUtc, IReadOnlyList<SlineOrganization> Organizations);

/// <summary>One invoice as the store keeps it; only the fields SlineBook reads.</summary>
public sealed record StoreInvoice(
    string Key,
    string? Kind,
    string? Source,
    string? InvoiceDate,
    string? Khmshdon,
    string? Khhdon,
    string? Shdon,
    string? CqtCode,
    string? SellerTaxCode,
    string? SellerName,
    string? SellerAddress,
    string? BuyerTaxCode,
    string? BuyerName,
    string? BuyerAddress,
    string? Currency,
    decimal ExchangeRate,
    decimal TotalAmountBeforeTax,
    decimal TotalTaxAmount,
    decimal TotalAmount,
    decimal TotalFeeAmount,
    string? Status,
    string? DetailStatus,
    byte[]? DetailJson = null);

/// <summary>"Source" is the newer invoice, the target the one it replaces, adjusts or explains.</summary>
public sealed record StoreRelation(
    string SourceInvoiceKey,
    string? RelationType,
    string? TargetKhmshdon,
    string? TargetKhhdon,
    string? TargetShdon,
    string? TargetInvoiceDate);

public sealed record StoreDeletedKey(string Key, DateTimeOffset DeletedAt);

public sealed record StoreChangesPage(
    long NextSeq,
    bool HasMore,
    IReadOnlyList<StoreInvoice> Invoices,
    IReadOnlyList<StoreRelation> Relations,
    IReadOnlyList<StoreDeletedKey> DeletedKeys);

public sealed record StoreCoverage(
    IReadOnlyList<DateOnly> MissingPurchaseDates, IReadOnlyList<DateOnly> MissingSaleDates, int FailedDetailCount);

/// <summary>A failed call to the store, with a message ready for the user. It never carries the API key.</summary>
public sealed class SlineStoreException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>SLINE's read-only API for SlineBook. Every failure is a <see cref="SlineStoreException"/>.</summary>
public interface ISlineInvoiceStoreClient
{
    Task<SlineStoreAccount> MeAsync(SlineConnection connection, CancellationToken cancellationToken = default);

    Task<StoreChangesPage> ChangesAsync(
        SlineConnection connection, string ownerMst, long sinceSeq, int limit, CancellationToken cancellationToken = default);

    Task<StoreCoverage> CoverageAsync(
        SlineConnection connection, string ownerMst, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default);
}
