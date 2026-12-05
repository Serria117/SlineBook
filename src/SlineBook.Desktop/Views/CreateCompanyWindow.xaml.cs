using System.Windows;
using SlineBook.Desktop.ViewModels;

namespace SlineBook.Desktop.Views;

public partial class CreateCompanyWindow : Window
{
    public CreateCompanyWindow(CreateCompanyViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.Completed += (_, _) => DialogResult = true;
        Loaded += (_, _) => NameBox.Focus();
    }
}
