using SlineBook.Application.Accounts;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.EInvoices;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Application.Vouchers;
using SlineBook.Domain.Common;
using SlineBook.Domain.Policies;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Invoices;

/// <summary>
/// One line of a purchase or sales invoice: the account the amount before tax goes to (expense, asset or revenue
/// account chosen by the user) and the amount. The debt account (331 or 131) and tax accounts come from posting roles.
/// </summary>
public sealed record InvoiceLineInput(
    Guid AccountId,
    decimal Amount,
    string? Description = null,
    Guid? CostItemId = null,
    Guid? DepartmentId = null,
    Guid? ItemId = null,
    string? ItemName = null,
    decimal? Quantity = null,
    decimal? UnitPrice = null,
    string? UnitName = null,
    Guid? WarehouseId = null,
    decimal? DiscountRate = null,
    decimal DiscountAmount = 0m,
    string? VatKey = null);

/// <summary>
/// Saves a draft purchase or sales invoice (not through stock; ADR-037). Everything goes through the debt account
/// first (D1, ADR-033): a purchase is <c>Nợ chi phí/TS, Nợ thuế GTGT đầu vào / Có 331</c>, a sale is
/// <c>Nợ 131 / Có doanh thu, Có thuế GTGT đầu ra</c>. When part of it is paid on entry a receipt/payment voucher is
/// generated and replaced on every save; it settles the debt when the invoice is posted.
/// </summary>
public sealed record SaveInvoiceCommand(
    Guid? Id,
    VoucherType Type,
    string? Number,
    DateOnly VoucherDate,
    DateOnly PostingDate,
    DateOnly? InvoiceDate,
    Guid? PartnerId,
    string? Description,
    IReadOnlyList<InvoiceLineInput> Lines,
    IReadOnlyList<VatLineInput> VatLines,
    PaymentMethod PaymentMethod = PaymentMethod.None,
    Guid? BankAccountId = null,
    decimal PaymentAmount = 0m,
    bool IsFixedAsset = false,
    uint RowVersion = 0,
    TradeKind? TradeKind = null,
    IReadOnlyList<Guid>? EInvoiceIds = null,
    DateOnly? DueDate = null);

