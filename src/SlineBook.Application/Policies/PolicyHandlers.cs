using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Common;
using SlineBook.Domain.Policies;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Policies;

public sealed record PolicyEntryDto(Guid Id, PolicyKind Kind, string Value, DateOnly EffectiveFrom, string? Note, string? CreatedBy, DateTimeOffset CreatedAt);

/// <summary>One policy with the value in force on the reference date and its full history.</summary>
public sealed record PolicyStateDto(PolicyKind Kind, string? CurrentValue, bool RequiresFiscalYearStart, bool AppliesToSectors, IReadOnlyList<PolicyEntryDto> History);

public sealed record VatDirectRateDto(Guid Id, string Code, string Name, decimal RatePercent, DateOnly EffectiveFrom, DateOnly? EffectiveTo, bool IsActive, string? Note, uint RowVersion);

public sealed record BusinessSettingsDto(
    string RegimeCode,
    DateOnly AccountingStartDate,
    int FiscalYearStartMonth,
    DateOnly? LockDate,
    DateOnly ReferenceDate,
    BusinessSector Sectors,
    string AccountingCurrency,
    int QuantityDecimals,
    int UnitPriceDecimals,
    int ForeignAmountDecimals,
    IReadOnlyList<PolicyStateDto> Policies,
    IReadOnlyList<VatDirectRateDto> VatDirectRates);

/// <summary>"Hệ thống › Tùy chọn": business profile, policies (value in force on <see cref="ReferenceDate"/>) and direct-VAT rates.</summary>
public sealed record GetBusinessSettingsQuery(DateOnly? ReferenceDate = null);

public sealed class GetBusinessSettingsHandler(IDatasetDbContextFactory dbFactory, IDatasetContext dataset, Authorizer authorizer, IClock clock)
    : IQueryHandler<GetBusinessSettingsQuery, Result<BusinessSettingsDto>>
{
    public async Task<Result<BusinessSettingsDto>> HandleAsync(GetBusinessSettingsQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.AccountView) is { } forbidden)
        {
            return forbidden;
        }

        if (dataset.Session is not { } session)
        {
            return new Error("dataset.not_open", AppMessages.NoDatasetOpen);
        }

        await using var db = dbFactory.Create();
        var profile = await db.BusinessProfile.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? BusinessProfile.Create(session.Sectors);
        var policies = await db.AccountingPolicies.AsNoTracking().OrderBy(p => p.Kind).ThenBy(p => p.EffectiveFrom).ToListAsync(cancellationToken);
        var rates = await db.VatDirectRates.AsNoTracking().OrderBy(r => r.Code).ThenBy(r => r.EffectiveFrom).ToListAsync(cancellationToken);
        var lockDate = (await db.PeriodLock.AsNoTracking().SingleOrDefaultAsync(cancellationToken))?.LockDate;
        var reference = query.ReferenceDate ?? clock.Today;

        var states = Enum.GetValues<PolicyKind>()
            .Select(kind => new PolicyStateDto(
                kind,
                PolicyRules.ValueOn(policies, kind, reference) ?? policies.Where(p => p.Kind == kind).Select(p => p.Value).FirstOrDefault(),
                PolicyCatalog.RequiresFiscalYearStart(kind),
                PolicyCatalog.AppliesTo(kind, profile.Sectors),
                policies.Where(p => p.Kind == kind)
                    .Select(p => new PolicyEntryDto(p.Id, p.Kind, p.Value, p.EffectiveFrom, p.Note, p.CreatedBy, p.CreatedAt))
                    .ToList()))
            .ToList();

        return Result.Success(new BusinessSettingsDto(
            session.RegimeCode,
            session.AccountingStartDate,
            session.FiscalYearStartMonth,
            lockDate,
            reference,
            profile.Sectors,
            profile.AccountingCurrency,
            profile.QuantityDecimals,
            profile.UnitPriceDecimals,
            profile.ForeignAmountDecimals,
            states,
            rates.Select(r => new VatDirectRateDto(r.Id, r.Code, r.Name, r.RatePercent, r.EffectiveFrom, r.EffectiveTo, r.IsActive, r.Note, r.RowVersion)).ToList()));
    }
}

