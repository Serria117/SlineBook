using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.EInvoices;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.SlineStore;

public sealed record GetSlineConnectionQuery;

/// <summary>What the screen may know: the key itself stays in the store.</summary>
/// <param name="LastSyncedAt">Last complete sync of the open dataset with this server.</param>
public sealed record SlineConnectionView(string? ServerUrl, bool HasKey, DateTimeOffset? LastSyncedAt, string? LastError);

public sealed record SaveSlineConnectionCommand(string ServerUrl, string? ApiKey)
{
    public override string ToString() => $"SaveSlineConnectionCommand {{ ServerUrl = {ServerUrl} }}";
}

public sealed record RemoveSlineConnectionCommand;

public sealed record TestSlineConnectionCommand(string ServerUrl, string? ApiKey)
{
    public override string ToString() => $"TestSlineConnectionCommand {{ ServerUrl = {ServerUrl} }}";
}

/// <param name="DatasetAllowed">Whether the key covers the tax code of the open dataset.</param>
/// <param name="ExpiryWarning">Set when fewer than 30 days are left.</param>
public sealed record SlineConnectionTest(
    string KeyName,
    DateTimeOffset ExpiresAtUtc,
    IReadOnlyList<SlineOrganization> Organizations,
    bool DatasetAllowed,
    int DaysLeft,
    string? ExpiryWarning);

public sealed class GetSlineConnectionHandler(
    ISlineConnectionStore store,
    IDatasetDbContextFactory dbFactory,
    IDatasetContext dataset,
    Authorizer authorizer)
    : IQueryHandler<GetSlineConnectionQuery, Result<SlineConnectionView>>
{
    public async Task<Result<SlineConnectionView>> HandleAsync(
        GetSlineConnectionQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherCreate) is { } forbidden)
        {
            return forbidden;
        }

        if (await store.FindAsync(cancellationToken) is not { } connection)
        {
            return Result.Success(new SlineConnectionView(null, false, null, null));
        }

        var taxCode = EInvoice.NormalizeTaxCode(dataset.Session?.TaxCode);
        InvoiceStoreState? state = null;
        if (taxCode.Length > 0)
        {
            await using var db = dbFactory.Create();
            state = await db.InvoiceStoreStates.AsNoTracking()
                .SingleOrDefaultAsync(x => x.ServerUrl == connection.ServerUrl && x.OwnerMst == taxCode, cancellationToken);
        }

        return Result.Success(new SlineConnectionView(
            connection.ServerUrl, connection.ApiKey is not null, state?.LastSyncedAt, state?.LastError));
    }
}

public sealed class SaveSlineConnectionHandler(ISlineConnectionStore store, Authorizer authorizer)
    : ICommandHandler<SaveSlineConnectionCommand, Result>
{
    public async Task<Result> HandleAsync(SaveSlineConnectionCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherCreate) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        var resolved = SlineConnectionRules.Resolve(command.ServerUrl, command.ApiKey, await store.FindAsync(cancellationToken));
        if (resolved.IsFailure)
        {
            return Result.Failure(resolved.Error!);
        }

        await store.SaveAsync(resolved.Value, cancellationToken);
        return Result.Success();
    }
}

public sealed class RemoveSlineConnectionHandler(ISlineConnectionStore store, Authorizer authorizer)
    : ICommandHandler<RemoveSlineConnectionCommand, Result>
{
    public async Task<Result> HandleAsync(RemoveSlineConnectionCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherCreate) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await store.RemoveAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed class TestSlineConnectionHandler(
    ISlineConnectionStore store,
    ISlineInvoiceStoreClient client,
    IDatasetContext dataset,
    Authorizer authorizer)
    : ICommandHandler<TestSlineConnectionCommand, Result<SlineConnectionTest>>
{
    private const int WarnBelowDays = 30;

    public async Task<Result<SlineConnectionTest>> HandleAsync(
        TestSlineConnectionCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherCreate) is { } forbidden)
        {
            return forbidden;
        }

        var resolved = SlineConnectionRules.Resolve(command.ServerUrl, command.ApiKey, await store.FindAsync(cancellationToken));
        if (resolved.IsFailure)
        {
            return resolved.Error!;
        }

        SlineStoreAccount account;
        try
        {
            account = await client.MeAsync(resolved.Value, cancellationToken);
        }
        catch (SlineStoreException ex)
        {
            return new Error(ex.Code, ex.Message);
        }

        var daysLeft = (int)Math.Floor((account.ExpiresAtUtc - DateTimeOffset.UtcNow).TotalDays);
        return Result.Success(new SlineConnectionTest(
            account.KeyName,
            account.ExpiresAtUtc,
            account.Organizations,
            SlineTaxCodes.Find(account, dataset.Session?.TaxCode) is not null,
            daysLeft,
            daysLeft < WarnBelowDays ? SlineStoreTexts.ExpiresSoon(daysLeft) : null));
    }
}

/// <summary>SLINE and the dataset may write the same branch code with or without its '-'.</summary>
internal static class SlineTaxCodes
{
    public static SlineOrganization? Find(SlineStoreAccount account, string? taxCode)
    {
        var wanted = Bare(taxCode);
        return wanted.Length == 0 ? null : account.Organizations.FirstOrDefault(o => Bare(o.TaxId) == wanted);
    }

    private static string Bare(string? taxCode) => EInvoice.NormalizeTaxCode(taxCode).Replace("-", string.Empty, StringComparison.Ordinal);
}
