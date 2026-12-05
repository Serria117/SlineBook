using System.Windows;

namespace SlineBook.Desktop;

/// <summary>
/// Application entry point. The composition root (Generic Host, DI, Serilog) is added in P1;
/// for P0 the app only opens a placeholder window so the WPF project builds and runs.
/// </summary>
public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var window = new Window
        {
            Title = "SlineBook",
            Width = 960,
            Height = 600,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = new System.Windows.Controls.TextBlock
            {
                Text = "SlineBook – khung giải pháp (P0)",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 16,
            },
        };
        window.Show();
    }
}
