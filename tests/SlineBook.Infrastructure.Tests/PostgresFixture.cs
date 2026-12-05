using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using SlineBook.Application;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Infrastructure.Connections;
using SlineBook.Infrastructure.Persistence;

namespace SlineBook.Infrastructure.Tests;

/// <summary>
/// Real PostgreSQL environment for one test class: a throw-away master database (<c>sline_master_test_*</c>)
/// plus every dataset database the tests create. All of them are dropped on dispose.
/// </summary>
public sealed class PostgresFixture : IAsyncDisposable
{
    private readonly List<string> _createdDatabases = [];

    private PostgresFixture(ServiceProvider services, string serverConnectionString)
    {
        Services = services;
        ServerConnectionString = serverConnectionString;
    }

    public ServiceProvider Services { get; }

    public string ServerConnectionString { get; }

    public ServerConnection Connection => Services.GetRequiredService<ServerConnection>();

    public static async Task<PostgresFixture> CreateAsync(Action<IServiceCollection>? configure = null)
    {
        var serverConnectionString = TestDatabase.RequireServerConnectionString();

        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
        services.AddSlineBookApplication();
        services.AddSlineBookInfrastructureCore();
        configure?.Invoke(services);

        var provider = services.BuildServiceProvider();
        var connection = provider.GetRequiredService<ServerConnection>();
        connection.Configure(serverConnectionString);
        connection.MasterDatabaseName = "sline_master_test_" + Guid.NewGuid().ToString("N")[..8];

        var fixture = new PostgresFixture(provider, serverConnectionString);
        fixture.Track(connection.MasterDatabaseName);
        await provider.GetRequiredService<IMasterDatabaseManager>().InitializeAsync();
        return fixture;
    }

    /// <summary>Registers a database to drop at the end.</summary>
    public void Track(string databaseName) => _createdDatabases.Add(databaseName);

    public T Get<T>()
        where T : notnull => Services.GetRequiredService<T>();

    /// <summary>Creates the first admin and signs in, so handlers that need a system administrator can run.</summary>
    public async Task SignInAsAdminAsync()
    {
        var createAdmin = Get<Application.Abstractions.ICommandHandler<Application.Auth.CreateFirstAdminCommand, Application.Common.Result<Guid>>>();
        await createAdmin.HandleAsync(new("admin", "Quản trị", "Admin@12345", "Admin@12345"));
        var login = Get<Application.Abstractions.ICommandHandler<Application.Auth.LoginCommand, Application.Common.Result<SignedInUser>>>();
        var result = await login.HandleAsync(new("admin", "Admin@12345"));
        result.IsSuccess.ShouldBeTrue(result.Error?.Message);
    }

    public async Task<bool> DatabaseExistsAsync(string name)
    {
        await using var connection = new NpgsqlConnection(ServerConnectionString);
        await connection.OpenAsync();
        await using var cmd = new NpgsqlCommand("select exists(select 1 from pg_database where datname = @n)", connection);
        cmd.Parameters.AddWithValue("n", name);
        return await cmd.ExecuteScalarAsync() is true;
    }

    public async Task<T?> ScalarAsync<T>(string database, string sql)
    {
        await using var connection = new NpgsqlConnection(NpgsqlConnectionStrings.WithDatabase(ServerConnectionString, database));
        await connection.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, connection);
        return (T?)await cmd.ExecuteScalarAsync();
    }

    public async ValueTask DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await using var connection = new NpgsqlConnection(ServerConnectionString);
        await connection.OpenAsync();
        foreach (var name in _createdDatabases.Distinct())
        {
            // FORCE cannot terminate an autovacuum worker (owned by the superuser): wait for it and retry.
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", connection);
                    await cmd.ExecuteNonQueryAsync();
                    break;
                }
                catch (PostgresException ex) when (ex.SqlState is "42501" or "55006" && attempt < 20)
                {
                    await Task.Delay(500);
                }
            }
        }

        await Services.DisposeAsync();
    }
}
