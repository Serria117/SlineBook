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
    bool IsDeductible);

public sealed record VatRateTotal(decimal VatRatePercent, decimal GoodsAmount, decimal VatAmount);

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
            .Select(x =>
            {
                var sign = x.Voucher.Type is VoucherType.PurchaseAdjustment or VoucherType.SalesAdjustment ? -1m : 1m;
                var name = x.Voucher.PartnerId is { } id ? names.GetValueOrDefault(id) : null;
                return new VatListingRow(
                    x.Line.FilingPeriodStart, x.Line.InvoiceSeries, x.Line.InvoiceNo, x.Line.InvoiceDate, x.Voucher.Number, x.Voucher.PostingDate,
                    name, x.Line.PartnerTaxCode, sign * x.Line.GoodsAmount, x.Line.VatRatePercent, sign * x.Line.VatAmount, x.Line.IsDeductible);
            })
            .ToList();

        var byRate = rows
            .GroupBy(r => r.VatRatePercent)
            .OrderBy(g => g.Key)
            .Select(g => new VatRateTotal(g.Key, g.Sum(r => r.GoodsAmount), g.Sum(r => r.VatAmount)))
            .ToList();
        return Result.Success(new VatListing(
            rows, byRate, rows.Sum(r => r.GoodsAmount), rows.Sum(r => r.VatAmount), rows.Where(r => r.IsDeductible).Sum(r => r.VatAmount)));
    }
}
