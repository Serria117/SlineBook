using System.Windows;
using SlineBook.Application.Datasets;

namespace SlineBook.Desktop.Views;

/// <summary>Temporary main window shown after a dataset is opened. Replaced by the real Shell in P2.</summary>
public partial class ShellPlaceholderWindow : Window
{
    public ShellPlaceholderWindow(DatasetSession session)
    {
        InitializeComponent();
        TitleText.Text = $"{session.Alias} · {session.CompanyName} · {session.RegimeCode} · Năm tài chính {session.FiscalYear.Year}";
        Title = $"SlineBook – {session.Alias}";
    }
}
