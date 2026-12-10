using System.Windows;
using System.Windows.Media;
using SlineBook.Desktop.ViewModels;

namespace SlineBook.Desktop.Views;

public partial class CreateCompanyWindow : Window
{
    private static readonly Geometry MaximizeIcon = Geometry.Parse("M 0,0 H 10 V 10 H 0 Z");
    private static readonly Geometry RestoreIcon = Geometry.Parse("M 2,0 H 10 V 8 H 8 V 10 H 0 V 2 H 2 Z M 2,2 V 8 H 8 V 2 Z");

    public CreateCompanyWindow(CreateCompanyViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        StateChanged += (_, _) => UpdateWindowStateChrome();
        viewModel.ConfirmOverwrite = (message, title) =>
            MessageBox.Show(this, message, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        viewModel.Completed += (_, _) => DialogResult = true;
        Loaded += (_, _) =>
        {
            UpdateWindowStateChrome();
            TaxCodeBox.Focus();
        };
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

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
