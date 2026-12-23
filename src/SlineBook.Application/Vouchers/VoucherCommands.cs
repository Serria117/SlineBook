using SlineBook.Application.Accounts;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Inventory;
using SlineBook.Application.Invoices;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Common;
using SlineBook.Domain.Partners;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Vouchers;

/// <summary>
/// Saves a draft voucher (new when <see cref="Id"/> is null). An empty <see cref="Number"/> takes the next number of
/// the voucher type's sequence. Lines are the full set; bank account ids on lines are derived, not trusted.
/// </summary>
public sealed record SaveVoucherCommand(
    Guid? Id,
    VoucherType Type,
    string? Number,
    VoucherHeader Header,
    IReadOnlyList<VoucherLineInput> Lines,
    uint RowVersion = 0,
    IReadOnlyList<VatLineInput>? VatLines = null);

public sealed record SavedVoucher(Guid Id, string Number, uint RowVersion, IReadOnlyList<string>? Warnings = null);

public sealed class SaveVoucherHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    ICurrentSession session,
    IClock clock,
    AccountRuleStore accountRules) : ICommandHandler<SaveVoucherCommand, Result<SavedVoucher>>
{
    public async Task<Result<SavedVoucher>> HandleAsync(SaveVoucherCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(command.Id is null ? PermissionCodes.VoucherCreate : PermissionCodes.VoucherUpdate) is { } forbidden)
        {
            return forbidden;
        }

        // Stock vouchers have checks of their own (ADR-074); only their form may write them.
        if (VoucherTypeInfo.IsStockVoucher(command.Type))
        {
            return new Error("voucher.stock_form_only", VoucherTexts.StockFormOnly);
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            if (await CheckCounterAccountsAsync(db, command, cancellationToken) is { } notAllowed)
            {
                return notAllowed;
            }

            var staged = await StageAsync(db, command, session.User?.UserName, clock.Now, cancellationToken);
            if (staged.IsFailure)
            {
                return staged.Error!;
            }

            var voucher = staged.Value;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success(new SavedVoucher(voucher.Id, voucher.Number, voucher.RowVersion));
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
    /// A receipt or payment typed by the user may only post against the accounts its list allows (ADR-066). Vouchers
    /// the application generates go through <see cref="StageAsync"/> and are not checked.
    /// </summary>
    private async Task<Error?> CheckCounterAccountsAsync(IDatasetDbContext db, SaveVoucherCommand command, CancellationToken cancellationToken)
    {
        if (AccountRules.ForMoneyVoucher(command.Type) is not { } kind)
        {
            return null;
        }

        var receipt = command.Type is VoucherType.CashReceipt or VoucherType.BankCredit;
        var counters = command.Lines.Select(l => receipt ? l.CreditAccountId : l.DebitAccountId).ToList();
        var numbers = await db.Accounts.AsNoTracking().Where(a => counters.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => a.Number, cancellationToken);
        var rules = await accountRules.LoadAsync(cancellationToken);
        for (var i = 0; i < counters.Count; i++)
        {
            if (numbers.TryGetValue(counters[i], out var number) && !rules.Allows(kind, number))
            {
                return new Error(
                    "voucher.account_not_allowed",
                    string.Format(System.Globalization.CultureInfo.InvariantCulture, VoucherTexts.CounterAccountNotAllowed, i + 1, number, VoucherTexts.MoneyVoucherName(command.Type)));
            }
        }

        return null;
    }

    /// <summary>
    /// Applies <paramref name="command"/> to the change tracker of <paramref name="db"/> (header, lines, VAT lines,
    /// history) without saving, so another handler can add related rows in the same transaction.
    /// </summary>
    internal static async Task<Result<Voucher>> StageAsync(
        IDatasetDbContext db,
        SaveVoucherCommand command,
        string? userName,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
    var header = command.Header;
    if (header.PartnerId is { } partnerId)
    {
        var partner = await db.Partners.AsNoTracking()
            .Where(p => p.Id == partnerId)
            .Select(p => new { p.Code, p.Name })
            .SingleOrDefaultAsync(cancellationToken);
        if (partner is null)
        {
            return new Error("voucher.partner_not_found", VoucherTexts.PartnerNotFound);
        }

        header = header with { PartnerSearchText = partner.Code + " " + partner.Name };
    }

    var bankAccounts = await db.BankAccounts.AsNoTracking().ToListAsync(cancellationToken);
    var lines = VoucherPostingChecker.ApplyBankBinding(command.Lines, bankAccounts);

    Voucher voucher;
    string action;
    if (command.Id is null)
    {
        var created = await CreateAsync(db, command, header, cancellationToken);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        voucher = created.Value;
        action = VoucherTexts.ActionCreated;
        voucher.ReplaceLines(lines, command.VatLines);
        db.Vouchers.Add(voucher);
    }
    else
    {
        var loaded = await db.Vouchers.Include(v => v.Lines).Include(v => v.VatLines).SingleOrDefaultAsync(v => v.Id == command.Id, cancellationToken);
        if (loaded is null)
        {
            return new Error("voucher.not_found", VoucherTexts.NotFound);
        }

        if (loaded.IsAutoGenerated)
        {
            return new Error("voucher.auto_generated_locked", VoucherTexts.AutoGeneratedLocked);
        }

        if (loaded.Type != command.Type)
        {
            return new Error("voucher.type_changed", VoucherTexts.TypeChanged);
        }

        voucher = loaded;
        db.Entry(voucher).Property(v => v.RowVersion).OriginalValue = command.RowVersion;
        var number = (command.Number ?? string.Empty).Trim();
        if (number.Length > 0 && !string.Equals(number, voucher.Number, StringComparison.Ordinal))
        {
            if (await db.Vouchers.AnyAsync(v => v.Type == voucher.Type && v.Number == number && v.Id != voucher.Id, cancellationToken))
            {
                return new Error("voucher.number_taken", VoucherTexts.NumberTaken);
            }

            voucher.SetNumber(number);
        }

        voucher.Update(header);
        voucher.ReplaceLines(lines, command.VatLines);
        db.Entry(voucher).State = EntityState.Modified;
        foreach (var vatLine in voucher.VatLines)
        {
            db.Entry(vatLine).State = EntityState.Added;
        }

        foreach (var line in voucher.Lines)
        {
            db.Entry(line).State = EntityState.Added;
        }

        action = VoucherTexts.ActionEdited;
    }


        db.VoucherHistories.Add(new VoucherHistory(voucher.Id, now, userName, action));
        return Result.Success(voucher);
    }

    private static async Task<Result<Voucher>> CreateAsync(IDatasetDbContext db, SaveVoucherCommand command, VoucherHeader header, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(command.Type))
        {
            return new Error("voucher.type_invalid", "Loại chứng từ không hợp lệ.");
        }

        var sequence = await db.LockCodeSequenceAsync(CodeSequence.ForVoucher(command.Type), cancellationToken);
        string number;
        if (string.IsNullOrWhiteSpace(command.Number))
        {
            if (sequence is null)
            {
                return new Error("sequence.not_found", VoucherTexts.SequenceNotFound);
            }

            number = sequence.Next();
            for (var guard = 0; guard < 10_000 && await db.Vouchers.AnyAsync(v => v.Type == command.Type && v.Number == number, cancellationToken); guard++)
            {
                sequence.Consume(number);
                number = sequence.Next();
            }
        }
        else
        {
            number = command.Number.Trim();
            if (await db.Vouchers.AnyAsync(v => v.Type == command.Type && v.Number == number, cancellationToken))
            {
                return new Error("voucher.number_taken", VoucherTexts.NumberTaken);
            }
        }

        var voucher = Voucher.Create(command.Type, number, header);
        sequence?.Consume(number);
        return Result.Success(voucher);
    }
}

