using System.Windows;
using SlineBook.Desktop.ViewModels;

namespace SlineBook.Desktop.Views;

public partial class CreateDatasetWindow : Window
{
    public CreateDatasetWindow(CreateDatasetViewModel viewModel, Guid? companyId)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.Completed += (_, _) => DialogResult = true;
        Loaded += async (_, _) => await viewModel.LoadAsync(companyId);
    }
}
