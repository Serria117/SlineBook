using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.EInvoices;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Portal;

/// <summary>Recent portal fetch runs of this dataset, newest first.</summary>
public sealed record ListPortalFetchRunsQuery(int Take = 50);

public sealed record PortalFetchRunDto(
    Guid Id,
    DateOnly From,
    DateOnly To,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    PortalFetchOutcome Outcome,
    int Queried,
    int Imported,
    int Duplicates,
    int Rejected,
    bool IsRetry,
    string? Error);

public sealed class ListPortalFetchRunsHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<ListPortalFetchRunsQuery, Result<IReadOnlyList<PortalFetchRunDto>>>
{
    public async Task<Result<IReadOnlyList<PortalFetchRunDto>>> HandleAsync(
        ListPortalFetchRunsQuery query,
        CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var runs = await db.PortalFetchRuns.AsNoTracking()
            .OrderByDescending(x => x.StartedAt)
            .Take(Math.Clamp(query.Take, 1, 500))
            .Select(x => new PortalFetchRunDto(
                x.Id, x.FromDate, x.ToDate, x.StartedAt, x.FinishedAt, x.Outcome,
                x.Queried, x.Imported, x.Duplicates, x.Rejected, x.IsRetry, x.Error))
            .ToListAsync(cancellationToken);

        return Result.Success<IReadOnlyList<PortalFetchRunDto>>(runs);
    }
}

/// <summary>Invoices the portal listed but whose detail or original XML is still missing.</summary>
public sealed record ListPortalPendingInvoicesQuery;

public sealed record PortalPendingInvoiceDto(
    Guid Id,
    EInvoiceDirection Direction,
    bool IsCashRegister,
    string TemplateCode,
    string Series,
    string InvoiceNo,
    string SellerTaxCode,
    bool NeedsDetail,
    bool NeedsXml,
    int Attempts,
    string? LastError,
    int? LastStatus,
    DateTimeOffset FirstFailedAt,
    DateTimeOffset LastFailedAt);

public sealed class ListPortalPendingInvoicesHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<ListPortalPendingInvoicesQuery, Result<IReadOnlyList<PortalPendingInvoiceDto>>>
{
    public async Task<Result<IReadOnlyList<PortalPendingInvoiceDto>>> HandleAsync(
        ListPortalPendingInvoicesQuery query,
        CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var rows = await db.PortalPendingInvoices.AsNoTracking()
            .OrderByDescending(x => x.LastFailedAt)
            .Take(500)
            .Select(x => new PortalPendingInvoiceDto(
                x.Id, x.Direction, x.IsCashRegister, x.TemplateCode, x.Series, x.InvoiceNo, x.SellerTaxCode,
                x.NeedsDetail, x.NeedsXml, x.Attempts, x.LastError, x.LastStatus, x.FirstFailedAt, x.LastFailedAt))
            .ToListAsync(cancellationToken);

        return Result.Success<IReadOnlyList<PortalPendingInvoiceDto>>(rows);
    }
}

/// <summary>Builds the retry request from queued invoices, so the portal does not list them again.</summary>
public static class PortalPendingRetry
{
    public static IReadOnlyList<PortalFetchFailure> Failures(IEnumerable<PortalPendingInvoiceDto> rows) =>
        rows.Select(row => new PortalFetchFailure(
                $"{row.Series} / {row.InvoiceNo}",
                row.NeedsDetail ? "Chi tiết" : "XML gốc",
                row.LastError ?? string.Empty,
                row.Direction == EInvoiceDirection.Purchase
                    ? PortalInvoiceDirection.Purchase
                    : PortalInvoiceDirection.Sale,
                new PortalInvoiceHeader(
                    row.Id.ToString(),
                    row.TemplateCode,
                    row.Series,
                    row.InvoiceNo,
                    row.SellerTaxCode,
                    row.IsCashRegister ? PortalInvoiceSubsystem.Pos : PortalInvoiceSubsystem.Standard)))
            .ToList();
}
