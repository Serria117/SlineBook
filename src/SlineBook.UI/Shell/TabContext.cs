namespace SlineBook.UI.Shell;

/// <summary>
/// Scoped per tab: which tab the components of this scope live in and what to render. Components inject it to
/// change their own title or dirty flag without knowing the key.
/// </summary>
public sealed class TabContext(IShellService shell)
{
    private bool _isDirty;

    public string Key { get; private set; } = string.Empty;

    public string Title { get; private set; } = string.Empty;

    public Type? Component { get; private set; }

    public IReadOnlyDictionary<string, object?> Parameters { get; private set; } = new Dictionary<string, object?>();

    public bool IsDirty => _isDirty;

    public void Initialize(TabRequest request)
    {
        if (Component is not null)
        {
            throw new InvalidOperationException("Tab context is already initialized.");
        }

        Key = request.Key;
        Title = request.Title;
        Component = request.Component;
        Parameters = request.Parameters ?? new Dictionary<string, object?>();
    }

    public void SetTitle(string title)
    {
        Title = title;
        shell.SetTitle(Key, title);
    }

    public void SetDirty(bool isDirty)
    {
        if (_isDirty == isDirty)
        {
            return;
        }

        _isDirty = isDirty;
        shell.SetDirty(Key, isDirty);
    }

    public Task<bool> CloseAsync() => shell.CloseTabAsync(Key);
}
