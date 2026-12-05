using Microsoft.EntityFrameworkCore;
using SlineBook.Domain.Accounts;
using SlineBook.Domain.Datasets;
using SlineBook.Domain.Policies;

namespace SlineBook.Application.Persistence;

/// <summary>
/// The database of the dataset open in the current tab, as seen by use cases (same approach as
/// <see cref="IMasterDbContext"/>, ADR-010). Create one per operation with <see cref="IDatasetDbContextFactory"/>.
/// </summary>
public interface IDatasetDbContext : IAsyncDisposable, IDisposable
{
    DbSet<Account> Accounts { get; }

    DbSet<BusinessProfile> BusinessProfile { get; }

    DbSet<AccountingPolicy> AccountingPolicies { get; }

    DbSet<VatDirectRate> VatDirectRates { get; }

    DbSet<PeriodLock> PeriodLock { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Change-tracking entry, used to apply the row version the user edited (optimistic concurrency).</summary>
    Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<TEntity> Entry<TEntity>(TEntity entity)
        where TEntity : class;
}

/// <summary>Scoped per tab: opens the dataset of the tab's <c>IDatasetContext</c>.</summary>
public interface IDatasetDbContextFactory
{
    IDatasetDbContext Create();
}
