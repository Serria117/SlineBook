using Microsoft.JSInterop;

namespace SlineBook.UI.Shell;

/// <summary>Keyboard shortcuts of brief §6.4.</summary>
public enum Shortcut
{
    Save,
    SaveDraft,
    Post,
    New,
    Escape,
    CommandPalette,
    CloseTab,
}

/// <summary>
/// Scoped per tab. A small script (<c>sb.js</c>) forwards key presses from the WebView; Ctrl+K and Ctrl+W go to
/// the shell, the rest are raised for the screen of this tab.
/// </summary>
public sealed class ShortcutService(IShellService shell, TabContext tab) : IDisposable
{
    private DotNetObjectReference<ShortcutService>? _reference;

    public event Func<Shortcut, Task>? Pressed;

    public async Task AttachAsync(IJSRuntime js)
    {
        _reference ??= DotNetObjectReference.Create(this);
        await js.InvokeVoidAsync("sb.shortcuts.attach", _reference);
    }

    [JSInvokable]
    public async Task OnShortcut(string name)
    {
        switch (name)
        {
            case "palette":
                shell.OpenCommandPalette();
                return;
            case "close":
                await tab.CloseAsync();
                return;
        }

        var shortcut = name switch
        {
            "save" => Shortcut.Save,
            "save-draft" => Shortcut.SaveDraft,
            "post" => Shortcut.Post,
            "new" => Shortcut.New,
            _ => Shortcut.Escape,
        };

        if (_exclusive.Count > 0)
        {
            await _exclusive[^1].Invoke(shortcut);
            return;
        }

        if (Pressed is not null)
        {
            await Pressed.Invoke(shortcut);
        }
    }

    private readonly List<Func<Shortcut, Task>> _exclusive = [];

    /// <summary>
    /// A dialog opened over a form takes the shortcuts alone while it is open, so Ctrl+S or Esc does not also
    /// reach the form underneath. The newest dialog wins.
    /// </summary>
    public void PushExclusive(Func<Shortcut, Task> handler) => _exclusive.Add(handler);

    public void PopExclusive(Func<Shortcut, Task> handler) => _exclusive.Remove(handler);

    public void Dispose() => _reference?.Dispose();
}
