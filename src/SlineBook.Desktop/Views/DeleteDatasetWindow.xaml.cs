using System.Windows;
using SlineBook.Desktop.ViewModels;

namespace SlineBook.Desktop.Views;

public partial class DeleteDatasetWindow : Window
{
    public DeleteDatasetWindow(DeleteDatasetViewModel viewModel, CompanyItem company, DatasetItem dataset)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.Initialize(company, dataset);
        viewModel.Completed += (_, _) => DialogResult = true;
        Loaded += (_, _) => ConfirmBox.Focus();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
