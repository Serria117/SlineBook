using SlineBook.Domain.Policies;

namespace SlineBook.UI.Shell;

/// <summary>
/// A navigable function of the application (brief §6.2 module registry). The sidebar, the menu and the Ctrl+K
/// search all read these definitions.
/// </summary>
/// <param name="Id">Stable identifier, also the tab key of the module's root screen.</param>
/// <param name="Title">Vietnamese title shown in the sidebar and tab.</param>
/// <param name="Icon">Icon key (see <see cref="ModuleIcons"/>).</param>
/// <param name="Group">Sidebar group heading; empty = no heading.</param>
/// <param name="RootComponent">Blazor component opened in a new tab.</param>
/// <param name="Permission">Permission required to see the module; null = everyone signed in.</param>
/// <param name="Keywords">Extra search terms for Ctrl+K (e.g. account numbers).</param>
public sealed record ModuleDefinition(
    string Id,
    string Title,
    string Icon,
    string Group,
    Type RootComponent,
    string? Permission = null,
    IReadOnlyList<string>? Keywords = null,
    IReadOnlyDictionary<string, object?>? Parameters = null)
{
    public int Order { get; init; }

    /// <summary>Menu bar entry the module belongs to (Nghiệp vụ, Báo cáo, Tiện ích…).</summary>
    public string MenuGroup { get; init; } = Group;

    /// <summary>
    /// Workspace this module is a sub-tab of; opening the module opens the workspace tab on that sub-tab. Null for
    /// top-level modules.
    /// </summary>
    public string? ParentId { get; init; }

    /// <summary>Short note shown next to the title in the sidebar (e.g. the wave that delivers a placeholder).</summary>
    public string? Badge { get; init; }

    /// <summary>The sidebar entry sits below the scrolling list (Thiết lập &amp; Đầu kỳ).</summary>
    public bool PinToBottom { get; init; }

    /// <summary>Whether the module appears in the left sidebar.</summary>
    public bool ShowInSidebar { get; init; } = true;

    /// <summary>Whether the module appears in the top menu bar.</summary>
    public bool ShowInMenu { get; init; } = true;

    /// <summary>
    /// The module is shown when the dataset has at least one of these business sectors; <c>None</c> = always
    /// (business-settings analysis 2026-12-05: Kho hidden for service-only businesses, Giá thành for trade/service).
    /// </summary>
    public BusinessSector Sectors { get; init; } = BusinessSector.None;

    public bool AppliesTo(BusinessSector datasetSectors) => Sectors == BusinessSector.None || (Sectors & datasetSectors) != 0;
}
