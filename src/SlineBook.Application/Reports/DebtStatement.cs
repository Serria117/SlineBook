using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Reports;

/// <summary>
/// Data of the printed biên bản đối chiếu công nợ of one partner: both parties and every voucher of the period.
/// Balances follow <see cref="GetDebtSummaryQuery"/>.
/// </summary>
public sealed record GetDebtStatementQuery(DebtSide Side, Guid PartnerId, DateOnly From, DateOnly To);

public sealed record DebtParty(string Name, string? Address, string? TaxCode);

public sealed record DebtStatementLine(
    DateOnly PostingDate,
    string VoucherNumber,
    VoucherType VoucherType,
    string InvoiceNumbers,
    string? Description,
    decimal Increase,
    decimal Decrease,
    decimal Balance);

public sealed record DebtStatement(
    DebtSide Side,
    DateOnly From,
    DateOnly To,
    DebtParty Company,
    DebtParty Partner,
    decimal Opening,
    IReadOnlyList<DebtStatementLine> Lines)
{
    public decimal Increase => Lines.Sum(l => l.Increase);

    public decimal Decrease => Lines.Sum(l => l.Decrease);

    public decimal Closing => Opening + Increase - Decrease;
}

public sealed class GetDebtStatementHandler(
    IDatasetDbContextFactory dbFactory,
    IMasterDbContextFactory masterFactory,
    IDatasetContext dataset,
    Authorizer authorizer)
    : IQueryHandler<GetDebtStatementQuery, Result<DebtStatement>>
{
    public async Task<Result<DebtStatement>> HandleAsync(GetDebtStatementQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var master = masterFactory.Create();
        var companyId = dataset.Session!.CompanyId;
        var company = await master.Companies.AsNoTracking()
            .Where(c => c.Id == companyId)
            .Select(c => new DebtParty(c.Name, c.Address, c.TaxCode))
            .SingleAsync(cancellationToken);

        await using var db = dbFactory.Create();
        var partner = await db.Partners.AsNoTracking()
            .Where(p => p.Id == query.PartnerId)
            .Select(p => new DebtParty(p.Name, p.Address, p.TaxCode))
            .SingleAsync(cancellationToken);

        var entries = (await DebtData.LoadAsync(db, query.Side, query.To, cancellationToken))
            .Where(e => e.PartnerId == query.PartnerId)
            .ToList();
        var opening = entries.Where(e => e.IsOpening || e.PostingDate < query.From).Sum(e => e.IsIncrease ? e.Amount : -e.Amount);
        var within = entries.Where(e => !e.IsOpening && e.PostingDate >= query.From).ToList();

        var voucherIds = within.Select(e => e.VoucherId).Distinct().ToList();
        var vouchers = await db.Vouchers.AsNoTracking()
            .Include(v => v.VatLines)
            .Where(v => voucherIds.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, cancellationToken);

        // One line per voucher and direction: the goods and the VAT entry of an invoice read as one amount.
        var balance = opening;
        var lines = within
            .GroupBy(e => (e.VoucherId, e.IsIncrease))
            .Select(g => (Voucher: vouchers[g.Key.VoucherId], g.First().PostingDate, g.Key.IsIncrease, Amount: g.Sum(e => e.Amount)))
            .OrderBy(x => x.PostingDate).ThenByDescending(x => x.IsIncrease).ThenBy(x => x.Voucher.Number, StringComparer.Ordinal)
            .ToList()
            .Select(x =>
            {
                var increase = x.IsIncrease ? x.Amount : 0m;
                var decrease = x.IsIncrease ? 0m : x.Amount;
                balance += increase - decrease;
                var invoices = string.Join(", ", x.Voucher.VatLines
                    .Select(l => l.InvoiceNo)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct());
                return new DebtStatementLine(x.PostingDate, x.Voucher.Number, x.Voucher.Type, invoices, x.Voucher.Description, increase, decrease, balance);
            })
            .ToList();

        return Result.Success(new DebtStatement(query.Side, query.From, query.To, company, partner, opening, lines));
    }
}
