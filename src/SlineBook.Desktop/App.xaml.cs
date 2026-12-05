using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using SlineBook.Application;
using SlineBook.Desktop.Services;
using SlineBook.Desktop.ViewModels;
using SlineBook.Desktop.Views;
using SlineBook.Infrastructure;
using SlineBook.Infrastructure.Logging;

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
            .ConfigureServices(services =>
            {
                services.AddSlineBookApplication();
                services.AddSlineBookInfrastructure();
                services.AddSingleton<IDialogService, DialogService>();
                services.AddTransient<LoginViewModel>();
                services.AddTransient<LoginWindow>();
                services.AddTransient<ConnectionViewModel>();
                services.AddTransient<CreateCompanyViewModel>();
                services.AddTransient<FirstAdminViewModel>();
                services.AddTransient<CreateDatasetViewModel>();
            })
            .Build();

        await _host.StartAsync();
        Log.Information("SlineBook started");

        var start = _host.Services.GetRequiredService<LoginWindow>();
        start.Closed += (_, _) =>
        {
            if (Windows.Count == 0)
            {
                Shutdown();
            }
        };
        MainWindow = start;
        start.Show();
    }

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
