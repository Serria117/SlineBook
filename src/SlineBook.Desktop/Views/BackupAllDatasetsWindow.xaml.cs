using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using SlineBook.Desktop.ViewModels;

namespace SlineBook.Desktop.Views;

public partial class BackupAllDatasetsWindow : Window
{
    private static readonly Geometry MaximizeIcon = Geometry.Parse("M 0,0 H 10 V 10 H 0 Z");
    private static readonly Geometry RestoreIcon = Geometry.Parse("M 2,0 H 10 V 8 H 8 V 10 H 0 V 2 H 2 Z M 2,2 V 8 H 8 V 2 Z");

    private readonly BackupAllDatasetsViewModel _viewModel;

    public BackupAllDatasetsWindow(BackupAllDatasetsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        StateChanged += (_, _) => UpdateWindowStateChrome();

        viewModel.RequestDestinationFolder = () =>
        {
            var dlg = new OpenFolderDialog
            {
                Title = UiText.BackupAllDestinationLabel,
            };
            return dlg.ShowDialog(this) == true ? dlg.FolderName : null;
        };

        Loaded += async (_, _) =>
        {
            UpdateWindowStateChrome();
            await viewModel.LoadAsync();
        };

        Closing += OnWindowClosing;
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_viewModel.IsBusy)
        {
            _viewModel.CancelIfBusy();
            e.Cancel = true;
        }
    }

    private void UpdateWindowStateChrome()
    {
        var isMaximized = WindowState == WindowState.Maximized;
        RootBorder.Margin = isMaximized ? new Thickness(7) : new Thickness(0);
        RootBorder.BorderThickness = isMaximized ? new Thickness(0) : new Thickness(1);
        MaximizeGlyph.Data = isMaximized ? RestoreIcon : MaximizeIcon;
        MaximizeButton.ToolTip = isMaximized ? UiText.RestoreWindow : UiText.Maximize;
    }

    private void OnMaximizeRestoreClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCancelOrCloseClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.IsBusy)
        {
            _viewModel.CancelIfBusy();
        }
        else
        {
            Close();
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => OnCancelOrCloseClick(sender, e);
}
