namespace SlineBook.UI.Shell;

public enum ToastKind
{
    Info,
    Success,
    Warning,
    Error,
}

/// <summary>Request to open a screen in a tab.</summary>
/// <param name="Key">Identity of the tab, e.g. <c>partner:{id}</c>. Opening an existing key activates that tab.</param>
public sealed record TabRequest(string Key, string Title, Type Component, IReadOnlyDictionary<string, object?>? Parameters = null);

/// <summary>
/// Blazor → WPF bridge (brief §6.2). Implemented by the Desktop shell as a singleton; methods are safe to call
/// from any thread. Per-tab operations take the tab key, which components get from <see cref="TabContext"/>.
/// </summary>
/// <summary>Asks the open workspace tab <see cref="WorkspaceKey"/> to show the sub-tab of module <see cref="ChildId"/>.</summary>
public sealed record SubTabRequest(string WorkspaceKey, string ChildId);

public interface IShellService
{
    /// <summary>Raised when a child module is opened while its workspace tab already exists.</summary>
    event EventHandler<SubTabRequest>? SubTabRequested;

    void OpenTab(TabRequest request);

    void OpenModule(string moduleId);

    /// <summary>Closes a tab; asks for confirmation first when it has unsaved changes.</summary>
    Task<bool> CloseTabAsync(string key);

    void SetTitle(string key, string title);

    void SetDirty(string key, bool isDirty);

    /// <summary>
    /// True while a long operation runs in a tab (a portal fetch, for example). The shell must not change the
    /// company or the dataset while it is set: the tab would be torn down under the running work.
    /// </summary>
    bool IsBusy { get; }

    /// <summary>True while that one tab runs a long operation, so it must not be closed.</summary>
    bool IsTabBusy(string key);

    /// <summary>Marks a long operation as running until the returned scope is disposed.</summary>
    IDisposable BeginBusy(string? tabKey = null);

    void ShowToast(string message, ToastKind kind = ToastKind.Info);

    Task<bool> ConfirmAsync(string message, string? title = null);

    void OpenCommandPalette();

    /// <summary>
    /// Reloads the open dataset's session (e.g. after its business sectors changed) and refreshes the sidebar.
    /// Open tabs are kept.
    /// </summary>
    Task RefreshDatasetAsync();

    /// <summary>Asks where to save a file (Windows "Save as" dialog) and writes it; returns the path, or null when cancelled.</summary>
    Task<string?> SaveFileAsync(string suggestedName, byte[] content, string filter = "Excel (*.xlsx)|*.xlsx");

    /// <summary>Asks for a file to open (Windows "Open" dialog); returns its name and content, or null when cancelled.</summary>
    Task<PickedFile?> PickFileAsync(string filter = "Excel (*.xlsx)|*.xlsx");

    /// <summary>Lets the user pick several files; empty when cancelled.</summary>
    Task<IReadOnlyList<PickedFile>> PickFilesAsync(string filter);

    /// <summary>Opens a saved file with its default application (e.g. an error report in Excel).</summary>
    void OpenFile(string path);
}

public sealed record PickedFile(string Name, byte[] Content);