public sealed record PostVoucherCommand(Guid Id, bool ConfirmWarnings = false);

/// <summary>When warnings need confirmation the voucher is not posted: <see cref="Posted"/> is false and the warnings are listed.</summary>
public sealed record PostVoucherOutcome(bool Posted, IReadOnlyList<VoucherIssue> Warnings);

public sealed class PostVoucherHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    ICurrentSession session,
    IClock clock,
    PostingAccountResolver resolver) : ICommandHandler<PostVoucherCommand, Result<PostVoucherOutcome>>
{
    public async Task<Result<PostVoucherOutcome>> HandleAsync(PostVoucherCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherPost) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var voucher = await db.Vouchers.Include(v => v.Lines).SingleOrDefaultAsync(v => v.Id == command.Id, cancellationToken);
            if (voucher is null)
            {
                return new Error("voucher.not_found", VoucherTexts.NotFound);
            }

            if (voucher.IsAutoGenerated)
            {
                return new Error("voucher.auto_generated_locked", VoucherTexts.AutoGeneratedLocked);
            }

            if (voucher.Status == VoucherStatus.Posted)
            {
                return new Error("voucher.already_posted", "Chứng từ đã được ghi sổ.");
            }

            var accounts = await db.Accounts.AsNoTracking().ToListAsync(cancellationToken);
            var bankAccounts = await db.BankAccounts.AsNoTracking().ToListAsync(cancellationToken);
            var partnerIds = voucher.Lines.Select(l => l.PartnerId).Append(voucher.PartnerId).Where(id => id is not null).Select(id => id!.Value).Distinct().ToList();
            var partners = await db.Partners.AsNoTracking()
                .Where(p => partnerIds.Contains(p.Id))
                .Select(p => new PartnerState(p.Id, p.Code, p.IsActive))
                .ToDictionaryAsync(p => p.Id, cancellationToken);
            var lockDate = (await db.PeriodLock.AsNoTracking().SingleOrDefaultAsync(cancellationToken))?.LockDate;

            var check = VoucherPostingChecker.Check(voucher, new VoucherCheckContext(accounts, bankAccounts, partners, lockDate));
            if (!check.CanPost)
            {
                return new Error(check.Errors[0].Code, string.Join('\n', check.Errors.Select(e => e.Message)));
            }

            var stock = await StockPosting.CheckAsync(db, resolver, voucher, cancellationToken);
            if (stock.Errors.Count > 0)
            {
                return new Error(stock.Errors[0].Code, string.Join('\n', stock.Errors.Select(e => e.Message)));
            }

            var payments = InvoicePayments.IsInvoice(voucher)
                ? await db.Vouchers.Include(v => v.Lines)
                    .Where(v => v.ParentVoucherId == voucher.Id && v.IsAutoGenerated)
                    .ToListAsync(cancellationToken)
                : [];
            if (InvoicePayments.IsInvoice(voucher) && voucher.PaymentMethod != PaymentMethod.None && voucher.PaymentAmount > 0m && payments.Count == 0)
            {
                return new Error("invoice.payment_missing", VoucherTexts.PaymentVoucherMissing);
            }

            var paymentCheckContext = new VoucherCheckContext(accounts, bankAccounts, partners, lockDate);
            foreach (var payment in payments)
            {
                var paymentCheck = VoucherPostingChecker.Check(payment, paymentCheckContext);
                if (!paymentCheck.CanPost)
                {
                    return new Error(paymentCheck.Errors[0].Code, string.Join('\n', paymentCheck.Errors.Select(e => e.Message)));
                }
            }

            IReadOnlyList<VoucherIssue> warnings =
                [.. check.Warnings, .. stock.Warnings, .. await PostingWarnings.CheckAsync(db, voucher, payments, cancellationToken)];
            if (warnings.Count > 0 && !command.ConfirmWarnings)
            {
                return Result.Success(new PostVoucherOutcome(false, warnings));
            }

            Voucher? original = null;
            if (InvoicePayments.IsAdjustment(voucher))
            {
                original = await db.Vouchers.AsNoTracking().SingleOrDefaultAsync(v => v.Id == voucher.ParentVoucherId, cancellationToken);
                if (original is null || original.Status != VoucherStatus.Posted)
                {
                    return new Error("adjustment.original_invalid", VoucherTexts.AdjustmentOriginalInvalid);
                }

                var posted = await db.Vouchers.AsNoTracking()
                    .Where(v => v.ParentVoucherId == original.Id && v.Type == voucher.Type && v.Status == VoucherStatus.Posted && v.Id != voucher.Id)
                    .SumAsync(v => v.TotalAmount, cancellationToken);
                if (posted + voucher.TotalAmount > original.TotalAmount)
                {
                    return new Error("adjustment.exceeds_original", string.Format(System.Globalization.CultureInfo.GetCultureInfo("vi-VN"), VoucherTexts.AdjustmentExceedsOriginal, original.TotalAmount - posted));
                }
            }

            voucher.Post(clock.Now, session.User?.UserName);
            var entries = voucher.Lines.SelectMany(l => LedgerEntry.FromLine(voucher, l)).ToList();
            db.LedgerEntries.AddRange(entries);
            db.VoucherHistories.Add(new VoucherHistory(voucher.Id, clock.Now, session.User?.UserName, VoucherTexts.ActionPosted));
            if (original is not null)
            {
                // The original first; what it no longer owes goes against the increase made by the same correcting invoice.
                var targets = (await CorrectionSiblings.OfAsync(db, voucher, cancellationToken)).Prepend(original.Id).ToList();
                var originalEntries = await db.LedgerEntries.AsNoTracking().Where(e => targets.Contains(e.VoucherId)).ToListAsync(cancellationToken);
                var settled = await CorrectionSiblings.SettledAsync(db, originalEntries, cancellationToken);
                db.Settlements.AddRange(InvoicePayments.SettleAdjustment(voucher, entries, originalEntries, settled));
            }

            foreach (var payment in payments)
            {
                payment.Post(clock.Now, session.User?.UserName);
                var paymentEntries = payment.Lines.SelectMany(l => LedgerEntry.FromLine(payment, l)).ToList();
                db.LedgerEntries.AddRange(paymentEntries);
                db.Settlements.AddRange(InvoicePayments.Settle(voucher, entries, payment, paymentEntries));
                db.VoucherHistories.Add(new VoucherHistory(payment.Id, clock.Now, session.User?.UserName, VoucherTexts.ActionPosted));
            }

            await db.SaveChangesAsync(cancellationToken);
            if (InvoicePayments.IsInvoice(voucher))
            {
                // The reduction of the same correcting invoice may have been posted first.
                var reductions = await CorrectionSiblings.OfAsync(db, voucher, cancellationToken);
                foreach (var reduction in await db.Vouchers.AsNoTracking().Where(x => reductions.Contains(x.Id)).ToListAsync(cancellationToken))
                {
                    var reductionEntries = await db.LedgerEntries.AsNoTracking().Where(e => e.VoucherId == reduction.Id).ToListAsync(cancellationToken);
                    var settled = await CorrectionSiblings.SettledAsync(db, [.. entries, .. reductionEntries], cancellationToken);
                    db.Settlements.AddRange(InvoicePayments.SettleAdjustment(reduction, reductionEntries, entries, settled));
                    await db.SaveChangesAsync(cancellationToken);
                }
            }

            var applied = await StockPosting.ApplyAsync(db, resolver, voucher, clock.Now, cancellationToken);
            if (applied.IsFailure)
            {
                return applied.Error!;
            }

            await transaction.CommitAsync(cancellationToken);
            return Result.Success(new PostVoucherOutcome(true, warnings));
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new Error("concurrency", AppMessages.ConcurrencyConflict);
        }
    }
}

