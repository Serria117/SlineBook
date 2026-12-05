using Microsoft.EntityFrameworkCore;
using SlineBook.Domain.Master;

namespace SlineBook.Application.Persistence;

/// <summary>
/// The master database as seen by use cases. Handlers query it with LINQ directly instead of going through
/// one repository per table (decision ADR-010). Create a short-lived instance per operation via
/// <see cref="IMasterDbContextFactory"/>.
/// </summary>
public interface IMasterDbContext : IAsyncDisposable, IDisposable
{
    DbSet<AppUser> Users { get; }

    DbSet<Role> Roles { get; }

    DbSet<RolePermission> RolePermissions { get; }

    DbSet<Company> Companies { get; }

    DbSet<Dataset> Datasets { get; }

    DbSet<DatasetRegimeHistory> DatasetRegimeHistory { get; }

    DbSet<UserDatasetRole> UserDatasetRoles { get; }

    DbSet<RegimePackageRecord> RegimePackages { get; }

    DbSet<AdminUnit> AdminUnits { get; }

    DbSet<Bank> Banks { get; }

    DbSet<Currency> Currencies { get; }

    DbSet<SystemSetting> SystemSettings { get; }

    DbSet<SchemaInfo> SchemaInfo { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IMasterDbContextFactory
{
    IMasterDbContext Create();
}
