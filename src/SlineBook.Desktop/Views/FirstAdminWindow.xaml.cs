using System.Windows;
using SlineBook.Desktop.ViewModels;

namespace SlineBook.Desktop.Views;

public partial class FirstAdminWindow : Window
{
    private readonly FirstAdminViewModel _viewModel;

    public FirstAdminWindow(FirstAdminViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        viewModel.Completed += (_, _) => DialogResult = true;
    }

    /// <summary>Password typed here, handed back so the user does not have to retype it on the login form.</summary>
    public string EnteredPassword => PasswordBox.Password;

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        _viewModel.Password = PasswordBox.Password;
        _viewModel.ConfirmPassword = ConfirmBox.Password;
    }
}
