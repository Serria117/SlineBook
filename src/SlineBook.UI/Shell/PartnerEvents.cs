namespace SlineBook.UI.Shell;

/// <summary>
/// Application-wide notice that partners or groups changed (singleton), so lists open in other tabs reload.
/// Raised from any tab's thread: subscribers must marshal with <c>InvokeAsync</c>.
/// </summary>
public sealed class PartnerEvents
{
    public event Action? Changed;

    public void Raise() => Changed?.Invoke();
}
