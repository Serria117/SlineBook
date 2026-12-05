using SlineBook.Application.Persistence;

namespace SlineBook.Infrastructure.Persistence.DatasetDb;

/// <summary>
/// Seeds a new dataset database. P1: nothing beyond what migrations create (lock row).
/// P3 adds the chart of accounts copied from the chosen regime package; P4 adds code sequences.
/// </summary>
public sealed class DatasetSeeder : IDatasetSeeder
{
    public Task SeedAsync(string databaseName, DatasetSeedOptions options, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}
