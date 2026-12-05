using Microsoft.Extensions.DependencyInjection;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Auth;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Security;
using SlineBook.Regimes.Catalog;

namespace SlineBook.Application;

public static class DependencyInjection
{
    /// <summary>Registers use-case handlers and application services. Handlers are listed explicitly (no scanning).</summary>
    public static IServiceCollection AddSlineBookApplication(this IServiceCollection services)
    {
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<ICurrentSession, CurrentSession>();
        services.AddSingleton<IRegimeCatalog, BuiltInRegimeCatalog>();

        // Per tab (DI scope).
        services.AddScoped<IDatasetContext, DatasetContext>();
        services.AddScoped<Authorizer>();

        services.AddTransient<ICommandHandler<CreateFirstAdminCommand, Result<Guid>>, CreateFirstAdminHandler>();
        services.AddTransient<ICommandHandler<LoginCommand, Result<SignedInUser>>, LoginHandler>();
        services.AddTransient<IQueryHandler<ListDatasetsQuery, Result<IReadOnlyList<CompanyDatasets>>>, ListDatasetsHandler>();
        services.AddTransient<IQueryHandler<ListCompaniesQuery, Result<IReadOnlyList<CompanyOption>>>, ListCompaniesHandler>();
        services.AddTransient<ICommandHandler<CreateCompanyCommand, Result<CompanyOption>>, CreateCompanyHandler>();
        services.AddTransient<ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>>, CreateDatasetHandler>();
        services.AddTransient<IQueryHandler<CheckDatasetUpgradeQuery, Result<DatasetUpgradeInfo>>, CheckDatasetUpgradeHandler>();
        services.AddTransient<ICommandHandler<UpgradeDatasetCommand, Result>, UpgradeDatasetHandler>();
        services.AddTransient<IQueryHandler<OpenDatasetQuery, Result<DatasetSession>>, OpenDatasetHandler>();

        return services;
    }
}