/// <summary>
/// The other vouchers made from the same correcting invoice (ADR-061): for a reduction the posted increase, for an
/// increase the posted reduction.
/// </summary>
internal static class CorrectionSiblings
{
    public static async Task<List<Guid>> OfAsync(IDatasetDbContext db, Voucher voucher, CancellationToken cancellationToken)
    {
        var invoices = db.EInvoiceVouchers.Where(l => l.VoucherId == voucher.Id).Select(l => l.EInvoiceId);
        var others = db.EInvoiceVouchers.Where(l => l.VoucherId != voucher.Id && invoices.Contains(l.EInvoiceId)).Select(l => l.VoucherId);
        var wanted = voucher.Type switch
        {
            VoucherType.PurchaseAdjustment => VoucherType.PurchaseInvoice,
            VoucherType.SalesAdjustment => VoucherType.SalesInvoice,
            VoucherType.PurchaseInvoice => VoucherType.PurchaseAdjustment,
            VoucherType.SalesInvoice => VoucherType.SalesAdjustment,
            _ => voucher.Type,
        };
        return wanted == voucher.Type
            ? []
            : await db.Vouchers.AsNoTracking()
                .Where(x => others.Contains(x.Id) && x.Type == wanted && x.Status == VoucherStatus.Posted)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);
    }

    /// <summary>How much of each entry is already settled, on either side.</summary>
    public static async Task<Dictionary<Guid, decimal>> SettledAsync(
        IDatasetDbContext db, IReadOnlyList<LedgerEntry> entries, CancellationToken cancellationToken)
    {
        var ids = entries.Select(e => e.Id).ToList();
        var rows = await db.Settlements.AsNoTracking()
            .Where(x => ids.Contains(x.IncreaseEntryId) || ids.Contains(x.DecreaseEntryId))
            .Select(x => new { x.IncreaseEntryId, x.DecreaseEntryId, x.Amount })
            .ToListAsync(cancellationToken);
        return rows.SelectMany(x => new[] { (Id: x.IncreaseEntryId, x.Amount), (Id: x.DecreaseEntryId, x.Amount) })
            .GroupBy(x => x.Id)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
    }
}

