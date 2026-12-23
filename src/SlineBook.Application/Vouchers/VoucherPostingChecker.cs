using System.Globalization;
using SlineBook.Domain.Accounts;
using SlineBook.Domain.Banking;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Application.Vouchers;

/// <summary>One finding of the pre-posting check. Errors block posting; warnings need the user's confirmation.</summary>
public sealed record VoucherIssue(string Code, string Message);

public sealed record VoucherCheck(IReadOnlyList<VoucherIssue> Errors, IReadOnlyList<VoucherIssue> Warnings)
{
    public bool CanPost => Errors.Count == 0;
}

public sealed record PartnerState(Guid Id, string Code, bool IsActive);

/// <summary>Data the checker needs, loaded by the handler (the checker itself reads no database).</summary>
public sealed record VoucherCheckContext(
    IReadOnlyCollection<Account> Accounts,
    IReadOnlyCollection<BankAccount> BankAccounts,
    IReadOnlyDictionary<Guid, PartnerState> Partners,
    DateOnly? LockDate);

/// <summary>
/// Rules that decide whether a voucher may be posted: lock date, accounts exist, are active and are leaf accounts
/// (ADR-041), debt accounts have a partner, bank vouchers use the bank account's own ledger account.
/// </summary>
public static class VoucherPostingChecker
{
    /// <summary>
    /// Accounts tracked per partner (receivables, payables, advances, employees, other receivables and payables).
    /// A line on one of them must name the partner.
    /// </summary>
    private static readonly string[] DebtPrefixes = ["131", "331", "141", "334", "138", "338"];

    /// <summary>Deposit accounts: 112 and everything below it.</summary>
    private const string BankPrefix = "112";

    public static bool IsDebtAccount(string number) =>
        DebtPrefixes.Any(p => number.StartsWith(p, StringComparison.Ordinal));

    /// <summary>
    /// A count difference on a stock voucher waits on 1381 or 3381 without anybody owing it yet, so it needs no partner (ADR-074).
    /// </summary>
    private static bool NeedsPartner(VoucherType type, string number) =>
        IsDebtAccount(number)
        && !(VoucherTypeInfo.IsStockVoucher(type)
            && (number.StartsWith("1381", StringComparison.Ordinal) || number.StartsWith("3381", StringComparison.Ordinal)));

    public static bool IsCashAccountNumber(string number) => number.StartsWith("111", StringComparison.Ordinal);

    public static bool IsBankAccountNumber(string number) => number.StartsWith(BankPrefix, StringComparison.Ordinal);

    /// <summary>The bank account whose ledger account is <paramref name="accountId"/>, if any.</summary>
    public static BankAccount? BankFor(Guid accountId, IEnumerable<BankAccount> bankAccounts) =>
        bankAccounts.FirstOrDefault(b => b.GlAccountId == accountId);

    /// <summary>Fills each line's bank account ids from the bank accounts bound to its accounts (ADR-041).</summary>
    public static IReadOnlyList<VoucherLineInput> ApplyBankBinding(IEnumerable<VoucherLineInput> lines, IReadOnlyCollection<BankAccount> bankAccounts) =>
        lines.Select(l => l with
        {
            DebitBankAccountId = BankFor(l.DebitAccountId, bankAccounts)?.Id,
            CreditBankAccountId = BankFor(l.CreditAccountId, bankAccounts)?.Id,
        }).ToList();

