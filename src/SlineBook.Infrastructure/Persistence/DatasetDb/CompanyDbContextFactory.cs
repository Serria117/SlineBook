using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Connections;
using SlineBook.Application.Datasets;
using SlineBook.Application.Persistence;

namespace SlineBook.Infrastructure.Persistence.DatasetDb;

/// <summary>
/// Creates <see cref="CompanyDbContext"/> for the dataset open in the current DI scope (tab), brief §4.4.
/// Contexts are short-lived: create one per operation and dispose it.
/// </summary>
public sealed class CompanyDbContextFactory(IDatasetContext datasetContext, AuditInterceptor audit)
    : IDbContextFactory<CompanyDbContext>, IDatasetDbContextFactory
{
    public CompanyDbContext CreateDbContext() =>
        new(DbContextOptionsFactory.ForCompany(datasetContext.ConnectionString, audit));

    public IDatasetDbContext Create() => CreateDbContext();
}

/// <summary>Creates a context for an explicit database (provisioning and upgrades, which run outside a tab).</summary>
public sealed class CompanyDbContextProvider(IServerConnection connection, AuditInterceptor audit)
{
    public CompanyDbContext Create(string databaseName) =>
        new(DbContextOptionsFactory.ForCompany(connection.BuildConnectionString(databaseName), audit));
}
