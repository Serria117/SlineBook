using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Catalogs;

public sealed record BankDto(string Code, string ShortName, string Name, bool IsActive);

/// <summary>Banks of the shared catalog in <c>sline_master</c> (same list for every company), ordered by short name.</summary>
public sealed record ListBanksQuery;

public sealed class ListBanksHandler(IMasterDbContextFactory masterFactory, Authorizer authorizer)
    : IQueryHandler<ListBanksQuery, Result<IReadOnlyList<BankDto>>>
{
    public async Task<Result<IReadOnlyList<BankDto>>> HandleAsync(ListBanksQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.CatalogView) is { } forbidden)
        {
            return forbidden;
        }

        await using var master = masterFactory.Create();
        var banks = await master.Banks.AsNoTracking()
            .OrderBy(b => b.ShortName)
            .Select(b => new BankDto(b.Code, b.ShortName, b.Name, b.IsActive))
            .ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<BankDto>>(banks);
    }
}
