using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using SlineBook.Application;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Auth;
using SlineBook.Application.Common;
using SlineBook.Application.Connections;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Infrastructure;
using SlineBook.Infrastructure.Connections;

// Usage: SlineBook.DevTool setup [path-to-login.json]
//        SlineBook.DevTool import-regimes <workbook.xlsx> <output-dir> [version]
//        SlineBook.DevTool import-admin-units <file.json>  (owner's administrative-unit snapshot, see MasterCatalogImporter)
//        SlineBook.DevTool import-banks <file.json>        (owner's bank list, see MasterCatalogImporter)
//        SlineBook.DevTool portal-fetch --mst <MST> --from dd/MM/yyyy --to dd/MM/yyyy --out <dir>
//
// import-regimes: builds TT133/TT200/TT99 package JSON from the owner's v2 workbook
// (written to src/SlineBook.Regimes/Packages, embedded into the app).
//
// Uses SLINEBOOK_TEST_PG (process or Windows User scope) to:
//   1. create/upgrade sline_master,
//   2. create a system administrator "admin" with a random password (or reset its password),
//   3. save the PostgreSQL connection as the app's last-used profile (password encrypted with DPAPI),
//   4. write the admin credentials to login.json (git-ignored) for manual testing.
// Credentials are never printed to the console.
if (args.Length >= 3 && args[0] == "import-regimes")
{
    var version = args.Length > 3 ? args[3] : SlineBook.Infrastructure.Regimes.RegimePackageFiles.DefaultVersion;
    var packages = SlineBook.Infrastructure.Regimes.RegimeWorkbookImporter.Import(Path.GetFullPath(args[1]), version);
    foreach (var file in SlineBook.Infrastructure.Regimes.RegimePackageFiles.Write(packages, Path.GetFullPath(args[2])))
    {
        Console.WriteLine($"Wrote {file}");
    }

    return 0;
}

if (args.Length > 0 && args[0] == "portal-fetch")
{
    return await SlineBook.DevTool.PortalFetchCommand.RunAsync(args);
}

var catalogImport = args.Length >= 2 && args[0] is "import-admin-units" or "import-banks";
if (args.Length == 0 || (args[0] != "setup" && !catalogImport))
{
    Console.WriteLine("Usage: SlineBook.DevTool setup [login.json path] | import-regimes <workbook.xlsx> <output-dir> [version] | import-admin-units <file.json> | import-banks <file.json>");
    return 1;
}

var loginFile = Path.GetFullPath(args.Length > 1 && !catalogImport ? args[1] : "login.json");
var serverConnectionString = Environment.GetEnvironmentVariable("SLINEBOOK_TEST_PG")
    ?? Environment.GetEnvironmentVariable("SLINEBOOK_TEST_PG", EnvironmentVariableTarget.User);
if (string.IsNullOrWhiteSpace(serverConnectionString))
{
    Console.Error.WriteLine("SLINEBOOK_TEST_PG is not set. Run scripts/setup-dev-postgres.ps1 first.");
    return 1;
}

var services = new ServiceCollection();
services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
services.AddSlineBookApplication();
services.AddSlineBookInfrastructure();
await using var provider = services.BuildServiceProvider();

var builder = new NpgsqlConnectionStringBuilder(serverConnectionString);
var profile = ConnectionDefaults.NewProfile(ConnectionKind.Local) with
{
    Host = builder.Host ?? ConnectionDefaults.LocalHost,
    Port = builder.Port,
    Username = builder.Username ?? string.Empty,
};
var dbPassword = builder.Password ?? string.Empty;
provider.GetRequiredService<ServerConnection>().Configure(profile, dbPassword);

Console.WriteLine($"Server: {profile.Host}:{profile.Port} as {profile.Username}");
await provider.GetRequiredService<IMasterDatabaseManager>().InitializeAsync();
Console.WriteLine("sline_master is ready.");

if (catalogImport)
{
    var importer = provider.GetRequiredService<SlineBook.Infrastructure.Catalogs.MasterCatalogImporter>();
    var catalogJson = await File.ReadAllTextAsync(Path.GetFullPath(args[1]));
    var result = args[0] == "import-banks" ? await importer.ImportBanksAsync(catalogJson) : await importer.ImportAdminUnitsAsync(catalogJson);
    Console.WriteLine($"Imported {result.Imported} rows into sline_master (skipped {result.Skipped}, closed {result.Closed}).");
    return 0;
}

const string adminUser = "admin";
var adminPassword = "Sb-" + RandomNumberGenerator.GetString("ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789", 12);

await using (var db = provider.GetRequiredService<IMasterDbContextFactory>().Create())
{
    var existing = await db.Users.SingleOrDefaultAsync(u => u.UserName == adminUser);
    if (existing is null)
    {
        var created = await provider.GetRequiredService<ICommandHandler<CreateFirstAdminCommand, Result<Guid>>>()
            .HandleAsync(new CreateFirstAdminCommand(adminUser, "Quản trị hệ thống", adminPassword, adminPassword));
        if (created.IsFailure)
        {
            Console.Error.WriteLine($"Could not create admin: {created.Error!.Message}");
            return 1;
        }

        Console.WriteLine("Created system administrator 'admin'.");
    }
    else
    {
        existing.SetPasswordHash(provider.GetRequiredService<IPasswordHashService>().Hash(existing, adminPassword));
        existing.IsActive = true;
        existing.IsSystemAdmin = true;
        await db.SaveChangesAsync();
        Console.WriteLine("Reset password of existing user 'admin'.");
    }
}

var store = provider.GetRequiredService<IConnectionProfileStore>();
var saved = (await store.LoadAsync()).FirstOrDefault(p =>
    p.Host == profile.Host && p.Port == profile.Port && p.Username == profile.Username);
var finalProfile = saved is null ? profile : profile with { Id = saved.Id };
await store.SaveAsync(finalProfile, dbPassword);
await store.SetLastUsedAsync(finalProfile.Id);
Console.WriteLine($"Saved connection profile '{finalProfile.Name}' (password encrypted with DPAPI).");

var json = JsonSerializer.Serialize(
    new
    {
        note = "Tài khoản test tạm thời, chỉ dùng trên máy dev. File này bị .gitignore, không commit.",
        server = $"{profile.Host}:{profile.Port}",
        userName = adminUser,
        password = adminPassword,
        createdAt = DateTimeOffset.Now,
    },
    new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
await File.WriteAllTextAsync(loginFile, json);
Console.WriteLine($"Wrote credentials to {loginFile}");
return 0;
