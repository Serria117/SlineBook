using System.Windows;
using SlineBook.Application.Connections;
using SlineBook.Desktop.ViewModels;

namespace SlineBook.Desktop.Views;

public partial class ConnectionWindow : Window
{
    private readonly ConnectionViewModel _viewModel;

    public ConnectionWindow(ConnectionViewModel viewModel, ConnectionProfile? profile, string? password)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        viewModel.PasswordLoaded += (_, value) => PasswordBox.Password = value;
        viewModel.Saved += (_, _) => DialogResult = true;
        viewModel.Load(profile, password);
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e) => _viewModel.Password = PasswordBox.Password;
}
