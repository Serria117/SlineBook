using System.Windows;
using SlineBook.Desktop.ViewModels;

namespace SlineBook.Desktop.Views;

public partial class CreateCompanyWindow : Window
{
    public CreateCompanyWindow(CreateCompanyViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.ConfirmOverwrite = (message, title) =>
            MessageBox.Show(this, message, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        viewModel.Completed += (_, _) => DialogResult = true;
        Loaded += (_, _) => TaxCodeBox.Focus();
    }
}
