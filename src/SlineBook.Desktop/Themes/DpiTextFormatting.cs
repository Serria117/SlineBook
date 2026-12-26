using System.Windows;
using System.Windows.Media;

namespace SlineBook.Desktop.Themes;

/// <summary>
/// Picks the WPF text formatting mode of a window from the scale of the monitor it is on, and picks it again when the
/// window moves to another monitor (ADR-078).
/// </summary>
public static class DpiTextFormatting
{
    /// <summary>Below this scale small text is soft in Ideal mode, so Display mode is used.</summary>
    private const double IdealMinScale = 1.5;

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(DpiTextFormatting), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(Window window) => (bool)window.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(Window window, bool value) => window.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Window window)
        {
            return;
        }

        if ((bool)e.NewValue)
        {
            window.SourceInitialized += OnSourceInitialized;
            window.DpiChanged += OnDpiChanged;
            if (PresentationSource.FromVisual(window) is not null)
            {
                Apply(window, VisualTreeHelper.GetDpi(window));
            }
        }
        else
        {
            window.SourceInitialized -= OnSourceInitialized;
            window.DpiChanged -= OnDpiChanged;
            window.ClearValue(TextOptions.TextFormattingModeProperty);
        }
    }

    private static void OnSourceInitialized(object? sender, EventArgs e)
    {
        var window = (Window)sender!;
        Apply(window, VisualTreeHelper.GetDpi(window));
    }

    private static void OnDpiChanged(object sender, DpiChangedEventArgs e)
    {
        // Image raises the same bubbling routed event, so only the window's own change counts.
        if (ReferenceEquals(e.OriginalSource, sender))
        {
            Apply((Window)sender, e.NewDpi);
        }
    }

    private static void Apply(Window window, DpiScale dpi) =>
        TextOptions.SetTextFormattingMode(
            window, dpi.DpiScaleX < IdealMinScale ? TextFormattingMode.Display : TextFormattingMode.Ideal);
}
