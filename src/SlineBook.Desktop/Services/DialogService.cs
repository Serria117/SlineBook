using System.Windows;

namespace SlineBook.Desktop.Services;

/// <summary>Message boxes for view models (keeps them testable and free of WPF types).</summary>
public interface IDialogService
{
    bool Confirm(string message, string? title = null);

    void Info(string message, string? title = null);

    void Error(string message);
}

public sealed class DialogService : IDialogService
{
    public bool Confirm(string message, string? title = null) =>
        MessageBox.Show(ActiveWindow, message, title ?? UiText.ConfirmTitle, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public void Info(string message, string? title = null) =>
        MessageBox.Show(ActiveWindow, message, title ?? UiText.InfoTitle, MessageBoxButton.OK, MessageBoxImage.Information);

    public void Error(string message) =>
        MessageBox.Show(ActiveWindow, message, UiText.ErrorTitle, MessageBoxButton.OK, MessageBoxImage.Error);

    private static Window ActiveWindow =>
        System.Windows.Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
        ?? System.Windows.Application.Current.MainWindow;
}
