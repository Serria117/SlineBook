using System.Runtime.Versioning;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Auth;
using SlineBook.Application.Connections;
using SlineBook.Application.EInvoices;
using SlineBook.Application.Persistence;
using SlineBook.Application.Portal;
using SlineBook.Application.SlineStore;
using SlineBook.Application.Security;
using SlineBook.Infrastructure.Auth;
using SlineBook.Infrastructure.Connections;
using SlineBook.Infrastructure.EInvoices;
using SlineBook.Infrastructure.Persistence;
using SlineBook.Infrastructure.Persistence.DatasetDb;
using SlineBook.Infrastructure.Persistence.Master;
using SlineBook.Infrastructure.Portal;
using SlineBook.Infrastructure.Portal.Captcha;
using SlineBook.Infrastructure.Portal.Gdt;
using SlineBook.Infrastructure.SlineStore;
using SlineBook.Infrastructure.Security;

namespace SlineBook.Infrastructure;

public static class DependencyInjection
{
    [SupportedOSPlatform("windows")]
    public static IServiceCollection AddSlineBookInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<ISecretProtector, DpapiSecretProtector>();
        services.AddSingleton<IExtensionBridge, Extension.ExtensionBridge>();
        services.AddSingleton<IConnectionProfileStore>(sp => new ConnectionProfileStore(sp.GetRequiredService<ISecretProtector>()));
        services.AddSingleton<ILoginCredentialStore>(sp => new LoginCredentialStore(sp.GetRequiredService<ISecretProtector>()));
        services.AddSingleton<IPortalCredentialStore>(sp => new PortalCredentialStore(sp.GetRequiredService<ISecretProtector>()));
        services.AddSingleton<ISlineConnectionStore>(sp => new SlineConnectionStore(sp.GetRequiredService<ISecretProtector>()));
        return services.AddSlineBookInfrastructureCore();
    }

    /// <summary>Everything except the Windows-only secret store (used directly by integration tests).</summary>
    public static IServiceCollection AddSlineBookInfrastructureCore(this IServiceCollection services)
    {
        services.AddSingleton<ServerConnection>();
        services.AddSingleton<IServerConnection>(sp => sp.GetRequiredService<ServerConnection>());
        services.AddSingleton<IConnectionTester, ConnectionTester>();
        services.AddSingleton<IPasswordHashService, PasswordHashService>();
        services.AddSingleton<AuditInterceptor>();
        services.AddSingleton<IEInvoiceReader, EInvoiceFileReader>();
        services.AddSingleton<ISlineInvoiceStoreClient>(_ => new SlineInvoiceStoreClient());
        services.AddSingleton<Application.Banking.Statements.IStatementSheetReader, Banking.StatementSheetReader>();
        services.AddSingleton<IPortalCaptchaSolver, GdtSvgCaptchaSolver>();
        services.AddSingleton<IPortalSessionFactory, PortalSessionFactory>();

        services.AddSingleton<MasterDbContextFactory>();
        services.AddSingleton<IMasterDbContextFactory>(sp => sp.GetRequiredService<MasterDbContextFactory>());
        services.AddSingleton<IMasterDatabaseManager, MasterDatabaseManager>();

        services.AddSingleton<CompanyDbContextProvider>();
        services.AddSingleton<IDatasetDatabaseManager, DatasetDatabaseManager>();
        services.AddSingleton<IDatasetBackupService, DatasetBackupService>();
        services.AddSingleton<IDatasetSeeder, DatasetSeeder>();
        services.AddScoped<CompanyDbContextFactory>();
        services.AddScoped<IDbContextFactory<CompanyDbContext>>(sp => sp.GetRequiredService<CompanyDbContextFactory>());
        services.AddScoped<IDatasetDbContextFactory>(sp => sp.GetRequiredService<CompanyDbContextFactory>());
        services.AddSingleton<Application.Partners.IPartnerExcel, Excel.PartnerExcel>();
        services.AddSingleton<Application.Opening.IOpeningExcel, Excel.OpeningExcel>();
        services.AddSingleton<Application.Reports.IReportExcel, Excel.ReportExcel>();
        services.AddSingleton<Application.Partners.ITaxCodeLookupService, TaxLookup.CassoTaxCodeLookupService>();
        services.AddSingleton<Catalogs.MasterCatalogImporter>();

        return services;
    }
}