public sealed record UnpostVoucherCommand(Guid Id);

public sealed class UnpostVoucherHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    ICurrentSession session,
    IClock clock,
    PostingAccountResolver resolver) : ICommandHandler<UnpostVoucherCommand, Result>
{
    public async Task<Result> HandleAsync(UnpostVoucherCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherUnpost) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var voucher = await db.Vouchers.SingleOrDefaultAsync(v => v.Id == command.Id, cancellationToken);
            if (voucher is null)
            {
                return Result.Failure(new Error("voucher.not_found", VoucherTexts.NotFound));
            }

            if (voucher.IsAutoGenerated)
            {
                return Result.Failure(new Error("voucher.auto_generated_locked", VoucherTexts.AutoGeneratedLocked));
            }

            if (voucher.Status != VoucherStatus.Posted)
            {
                return Result.Failure(new Error("voucher.not_posted", VoucherTexts.NotPosted));
            }

            var lockDate = (await db.PeriodLock.AsNoTracking().SingleOrDefaultAsync(cancellationToken))?.LockDate;
            if (lockDate is { } locked && voucher.PostingDate <= locked)
            {
                return Result.Failure(new Error("voucher.period_locked", string.Format(System.Globalization.CultureInfo.CurrentCulture, VoucherTexts.PeriodLocked, voucher.PostingDate, locked)));
            }

            // The receipt/payment generated for an invoice goes with it: drop its automatic settlements and ledger rows first.
            var payments = await db.Vouchers
                .Where(v => v.ParentVoucherId == voucher.Id && v.IsAutoGenerated && v.Status == VoucherStatus.Posted)
                .ToListAsync(cancellationToken);
            if (payments.Count > 0)
            {
                var paymentIds = payments.Select(p => p.Id).ToList();
                var paymentEntries = await db.LedgerEntries.Where(e => paymentIds.Contains(e.VoucherId)).ToListAsync(cancellationToken);
                var paymentEntryIds = paymentEntries.Select(e => e.Id).ToList();
                var automatic = await db.Settlements
                    .Where(x => x.Kind == SettlementKind.AutoImmediate && paymentEntryIds.Contains(x.DecreaseEntryId))
                    .ToListAsync(cancellationToken);
                db.Settlements.RemoveRange(automatic);
                if (await db.Settlements.AnyAsync(x => paymentEntryIds.Contains(x.DecreaseEntryId) && !automatic.Select(a => a.Id).Contains(x.Id), cancellationToken))
                {
                    return Result.Failure(new Error("voucher.settled", VoucherTexts.Settled));
                }

                db.LedgerEntries.RemoveRange(paymentEntries);
                foreach (var payment in payments)
                {
                    payment.Unpost();
                }

                // Settlements by other means of the invoice's own entries are checked below, after these are gone.
                await db.SaveChangesAsync(cancellationToken);
            }

            var entries = await db.LedgerEntries.Where(e => e.VoucherId == voucher.Id).ToListAsync(cancellationToken);
            var entryIds = entries.Select(e => e.Id).ToList();
            // The settlement of an adjustment against its invoice is automatic, so it goes with the adjustment.
            var ownAdjustments = await db.Settlements
                .Where(x => x.Kind == SettlementKind.Adjustment && entryIds.Contains(x.DecreaseEntryId))
                .ToListAsync(cancellationToken);
            // So is what the reduction of the same correcting invoice settled against this increase.
            var siblings = InvoicePayments.IsInvoice(voucher) ? await CorrectionSiblings.OfAsync(db, voucher, cancellationToken) : [];
            if (siblings.Count > 0)
            {
                var siblingEntries = await db.LedgerEntries.Where(e => siblings.Contains(e.VoucherId)).Select(e => e.Id).ToListAsync(cancellationToken);
                ownAdjustments.AddRange(await db.Settlements
                    .Where(x => x.Kind == SettlementKind.Adjustment && entryIds.Contains(x.IncreaseEntryId) && siblingEntries.Contains(x.DecreaseEntryId))
                    .ToListAsync(cancellationToken));
            }

            db.Settlements.RemoveRange(ownAdjustments);
            var ownIds = ownAdjustments.Select(x => x.Id).ToList();
            if (await db.Settlements.AnyAsync(x => (entryIds.Contains(x.IncreaseEntryId) || entryIds.Contains(x.DecreaseEntryId)) && !ownIds.Contains(x.Id), cancellationToken))
            {
                return Result.Failure(new Error("voucher.settled", VoucherTexts.Settled));
            }

            // An adjustment of an invoice that was already paid settles nothing, so the check above does not see it.
            var adjustments = InvoicePayments.IsInvoice(voucher)
                ? await db.Vouchers.AsNoTracking()
                    .Where(v => v.ParentVoucherId == voucher.Id && !v.IsAutoGenerated && v.Status == VoucherStatus.Posted)
                    .OrderBy(v => v.Number)
                    .Select(v => v.Number)
                    .ToListAsync(cancellationToken)
                : [];
            if (adjustments.Count > 0)
            {
                return Result.Failure(new Error(
                    "voucher.has_adjustments",
                    string.Format(System.Globalization.CultureInfo.InvariantCulture, VoucherTexts.HasPostedAdjustments, string.Join(", ", adjustments))));
            }

            db.LedgerEntries.RemoveRange(entries);
            voucher.Unpost();
            db.VoucherHistories.Add(new VoucherHistory(voucher.Id, clock.Now, session.User?.UserName, VoucherTexts.ActionUnposted));
            await db.SaveChangesAsync(cancellationToken);
            var removed = await StockPosting.RemoveAsync(db, resolver, voucher, cancellationToken);
            if (removed.IsFailure)
            {
                return removed;
            }

            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }
        catch (DomainException ex)
        {
            return Result.Failure(new Error(ex.Code, ex.Message));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(new Error("concurrency", AppMessages.ConcurrencyConflict));
        }
    }
}

