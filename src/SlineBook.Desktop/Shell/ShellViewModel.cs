using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SlineBook.Application.Datasets;
using SlineBook.Application.Security;
using SlineBook.UI.Shell;

namespace SlineBook.Desktop.Shell;

/// <summary>A sidebar, menu or command-palette entry for one module.</summary>
public sealed partial class NavItem(ModuleDefinition module) : ObservableObject
{
    public ModuleDefinition Module { get; } = module;

    public string Title => Module.Title;

    public string? Badge => Module.Badge;

    public bool HasBadge => !string.IsNullOrEmpty(Module.Badge);

    public Geometry Icon { get; } = IconGeometry.Of(module.Icon);

    [ObservableProperty]
    private bool _isSelected;
}

public sealed partial class NavGroup(string title, IReadOnlyList<NavItem> items, bool collapsible) : ObservableObject
{
    public string Title { get; } = title;

    public IReadOnlyList<NavItem> Items { get; } = items;

    public bool HasTitle => !string.IsNullOrEmpty(Title);

    /// <summary>The group heading toggles its items (Phân hệ mở rộng starts collapsed).</summary>
    public bool IsCollapsible { get; } = collapsible;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ItemsVisible), nameof(Arrow))]
    private bool _isExpanded = !collapsible;

    public bool ItemsVisible => IsExpanded;

    public string Arrow => !IsCollapsible ? string.Empty : IsExpanded ? "▾" : "▸";
}

public sealed record MenuGroup(string Title, IReadOnlyList<NavItem> Items);

/// <summary>A tab header of the MDI strip.</summary>
public sealed record TabHeader(string Key, string Title, bool IsDirty, bool IsActive, bool IsPinned);

/// <summary>Converts the SVG path data of <see cref="ModuleIcons"/> into frozen WPF geometries.</summary>
public static class IconGeometry
{
    private static readonly Dictionary<string, Geometry> Cache = [];

    public static Geometry Of(string icon)
    {
        if (!Cache.TryGetValue(icon, out var geometry))
        {
            geometry = Geometry.Parse(ModuleIcons.PathOf(icon));
            geometry.Freeze();
            Cache[icon] = geometry;
        }

        return geometry;
    }
}

/// <summary>Data of the shell window: title bar, sidebar, tab strip, status bar and Ctrl+K palette.</summary>
public sealed partial class ShellViewModel : ObservableObject
{
    private readonly ShellService _shell;
    private readonly IModuleRegistry _modules;
    private readonly NewRecordBroker _newRecords;
    private readonly ICurrentSession _currentSession;
    private List<NavItem> _allItems = [];

    public ShellViewModel(ShellService shell, IModuleRegistry modules, ICurrentSession currentSession, NewRecordBroker newRecords)
    {
        _shell = shell;
        _newRecords = newRecords;
        _modules = modules;
        _currentSession = currentSession;
        _shell.Tabs.Changed += (_, _) => SyncTabs();
    }

    public ObservableCollection<NavGroup> NavGroups { get; } = [];

    /// <summary>Sidebar entries pinned under the scrolling list (Thiết lập &amp; Đầu kỳ).</summary>
    public ObservableCollection<NavItem> PinnedItems { get; } = [];

