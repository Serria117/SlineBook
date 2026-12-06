using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Master;
using SlineBook.Domain.Security;
using SlineBook.Infrastructure.Connections;
using SlineBook.Regimes.Catalog;
using SlineBook.Regimes.Format;

namespace SlineBook.Infrastructure.Persistence.Master;

public sealed class MasterDatabaseManager(
    ServerConnection connection,
    MasterDbContextFactory contextFactory,
    IClock clock,
    ICurrentSession session,
    IRegimeCatalog regimes,
    ILogger<MasterDatabaseManager> logger) : IMasterDatabaseManager
{
    private string MaintenanceConnectionString => connection.BuildConnectionString(NpgsqlConnectionStrings.MaintenanceDatabase);

    public async Task<MasterDatabaseStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        if (!await PostgresAdmin.DatabaseExistsAsync(MaintenanceConnectionString, connection.MasterDatabaseName, cancellationToken))
        {
            return new MasterDatabaseStatus(false, [], false);
        }

        await using var db = contextFactory.CreateContext();
        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        var hasAdmin = pending.Count == 0 && await db.Users.AnyAsync(u => u.IsSystemAdmin && u.IsActive, cancellationToken);
        return new MasterDatabaseStatus(true, pending, hasAdmin);
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (!await PostgresAdmin.DatabaseExistsAsync(MaintenanceConnectionString, connection.MasterDatabaseName, cancellationToken))
        {
            logger.LogInformation("Creating database {Database}", connection.MasterDatabaseName);
            await PostgresAdmin.CreateDatabaseAsync(MaintenanceConnectionString, connection.MasterDatabaseName, cancellationToken);
        }

        await using var db = contextFactory.CreateContext();
        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        if (pending.Count > 0)
        {
            logger.LogInformation("Applying {Count} master migration(s)", pending.Count);
            await db.Database.MigrateAsync(cancellationToken);
            db.SchemaInfo.Add(new SchemaInfo
            {
                AppVersion = AppVersion.Current,
                LastMigration = pending[^1],
                AppliedAt = clock.Now,
                AppliedBy = session.User?.UserName ?? "setup",
            });
        }

        await SeedAsync(db, cancellationToken);
        await SeedRegimePackagesAsync(db, regimes, cancellationToken);
        await Catalogs.MasterCatalogImporter.SeedBuiltInAsync(db, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Stores each built-in package version once (brief §5: packages are kept in master).</summary>
    private static async Task SeedRegimePackagesAsync(MasterDbContext db, IRegimeCatalog regimes, CancellationToken cancellationToken)
    {
        var stored = await db.RegimePackages.Select(p => new { p.Code, p.Version }).ToListAsync(cancellationToken);
        foreach (var regime in regimes.GetAvailable())
        {
            if (stored.Any(s => s.Code == regime.Code && s.Version == regime.Version))
            {
                continue;
            }

            var package = regimes.GetPackage(regime.Code)!;
            db.RegimePackages.Add(new RegimePackageRecord(package.Code, package.Version, package.Name, RegimePackageSerializer.Serialize(package)));
        }
    }

    /// <summary>Built-in roles and ISO 4217 currencies. No legal/regulatory data is invented here.</summary>
    private static async Task SeedAsync(MasterDbContext db, CancellationToken cancellationToken)
    {
        var roles = await db.Roles.Include(r => r.Permissions).ToListAsync(cancellationToken);
        var accountant = roles.FirstOrDefault(r => r.Code == SystemRoles.Accountant);
        if (accountant is null)
        {
            accountant = new Role(SystemRoles.Accountant, "Kế toán", isSystem: true);
            db.Roles.Add(accountant);
        }

        foreach (var permission in Permissions.All.Where(p => p is not (Permissions.UserManage or Permissions.PeriodUnlock or Permissions.DatasetCreate)))
        {
            accountant.Grant(permission);
        }

        var viewer = roles.FirstOrDefault(r => r.Code == SystemRoles.Viewer);
        if (viewer is null)
        {
            viewer = new Role(SystemRoles.Viewer, "Chỉ xem", isSystem: true);
            db.Roles.Add(viewer);
        }

        viewer.Grant(Permissions.PartnerView);
        viewer.Grant(Permissions.PartnerExport);
        viewer.Grant(Permissions.AccountView);
        viewer.Grant(Permissions.CatalogView);
        viewer.Grant(Permissions.VoucherView);
        viewer.Grant(Permissions.BankAccountView);

        var currencies = await db.Currencies.Select(c => c.Code).ToListAsync(cancellationToken);
        foreach (var (code, name, decimals) in new[] { ("VND", "Đồng Việt Nam", 0), ("USD", "Đô la Mỹ", 2), ("EUR", "Euro", 2) })
        {
            if (!currencies.Contains(code))
            {
                db.Currencies.Add(new Currency { Code = code, Name = name, DecimalPlaces = decimals });
            }
        }
    }
}
