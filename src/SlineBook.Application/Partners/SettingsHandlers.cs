using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Common;
using SlineBook.Domain.Partners;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Partners;

/// <summary>Automatic code settings (KH/NCC/NV prefixes), shown in "Tùy chọn".</summary>
public sealed record ListCodeSequencesQuery;

public sealed class ListCodeSequencesHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<ListCodeSequencesQuery, Result<IReadOnlyList<CodeSequenceDto>>>
{
    public async Task<Result<IReadOnlyList<CodeSequenceDto>>> HandleAsync(ListCodeSequencesQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var sequences = await db.CodeSequences.AsNoTracking().OrderBy(s => s.EntityType).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<CodeSequenceDto>>(sequences.Select(ToDto).ToList());
    }

    internal static CodeSequenceDto ToDto(CodeSequence s) =>
        new(s.EntityType, PartnerTexts.Sequence(s.EntityType), s.Prefix, s.Padding, s.NextNumber, s.Next());
}

public sealed record UpdateCodeSequenceCommand(string EntityType, string Prefix, int Padding, long NextNumber);

public sealed class UpdateCodeSequenceHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<UpdateCodeSequenceCommand, Result<CodeSequenceDto>>
{
    public async Task<Result<CodeSequenceDto>> HandleAsync(UpdateCodeSequenceCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PolicyChange) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var sequence = await db.LockCodeSequenceAsync(command.EntityType, cancellationToken);
        if (sequence is null)
        {
            return new Error("sequence.not_found", PartnerTexts.SequenceNotFound);
        }

        try
        {
            sequence.Configure(command.Prefix, command.Padding, command.NextNumber);
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success(ListCodeSequencesHandler.ToDto(sequence));
    }
}

/// <summary>Saved filters of a list screen, per user ("Bộ lọc đã lưu").</summary>
public sealed record ListSavedFiltersQuery(string Screen);

public sealed class ListSavedFiltersHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer, ICurrentSession session)
    : IQueryHandler<ListSavedFiltersQuery, Result<IReadOnlyList<SavedFilterDto>>>
{
    public async Task<Result<IReadOnlyList<SavedFilterDto>>> HandleAsync(ListSavedFiltersQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerView) is { } forbidden)
        {
            return forbidden;
        }

        var owner = session.User!.UserName;
        await using var db = dbFactory.Create();
        var filters = await db.SavedFilters.AsNoTracking()
            .Where(f => f.Screen == query.Screen && f.Owner == owner)
            .OrderBy(f => f.Name)
            .Select(f => new SavedFilterDto(f.Id, f.Name, f.Json))
            .ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<SavedFilterDto>>(filters);
    }
}

public sealed record SaveFilterCommand(string Screen, string Name, string Json);

public sealed class SaveFilterHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer, ICurrentSession session)
    : ICommandHandler<SaveFilterCommand, Result<SavedFilterDto>>
{
    public async Task<Result<SavedFilterDto>> HandleAsync(SaveFilterCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        try
        {
            var filter = new SavedFilter(command.Screen, session.User!.UserName, command.Name, command.Json);
            if (await db.SavedFilters.AnyAsync(f => f.Screen == filter.Screen && f.Owner == filter.Owner && f.Name == filter.Name, cancellationToken))
            {
                return new Error("filter.name_taken", PartnerTexts.FilterNameTaken);
            }

            db.SavedFilters.Add(filter);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(new SavedFilterDto(filter.Id, filter.Name, filter.Json));
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }
    }
}

public sealed record DeleteSavedFilterCommand(Guid Id);

public sealed class DeleteSavedFilterHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer, ICurrentSession session)
    : ICommandHandler<DeleteSavedFilterCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteSavedFilterCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerView) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        var owner = session.User!.UserName;
        await using var db = dbFactory.Create();
        var filter = await db.SavedFilters.SingleOrDefaultAsync(f => f.Id == command.Id && f.Owner == owner, cancellationToken);
        if (filter is not null)
        {
            db.SavedFilters.Remove(filter);
            await db.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}
