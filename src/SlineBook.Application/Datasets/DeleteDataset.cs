using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;

namespace SlineBook.Application.Datasets;

public sealed record DeleteDatasetCommand(Guid DatasetId);

public sealed class DeleteDatasetHandler(
    IMasterDbContextFactory dbFactory,
    IDatasetDatabaseManager databases,
    ICurrentSession session,
    ILogger<DeleteDatasetHandler> logger) : ICommandHandler<DeleteDatasetCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteDatasetCommand command, CancellationToken cancellationToken = default)
    {
        if (new Authorizer(session).RequireSystemAdmin() is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        var dataset = await db.Datasets.SingleOrDefaultAsync(d => d.Id == command.DatasetId, cancellationToken);
        if (dataset is null)
        {
            return Result.Failure(new Error("dataset.not_found", AppMessages.DatasetNotFound));
        }

        try
        {
            await databases.DropDatabaseAsync(dataset.DatabaseName, cancellationToken);
            await db.DatasetRegimeHistory.Where(h => h.DatasetId == dataset.Id).ExecuteDeleteAsync(cancellationToken);
            await db.UserDatasetRoles.Where(r => r.DatasetId == dataset.Id).ExecuteDeleteAsync(cancellationToken);
            db.Datasets.Remove(dataset);
            await db.SaveChangesAsync(cancellationToken);

            logger.LogWarning(
                "Dataset {Alias} ({DatabaseName}) deleted by {User}",
                dataset.Alias,
                dataset.DatabaseName,
                session.User?.UserName ?? "unknown");
            return Result.Success();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Deleting dataset {DatasetId} ({DatabaseName}) failed", dataset.Id, dataset.DatabaseName);
            return Result.Failure(new Error(
                "dataset.delete_failed",
                string.Format(CultureInfo.CurrentCulture, AppMessages.DeleteDatasetFailed, ex.Message)));
        }
    }
}
