using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Persistence;
using SlineBook.Application.Reports;
using SlineBook.Domain.Partners;
using SlineBook.Application.Security;
using SlineBook.Application.Vouchers;
using SlineBook.Domain.Accounts;
using SlineBook.Domain.Common;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Opening;

public static class OpeningTexts
{
    public const string Settled = "Số dư đầu kỳ đã được gạch nợ, bỏ gạch nợ trước khi sửa.";
    public const string Description = "Số dư đầu kỳ";
    public const string ActionSaved = "Lưu số dư đầu kỳ";
    public const string NoDataset = "Chưa mở bộ dữ liệu.";
    public const string Locked = "Kỳ đã khóa sổ đến {0:dd/MM/yyyy}, không sửa được số dư đầu kỳ.";
    public const string AccountNotFound = "Dòng {0}: không tìm thấy tài khoản.";
    public const string NotPostable = "Dòng {0}: tài khoản {1} còn tài khoản chi tiết hoặc đã ngừng sử dụng, hãy nhập vào tài khoản chi tiết.";
    public const string AmountInvalid = "Dòng {0}: số tiền phải lớn hơn 0.";
    public const string PartnerRequired = "Dòng {0}: tài khoản {1} phải chọn đối tượng.";
    public const string PartnerNotAllowed = "Dòng {0}: tài khoản {1} không theo dõi theo đối tượng.";
    public const string PartnerNotFound = "Dòng {0}: không tìm thấy đối tượng.";
    public const string BankRequired = "Dòng {0}: tài khoản {1} thuộc tiền gửi ngân hàng, phải gắn với một tài khoản ngân hàng.";
    public const string BankMismatch = "Dòng {0}: tài khoản ngân hàng không gắn với tài khoản {1}.";
    public const string Duplicate = "Dòng {0}: trùng tài khoản, đối tượng và bên với dòng {1}.";
    public const string Unbalanced = "Tổng dư Nợ {0:N0} khác tổng dư Có {1:N0}, chênh lệch {2:N0}.";
}

/// <summary>One line of the opening balance sheet: an account (with partner for debts), side and amount.</summary>
public sealed record OpeningLineInput(Guid AccountId, LedgerSide Side, decimal Amount, Guid? PartnerId = null, string? RefNumber = null, DateOnly? RefDate = null);

public sealed record OpeningLineDto(
    Guid AccountId,
    string AccountNumber,
    string AccountName,
    LedgerSide Side,
    decimal Amount,
    Guid? PartnerId,
    string? PartnerCode,
    string? PartnerName,
    Guid? BankAccountId,
    string? BankAccountCode,
    string? RefNumber = null,
    DateOnly? RefDate = null);

public sealed record OpeningBalanceSheet(
    DateOnly Date,
    bool Exists,
    bool IsLocked,
    IReadOnlyList<OpeningLineDto> Lines,
    decimal TotalDebit,
    decimal TotalCredit);

/// <summary>Pure checks of an opening balance sheet, so they can be tested without a database.</summary>
public static class OpeningBalanceChecker
{
    public static Result<IReadOnlyList<(OpeningLineInput Line, Guid? BankAccountId)>> Check(
        IReadOnlyList<OpeningLineInput> lines,
        IReadOnlyCollection<Account> accounts,
        IReadOnlyCollection<Domain.Banking.BankAccount> bankAccounts,
        IReadOnlySet<Guid> existingPartners)
    {
        var resolved = new List<(OpeningLineInput, Guid?)>();
        var seen = new Dictionary<(Guid, Guid?, LedgerSide, string), int>();
        decimal debit = 0m, credit = 0m;
        for (var i = 0; i < lines.Count; i++)
        {
            var no = i + 1;
            var line = lines[i];
            var account = accounts.FirstOrDefault(a => a.Id == line.AccountId);
            if (account is null)
            {
                return Fail("opening.account_not_found", OpeningTexts.AccountNotFound, no);
            }

            if (!PostingRoleResolver.IsPostable(account, accounts))
            {
                return Fail("opening.not_postable", OpeningTexts.NotPostable, no, account.Number);
            }

            if (line.Amount <= 0m)
            {
                return Fail("opening.amount_invalid", OpeningTexts.AmountInvalid, no);
            }

            var isDebt = VoucherPostingChecker.IsDebtAccount(account.Number);
            if (isDebt && line.PartnerId is null)
            {
                return Fail("opening.partner_required", OpeningTexts.PartnerRequired, no, account.Number);
            }

            if (!isDebt && line.PartnerId is not null)
            {
                return Fail("opening.partner_not_allowed", OpeningTexts.PartnerNotAllowed, no, account.Number);
            }

            if (line.PartnerId is { } partnerId && !existingPartners.Contains(partnerId))
            {
                return Fail("opening.partner_not_found", OpeningTexts.PartnerNotFound, no);
            }

            Guid? bankId = null;
            if (VoucherPostingChecker.IsBankAccountNumber(account.Number))
            {
                var bank = VoucherPostingChecker.BankFor(account.Id, bankAccounts);
                if (bank is null)
                {
                    return Fail("opening.bank_required", OpeningTexts.BankRequired, no, account.Number);
                }

                bankId = bank.Id;
            }

            var key = (line.AccountId, line.PartnerId, line.Side, line.RefNumber?.Trim().ToUpperInvariant() ?? string.Empty);
            if (seen.TryGetValue(key, out var first))
            {
                return Fail("opening.duplicate", OpeningTexts.Duplicate, no, first);
            }

            seen[key] = no;
            if (line.Side == LedgerSide.Debit)
            {
                debit += line.Amount;
            }
            else
            {
                credit += line.Amount;
            }

            resolved.Add((line, bankId));
        }

        if (debit != credit)
        {
            return new Error("opening.unbalanced", string.Format(System.Globalization.CultureInfo.CurrentCulture, OpeningTexts.Unbalanced, debit, credit, Math.Abs(debit - credit)));
        }

        return Result.Success<IReadOnlyList<(OpeningLineInput, Guid?)>>(resolved);
    }

