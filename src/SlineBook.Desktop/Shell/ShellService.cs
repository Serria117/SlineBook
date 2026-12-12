using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.AspNetCore.Components.WebView.Wpf;
using Microsoft.Extensions.Logging;
using SlineBook.Application.Datasets;
using SlineBook.Application.Security;
using SlineBook.UI.Pages;
using SlineBook.UI.Shell;

namespace SlineBook.Desktop.Shell;

/// <summary>
/// WPF implementation of <see cref="IShellService"/> (singleton). Each tab is a <see cref="BlazorWebView"/> kept
/// alive in the shell's tab host and shown or hidden on activation. BlazorWebView creates one DI scope per page,
/// which is the tab's scope; <see cref="TabRoot"/> receives the request and dataset session as root parameters.
/// All WebViews share one WebView2 user data folder so only one browser process group is started.
/// </summary>
public sealed class ShellService(
    IServiceProvider services,
    IModuleRegistry modules,
    ICurrentSession currentSession,
    ILogger<ShellService> logger) : IShellService
{
    private readonly object _busyGate = new();
    private readonly Dictionary<string, int> _busyTabs = new(StringComparer.Ordinal);
    private int _busy;

    public static readonly string UserDataFolder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SlineBook", "webview");

    private readonly Dictionary<string, BlazorWebView> _views = [];
    private Window? _owner;
    private Panel? _host;

    public TabRegistry Tabs { get; } = new();

    public DatasetSession? Session { get; private set; }

    /// <summary>Permissions used to filter modules; null for system administrators (everything visible).</summary>
    public IReadOnlySet<string>? Permissions =>
        currentSession.User?.IsSystemAdmin == true ? null : Session?.Permissions ?? new HashSet<string>();

    /// <summary>Sectors of the open dataset, used to show modules by business sector.</summary>
    public Domain.Policies.BusinessSector Sectors => Session?.Sectors ?? Domain.Policies.BusinessSector.None;

    /// <summary>Set by the shell window: reloads the dataset session (see <see cref="RefreshDatasetAsync"/>).</summary>
    public Func<Task>? DatasetRefreshHandler { get; set; }

    /// <summary>Raised on the UI thread when Ctrl+K is pressed (in WPF or inside a tab).</summary>
    public event EventHandler? CommandPaletteRequested;

    /// <summary>Raised on the UI thread for <see cref="ShowToast"/>.</summary>
    public event EventHandler<(string Message, ToastKind Kind)>? ToastRequested;

    public void Attach(Window owner, Panel host, DatasetSession session)
    {
        _owner = owner;
        _host = host;
        Session = session;
        Tabs.Changed -= OnTabsChanged;
        Tabs.Changed += OnTabsChanged;
    }

    /// <summary>
    /// Closes open tabs (skipping pinned ones unless <paramref name="includePinned"/> is true).
    /// Returns false when the user keeps a dirty tab open.
    /// </summary>
    public Task<bool> CloseAllTabsAsync(bool includePinned = false) => OnUiAsync(async () =>
    {
        foreach (var tab in Tabs.Tabs.ToList())
        {
            if (!includePinned && tab.IsPinned)
            {
                continue;
            }

            if (!await CloseTabCoreAsync(tab.Key, includePinned))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Closes every unpinned tab except <paramref name="keepKey"/>.</summary>
    public Task<bool> CloseOtherTabsAsync(string keepKey) => OnUiAsync(async () =>
    {
        foreach (var tab in Tabs.Tabs.Where(t => t.Key != keepKey && !t.IsPinned).ToList())
        {
            if (!await CloseTabCoreAsync(tab.Key, includePinned: false))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Closes every unpinned tab positioned after <paramref name="fromKey"/>.</summary>
    public Task<bool> CloseTabsToRightAsync(string fromKey) => OnUiAsync(async () =>
    {
        var list = Tabs.Tabs.ToList();
        var index = list.FindIndex(t => t.Key == fromKey);
        if (index < 0)
        {
            return true;
        }

        foreach (var tab in list.Skip(index + 1).Where(t => !t.IsPinned).ToList())
        {
            if (!await CloseTabCoreAsync(tab.Key, includePinned: false))
            {
                return false;
            }
        }

        return true;
    });

    public void SetTabPinned(string key, bool isPinned) => OnUi(() => Tabs.SetPinned(key, isPinned));

    /// <summary>Detaches the shell window after all tabs were closed.</summary>
    public void Detach()
    {
        Tabs.Changed -= OnTabsChanged;
        _owner = null;
        _host = null;
        Session = null;
    }

    /// <summary>Updates the session of the same dataset and fiscal year (e.g. new sectors); open tabs are kept.</summary>
    public void UpdateSession(DatasetSession session)
    {
        if (Session is null || Session.DatasetId != session.DatasetId || Session.FiscalYear != session.FiscalYear)
        {
            throw new InvalidOperationException("UpdateSession only refreshes the open dataset and fiscal year.");
        }

        Session = session;
    }

    public Task RefreshDatasetAsync() => OnUiAsync(async () =>
    {
        if (DatasetRefreshHandler is { } handler)
        {
            await handler();
        }

        return true;
    });

    /// <summary>Re-targets the shell to another fiscal year of the same dataset (tabs must be closed first).</summary>
    public void ReplaceSession(DatasetSession session)
    {
        if (Tabs.Tabs.Count > 0)
        {
            throw new InvalidOperationException("Close all tabs before replacing the dataset session.");
        }

        Session = session;
    }

    public void OpenTab(TabRequest request) => OnUi(() =>
    {
        if (_host is null || Session is null)
        {
            return;
        }

        if (Tabs.Find(request.Key) is null)
        {
            var view = new BlazorWebView
            {
                HostPage = "wwwroot/index.html",
                Services = services,
                Visibility = Visibility.Collapsed,
            };
            view.BlazorWebViewInitializing += (_, e) => e.UserDataFolder = UserDataFolder;
            view.RootComponents.Add(new RootComponent
            {
                Selector = "#app",
                ComponentType = typeof(TabRoot),
                Parameters = new Dictionary<string, object?>
                {
                    [nameof(TabRoot.Request)] = request,
                    [nameof(TabRoot.Session)] = Session,
                },
            });
            _views[request.Key] = view;
            _host.Children.Add(view);
            logger.LogDebug("Opened tab {TabKey}", request.Key);
        }

        Tabs.Open(request);
        SyncVisibility();
    });

    /// <summary>Restores and activates the shell window after a request from outside the app.</summary>
    public void BringToFront() => OnUi(() =>
    {
        if (_owner is null)
        {
            return;
        }

        if (_owner.WindowState == WindowState.Minimized)
        {
            _owner.WindowState = WindowState.Normal;
        }

        _owner.Activate();
        // Windows may refuse to hand over the foreground; a moment on top still shows the window.
        _owner.Topmost = true;
        _owner.Topmost = false;
    });

    public void OpenModule(string moduleId)
    {
        var module = modules.Find(moduleId);
        if (module is null || !modules.Visible(Permissions, Sectors).Contains(module))
        {
            return;
        }

        if (module.ParentId is not null && modules.Find(module.ParentId) is { } parent)
        {
            // A child module is a sub-tab of its workspace: open (or reuse) the workspace tab and select the sub-tab.
            var parameters = new Dictionary<string, object?>(parent.Parameters ?? new Dictionary<string, object?>())
            {
                ["ActiveChild"] = module.Id,
            };
            OnUi(() =>
            {
                var existed = Tabs.Find(parent.Id) is not null;
                OpenTab(new TabRequest(parent.Id, parent.Title, parent.RootComponent, parameters));
                if (existed)
                {
                    SubTabRequested?.Invoke(this, new SubTabRequest(parent.Id, module.Id));
                }
            });
            return;
        }

        OpenTab(new TabRequest(module.Id, module.Title, module.RootComponent, module.Parameters));
    }

    public event EventHandler<SubTabRequest>? SubTabRequested;

    public void ActivateTab(string key) => OnUi(() => Tabs.Activate(key));

    public Task<bool> CloseTabAsync(string key) => OnUiAsync(() => CloseTabCoreAsync(key, includePinned: false));

    public void SetTitle(string key, string title) => OnUi(() => Tabs.SetTitle(key, title));

    public void SetDirty(string key, bool isDirty) => OnUi(() => Tabs.SetDirty(key, isDirty));

    public bool IsBusy
    {
        get
        {
            lock (_busyGate)
            {
                return _busy > 0;
            }
        }
    }

    public bool IsTabBusy(string key)
    {
        lock (_busyGate)
        {
            return _busyTabs.TryGetValue(key, out var count) && count > 0;
        }
    }

    public IDisposable BeginBusy(string? tabKey = null)
    {
        lock (_busyGate)
        {
            _busy++;
            if (!string.IsNullOrEmpty(tabKey))
            {
                _busyTabs[tabKey] = _busyTabs.GetValueOrDefault(tabKey) + 1;
            }
        }

        return new BusyScope(this, tabKey);
    }

    private sealed class BusyScope(ShellService owner, string? tabKey) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0)
            {
                return;
            }

            lock (owner._busyGate)
            {
                owner._busy--;
                if (string.IsNullOrEmpty(tabKey) || !owner._busyTabs.TryGetValue(tabKey, out var count))
                {
                    return;
                }

                if (count <= 1)
                {
                    owner._busyTabs.Remove(tabKey);
                }
                else
                {
                    owner._busyTabs[tabKey] = count - 1;
                }
            }
        }
    }

    public void ShowToast(string message, ToastKind kind = ToastKind.Info) =>
        OnUi(() => ToastRequested?.Invoke(this, (message, kind)));

    public Task<bool> ConfirmAsync(string message, string? title = null) =>
        OnUiAsync(() => Task.FromResult(Confirm(message, title ?? UiText.ConfirmTitle)));

    public Task<string?> SaveFileAsync(string suggestedName, byte[] content, string filter = "Excel (*.xlsx)|*.xlsx") => OnUiAsync(async () =>
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { FileName = suggestedName, Filter = filter, AddExtension = true, OverwritePrompt = true };
        if (dialog.ShowDialog(_owner) != true)
        {
            return null;
        }

        await File.WriteAllBytesAsync(dialog.FileName, content);
        return (string?)dialog.FileName;
    });

    public Task<PickedFile?> PickFileAsync(string filter = "Excel (*.xlsx)|*.xlsx") => OnUiAsync(async () =>
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = filter, CheckFileExists = true, Multiselect = false };
        if (dialog.ShowDialog(_owner) != true)
        {
            return null;
        }

        // Excel keeps an open workbook locked for writing only, so a shared read works while it is open.
        await using var stream = new FileStream(dialog.FileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        return (PickedFile?)new PickedFile(Path.GetFileName(dialog.FileName), buffer.ToArray());
    });

    public Task<IReadOnlyList<PickedFile>> PickFilesAsync(string filter) => OnUiAsync(async () =>
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = filter, CheckFileExists = true, Multiselect = true };
        if (dialog.ShowDialog(_owner) != true)
        {
            return (IReadOnlyList<PickedFile>)[];
        }

        var files = new List<PickedFile>();
        foreach (var path in dialog.FileNames)
        {
            files.Add(new PickedFile(Path.GetFileName(path), await File.ReadAllBytesAsync(path)));
        }

        return files;
    });

    public void OpenFile(string path) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();

    public void OpenCommandPalette() => OnUi(() => CommandPaletteRequested?.Invoke(this, EventArgs.Empty));

    private async Task<bool> CloseTabCoreAsync(string key, bool includePinned)
    {
        if (IsTabBusy(key))
        {
            Confirm(UiText.BusyCannotCloseTab, UiText.BusyTitle);
            return false;
        }

        var closed = await Tabs.CloseAsync(
            key,
            tab => Task.FromResult(
                Confirm(string.Format(System.Globalization.CultureInfo.CurrentCulture, UiText.UnsavedCloseTab, tab.Title), UiText.UnsavedTitle)),
            includePinned);
        if (closed && _views.Remove(key, out var view))
        {
            // The close may come from inside this WebView (Ctrl+W via JS interop): dispose after the call returns.
            view.Visibility = Visibility.Collapsed;
            var host = _host;
            _ = Dispatcher.InvokeAsync(
                async () =>
                {
                    host?.Children.Remove(view);
                    await view.DisposeAsync();
                },
                DispatcherPriority.Background);
        }

        return closed;
    }

    private bool Confirm(string message, string title) =>
        _owner is null
            ? MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes
            : MessageBox.Show(_owner, message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

    private void OnTabsChanged(object? sender, EventArgs e) => SyncVisibility();

    private void SyncVisibility()
    {
        foreach (var (key, view) in _views)
        {
            var active = Tabs.Active?.Key == key;
            view.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            if (active)
            {
                view.Focus();
            }
        }
    }

    private static Dispatcher Dispatcher => System.Windows.Application.Current.Dispatcher;

    private static void OnUi(Action action)
    {
        if (Dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.Invoke(action);
        }
    }

    private static Task<T> OnUiAsync<T>(Func<Task<T>> action) =>
        Dispatcher.CheckAccess() ? action() : Dispatcher.InvokeAsync(action).Task.Unwrap();
}