public sealed class SaveInvoiceHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    ICurrentSession session,
    IClock clock,
    PostingAccountResolver resolver,
    AccountRuleStore accountRules) : ICommandHandler<SaveInvoiceCommand, Result<SavedVoucher>>
{
    public async Task<Result<SavedVoucher>> HandleAsync(SaveInvoiceCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(command.Id is null ? PermissionCodes.VoucherCreate : PermissionCodes.VoucherUpdate) is { } forbidden)
        {
            return forbidden;
        }

        if (command.Type is not (VoucherType.PurchaseInvoice or VoucherType.SalesInvoice))
        {
            return new Error("invoice.type_invalid", VoucherTexts.InvoiceTypeInvalid);
        }

        if (command.PartnerId is null)
        {
            return new Error("invoice.partner_required", VoucherTexts.InvoicePartnerRequired);
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var saved = await SaveInTransactionAsync(db, command, cancellationToken);
            if (saved.IsFailure)
            {
                return saved.Error!;
            }

            if (command.EInvoiceIds is { Count: > 0 } eInvoices
                && await EInvoiceFillLinks.AddAsync(db, eInvoices, saved.Value.Invoice, cancellationToken) is { } notLinked)
            {
                return notLinked;
            }

            await transaction.CommitAsync(cancellationToken);
            var (invoice, vatLines) = saved.Value;
            var warnings = await DuplicateInvoiceWarningsAsync(db, invoice, vatLines, cancellationToken);
            return Result.Success(new SavedVoucher(invoice.Id, invoice.Number, invoice.RowVersion, warnings));
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new Error("concurrency", AppMessages.ConcurrencyConflict);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            return new Error("voucher.number_taken", VoucherTexts.NumberTaken);
        }
    }

    /// <summary>
    /// The whole save inside the caller's transaction, so other work (an imported e-invoice) can be committed with it.
    /// The caller has checked the permission and handles domain and database exceptions.
    /// </summary>
    internal async Task<Result<(Voucher Invoice, IReadOnlyList<VatLineInput> VatLines)>> SaveInTransactionAsync(
        IDatasetDbContext db, SaveInvoiceCommand command, CancellationToken cancellationToken)
    {
            var isPurchase = command.Type == VoucherType.PurchaseInvoice;
            var roles = new List<PostingRole> { isPurchase ? PostingRole.PayableSupplier : PostingRole.ReceivableCustomer };
            if (command.VatLines.Any(v => v.VatAmount > 0m || v.GoodsAmount > 0m))
            {
                roles.Add(isPurchase ? (command.IsFixedAsset ? PostingRole.VatInputFixedAsset : PostingRole.VatInputGoods) : PostingRole.VatOutput);
            }

            var paysNow = command.PaymentMethod != PaymentMethod.None && command.PaymentAmount > 0m;
            if (paysNow && command.PaymentMethod == PaymentMethod.Cash)
            {
                roles.Add(PostingRole.Cash);
            }

            var accounts = await resolver.ResolveAsync(db, command.PostingDate, roles, cancellationToken);
            if (accounts.IsFailure)
            {
                return accounts.Error!;
            }

            var purchaseKind = command.TradeKind ?? TradeKind.Goods;
            if (isPurchase && purchaseKind == TradeKind.Services && command.IsFixedAsset)
            {
                return new Error("invoice.services_fixed_asset", VoucherTexts.InvoiceServicesFixedAsset);
            }

            {
                var lineAccountIds = command.Lines.Select(l => l.AccountId).Distinct().ToList();
                var numbers = await db.Accounts.AsNoTracking().Where(a => lineAccountIds.Contains(a.Id))
                    .ToDictionaryAsync(a => a.Id, a => a.Number, cancellationToken);
                var rules = await accountRules.LoadAsync(cancellationToken);
                for (var i = 0; i < command.Lines.Count; i++)
                {
                    if (numbers.TryGetValue(command.Lines[i].AccountId, out var number) && !(isPurchase
                            ? rules.AllowsPurchase(number, purchaseKind, command.IsFixedAsset)
                            : rules.AllowsSale(number, purchaseKind)))
                    {
                        return new Error(
                            "invoice.account_not_allowed",
                            string.Format(CultureInfo.GetCultureInfo("vi-VN"), VoucherTexts.InvoiceAccountNotAllowed, i + 1, number, KindLabel(isPurchase, purchaseKind, command.IsFixedAsset)));
                    }
                }
            }

            var vatLines = await PrepareVatLinesAsync(db, command, cancellationToken);
            var built = InvoiceLines.Build(command, vatLines, accounts.Value);
            if (built.IsFailure)
            {
                return built.Error!;
            }

            var header = new VoucherHeader(
                command.VoucherDate,
                command.PostingDate,
                command.InvoiceDate,
                command.PartnerId,
                command.Description,
                command.PaymentMethod,
                command.PaymentMethod == PaymentMethod.Bank ? command.BankAccountId : null,
                command.PaymentMethod == PaymentMethod.None ? 0m : command.PaymentAmount,
                TradeKind: purchaseKind,
                DueDate: command.DueDate);

            var save = new SaveVoucherCommand(command.Id, command.Type, command.Number, header, built.Value, command.RowVersion, vatLines);
            var staged = await SaveVoucherHandler.StageAsync(db, save, session.User?.UserName, clock.Now, cancellationToken);
            if (staged.IsFailure)
            {
                return staged.Error!;
            }

            var invoice = staged.Value;
            await db.SaveChangesAsync(cancellationToken);

            // The generated receipt/payment is rebuilt from the invoice every time (D1): drop the old one, then add the new one.
            var previous = await db.Vouchers.Include(v => v.Lines)
                .Where(v => v.ParentVoucherId == invoice.Id && v.IsAutoGenerated)
                .ToListAsync(cancellationToken);
            if (previous.Count > 0)
            {
                db.Vouchers.RemoveRange(previous);
                await db.SaveChangesAsync(cancellationToken);
            }

            if (paysNow)
            {
                var generated = await GeneratePaymentAsync(db, invoice, accounts.Value, previous.FirstOrDefault(), cancellationToken);
                if (generated.IsFailure)
                {
                    return generated.Error!;
                }

                await db.SaveChangesAsync(cancellationToken);
            }

            return Result.Success<(Voucher, IReadOnlyList<VatLineInput>)>((invoice, vatLines));
    }

    private static string KindLabel(bool isPurchase, TradeKind kind, bool isFixedAsset) => isPurchase
        ? kind == TradeKind.Services ? "mua dịch vụ" : isFixedAsset ? "mua tài sản cố định" : "mua hàng hóa"
        : kind == TradeKind.Services ? "bán dịch vụ" : "bán hàng hóa";

    /// <summary>
    /// An invoice may be split over several vouchers (e.g. goods and services), so a repeated invoice is only a
    /// warning: it names the other voucher and the goods amount already entered there. Suppliers number their own
    /// invoices, so a purchase is compared within its supplier; our own invoice numbers are unique over all customers.
    /// </summary>
    private static async Task<IReadOnlyList<string>> DuplicateInvoiceWarningsAsync(
        IDatasetDbContext db, Voucher invoice, IReadOnlyList<VatLineInput> vatLines, CancellationToken cancellationToken)
    {
        var (voucherId, type, partnerId) = (invoice.Id, invoice.Type, invoice.PartnerId);
        var anyPartner = type == VoucherType.SalesInvoice;
        var warnings = new List<string>();
        foreach (var key in vatLines.Where(v => !string.IsNullOrWhiteSpace(v.InvoiceNo))
                     .Select(v => (Series: v.InvoiceSeries?.Trim() ?? string.Empty, No: v.InvoiceNo!.Trim())).Distinct())
        {
            var others = await db.Vouchers.AsNoTracking()
                .Where(v => v.Id != voucherId && v.Type == type && (anyPartner || v.PartnerId == partnerId))
                .SelectMany(v => v.VatLines.Where(l => l.InvoiceNo == key.No && (l.InvoiceSeries ?? string.Empty) == key.Series)
                    .Select(l => new { v.Number, l.GoodsAmount }))
                .ToListAsync(cancellationToken);
            foreach (var group in others.GroupBy(o => o.Number))
            {
                warnings.Add(string.Format(CultureInfo.GetCultureInfo("vi-VN"), VoucherTexts.InvoiceDuplicateWarning,
                    string.Join(' ', new[] { key.Series, key.No }.Where(s => s.Length > 0)), group.Key, group.Sum(o => o.GoodsAmount)));
            }
        }

        return warnings;
    }

    /// <summary>Fills what the user left empty on each VAT line: invoice date, partner tax code, and the filing period of the policy (ADR-044).</summary>
    private static async Task<IReadOnlyList<VatLineInput>> PrepareVatLinesAsync(IDatasetDbContext db, SaveInvoiceCommand command, CancellationToken cancellationToken)
    {
        if (command.VatLines.Count == 0)
        {
            return command.VatLines;
        }

        var period = await VatFilingPolicy.GetAsync(db, command.PostingDate, cancellationToken);
        var taxCode = await db.Partners.AsNoTracking()
            .Where(p => p.Id == command.PartnerId)
            .Select(p => p.TaxCode)
            .SingleOrDefaultAsync(cancellationToken);
        return command.VatLines.Select(v => v with
        {
            InvoiceDate = v.InvoiceDate ?? command.InvoiceDate,
            PartnerTaxCode = string.IsNullOrWhiteSpace(v.PartnerTaxCode) ? taxCode : v.PartnerTaxCode,
            FilingPeriodStart = v.FilingPeriodStart ?? VatFilingPeriods.StartOf(command.PostingDate, period),
        }).ToList();
    }

    private async Task<Result> GeneratePaymentAsync(
        IDatasetDbContext db,
        Voucher invoice,
        IReadOnlyDictionary<PostingRole, Guid> accounts,
        Voucher? previous,
        CancellationToken cancellationToken)
    {
        var isPurchase = invoice.Type == VoucherType.PurchaseInvoice;
        var debtAccount = accounts[isPurchase ? PostingRole.PayableSupplier : PostingRole.ReceivableCustomer];
        Guid moneyAccount;
        VoucherType childType;
        if (invoice.PaymentMethod == PaymentMethod.Bank)
        {
            var bank = invoice.BankAccountId is { } bankId
                ? await db.BankAccounts.AsNoTracking().SingleOrDefaultAsync(b => b.Id == bankId, cancellationToken)
                : null;
            if (bank is null)
            {
                return Result.Failure(new Error("invoice.bank_required", VoucherTexts.PaymentBankMissing));
            }

            moneyAccount = bank.GlAccountId;
            childType = isPurchase ? VoucherType.BankDebit : VoucherType.BankCredit;
        }
        else
        {
            moneyAccount = accounts[PostingRole.Cash];
            childType = isPurchase ? VoucherType.CashPayment : VoucherType.CashReceipt;
        }

        var header = new VoucherHeader(
            invoice.VoucherDate,
            invoice.PostingDate,
            Description: string.Format(CultureInfo.CurrentCulture, VoucherTexts.PaymentDescription, invoice.Number),
            PartnerId: invoice.PartnerId,
            BankAccountId: invoice.PaymentMethod == PaymentMethod.Bank ? invoice.BankAccountId : null);
        var line = isPurchase
            ? new VoucherLineInput(debtAccount, moneyAccount, invoice.PaymentAmount, invoice.PartnerId, Description: header.Description)
            : new VoucherLineInput(moneyAccount, debtAccount, invoice.PaymentAmount, invoice.PartnerId, Description: header.Description);

        // Keep the old number when the type did not change, so editing an invoice does not burn numbers.
        var number = previous is not null && previous.Type == childType ? previous.Number : null;
        var save = new SaveVoucherCommand(null, childType, number, header, [line]);
        var staged = await SaveVoucherHandler.StageAsync(db, save, session.User?.UserName, clock.Now, cancellationToken);
        if (staged.IsFailure)
        {
            return Result.Failure(staged.Error!);
        }

        staged.Value.MarkAutoGenerated(invoice.Id);
        return Result.Success();
    }
}

