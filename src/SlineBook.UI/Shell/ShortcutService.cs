using Microsoft.JSInterop;

namespace SlineBook.UI.Shell;

/// <summary>Keyboard shortcuts of brief §6.4.</summary>
public enum Shortcut
{
    Save,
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
            "post" => Shortcut.Post,
            "new" => Shortcut.New,
            _ => Shortcut.Escape,
        };

        if (Pressed is not null)
        {
            await Pressed.Invoke(shortcut);
        }
    }

    public void Dispose() => _reference?.Dispose();
}
