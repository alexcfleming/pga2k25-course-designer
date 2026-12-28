using Pga2K25.Studio.Services;

namespace Pga2K25.Studio.ViewModels;

/// <summary>One tab of a menu page: its label, and the workspace section it opens (a product's name, or a tool).</summary>
public sealed record MenuTab(string Label, string Section);

/// <summary>One entry in the workspace menu: a page of one or more tabs.</summary>
public sealed record MenuPage(string Title, string Icon, params MenuTab[] Tabs);

/// <summary>A labelled run of menu entries.</summary>
public sealed record MenuGroup(string Title, params MenuPage[] Pages);

/// <summary>
/// The workspace menu (7.0): thirteen entries in the order the work goes, every product and tool on exactly one of them.
/// Products that are chosen the same way share an entry as tabs: the books, the artwork, the cards and the estimate.
/// </summary>
public static class WorkspaceMenu
{
    static MenuPage Page(string title, string icon) => new(title, icon, new MenuTab(title, title));

    public static readonly IReadOnlyList<MenuGroup> Groups =
    [
        new("Home", Page(WorkspaceViewModel.HomeSection, "\uE80F")),
        new("Design",
            new MenuPage("Map", "\uE909", new MenuTab("Map", WorkspaceViewModel.TerrainSection)),
            Page(WorkspaceViewModel.HoleSimSection, "\uE81D"),
            Page(WorkspaceViewModel.RoutingLabSection, "\uE8B1")),
        new("Check",
            Page(WorkspaceViewModel.MeasurementsSection, "\uED5E"),
            Page(Products.DifficultyProduct, "\uE9D2"),
            Page(WorkspaceViewModel.ReadinessSection, "\uEADF"),
            Page(WorkspaceViewModel.CompareSection, "\uE8F1")),
        new("Produce",
            new MenuPage("Books", "\uE736", new MenuTab("Hole sheets", "Hole sheets"), new MenuTab("Greens book", "Greens book"),
                new MenuTab("Yardage book", "Yardage book"), new MenuTab("Course book", Products.CourseBookProduct)),
            new MenuPage("Artwork", "\uE790", new MenuTab("Scorecard maps", "Scorecard map"), new MenuTab("Hole illustrations", "Hole illustrations")),
            new MenuPage("Cards and estimate", "\uECA5", new MenuTab("Course cards", "Course cards"), new MenuTab("Course variety", Products.VarietyProduct),
                new MenuTab("Construction estimate", WorkspaceViewModel.EstimateProduct), new MenuTab("Estimate inputs", WorkspaceViewModel.EstimateInputsSection)),
            Page(WorkspaceViewModel.OverheadSection, "\uE714")),
        new("Setup", Page(WorkspaceViewModel.SettingsSection, "\uE713")),
    ];

    public static IEnumerable<MenuPage> Pages => Groups.SelectMany(g => g.Pages);

    /// <summary>The page a section is on.</summary>
    public static MenuPage PageOf(string section) => Pages.First(p => p.Tabs.Any(t => t.Section == section));

    /// <summary>
    /// A page's dot: amber when any of its products is behind the course's last save or half built, else green when any
    /// is built, else hollow. Null for a page with no products.
    /// </summary>
    public static ProductState? StateOf(MenuPage page, Func<string, ProductState?> stateOf)
    {
        var states = page.Tabs.Select(t => stateOf(t.Section)).OfType<ProductState>().ToList();
        if (states.Count == 0) return null;
        if (states.Contains(ProductState.OlderThanSave)) return ProductState.OlderThanSave;
        if (states.Contains(ProductState.Unfinished)) return ProductState.Unfinished;
        return states.Contains(ProductState.Built) ? ProductState.Built : ProductState.NotBuilt;
    }
}
