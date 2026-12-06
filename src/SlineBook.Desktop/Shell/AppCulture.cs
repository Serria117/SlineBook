using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Markup;

namespace SlineBook.Desktop.Shell;

/// <summary>
/// Global rule 11: numbers (1.039.309,25) and dates (dd/MM/yyyy) always follow vi-VN, whatever the Windows regional
/// settings are. Runs once when the assembly loads, before any window or thread uses the culture.
/// </summary>
internal static class AppCulture
{
    [ModuleInitializer]
    internal static void Apply()
    {
        var culture = CultureInfo.GetCultureInfo("vi-VN");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;

        // WPF controls (DatePicker, bindings) take their culture from the element language, not from the thread.
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));
    }
}
