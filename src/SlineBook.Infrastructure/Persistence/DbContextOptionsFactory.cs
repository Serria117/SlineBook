using Microsoft.EntityFrameworkCore;
using SlineBook.Infrastructure.Persistence.DatasetDb;
using SlineBook.Infrastructure.Persistence.Master;

namespace SlineBook.Infrastructure.Persistence;

/// <summary>Single place where the Npgsql/EF options for both contexts are defined (also used by design-time factories).</summary>
public static class DbContextOptionsFactory
{
    public static DbContextOptions<MasterDbContext> ForMaster(string connectionString, params Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor[] interceptors) =>
        Build<MasterDbContext>(connectionString, "__ef_migrations_history", interceptors);

    public static DbContextOptions<CompanyDbContext> ForCompany(string connectionString, params Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor[] interceptors) =>
        Build<CompanyDbContext>(connectionString, "__ef_migrations_history", interceptors);

    private static DbContextOptions<T> Build<T>(string connectionString, string historyTable, Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor[] interceptors)
        where T : DbContext
    {
        var builder = new DbContextOptionsBuilder<T>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(historyTable))
            .UseSnakeCaseNamingConvention();
        if (interceptors.Length > 0)
        {
            builder.AddInterceptors(interceptors);
        }

        return builder.Options;
    }
}