    private static Error Fail(string code, string template, params object[] args) =>
        new(code, string.Format(System.Globalization.CultureInfo.CurrentCulture, template, args));
}

public sealed record GetOpeningBalancesQuery;

public sealed class GetOpeningBalancesHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer, IDatasetContext dataset)
    : IQueryHandler<GetOpeningBalancesQuery, Result<OpeningBalanceSheet>>
{
    public async Task<Result<OpeningBalanceSheet>> HandleAsync(GetOpeningBalancesQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        if (dataset.Session is not { } session)
        {
            return new Error("opening.no_dataset", OpeningTexts.NoDataset);
        }

        await using var db = dbFactory.Create();
        var lockDate = (await db.PeriodLock.AsNoTracking().SingleOrDefaultAsync(cancellationToken))?.LockDate;
        var entries = await db.LedgerEntries.AsNoTracking().Where(e => e.IsOpening).OrderBy(e => e.Seq).ToListAsync(cancellationToken);
        var accountIds = entries.Select(e => e.AccountId).Distinct().ToList();
        var accounts = await db.Accounts.AsNoTracking().Where(a => accountIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, cancellationToken);
        var partnerIds = entries.Where(e => e.PartnerId != null).Select(e => e.PartnerId!.Value).Distinct().ToList();
        var partners = await db.Partners.AsNoTracking().Where(p => partnerIds.Contains(p.Id)).Select(p => new { p.Id, p.Code, p.Name }).ToDictionaryAsync(p => p.Id, cancellationToken);
        var bankIds = entries.Where(e => e.BankAccountId != null).Select(e => e.BankAccountId!.Value).Distinct().ToList();
        var banks = await db.BankAccounts.AsNoTracking().Where(b => bankIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Code, cancellationToken);

        IReadOnlyList<OpeningLineDto> lines = entries.Select(e =>
        {
            var account = accounts[e.AccountId];
            var partner = e.PartnerId is { } pid && partners.TryGetValue(pid, out var p) ? p : null;
            var bankCode = e.BankAccountId is { } bid && banks.TryGetValue(bid, out var code) ? code : null;
            return new OpeningLineDto(e.AccountId, account.Number, account.Name, e.Side, e.Amount, e.PartnerId, partner?.Code, partner?.Name, e.BankAccountId, bankCode, e.RefNumber, e.RefDate);
        }).ToList();

        var date = session.AccountingStartDate;
        return Result.Success(new OpeningBalanceSheet(
            date,
            entries.Count > 0,
            lockDate is { } l && l >= date,
            lines,
            entries.Where(e => e.Side == LedgerSide.Debit).Sum(e => e.Amount),
            entries.Where(e => e.Side == LedgerSide.Credit).Sum(e => e.Amount)));
    }
}

/// <summary>Replaces the whole opening balance sheet. It must balance; the voucher "DK" is created on first save.</summary>
public sealed record SaveOpeningBalancesCommand(IReadOnlyList<OpeningLineInput> Lines);