public sealed record DeleteVoucherCommand(Guid Id);

public sealed class DeleteVoucherHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<DeleteVoucherCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteVoucherCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherDelete) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        var voucher = await db.Vouchers.Include(v => v.Lines).SingleOrDefaultAsync(v => v.Id == command.Id, cancellationToken);
        if (voucher is null)
        {
            return Result.Failure(new Error("voucher.not_found", VoucherTexts.NotFound));
        }

        if (voucher.IsAutoGenerated)
        {
            return Result.Failure(new Error("voucher.auto_generated_locked", VoucherTexts.AutoGeneratedLocked));
        }

        if (voucher.Status != VoucherStatus.Draft)
        {
            return Result.Failure(new Error("voucher.delete_needs_draft", VoucherTexts.DeleteNeedsDraft));
        }

        // A generated receipt/payment goes with its invoice (D1).
        var generated = await db.Vouchers.Include(v => v.Lines)
            .Where(v => v.ParentVoucherId == voucher.Id && v.IsAutoGenerated && v.Status == VoucherStatus.Draft)
            .ToListAsync(cancellationToken);
        db.Vouchers.RemoveRange(generated);
        db.Vouchers.Remove(voucher);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(new Error("concurrency", AppMessages.ConcurrencyConflict));
        }
        catch (DbUpdateException)
        {
            // A child voucher (generated receipt/payment) still points at this one.
            return Result.Failure(new Error("voucher.in_use", "Chứng từ đang được chứng từ khác tham chiếu, không xóa được."));
        }

        return Result.Success();
    }
}
