using Microsoft.Extensions.DependencyInjection;
using SlineBook.UI.Shell;

namespace SlineBook.UI;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the module registry and the per-tab services. The host must also register an
    /// <see cref="IShellService"/> implementation (the WPF shell).
    /// </summary>
    public static IServiceCollection AddSlineBookUI(this IServiceCollection services, bool includeDeveloperPages)
    {
        services.AddSingleton<NewRecordBroker>();
        services.AddSingleton<EInvoiceInbound>();
        services.AddSingleton<IModuleRegistry>(_ => new ModuleRegistry(BuiltInModules.All(includeDeveloperPages)));
        services.AddSingleton<PartnerEvents>();
        services.AddScoped<TabContext>();
        services.AddScoped<ShortcutService>();
        services.AddScoped<ToastService>();
        return services;
    }
}
