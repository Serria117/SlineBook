using Microsoft.Extensions.DependencyInjection;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Accounts;
using SlineBook.Application.Auth;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Policies;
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
        // Factory: DI would otherwise pick the IEnumerable<RegimePackage> constructor with an empty sequence.
        services.AddSingleton<IRegimeCatalog>(_ => new BuiltInRegimeCatalog());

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

        // Chart of accounts and business settings (P3), dataset scope.
        services.AddTransient<IQueryHandler<ListAccountsQuery, Result<IReadOnlyList<AccountDto>>>, ListAccountsHandler>();
        services.AddTransient<ICommandHandler<CreateDetailAccountCommand, Result<AccountDto>>, CreateDetailAccountHandler>();
        services.AddTransient<ICommandHandler<RenameAccountCommand, Result<AccountDto>>, RenameAccountHandler>();
        services.AddTransient<ICommandHandler<SetAccountActiveCommand, Result<AccountDto>>, SetAccountActiveHandler>();
        services.AddTransient<IQueryHandler<GetBusinessSettingsQuery, Result<BusinessSettingsDto>>, GetBusinessSettingsHandler>();
        services.AddTransient<ICommandHandler<ChangePolicyCommand, Result>, ChangePolicyHandler>();
        services.AddTransient<ICommandHandler<UpdateBusinessProfileCommand, Result>, UpdateBusinessProfileHandler>();
        services.AddTransient<ICommandHandler<SaveVatDirectRateCommand, Result<Guid>>, SaveVatDirectRateHandler>();
        services.AddTransient<ICommandHandler<SetVatDirectRateActiveCommand, Result>, SetVatDirectRateActiveHandler>();
        services.AddScoped<IAccountingPolicies, AccountingPolicies>();

        return services;
    }
}