/// <summary>Records a new policy value from <see cref="EffectiveFrom"/> (consistency rules in <see cref="PolicyRules"/>).</summary>
public sealed record ChangePolicyCommand(PolicyKind Kind, string Value, DateOnly EffectiveFrom, string? Note = null);

public sealed class ChangePolicyHandler(
    IDatasetDbContextFactory dbFactory,
    IMasterDbContextFactory masterFactory,
    IDatasetContext dataset,
    Authorizer authorizer,
    IClock clock) : ICommandHandler<ChangePolicyCommand, Result>
{
    public async Task<Result> HandleAsync(ChangePolicyCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PolicyChange) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        if (dataset.Session is not { } session)
        {
            return Result.Failure(new Error("dataset.not_open", AppMessages.NoDatasetOpen));
        }

        if (!PolicyCatalog.IsValidValue(command.Kind, command.Value))
        {
            return Result.Failure(Error.Validation(AppMessages.PolicyValueInvalid));
        }

        if (command.Kind == PolicyKind.InventorySystem
            && !PolicyRules.IsInventorySystemAllowed(session.RegimeCode, Enum.Parse<InventorySystem>(command.Value)))
        {
            return Result.Failure(Error.Validation(AppMessages.PeriodicInventoryNotAllowedTt99));
        }

        await using var db = dbFactory.Create();
        var lockDate = (await db.PeriodLock.AsNoTracking().SingleOrDefaultAsync(cancellationToken))?.LockDate;
        if (PolicyRules.ValidateEffectiveDate(command.Kind, command.EffectiveFrom, session.AccountingStartDate, session.FiscalYearStartMonth, lockDate) is { } invalid)
        {
            return Result.Failure(Error.Validation(invalid));
        }

        if (await db.AccountingPolicies.AnyAsync(p => p.Kind == command.Kind && p.EffectiveFrom == command.EffectiveFrom, cancellationToken))
        {
            return Result.Failure(new Error("policy.duplicate_date", AppMessages.PolicyAlreadyEffective));
        }

        db.AccountingPolicies.Add(new AccountingPolicy(command.Kind, command.Value, command.EffectiveFrom, command.Note));
        await db.SaveChangesAsync(cancellationToken);

        if (command.Kind == PolicyKind.VatMethod)
        {
            var all = await db.AccountingPolicies.AsNoTracking().Where(p => p.Kind == PolicyKind.VatMethod).ToListAsync(cancellationToken);
            var current = Enum.Parse<VatMethod>(PolicyRules.ValueOn(all, PolicyKind.VatMethod, clock.Today) ?? nameof(VatMethod.Deduction));
            await MasterSummary.UpdateAsync(masterFactory, session.DatasetId, null, current, cancellationToken);
        }

        return Result.Success();
    }
}

/// <summary>Updates the business sectors and number formats of the open dataset.</summary>
public sealed record UpdateBusinessProfileCommand(BusinessSector Sectors, int QuantityDecimals, int UnitPriceDecimals, int ForeignAmountDecimals);

public sealed class UpdateBusinessProfileHandler(
    IDatasetDbContextFactory dbFactory,
    IMasterDbContextFactory masterFactory,
    IDatasetContext dataset,
    Authorizer authorizer,
    ICurrentSession currentSession,
    IClock clock) : ICommandHandler<UpdateBusinessProfileCommand, Result>
{
    public async Task<Result> HandleAsync(UpdateBusinessProfileCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PolicyChange) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        if (dataset.Session is not { } session)
        {
            return Result.Failure(new Error("dataset.not_open", AppMessages.NoDatasetOpen));
        }

        await using var db = dbFactory.Create();
        var profile = await db.BusinessProfile.SingleOrDefaultAsync(cancellationToken);
        try
        {
            if (profile is null)
            {
                profile = BusinessProfile.Create(command.Sectors, command.QuantityDecimals, command.UnitPriceDecimals, command.ForeignAmountDecimals);
                db.BusinessProfile.Add(profile);
            }
            else
            {
                // No vouchers exist yet (P3), so a sector can be removed freely; later phases add the
                // "no voucher of that sector" check from the business-settings analysis.
                profile.SetSectors(command.Sectors);
                profile.SetDecimals(command.QuantityDecimals, command.UnitPriceDecimals, command.ForeignAmountDecimals);
            }
        }
        catch (DomainException ex)
        {
            return Result.Failure(new Error(ex.Code, ex.Message));
        }

        profile.UpdatedAt = clock.Now;
        profile.UpdatedBy = currentSession.User?.UserName;
        await db.SaveChangesAsync(cancellationToken);
        await MasterSummary.UpdateAsync(masterFactory, session.DatasetId, command.Sectors, null, cancellationToken);
        return Result.Success();
    }
}