    /// <summary>Entries of the "Lập chứng từ nhanh" menu the user may open.</summary>
    public ObservableCollection<QuickCreateEntry> QuickCreateItems { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SidebarWidth), nameof(IsSidebarExpanded), nameof(CollapseToggleText))]
    private bool _isSidebarCollapsed;

    public bool IsSidebarExpanded => !IsSidebarCollapsed;

    public double SidebarWidth => IsSidebarCollapsed ? 56 : 232;

    public string CollapseToggleText => IsSidebarCollapsed ? "»" : "« " + UiText.CollapseMenu;

    [RelayCommand]
    private void ToggleSidebar() => IsSidebarCollapsed = !IsSidebarCollapsed;

    [RelayCommand]
    private static void ToggleGroup(NavGroup? group)
    {
        if (group is { IsCollapsible: true })
        {
            group.IsExpanded = !group.IsExpanded;
        }
    }

    [RelayCommand]
    private void QuickCreate(QuickCreateEntry? entry)
    {
        if (entry is not null)
        {
            SlineBook.UI.Shell.QuickCreate.OpenNew(_shell, _newRecords, entry);
        }
    }

    public ObservableCollection<MenuGroup> MenuGroups { get; } = [];

    public ObservableCollection<TabHeader> Tabs { get; } = [];

    public int TabCount => Tabs.Count;

    public ObservableCollection<NavItem> PaletteResults { get; } = [];

    [ObservableProperty]
    private DatasetSession? _session;

    [ObservableProperty]
    private string _paletteText = string.Empty;

    [ObservableProperty]
    private NavItem? _selectedPaletteItem;

    [ObservableProperty]
    private bool _isPaletteOpen;

    public string DatasetTitle => Session is null ? string.Empty : $"{Session.Alias} · {Session.CompanyName}";

    public string RegimeCode => Session?.RegimeCode ?? string.Empty;

    public string FiscalYearText => Session is null
        ? string.Empty
        : $"{UiText.FiscalYearPrefix} {Session.FiscalYear.Year.ToString(CultureInfo.InvariantCulture)}";

    public string UserName => _currentSession.User?.DisplayName ?? string.Empty;

    public string UserInitials => Initials(_currentSession.User?.DisplayName);

    public string StatusDatabase => Session is null ? string.Empty : $"{UiText.StatusDatabase}: {Session.DatabaseName}";

    public string StatusRegime => Session is null ? string.Empty : $"{UiText.StatusRegime}: {Session.RegimeCode} ({Session.RegimeVersion})";

    public string StatusUser => $"{UiText.StatusUser}: {UserName}";

    public bool HasPaletteResults => PaletteResults.Count > 0;

    public void Initialize(DatasetSession session)
    {
        Session = session;
        _allItems = _modules.Visible(_shell.Permissions, session.Sectors).Select(m => new NavItem(m)).ToList();

        NavGroups.Clear();
        PinnedItems.Clear();
        var sidebar = _allItems.Where(i => i.Module.ShowInSidebar).ToList();
        foreach (var item in sidebar.Where(i => i.Module.PinToBottom))
        {
            PinnedItems.Add(item);
        }

        foreach (var group in sidebar.Where(i => !i.Module.PinToBottom).GroupBy(i => i.Module.Group))
        {
            NavGroups.Add(new NavGroup(group.Key, group.ToList(), group.Key == SlineBook.UI.UiText.GroupExtensions));
        }

        QuickCreateItems.Clear();
        var visibleIds = _allItems.Select(i => i.Module.Id).ToHashSet();
        foreach (var entry in SlineBook.UI.Shell.QuickCreate.Entries.Where(e => visibleIds.Contains(e.ModuleId)))
        {
            QuickCreateItems.Add(entry);
        }

        MenuGroups.Clear();
        foreach (var group in _allItems.Where(i => i.Module.ShowInMenu).GroupBy(i => i.Module.MenuGroup))
        {
            MenuGroups.Add(new MenuGroup(group.Key, group.ToList()));
        }

        SyncTabs();
    }

    partial void OnSessionChanged(DatasetSession? value)
    {
        OnPropertyChanged(nameof(DatasetTitle));
        OnPropertyChanged(nameof(RegimeCode));
        OnPropertyChanged(nameof(FiscalYearText));
        OnPropertyChanged(nameof(StatusDatabase));
        OnPropertyChanged(nameof(StatusRegime));
    }

    partial void OnPaletteTextChanged(string value) => RefreshPalette();

    [RelayCommand]
    private void OpenModule(NavItem? item)
    {
        if (item is not null)
        {
            _shell.OpenModule(item.Module.Id);
        }
    }

    [RelayCommand]
    private void ActivateTab(TabHeader? tab)
    {
        if (tab is not null)
        {
            _shell.ActivateTab(tab.Key);
        }
    }

    [RelayCommand]
    private async Task CloseTabAsync(TabHeader? tab)
    {
        if (tab is { IsPinned: false })
        {
            await _shell.CloseTabAsync(tab.Key);
        }
    }

    [RelayCommand]
    private void TogglePinTab(TabHeader? tab)
    {
        if (tab is not null)
        {
            _shell.SetTabPinned(tab.Key, !tab.IsPinned);
        }
    }

    [RelayCommand]
    private async Task CloseOtherTabsAsync(TabHeader? tab)
    {
        var keepKey = tab?.Key ?? _shell.Tabs.Active?.Key;
        if (keepKey is not null)
        {
            await _shell.CloseOtherTabsAsync(keepKey);
        }
    }

    [RelayCommand]
    private async Task CloseTabsToRightAsync(TabHeader? tab)
    {
        if (tab is not null)
        {
            await _shell.CloseTabsToRightAsync(tab.Key);
        }
    }

    [RelayCommand]
    private async Task CloseAllUnpinnedTabsAsync() => await _shell.CloseAllTabsAsync(includePinned: false);

    [RelayCommand]
    private async Task CloseActiveTabAsync()
    {
        if (_shell.Tabs.Active is { IsPinned: false } active)
        {
            await _shell.CloseTabAsync(active.Key);
        }
    }

    [RelayCommand]
    private void ShowPalette()
    {
        PaletteText = string.Empty;
        RefreshPalette();
        IsPaletteOpen = true;
    }

    [RelayCommand]
    private void RunPaletteSelection()
    {
        var item = SelectedPaletteItem ?? PaletteResults.FirstOrDefault();
        IsPaletteOpen = false;
        OpenModule(item);
    }

    public void MovePaletteSelection(int delta)
    {
        if (PaletteResults.Count == 0)
        {
            return;
        }

        var index = SelectedPaletteItem is null ? -1 : PaletteResults.IndexOf(SelectedPaletteItem);
        index = Math.Clamp(index + delta, 0, PaletteResults.Count - 1);
        SelectedPaletteItem = PaletteResults[index];
    }

    private void RefreshPalette()
    {
        var found = _modules.Search(PaletteText, _shell.Permissions, max: 12, sectors: _shell.Sectors);
        PaletteResults.Clear();
        foreach (var module in found)
        {
            PaletteResults.Add(_allItems.FirstOrDefault(i => i.Module.Id == module.Id) ?? new NavItem(module));
        }

        SelectedPaletteItem = PaletteResults.FirstOrDefault();
        OnPropertyChanged(nameof(HasPaletteResults));
    }

    private void SyncTabs()
    {
        Tabs.Clear();
        foreach (var tab in _shell.Tabs.Tabs)
        {
            Tabs.Add(new TabHeader(tab.Key, tab.Title, tab.IsDirty, ReferenceEquals(tab, _shell.Tabs.Active), tab.IsPinned));
        }

        OnPropertyChanged(nameof(TabCount));

        var activeKey = _shell.Tabs.Active?.Key;
        foreach (var item in _allItems)
        {
            item.IsSelected = item.Module.Id == activeKey;
        }
    }

    public static string Initials(string? name)
    {
        var parts = (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => "?",
            1 => parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant(),
            _ => string.Concat(char.ToUpperInvariant(parts[^2][0]), char.ToUpperInvariant(parts[^1][0])),
        };
    }
}
