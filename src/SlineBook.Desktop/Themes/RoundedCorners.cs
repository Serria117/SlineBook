using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace SlineBook.Desktop.Themes;

/// <summary>
/// Asks DWM for rounded corners on a window, which Windows 11 leaves square when the window uses WindowChrome without a
/// glass frame (ADR-079).
/// </summary>
public static class RoundedCorners
{
    /// <summary>DWM window attribute that holds the corner preference.</summary>
    private const int DwmwaWindowCornerPreference = 33;

    /// <summary>Corner preference that lets the system decide.</summary>
    private const int DwmwcpDefault = 0;

    /// <summary>Corner preference for rounded corners.</summary>
    private const int DwmwcpRound = 2;

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(RoundedCorners), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(Window window) => (bool)window.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(Window window, bool value) => window.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Window window)
        {
            return;
        }

        var handle = new WindowInteropHelper(window).Handle;
        if ((bool)e.NewValue)
        {
            window.SourceInitialized += OnSourceInitialized;
            if (handle != IntPtr.Zero)
            {
                Apply(handle, DwmwcpRound);
            }
        }
        else
        {
            window.SourceInitialized -= OnSourceInitialized;
            if (handle != IntPtr.Zero)
            {
                Apply(handle, DwmwcpDefault);
            }
        }
    }

    private static void OnSourceInitialized(object? sender, EventArgs e) =>
        Apply(new WindowInteropHelper((Window)sender!).Handle, DwmwcpRound);

    private static void Apply(IntPtr handle, int preference)
    {
        // The HRESULT is ignored on purpose: Windows 10 does not know this attribute and keeps square corners.
        _ = DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref preference, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
