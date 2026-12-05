using SlineBook.Application.Persistence;
using SlineBook.Infrastructure.Connections;

namespace SlineBook.Infrastructure.Persistence.Master;

/// <summary>Creates short-lived <see cref="MasterDbContext"/> instances for the configured server.</summary>
public sealed class MasterDbContextFactory(ServerConnection connection, AuditInterceptor audit) : IMasterDbContextFactory
{
    public IMasterDbContext Create() => CreateContext();

    public MasterDbContext CreateContext() =>
        new(DbContextOptionsFactory.ForMaster(connection.BuildConnectionString(connection.MasterDatabaseName), audit));
}