/// <summary>Builds the posting lines of an invoice from its simple lines and VAT lines.</summary>
internal static class InvoiceLines
{
    public static Result<IReadOnlyList<VoucherLineInput>> Build(
        SaveInvoiceCommand command,
        IReadOnlyList<VatLineInput> vatLines,
        IReadOnlyDictionary<PostingRole, Guid> accounts)
    {
        var vietnamese = CultureInfo.GetCultureInfo("vi-VN");
        if (command.Lines.Count == 0)
        {
            return new Error("invoice.no_lines", VoucherTexts.InvoiceNoLines);
        }

        for (var i = 0; i < command.Lines.Count; i++)
        {
            if (command.Lines[i].AccountId == Guid.Empty || command.Lines[i].Amount <= 0m)
            {
                return new Error("invoice.line_invalid", string.Format(vietnamese, VoucherTexts.InvoiceLineInvalid, i + 1));
            }
        }

        var isPurchase = command.Type == VoucherType.PurchaseInvoice;
        var expected = isPurchase ? VatDirection.Input : VatDirection.Output;
        for (var i = 0; i < vatLines.Count; i++)
        {
            if (vatLines[i].Direction != expected)
            {
                return new Error("invoice.vat_direction", string.Format(vietnamese, VoucherTexts.VatDirectionMismatch, i + 1));
            }
        }

        var goods = command.Lines.Sum(l => l.Amount);
        if (vatLines.Count > 0 && vatLines.Sum(v => v.GoodsAmount) != goods)
        {
            return new Error("invoice.vat_goods_mismatch", string.Format(vietnamese, VoucherTexts.VatGoodsMismatch, vatLines.Sum(v => v.GoodsAmount), goods));
        }

        var debt = accounts[isPurchase ? PostingRole.PayableSupplier : PostingRole.ReceivableCustomer];
        var lines = new List<VoucherLineInput>();
        foreach (var l in command.Lines)
        {
            lines.Add(isPurchase
                ? new VoucherLineInput(l.AccountId, debt, l.Amount, command.PartnerId, l.ItemId, l.CostItemId, l.DepartmentId, l.Description, ItemName: l.ItemName, Quantity: l.Quantity, UnitPrice: l.UnitPrice, UnitName: l.UnitName, WarehouseId: l.WarehouseId, DiscountRate: l.DiscountRate, DiscountAmount: l.DiscountAmount, VatKey: l.VatKey)
                : new VoucherLineInput(debt, l.AccountId, l.Amount, command.PartnerId, l.ItemId, l.CostItemId, l.DepartmentId, l.Description, ItemName: l.ItemName, Quantity: l.Quantity, UnitPrice: l.UnitPrice, UnitName: l.UnitName, WarehouseId: l.WarehouseId, DiscountRate: l.DiscountRate, DiscountAmount: l.DiscountAmount, VatKey: l.VatKey));
        }

        var inputRole = command.IsFixedAsset ? PostingRole.VatInputFixedAsset : PostingRole.VatInputGoods;
        for (var i = 0; i < vatLines.Count; i++)
        {
            var vat = vatLines[i];
            if (vat.GoodsAmount <= 0m)
            {
                continue;
            }

            // Computed here only for the posting line; the domain recomputes the saved value the same way.
            var amount = vat.IsVatAmountManual ? vat.VatAmount : MoneyRounding.PercentOf(vat.GoodsAmount, vat.VatRatePercent, 0);
            if (amount <= 0m)
            {
                continue;
            }

            if (isPurchase)
            {
                // Tax that may not be claimed is cost (ADR-045): it goes to the accounts of the lines it taxes (ADR-063).
                var key = VatCost.KeyOf(vat.Category, vat.VatRatePercent);
                var debits = vat.IsDeductible
                    ? [(AccountId: accounts[inputRole], Amount: amount)]
                    : VatCost.Split(amount, key, command.Lines.Select(l => (l.AccountId, l.Amount, l.VatKey)).ToList());
                foreach (var debit in debits)
                {
                    lines.Add(new VoucherLineInput(debit.AccountId, debt, debit.Amount, command.PartnerId, Kind: VoucherLineKind.Tax, VatLineNo: i + 1, VatKey: key));
                }
            }
            else
            {
                lines.Add(new VoucherLineInput(debt, accounts[PostingRole.VatOutput], amount, command.PartnerId, Kind: VoucherLineKind.Tax, VatLineNo: i + 1));
            }
        }

        return Result.Success<IReadOnlyList<VoucherLineInput>>(lines);
    }
}

