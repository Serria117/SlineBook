using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using SlineBook.Application;
using SlineBook.Application.Abstractions;
using SlineBook.Desktop.Services;
using SlineBook.Desktop.Shell;
using SlineBook.Desktop.ViewModels;
using SlineBook.Desktop.Views;
using SlineBook.Infrastructure;
using SlineBook.Infrastructure.Logging;
using SlineBook.Infrastructure.TaxLookup;
using SlineBook.UI;
using SlineBook.UI.Shell;

namespace SlineBook.Desktop;

/// <summary>
/// Composition root: Generic Host with Serilog, Application and Infrastructure services, windows and view models.
/// Startup flow: login → company → dataset → shell (login screen redesigned 2026-12-05).
/// </summary>
public partial class App : System.Windows.Application
{
    private IHost? _host;

    public static IServiceProvider Services => ((App)Current)._host!.Services;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Log.Logger = SlineBookLogging.CreateLogger();
        DispatcherUnhandledException += OnUnhandledException;

        _host = Host.CreateDefaultBuilder(e.Args)
            .UseSerilog()
            .ConfigureAppConfiguration((_, config) =>
            {
                config.SetBasePath(AppContext.BaseDirectory);
                config.AddJsonFile("appsettings.json", optional: true, reloadOnChange: true);
                config.AddJsonFile("appsettings.local.json", optional: true, reloadOnChange: true);
            })
            .ConfigureServices((context, services) =>
            {
                services.AddSingleton(new CassoOptionsProvider(
                    () => context.Configuration["Casso:AppId"],
                    () => context.Configuration["Casso:AppSecret"]));
                services.AddSlineBookApplication();
                services.AddSlineBookInfrastructure();
                services.AddWpfBlazorWebView();
#if DEBUG
                services.AddBlazorWebViewDeveloperTools();
                services.AddSlineBookUI(includeDeveloperPages: true);
#else
                services.AddSlineBookUI(includeDeveloperPages: false);
#endif
                services.AddSingleton<ShellService>();
                services.AddSingleton<IShellService>(sp => sp.GetRequiredService<ShellService>());
                services.AddTransient<ShellViewModel>();
                services.AddTransient<ShellWindow>();
                services.AddSingleton<IDialogService, DialogService>();
                services.AddSingleton<ExtensionBridgeHost>();
                services.AddTransient<LoginViewModel>();
                services.AddTransient<LoginWindow>();
                services.AddTransient<ConnectionViewModel>();
                services.AddTransient<CreateCompanyViewModel>();
                services.AddTransient<FirstAdminViewModel>();
                services.AddTransient<CreateDatasetViewModel>();
                services.AddTransient<RestoreDatasetViewModel>();
                services.AddTransient<DeleteDatasetViewModel>();
                services.AddTransient<BackupAllDatasetsViewModel>();
            })
            .Build();

        await _host.StartAsync();
        Log.Information("SlineBook started");
        _host.Services.GetRequiredService<IExtensionBridge>().Start(_host.Services.GetRequiredService<ExtensionBridgeHost>());

        var start = _host.Services.GetRequiredService<LoginWindow>();
        ShutdownWhenLastWindowCloses(start);
        MainWindow = start;
        start.Show();
    }

    /// <summary>
    /// The app uses explicit shutdown (the login window closes before the shell opens and vice versa);
    /// top-level windows call this so the process ends when the last of them closes.
    /// </summary>
    public static void ShutdownWhenLastWindowCloses(Window window) =>
        window.Closed += (_, _) =>
        {
            if (Current.Windows.Count == 0)
            {
                Current.Shutdown();
            }
        };

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            await _host.StopAsync(TimeSpan.FromSeconds(5));
            _host.Dispose();
        }

        Log.Information("SlineBook stopped");
        await Log.CloseAndFlushAsync();
        base.OnExit(e);
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Unhandled UI exception");
        MessageBox.Show(e.Exception.Message, UiText.ErrorTitle, MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
