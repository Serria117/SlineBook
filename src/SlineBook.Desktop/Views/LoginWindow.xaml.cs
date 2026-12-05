using System.Windows;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using SlineBook.Desktop.ViewModels;

namespace SlineBook.Desktop.Views;

public partial class LoginWindow : Window
{
    private readonly LoginViewModel _viewModel;

    public LoginWindow(LoginViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;

        viewModel.RequestConnection = (profile, password) =>
        {
            var vm = App.Services.GetRequiredService<ConnectionViewModel>();
            var dialog = new ConnectionWindow(vm, profile, password) { Owner = this };
            return dialog.ShowDialog() == true ? vm.Result : null;
        };
        viewModel.RequestFirstAdmin = ShowFirstAdmin;
        viewModel.RequestAddCompany = () =>
        {
            var vm = App.Services.GetRequiredService<CreateCompanyViewModel>();
            return new CreateCompanyWindow(vm) { Owner = this }.ShowDialog() == true ? vm.Created : null;
        };
        viewModel.RequestAddDataset = companyId =>
        {
            var vm = App.Services.GetRequiredService<CreateDatasetViewModel>();
            return new CreateDatasetWindow(vm, companyId) { Owner = this }.ShowDialog() == true ? vm.Created : null;
        };
        viewModel.DatasetOpened += (_, session) =>
        {
            var shell = new ShellPlaceholderWindow(session);
            System.Windows.Application.Current.MainWindow = shell;
            shell.Show();
            Close();
        };

        Loaded += async (_, _) =>
        {
            await viewModel.LoadAsync();
            UserNameBox.Focus();
        };
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e) => _viewModel.Password = PasswordBox.Password;

    private void OnPasswordKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _viewModel.SignInCommand.CanExecute(null))
        {
            _viewModel.SignInCommand.Execute(null);
        }
    }

    private void OnDatasetDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.OpenCommand.CanExecute(null))
        {
            _viewModel.OpenCommand.Execute(null);
        }
    }

    private bool ShowFirstAdmin()
    {
        var vm = App.Services.GetRequiredService<FirstAdminViewModel>();
        var dialog = new FirstAdminWindow(vm) { Owner = this };
        var created = dialog.ShowDialog() == true;
        if (created && vm.CreatedUserName is not null)
        {
            _viewModel.UserName = vm.CreatedUserName;
            _viewModel.Password = dialog.EnteredPassword;
            PasswordBox.Password = dialog.EnteredPassword;
        }

        return created;
    }
}
