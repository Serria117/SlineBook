namespace SlineBook.UI.Shell;

/// <summary>SVG path data (24×24, stroke) for sidebar icons, taken from mockup 02. Used by both WPF and Blazor.</summary>
public static class ModuleIcons
{
    public const string Home = "home";

    public static IReadOnlyDictionary<string, string> Paths { get; } = new Dictionary<string, string>
    {
        ["home"] = "M3 11l9-7 9 7v9a1 1 0 0 1-1 1h-5v-6H9v6H4a1 1 0 0 1-1-1z",
        ["cash"] = "M3 7h18v10H3zM12 9.5a2.5 2.5 0 1 0 0 5 2.5 2.5 0 0 0 0-5z",
        ["bank"] = "M3 10l9-6 9 6M5 10v8M10 10v8M14 10v8M19 10v8M3 20h18",
        ["cart"] = "M3 4h2l2.5 11h11L21 7H7M9 20a1 1 0 1 0 0-2 1 1 0 0 0 0 2zM18 20a1 1 0 1 0 0-2 1 1 0 0 0 0 2z",
        ["tag"] = "M3 12V4h8l10 10-8 8zM7.5 7.5h.01",
        ["inv"] = "M6 3h12v18l-3-2-3 2-3-2-3 2zM9 8h6M9 12h6",
        ["box"] = "M3 7l9-4 9 4v10l-9 4-9-4zM3 7l9 4 9-4M12 11v10",
        ["tool"] = "M14 7a4 4 0 0 1-5 5l-5 5 3 3 5-5a4 4 0 0 1 5-5l-2-2z",
        ["asset"] = "M4 20V9l8-5 8 5v11zM9 20v-6h6v6",
        ["pay"] = "M16 11a4 4 0 1 0-8 0M4 21a8 8 0 0 1 16 0",
        ["tax"] = "M5 19L19 5M7 7h.01M17 17h.01",
        ["cost"] = "M4 20h16M7 16V9M12 16V5M17 16v-4",
        ["sum"] = "M5 4h14l-7 8 7 8H5",
        ["rep"] = "M4 4h16v16H4zM8 15v-3M12 15V9M16 15v-5",
        ["users"] = "M16 20v-1a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v1M9 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM22 20v-1a4 4 0 0 0-3-3.9M16 3.1a4 4 0 0 1 0 7.8",
        ["truck"] = "M2 5h12v11H2zM14 9h4l4 4v3h-8zM6 20a2 2 0 1 0 0-4 2 2 0 0 0 0 4zM18 20a2 2 0 1 0 0-4 2 2 0 0 0 0 4z",
        ["idcard"] = "M3 5h18v14H3zM8 11a2 2 0 1 0 0-4 2 2 0 0 0 0 4zM5 16c.5-2 1.5-3 3-3s2.5 1 3 3M14 9h5M14 13h4",
        ["folder"] = "M3 6h6l2 2h10v11H3z",
        ["list"] = "M8 6h12M8 12h12M8 18h12M4 6h.01M4 12h.01M4 18h.01",
        ["gear"] = "M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6zM19 12l2-1-1-3-2 .5-1.5-1.5.5-2-3-1-1 2h-2l-1-2-3 1 .5 2L6 7.5 4 7 3 10l2 1v2l-2 1 1 3 2-.5 1.5 1.5-.5 2 3 1 1-2h2l1 2 3-1-.5-2 1.5-1.5 2 .5 1-3-2-1z",
    };

    public static string PathOf(string icon) => Paths.TryGetValue(icon, out var path) ? path : Paths["list"];
}
