using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Reports;

/// <summary>
/// Bảng kê mua vào (Input) or bán ra (Output): the VAT lines of posted vouchers whose filing period starts between the
/// two dates. Returns, discounts and allowances are shown as negative amounts.
/// </summary>
public sealed record GetVatListingQuery(VatDirection Direction, DateOnly From, DateOnly To);

public sealed record VatListingRow(
    DateOnly? FilingPeriodStart,
    string? InvoiceSeries,
    string? InvoiceNo,
    DateOnly? InvoiceDate,
    string VoucherNumber,
    DateOnly PostingDate,
    string? PartnerName,
    string? PartnerTaxCode,
    decimal GoodsAmount,
    decimal VatRatePercent,
    decimal VatAmount,
    bool IsDeductible,
    VatCategory Category = VatCategory.Rate);

public sealed record VatRateTotal(decimal VatRatePercent, decimal GoodsAmount, decimal VatAmount, VatCategory Category = VatCategory.Rate);

public sealed record VatListing(
    IReadOnlyList<VatListingRow> Rows,
    IReadOnlyList<VatRateTotal> ByRate,
    decimal TotalGoods,
    decimal TotalVat,
    decimal DeductibleVat);

public sealed class GetVatListingHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<GetVatListingQuery, Result<VatListing>>
{
    public async Task<Result<VatListing>> HandleAsync(GetVatListingQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var vouchers = await db.Vouchers.AsNoTracking()
            .Include(v => v.VatLines)
            .Where(v => v.Status == VoucherStatus.Posted && v.VatLines.Any(l =>
                l.Direction == query.Direction && l.FilingPeriodStart >= query.From && l.FilingPeriodStart <= query.To))
            .ToListAsync(cancellationToken);
        var partnerIds = vouchers.Where(v => v.PartnerId != null).Select(v => v.PartnerId!.Value).Distinct().ToList();
        var names = await db.Partners.AsNoTracking()
            .Where(p => partnerIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);

        var rows = vouchers
            .SelectMany(v => v.VatLines
                .Where(l => l.Direction == query.Direction && l.FilingPeriodStart >= query.From && l.FilingPeriodStart <= query.To)
                .Select(l => (Voucher: v, Line: l)))
            .OrderBy(x => x.Line.InvoiceDate ?? x.Voucher.PostingDate)
            .ThenBy(x => x.Voucher.Number, StringComparer.Ordinal)
            .ThenBy(x => x.Line.LineNo)
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Line.InvoiceNo)
                ? (object)x.Line.Id
                : (
                    x.Line.InvoiceSeries?.Trim() ?? string.Empty,
                    x.Line.InvoiceNo.Trim(),
                    x.Line.InvoiceDate,
                    x.Line.PartnerTaxCode ?? (x.Voucher.PartnerId is { } pid ? pid.ToString() : string.Empty),
                    x.Line.VatRatePercent,
                    x.Line.Category,
                    x.Line.IsDeductible,
                    x.Line.FilingPeriodStart,
                    x.Voucher.Type is VoucherType.PurchaseAdjustment or VoucherType.SalesAdjustment))
            .Select(g =>
            {
                // One supplier invoice split over several vouchers is one row of the listing (owner decision 2026-12-09).
                var first = g.First();
                var sign = first.Voucher.Type is VoucherType.PurchaseAdjustment or VoucherType.SalesAdjustment ? -1m : 1m;
                var name = first.Voucher.PartnerId is { } id ? names.GetValueOrDefault(id) : null;
                var voucherNumbers = string.Join(", ", g.Select(x => x.Voucher.Number).Distinct());
                return new VatListingRow(
                    first.Line.FilingPeriodStart, first.Line.InvoiceSeries, first.Line.InvoiceNo, first.Line.InvoiceDate, voucherNumbers, first.Voucher.PostingDate,
                    name, first.Line.PartnerTaxCode, sign * g.Sum(x => x.Line.GoodsAmount), first.Line.VatRatePercent, sign * g.Sum(x => x.Line.VatAmount), first.Line.IsDeductible, first.Line.Category);
            })
            .ToList();

        var byRate = rows
            .GroupBy(r => (r.Category, r.VatRatePercent))
            .OrderBy(g => g.Key.Category)
            .ThenBy(g => g.Key.VatRatePercent)
            .Select(g => new VatRateTotal(g.Key.VatRatePercent, g.Sum(r => r.GoodsAmount), g.Sum(r => r.VatAmount), g.Key.Category))
            .ToList();
        return Result.Success(new VatListing(
            rows, byRate, rows.Sum(r => r.GoodsAmount), rows.Sum(r => r.VatAmount), rows.Where(r => r.IsDeductible).Sum(r => r.VatAmount)));
    }
}