/// <summary>Reads the VAT filing-period policy (monthly or quarterly) in force on a date.</summary>
public static class VatFilingPolicy
{
    public static async Task<VatFilingPeriod> GetAsync(IDatasetDbContext db, DateOnly date, CancellationToken cancellationToken)
    {
        var value = await db.AccountingPolicies.AsNoTracking()
            .Where(p => p.Kind == PolicyKind.VatFilingPeriod && p.EffectiveFrom <= date)
            .OrderByDescending(p => p.EffectiveFrom)
            .Select(p => p.Value)
            .FirstOrDefaultAsync(cancellationToken);
        return Enum.TryParse<VatFilingPeriod>(value, out var period) ? period : VatFilingPeriod.Quarterly;
    }
}

/// <summary>Start of the VAT filing period (month or quarter, by the company's policy) that contains a date.</summary>
public sealed record GetVatFilingPeriodStartQuery(DateOnly Date);

public sealed class GetVatFilingPeriodStartHandler(IDatasetDbContextFactory dbFactory)
    : IQueryHandler<GetVatFilingPeriodStartQuery, Result<DateOnly>>
{
    public async Task<Result<DateOnly>> HandleAsync(GetVatFilingPeriodStartQuery query, CancellationToken cancellationToken = default)
    {
        await using var db = dbFactory.Create();
        var period = await VatFilingPolicy.GetAsync(db, query.Date, cancellationToken);
        return Result.Success(VatFilingPeriods.StartOf(query.Date, period));
    }
}
