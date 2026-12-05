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
}
