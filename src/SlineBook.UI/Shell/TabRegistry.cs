namespace SlineBook.UI.Shell;

/// <summary>State of one open tab, independent of WPF so the rules can be unit-tested.</summary>
public sealed class TabState(TabRequest request)
{
    public string Key { get; } = request.Key;

    public TabRequest Request { get; } = request;

    public string Title { get; set; } = request.Title;

    public bool IsDirty { get; set; }
}

public enum OpenTabOutcome
{
    Created,
    Activated,
}

/// <summary>
/// Ordered set of open tabs with an active one (brief §6.2): one tab per key, re-opening a key activates it,
/// closing the active tab activates its neighbour, dirty tabs need confirmation before closing.
/// </summary>
public sealed class TabRegistry
{
    private readonly List<TabState> _tabs = [];

    public IReadOnlyList<TabState> Tabs => _tabs;

    public TabState? Active { get; private set; }

    public event EventHandler? Changed;

    public (OpenTabOutcome Outcome, TabState Tab) Open(TabRequest request)
    {
        var existing = Find(request.Key);
        if (existing is not null)
        {
            Activate(existing.Key);
            return (OpenTabOutcome.Activated, existing);
        }

        var tab = new TabState(request);
        _tabs.Add(tab);
        Active = tab;
        Changed?.Invoke(this, EventArgs.Empty);
        return (OpenTabOutcome.Created, tab);
    }

    public TabState? Find(string key) => _tabs.FirstOrDefault(t => t.Key == key);

    public void Activate(string key)
    {
        var tab = Find(key);
        if (tab is not null && !ReferenceEquals(tab, Active))
        {
            Active = tab;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SetTitle(string key, string title)
    {
        if (Find(key) is { } tab && tab.Title != title)
        {
            tab.Title = title;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SetDirty(string key, bool isDirty)
    {
        if (Find(key) is { } tab && tab.IsDirty != isDirty)
        {
            tab.IsDirty = isDirty;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Closes a tab. When it is dirty, <paramref name="confirmDiscard"/> decides; returns false when the user cancels.
    /// </summary>
    public async Task<bool> CloseAsync(string key, Func<TabState, Task<bool>> confirmDiscard)
    {
        var tab = Find(key);
        if (tab is null)
        {
            return true;
        }

        if (tab.IsDirty && !await confirmDiscard(tab))
        {
            return false;
        }

        var index = _tabs.IndexOf(tab);
        _tabs.RemoveAt(index);
        if (ReferenceEquals(Active, tab))
        {
            Active = _tabs.Count == 0 ? null : _tabs[Math.Min(index, _tabs.Count - 1)];
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Closes every tab (e.g. when switching dataset). Stops at the first dirty tab the user keeps.</summary>
    public async Task<bool> CloseAllAsync(Func<TabState, Task<bool>> confirmDiscard)
    {
        foreach (var tab in _tabs.ToList())
        {
            if (!await CloseAsync(tab.Key, confirmDiscard))
            {
                return false;
            }
        }

        return true;
    }
}