    public static VoucherCheck Check(Voucher voucher, VoucherCheckContext context)
    {
        var errors = new List<VoucherIssue>();
        var warnings = new List<VoucherIssue>();
        void Error(string code, string message) => errors.Add(new VoucherIssue(code, message));
        string Format(string template, params object[] args) => string.Format(CultureInfo.CurrentCulture, template, args);

        if (voucher.Type == VoucherType.Opening)
        {
            Error("voucher.type_not_supported", VoucherTexts.TypeNotSupported);
            return new VoucherCheck(errors, warnings);
        }

        if (voucher.PaymentMethod != PaymentMethod.None && voucher.Type is not (VoucherType.PurchaseInvoice or VoucherType.SalesInvoice))
        {
            Error("voucher.immediate_payment_pending", VoucherTexts.ImmediatePaymentPending);
        }

        if (voucher.Lines.Count == 0)
        {
            Error("voucher.no_lines", VoucherTexts.NoLines);
            return new VoucherCheck(errors, warnings);
        }

        if (context.LockDate is { } locked && voucher.PostingDate <= locked)
        {
            Error("voucher.period_locked", Format(VoucherTexts.PeriodLocked, voucher.PostingDate, locked));
        }

        var accounts = context.Accounts.ToDictionary(a => a.Id);
        var parentsWithActiveChildren = context.Accounts.Where(a => a.IsActive && a.ParentId is not null).Select(a => a.ParentId!.Value).ToHashSet();

        if (voucher.PartnerId is { } headerPartner)
        {
            CheckPartner(headerPartner);
        }

        BankAccount? bank = null;
        var isBankVoucher = voucher.Type is VoucherType.BankCredit or VoucherType.BankDebit;
        if (isBankVoucher)
        {
            bank = context.BankAccounts.FirstOrDefault(b => b.Id == voucher.BankAccountId);
            if (bank is null)
            {
                Error("voucher.bank_missing", VoucherTexts.BankAccountMissing);
            }
            else if (!bank.IsActive)
            {
                Error("voucher.bank_inactive", Format(VoucherTexts.BankAccountInactive, bank.Code));
            }
        }

        var unboundWarned = new HashSet<Guid>();
        foreach (var line in voucher.Lines)
        {
            var debit = CheckAccount(line.LineNo, line.DebitAccountId);
            var credit = CheckAccount(line.LineNo, line.CreditAccountId);
            if (debit is null || credit is null)
            {
                continue;
            }

            if (line.PartnerId is { } linePartner)
            {
                CheckPartner(linePartner);
            }
            else if (NeedsPartner(voucher.Type, debit.Number) || NeedsPartner(voucher.Type, credit.Number))
            {
                var debtNumber = NeedsPartner(voucher.Type, debit.Number) ? debit.Number : credit.Number;
                Error("voucher.partner_required", Format(VoucherTexts.PartnerRequired, line.LineNo, debtNumber));
            }

            CheckBankSide(line.LineNo, debit, line.DebitBankAccountId);
            CheckBankSide(line.LineNo, credit, line.CreditBankAccountId);

            if (voucher.Type == VoucherType.Offset)
            {
                if (!debit.Number.StartsWith("331", StringComparison.Ordinal) || !credit.Number.StartsWith("131", StringComparison.Ordinal))
                {
                    Error("voucher.offset_accounts", Format(VoucherTexts.OffsetAccounts, line.LineNo));
                }
                else if (line.PartnerId is null || (voucher.PartnerId is { } offsetPartner && line.PartnerId != offsetPartner))
                {
                    Error("voucher.offset_partner", Format(VoucherTexts.OffsetPartner, line.LineNo));
                }
            }

            if (voucher.Type is VoucherType.CashReceipt or VoucherType.CashPayment
                && !IsCashAccountNumber(debit.Number) && !IsCashAccountNumber(credit.Number))
            {
                Error("voucher.cash_line_account", Format(VoucherTexts.CashLineAccount, line.LineNo));
            }

            if (bank is not null && debit.Id != bank.GlAccountId && credit.Id != bank.GlAccountId)
            {
                Error("voucher.bank_line_account", Format(VoucherTexts.BankLineAccount, line.LineNo, accounts.GetValueOrDefault(bank.GlAccountId)?.Number ?? "112"));
            }
        }

        return new VoucherCheck(errors, warnings);

        Account? CheckAccount(int lineNo, Guid accountId)
        {
            if (!accounts.TryGetValue(accountId, out var account))
            {
                Error("voucher.account_missing", Format(VoucherTexts.AccountMissing, lineNo));
                return null;
            }

            if (!account.IsActive)
            {
                Error("voucher.account_inactive", Format(VoucherTexts.AccountInactive, lineNo, account.Number));
                return null;
            }

            if (parentsWithActiveChildren.Contains(account.Id))
            {
                Error("voucher.account_not_postable", Format(VoucherTexts.AccountNotPostable, lineNo, account.Number));
                return null;
            }

            return account;
        }

        void CheckPartner(Guid partnerId)
        {
            if (!context.Partners.TryGetValue(partnerId, out var state) || !state.IsActive)
            {
                Error("voucher.partner_inactive", Format(VoucherTexts.PartnerInactive, state?.Code ?? partnerId.ToString()));
            }
        }

        void CheckBankSide(int lineNo, Account account, Guid? bankAccountId)
        {
            var bound = BankFor(account.Id, context.BankAccounts);
            if (bound is not null)
            {
                if (bankAccountId != bound.Id)
                {
                    Error("voucher.bank_mismatch", Format(VoucherTexts.BankMismatch, lineNo, account.Number));
                }

                return;
            }

            if (!IsBankAccountNumber(account.Number))
            {
                return;
            }

            if (isBankVoucher)
            {
                Error("voucher.bank_gl_unbound", Format(VoucherTexts.BankGlUnbound, lineNo, account.Number));
            }
            else if (unboundWarned.Add(account.Id))
            {
                warnings.Add(new VoucherIssue("voucher.bank_gl_unbound", Format(VoucherTexts.BankGlUnboundWarning, account.Number)));
            }
        }
    }
}
