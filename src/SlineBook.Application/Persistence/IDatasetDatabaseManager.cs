namespace SlineBook.Application.Persistence;

/// <summary>Thrown when the PostgreSQL role lacks CREATEDB.</summary>
public sealed class MissingCreateDbPermissionException : Exception
{
    public MissingCreateDbPermissionException()
        : base("The PostgreSQL role does not have the CREATEDB privilege.")
    {
    }

    public MissingCreateDbPermissionException(string message)
        : base(message)
    {
    }

    public MissingCreateDbPermissionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Physical operations on dataset databases (<c>sline_c_*</c>).</summary>
public interface IDatasetDatabaseManager
{
    Task<IReadOnlySet<string>> ListDatabaseNamesAsync(CancellationToken cancellationToken = default);

    Task<bool> CanCreateDatabasesAsync(CancellationToken cancellationToken = default);

    /// <exception cref="MissingCreateDbPermissionException">The role lacks CREATEDB.</exception>
    Task CreateDatabaseAsync(string databaseName, CancellationToken cancellationToken = default);

    Task DropDatabaseAsync(string databaseName, CancellationToken cancellationToken = default);

    /// <summary>Atomically drops <paramref name="targetDatabaseName"/> and renames <paramref name="stagingDatabaseName"/> to it.</summary>
    Task ReplaceDatabaseAsync(string stagingDatabaseName, string targetDatabaseName, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetPendingMigrationsAsync(string databaseName, CancellationToken cancellationToken = default);

    /// <summary>Applies pending migrations and records the upgrade in <c>schema_info</c>.</summary>
    Task MigrateAsync(string databaseName, CancellationToken cancellationToken = default);
}

/// <summary>Options chosen by the user when creating a dataset that affect its initial data.</summary>
/// <param name="IncludeSuggestedAccounts">Also create TT99's "(Doanh nghiệp tự chi tiết)" detail accounts (D10).</param>
public sealed record DatasetSeedOptions(
    string RegimeCode,
    string RegimeVersion,
    DateOnly AccountingStartDate,
    int FiscalYearStartMonth,
    bool IncludeSuggestedAccounts,
    Domain.Policies.InitialPolicies Policies);

/// <summary>Seeds a freshly migrated dataset database: chart of accounts, business profile, accounting policies.</summary>
public interface IDatasetSeeder
{
    Task SeedAsync(string databaseName, DatasetSeedOptions options, CancellationToken cancellationToken = default);

    /// <summary>
    /// Brings an existing dataset up to its regime package: creates the chart of accounts, business profile and
    /// default policies when missing (datasets created before P3), adds accounts introduced by a newer package
    /// version and updates names of regime accounts. Never deletes or deactivates anything.
    /// </summary>
    Task<ChartUpgradeResult> UpgradeAsync(string databaseName, DatasetSeedOptions options, CancellationToken cancellationToken = default);
}

public sealed record ChartUpgradeResult(int AccountsAdded, int AccountsRenamed, bool ProfileCreated);
