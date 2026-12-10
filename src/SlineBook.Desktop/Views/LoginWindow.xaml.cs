using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
using SlineBook.Application.Datasets;
using SlineBook.Desktop.Shell;
using SlineBook.Desktop.ViewModels;

namespace SlineBook.Desktop.Views;

public partial class LoginWindow : Window
{
    private const double LoginWidth = 820;
    private const double LoginHeight = 520;
    private const double LoginMinWidth = 680;
    private const double LoginMinHeight = 460;

    private const double WorkspaceWidth = 980;
    private const double WorkspaceHeight = 640;
    private const double WorkspaceMinWidth = 760;
    private const double WorkspaceMinHeight = 500;

    private static readonly Geometry MaximizeIcon = Geometry.Parse("M 0,0 H 10 V 10 H 0 Z");
    private static readonly Geometry RestoreIcon = Geometry.Parse("M 2,0 H 10 V 8 H 8 V 10 H 0 V 2 H 2 Z M 2,2 V 8 H 8 V 2 Z");

    private readonly LoginViewModel _viewModel;
    private (Guid? CompanyId, Guid? DatasetId)? _resume;
    private bool _syncingPassword;

    public LoginWindow(LoginViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;

        StateChanged += (_, _) => UpdateWindowStateChrome();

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
        viewModel.RequestBackupFilePath = (dataset, company) =>
        {
            var defaultName = DatasetBackupFileName.Build(company?.TaxCode, dataset.Alias, DateTimeOffset.Now);
            var dlg = new SaveFileDialog
            {
                Title = UiText.BackupDialogTitle,
                Filter = UiText.BackupFileFilter,
                FileName = defaultName,
                DefaultExt = ".slinebak",
                AddExtension = true,
            };
            return dlg.ShowDialog(this) == true ? dlg.FileName : null;
        };
        viewModel.RequestRestoreDataset = (company, existingDatasets) =>
        {
            var vm = App.Services.GetRequiredService<RestoreDatasetViewModel>();
            return new RestoreDatasetWindow(vm, company, existingDatasets) { Owner = this }.ShowDialog() == true ? vm.Restored : null;
        };
        viewModel.RequestDeleteDataset = (company, dataset) =>
        {
            var vm = App.Services.GetRequiredService<DeleteDatasetViewModel>();
            return new DeleteDatasetWindow(vm, company, dataset) { Owner = this }.ShowDialog() == true && vm.Deleted;
        };
        viewModel.RequestBackupAll = () =>
        {
            using var vm = App.Services.GetRequiredService<BackupAllDatasetsViewModel>();
            new BackupAllDatasetsWindow(vm) { Owner = this }.ShowDialog();
        };
        viewModel.SignedIn += (_, _) => ExpandToWorkspaceSize();
        viewModel.PasswordLoaded += (_, password) =>
        {
            _syncingPassword = true;
            PasswordBox.Password = password;
            VisiblePasswordBox.Text = password;
            _syncingPassword = false;
        };
        viewModel.SignedOut += (_, _) =>
        {
            ClearPasswordInputs();
            RestoreLoginSize();
            UserNameBox.Focus();
        };
        viewModel.DatasetOpened += (_, session) =>
        {
            var shell = App.Services.GetRequiredService<ShellWindow>();
            App.ShutdownWhenLastWindowCloses(shell);
            System.Windows.Application.Current.MainWindow = shell;
            shell.Show();
            shell.Open(session);
            Close();
        };

        Loaded += async (_, _) =>
        {
            UpdateWindowStateChrome();
            await viewModel.LoadAsync();
            if (_resume is { } resume)
            {
                await viewModel.ResumeSignedInAsync(resume.CompanyId, resume.DatasetId);
            }
            else
            {
                UserNameBox.Focus();
            }
        };
    }

    /// <summary>Opens at the company/dataset step for the signed-in user (called before <see cref="Window.Show"/>).</summary>
    public void ResumeSignedIn(Guid? companyId, Guid? datasetId)
    {
        _resume = (companyId, datasetId);
        ApplyWorkspaceDimensions();
    }

