using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Connections;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Datasets;
using SlineBook.Domain.Master;
using SlineBook.Infrastructure.Connections;

namespace SlineBook.Infrastructure.Persistence.DatasetDb;

public sealed class DatasetDatabaseManager(
    IServerConnection connection,
    CompanyDbContextProvider contexts,
    IClock clock,
    ICurrentSession session,
    ILogger<DatasetDatabaseManager> logger) : IDatasetDatabaseManager
{
    private string MaintenanceConnectionString => connection.BuildConnectionString(NpgsqlConnectionStrings.MaintenanceDatabase);

    public Task<IReadOnlySet<string>> ListDatabaseNamesAsync(CancellationToken cancellationToken = default) =>
        PostgresAdmin.ListDatabasesAsync(MaintenanceConnectionString, cancellationToken);

    public Task<bool> CanCreateDatabasesAsync(CancellationToken cancellationToken = default) =>
        PostgresAdmin.CanCreateDatabasesAsync(MaintenanceConnectionString, cancellationToken);

    public async Task CreateDatabaseAsync(string databaseName, CancellationToken cancellationToken = default)
    {
        EnsureDatasetName(databaseName);
        logger.LogInformation("Creating dataset database {Database}", databaseName);
        await PostgresAdmin.CreateDatabaseAsync(MaintenanceConnectionString, databaseName, cancellationToken);
    }

    public async Task DropDatabaseAsync(string databaseName, CancellationToken cancellationToken = default)
    {
        EnsureDatasetName(databaseName);
        logger.LogWarning("Dropping dataset database {Database}", databaseName);
        await PostgresAdmin.DropDatabaseAsync(MaintenanceConnectionString, databaseName, cancellationToken);
    }

    public async Task ReplaceDatabaseAsync(string stagingDatabaseName, string targetDatabaseName, CancellationToken cancellationToken = default)
    {
        EnsureDatasetName(stagingDatabaseName);
        EnsureDatasetName(targetDatabaseName);
        logger.LogWarning("Replacing dataset database {Target} with staging database {Staging}", targetDatabaseName, stagingDatabaseName);
        await PostgresAdmin.ReplaceDatabaseAsync(MaintenanceConnectionString, stagingDatabaseName, targetDatabaseName, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> GetPendingMigrationsAsync(string databaseName, CancellationToken cancellationToken = default)
    {
        await using var db = contexts.Create(databaseName);
        return (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
    }

    public async Task MigrateAsync(string databaseName, CancellationToken cancellationToken = default)
    {
        await using var db = contexts.Create(databaseName);
        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        if (pending.Count == 0)
        {
            return;
        }

        logger.LogInformation("Applying {Count} migration(s) to {Database}", pending.Count, databaseName);
        await db.Database.MigrateAsync(cancellationToken);
        db.SchemaInfo.Add(new SchemaInfo
        {
            AppVersion = AppVersion.Current,
            LastMigration = pending[^1],
            AppliedAt = clock.Now,
            AppliedBy = session.User?.UserName ?? "system",
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    private static void EnsureDatasetName(string databaseName)
    {
        if (!DatabaseNaming.IsValidDatasetDatabaseName(databaseName))
        {
            throw new ArgumentException($"Not a dataset database name: '{databaseName}'.", nameof(databaseName));
        }
    }
}