/// <summary>Adds or edits a direct-VAT rate group (decision Q5: configured by the user, nothing seeded).</summary>
public sealed record SaveVatDirectRateCommand(Guid? Id, string Code, string Name, decimal RatePercent, DateOnly EffectiveFrom, DateOnly? EffectiveTo, string? Note, uint RowVersion = 0);

public sealed class SaveVatDirectRateHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<SaveVatDirectRateCommand, Result<Guid>>
{
    public async Task<Result<Guid>> HandleAsync(SaveVatDirectRateCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PolicyChange) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        try
        {
            VatDirectRate rate;
            if (command.Id is { } id)
            {
                var existing = await db.VatDirectRates.SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
                if (existing is null)
                {
                    return new Error("vatrate.not_found", AppMessages.VatRateNotFound);
                }

                db.Entry(existing).Property(r => r.RowVersion).OriginalValue = command.RowVersion;
                existing.Update(command.Name, command.RatePercent, command.EffectiveFrom, command.EffectiveTo, command.Note);
                rate = existing;
            }
            else
            {
                rate = new VatDirectRate(command.Code, command.Name, command.RatePercent, command.EffectiveFrom, command.EffectiveTo, command.Note);
                db.VatDirectRates.Add(rate);
            }

            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(rate.Id);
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
            return new Error("vatrate.duplicate", AppMessages.VatRateCodeTaken);
        }
    }
}

public sealed record SetVatDirectRateActiveCommand(Guid Id, bool IsActive);

public sealed class SetVatDirectRateActiveHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<SetVatDirectRateActiveCommand, Result>
{
    public async Task<Result> HandleAsync(SetVatDirectRateActiveCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PolicyChange) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        var rate = await db.VatDirectRates.SingleOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (rate is null)
        {
            return Result.Failure(new Error("vatrate.not_found", AppMessages.VatRateNotFound));
        }

        rate.SetActive(command.IsActive);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>
/// Answers "which method applies on date D" for the open dataset (used by Kho, Thuế, Giá thành… in later phases).
/// </summary>
public interface IAccountingPolicies
{
    Task<TEnum> GetAsync<TEnum>(PolicyKind kind, DateOnly date, CancellationToken cancellationToken = default)
        where TEnum : struct, Enum;
}

public sealed class AccountingPolicies(IDatasetDbContextFactory dbFactory) : IAccountingPolicies
{
    public async Task<TEnum> GetAsync<TEnum>(PolicyKind kind, DateOnly date, CancellationToken cancellationToken = default)
        where TEnum : struct, Enum
    {
        if (PolicyCatalog.ValueType(kind) != typeof(TEnum))
        {
            throw new ArgumentException($"{kind} is of type {PolicyCatalog.ValueType(kind).Name}, not {typeof(TEnum).Name}.", nameof(kind));
        }

        await using var db = dbFactory.Create();
        var rows = await db.AccountingPolicies.AsNoTracking().Where(p => p.Kind == kind).ToListAsync(cancellationToken);
        var value = PolicyRules.ValueOn(rows, kind, date) ?? rows.OrderBy(p => p.EffectiveFrom).Select(p => p.Value).FirstOrDefault()
            ?? throw new InvalidOperationException($"No {kind} policy in the dataset.");
        return Enum.Parse<TEnum>(value);
    }
}

internal static class MasterSummary
{
    public static async Task UpdateAsync(IMasterDbContextFactory factory, Guid datasetId, BusinessSector? sectors, VatMethod? vatMethod, CancellationToken cancellationToken)
    {
        await using var master = factory.Create();
        var row = await master.Datasets.SingleOrDefaultAsync(d => d.Id == datasetId, cancellationToken);
        if (row is null)
        {
            return;
        }

        row.SetBusinessSummary(sectors ?? row.Sectors, vatMethod ?? row.VatMethod);
        await master.SaveChangesAsync(cancellationToken);
    }
}