    private void UpdateWindowStateChrome()
    {
        var isMaximized = WindowState == WindowState.Maximized;
        RootBorder.Margin = isMaximized ? new Thickness(7) : new Thickness(0);
        RootBorder.BorderThickness = isMaximized ? new Thickness(0) : new Thickness(1);
        MaximizeGlyph.Data = isMaximized ? RestoreIcon : MaximizeIcon;
        MaximizeButton.ToolTip = isMaximized ? UiText.RestoreWindow : UiText.Maximize;
    }

    private void ExpandToWorkspaceSize() => ApplyWorkspaceDimensions();

    private void ApplyWorkspaceDimensions()
    {
        MinWidth = WorkspaceMinWidth;
        MinHeight = WorkspaceMinHeight;
        if (WindowState != WindowState.Normal)
        {
            return;
        }

        var workArea = SystemParameters.WorkArea;
        var targetWidth = Math.Min(Math.Max(Width, WorkspaceWidth), Math.Max(WorkspaceMinWidth, workArea.Width - 40));
        var targetHeight = Math.Min(Math.Max(Height, WorkspaceHeight), Math.Max(WorkspaceMinHeight, workArea.Height - 40));
        ResizeAndCenter(targetWidth, targetHeight);
    }

    private void RestoreLoginSize()
    {
        MinWidth = LoginMinWidth;
        MinHeight = LoginMinHeight;
        if (WindowState == WindowState.Normal)
        {
            ResizeAndCenter(LoginWidth, LoginHeight);
        }
    }

    private void ResizeAndCenter(double targetWidth, double targetHeight)
    {
        var workArea = SystemParameters.WorkArea;
        Width = targetWidth;
        Height = targetHeight;
        Left = workArea.Left + Math.Max(0, (workArea.Width - targetWidth) / 2);
        Top = workArea.Top + Math.Max(0, (workArea.Height - targetHeight) / 2);
    }

    private void ClearPasswordInputs()
    {
        _syncingPassword = true;
        PasswordBox.Password = string.Empty;
        VisiblePasswordBox.Text = string.Empty;
        _syncingPassword = false;
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeRestoreClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnUserNameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (_viewModel.IsPasswordVisible)
            {
                VisiblePasswordBox.Focus();
            }
            else
            {
                PasswordBox.Focus();
            }
        }
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_syncingPassword)
        {
            return;
        }

        _syncingPassword = true;
        _viewModel.Password = PasswordBox.Password;
        VisiblePasswordBox.Text = PasswordBox.Password;
        _syncingPassword = false;
    }

    private void OnVisiblePasswordChanged(object sender, TextChangedEventArgs e)
    {
        if (_syncingPassword)
        {
            return;
        }

        _syncingPassword = true;
        _viewModel.Password = VisiblePasswordBox.Text;
        PasswordBox.Password = VisiblePasswordBox.Text;
        _syncingPassword = false;
    }

    private void OnPasswordKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _viewModel.SignInCommand.CanExecute(null))
        {
            _viewModel.SignInCommand.Execute(null);
        }
    }

    private void OnDatasetDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FindAncestor<Button>(e.OriginalSource as DependencyObject) is not null)
        {
            return;
        }

        if (FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject) is not null
            && _viewModel.OpenCommand.CanExecute(null))
        {
            _viewModel.OpenCommand.Execute(null);
        }
    }

    private void OnDatasetKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _viewModel.OpenCommand.CanExecute(null))
        {
            e.Handled = true;
            _viewModel.OpenCommand.Execute(null);
        }
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match)
            {
                return match;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private bool ShowFirstAdmin()
    {
        var vm = App.Services.GetRequiredService<FirstAdminViewModel>();
        var dialog = new FirstAdminWindow(vm) { Owner = this };
        var created = dialog.ShowDialog() == true;
        if (created && vm.CreatedUserName is not null)
        {
            _viewModel.UserName = vm.CreatedUserName;
            _syncingPassword = true;
            _viewModel.Password = dialog.EnteredPassword;
            PasswordBox.Password = dialog.EnteredPassword;
            VisiblePasswordBox.Text = dialog.EnteredPassword;
            _syncingPassword = false;
        }

        return created;
    }
}
