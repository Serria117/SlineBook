using System.Windows;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using SlineBook.Desktop.ViewModels;

namespace SlineBook.Desktop.Views;

public partial class StartWindow : Window
{
    private readonly StartViewModel _viewModel;

    public StartWindow(StartViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;

        viewModel.SavedPasswordLoaded += (_, password) => DbPasswordBox.Password = password;
        viewModel.RequestFirstAdmin = ShowFirstAdmin;
        viewModel.RequestCreateDataset = ShowCreateDataset;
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
            AppUserBox.Focus();
        };
    }

    private void OnDbPasswordChanged(object sender, RoutedEventArgs e) => _viewModel.DbPassword = DbPasswordBox.Password;

    private void OnAppPasswordChanged(object sender, RoutedEventArgs e) => _viewModel.AppPassword = AppPasswordBox.Password;

    private void OnAppPasswordKeyDown(object sender, KeyEventArgs e)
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
            _viewModel.AppUserName = vm.CreatedUserName;
            _viewModel.AppPassword = dialog.EnteredPassword;
            AppPasswordBox.Password = dialog.EnteredPassword;
        }

        return created;
    }

    private bool ShowCreateDataset()
    {
        var vm = App.Services.GetRequiredService<CreateDatasetViewModel>();
        var dialog = new CreateDatasetWindow(vm) { Owner = this };
        return dialog.ShowDialog() == true;
    }
}