public sealed class SaveOpeningBalancesHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    IDatasetContext dataset,
    ICurrentSession session,
    IClock clock) : ICommandHandler<SaveOpeningBalancesCommand, Result<int>>
{
    public async Task<Result<int>> HandleAsync(SaveOpeningBalancesCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.OpeningManage) is { } forbidden)
        {
            return forbidden;
        }

        if (dataset.Session is not { } info)
        {
            return new Error("opening.no_dataset", OpeningTexts.NoDataset);
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var date = info.AccountingStartDate;
            var lockDate = (await db.PeriodLock.AsNoTracking().SingleOrDefaultAsync(cancellationToken))?.LockDate;
            if (lockDate is { } locked && locked >= date)
            {
                return new Error("opening.locked", string.Format(System.Globalization.CultureInfo.CurrentCulture, OpeningTexts.Locked, locked));
            }

            var accounts = await db.Accounts.AsNoTracking().ToListAsync(cancellationToken);
            var bankAccounts = await db.BankAccounts.AsNoTracking().ToListAsync(cancellationToken);
            var partnerIds = command.Lines.Where(l => l.PartnerId != null).Select(l => l.PartnerId!.Value).Distinct().ToList();
            var existing = (await db.Partners.AsNoTracking().Where(p => partnerIds.Contains(p.Id)).Select(p => p.Id).ToListAsync(cancellationToken)).ToHashSet();

            var check = OpeningBalanceChecker.Check(command.Lines, accounts, bankAccounts, existing);
            if (check.IsFailure)
            {
                return check.Error!;
            }

            var voucher = await db.Vouchers.SingleOrDefaultAsync(v => v.Type == VoucherType.Opening, cancellationToken);
            if (voucher is null)
            {
                voucher = Voucher.Create(VoucherType.Opening, "DK-" + date.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture),
                    new VoucherHeader(date, date, Description: OpeningTexts.Description));
                voucher.Post(clock.Now, session.User?.UserName);
                db.Vouchers.Add(voucher);
            }
            else
            {
                var oldIds = await db.LedgerEntries.Where(e => e.VoucherId == voucher.Id).Select(e => e.Id).ToListAsync(cancellationToken);
                if (await db.Settlements.AnyAsync(x => oldIds.Contains(x.IncreaseEntryId) || oldIds.Contains(x.DecreaseEntryId), cancellationToken))
                {
                    return new Error("opening.settled", OpeningTexts.Settled);
                }

                await db.LedgerEntries.Where(e => e.VoucherId == voucher.Id).ExecuteDeleteAsync(cancellationToken);
            }

            var seq = 1;
            db.LedgerEntries.AddRange(check.Value.Select(r =>
                LedgerEntry.Opening(voucher, seq++, r.Line.Side, r.Line.AccountId, r.Line.Amount, r.Line.PartnerId, r.BankAccountId, r.Line.RefNumber, r.Line.RefDate)));
            db.VoucherHistories.Add(new VoucherHistory(voucher.Id, clock.Now, session.User?.UserName, OpeningTexts.ActionSaved));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success(command.Lines.Count);
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }
    }
}

public sealed record OpeningAccountOption(
    Guid Id,
    string Number,
    string Name,
    bool NeedsPartner,
    bool NeedsBankAccount,
    bool IsPostable = true,
    bool IsSelectable = true);

/// <param name="CustomerTermDays">Payment term as a customer: its own, else of its group. Null when neither has one.</param>
/// <param name="SupplierTermDays">The same as a supplier.</param>
public sealed record OpeningPartnerOption(
    Guid Id, string Code, string Name, string? TaxCode = null, int? CustomerTermDays = null, int? SupplierTermDays = null);

public sealed record OpeningOptions(
    IReadOnlyList<OpeningAccountOption> Accounts,
    IReadOnlyList<OpeningPartnerOption> Partners,
    IReadOnlyList<OpeningAccountOption>? AllAccounts = null);

public sealed record GetOpeningOptionsQuery;

/// <summary>Accounts that can take an opening balance (active leaves) and the active partners to pick for debts.</summary>
public sealed class GetOpeningOptionsHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<GetOpeningOptionsQuery, Result<OpeningOptions>>
{
    public async Task<Result<OpeningOptions>> HandleAsync(GetOpeningOptionsQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var accounts = await db.Accounts.AsNoTracking().Where(a => a.IsActive).ToListAsync(cancellationToken);
        var bound = (await db.BankAccounts.AsNoTracking().Select(b => b.GlAccountId).ToListAsync(cancellationToken)).ToHashSet();
        var allAccounts = accounts
            .OrderBy(a => a.Number, StringComparer.Ordinal)
            .Select(a =>
            {
                var isPostable = PostingRoleResolver.IsPostable(a, accounts);
                var isBank = VoucherPostingChecker.IsBankAccountNumber(a.Number);
                var isSelectable = isPostable && (!isBank || bound.Contains(a.Id));
                return new OpeningAccountOption(
                    a.Id,
                    a.Number,
                    a.Name,
                    VoucherPostingChecker.IsDebtAccount(a.Number),
                    isBank,
                    isPostable,
                    isSelectable);
            })
            .ToList();
        var options = allAccounts.Where(a => a.IsSelectable).ToList();
        var partners = await db.Partners.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.Code)
            .Select(p => new OpeningPartnerOption(p.Id, p.Code, p.Name, p.TaxCode)).ToListAsync(cancellationToken);
        var customerTerms = await DebtData.TermsAsync(db, PartnerRoleType.Customer, null, cancellationToken);
        var supplierTerms = await DebtData.TermsAsync(db, PartnerRoleType.Supplier, null, cancellationToken);
        partners = partners.Select(p => p with
        {
            CustomerTermDays = customerTerms.TryGetValue(p.Id, out var asCustomer) ? asCustomer : null,
            SupplierTermDays = supplierTerms.TryGetValue(p.Id, out var asSupplier) ? asSupplier : null,
        }).ToList();
        return Result.Success(new OpeningOptions(options, partners, allAccounts));
    }
}
