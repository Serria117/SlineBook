using Microsoft.EntityFrameworkCore.Design;
using SlineBook.Infrastructure.Persistence.DatasetDb;
using SlineBook.Infrastructure.Persistence.Master;

namespace SlineBook.Infrastructure.Persistence;

/// <summary>
/// Used by <c>dotnet ef</c> only. Generating migrations needs no live database; commands that do
/// (e.g. <c>database update</c>) read <c>SLINEBOOK_DESIGN_PG</c>.
/// </summary>
internal static class DesignTime
{
    public static string ConnectionString(string database) =>
        Environment.GetEnvironmentVariable("SLINEBOOK_DESIGN_PG") is { Length: > 0 } cs
            ? Connections.NpgsqlConnectionStrings.WithDatabase(cs, database)
            : $"Host=localhost;Database={database}";
}

internal sealed class MasterDesignTimeFactory : IDesignTimeDbContextFactory<MasterDbContext>
{
    public MasterDbContext CreateDbContext(string[] args) =>
        new(DbContextOptionsFactory.ForMaster(DesignTime.ConnectionString("sline_master_design")));
}

internal sealed class CompanyDesignTimeFactory : IDesignTimeDbContextFactory<CompanyDbContext>
{
    public CompanyDbContext CreateDbContext(string[] args) =>
        new(DbContextOptionsFactory.ForCompany(DesignTime.ConnectionString("sline_c_design")));
}
