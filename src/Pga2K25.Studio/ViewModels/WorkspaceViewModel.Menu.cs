using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.Studio.Services;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// The workspace's left menu (<see cref="WorkspaceMenu"/>): thirteen entries under five headings, each opening on the tab
/// it was last left on. An entry with products carries a dot for built, older than the course file's last save, or not
/// built. The menu folds to a rail of icons, by hand (remembered in the app settings) or by itself in a small window.
/// </summary>
public partial class WorkspaceViewModel
{
    /// <summary>Glyphs in Segoe Fluent Icons (Windows 11), which keeps Segoe MDL2 Assets' code points (Windows 10).</summary>
    public static class Glyph
    {
        public const string Collapse = "\uE8A0", Expand = "\uE89F";
    }

    public IReadOnlyList<NavGroupViewModel> Menu { get; private set; } = [];
    IEnumerable<NavItemViewModel> AllNav => Menu.SelectMany(g => g.Items);
    NavItemViewModel? Nav(string section) => AllNav.FirstOrDefault(n => n.Page.Tabs.Any(t => t.Section == section));

    /// <summary>The tab each entry was last left on, by the entry's title.</summary>
    readonly Dictionary<string, string> _lastTab = [];

    /// <summary>The page's name at its head, and its tabs when it has more than one.</summary>
    public string PageTitle => WorkspaceMenu.PageOf(Section).Title;
    public ObservableCollection<TabViewModel> SectionTabs { get; } = [];
    [ObservableProperty] private bool _hasSectionTabs;

    [ObservableProperty] private bool _menuCollapsed;

    /// <summary>The window is too small for the full menu and the map's side panel together.</summary>
    [ObservableProperty] private bool _isNarrow;
    public bool MenuIsRail => MenuCollapsed || IsNarrow;
    public double MenuWidth => MenuIsRail ? 60 : 232;
    public string MenuToggleGlyph => MenuCollapsed ? Glyph.Expand : Glyph.Collapse;
    public string MenuToggleText => MenuCollapsed ? "Show the menu" : "Fold the menu";

    partial void OnMenuCollapsedChanged(bool value)
    {
        RaiseMenuShape();
        if (Settings.MenuCollapsed == value) return;
        Settings.MenuCollapsed = value;
        Settings.Save();
    }

    partial void OnIsNarrowChanged(bool value)
    {
        RaiseMenuShape();
        HoleDetailsOpen = false;
        OnPropertyChanged(nameof(ShowPanel));
        OnPropertyChanged(nameof(MapSpan));
    }

    /// <summary>The home page and the map carry their own headings; a small window gives the margins to the page.</summary>
    public bool ShowsTitle => !IsHome && !IsTerrain;
    public Avalonia.Thickness PageMargin => IsNarrow ? new(12) : new(24, 18, 24, 14);
    public Avalonia.Thickness HeaderMargin => ShowsTitle || ShowNewSave || HasRenameNotice || HasBuildNotice ? new(0, 0, 0, 14) : default;

    void RaiseMenuShape()
    {
        foreach (var name in new[] { nameof(PageMargin), nameof(MenuIsRail), nameof(MenuWidth), nameof(MenuToggleGlyph), nameof(MenuToggleText) }) OnPropertyChanged(name);
    }

    [RelayCommand] private void ToggleMenu() => MenuCollapsed = !MenuCollapsed;

    void InitMenu()
    {
        Menu = WorkspaceMenu.Groups.Select(g => new NavGroupViewModel(g.Title,
            g.Pages.Select(p => new NavItemViewModel(p, () => Section = _lastTab.GetValueOrDefault(p.Title, p.Tabs[0].Section))).ToList())).ToList();
        _menuCollapsed = Settings.MenuCollapsed;
        PropertyChanged += (_, e) => { if (e.PropertyName is nameof(ShowNewSave) or nameof(HasRenameNotice) or nameof(HasBuildNotice)) OnPropertyChanged(nameof(HeaderMargin)); };
        ShowMenuSelection();
        RefreshProductSections();
    }

    void ShowMenuSelection()
    {
        var page = WorkspaceMenu.PageOf(Section);
        _lastTab[page.Title] = Section;
        foreach (var n in AllNav) n.IsSelected = n.Page == page;
        SectionTabs.Clear();
        if (page.Tabs.Length > 1)
            foreach (var t in page.Tabs) SectionTabs.Add(new TabViewModel(t.Label, t.Section == Section, () => Section = t.Section));
        HasSectionTabs = SectionTabs.Count > 0;
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(ShowsTitle));
        OnPropertyChanged(nameof(HeaderMargin));
    }

    /// <summary>Each menu entry's dot and the home page's lists; the open viewer reloads after a build, not during one.</summary>
    void RefreshProductSections(bool viewer = true)
    {
        var saved = CourseSaved;
        var states = Products.All.ToDictionary(p => p.Name, p => Products.StateOf(p, _place, saved));
        foreach (var nav in AllNav)
        {
            // The map's dot is the printed map's: the live map itself always shows the save it was read from.
            nav.State = nav.Page.Title == "Map" ? null : WorkspaceMenu.StateOf(nav.Page, s => states.TryGetValue(s, out var state) ? state : null);
            nav.Detail = nav.State is null ? nav.Detail : string.Join(", ", nav.Page.Tabs.Where(t => states.ContainsKey(t.Section))
                .Select(t => $"{(nav.Page.Tabs.Length > 1 ? t.Label + " " : "")}{Words(states[t.Section])}"));
        }
        RefreshHome(states);
        if (viewer && ProductViewer is { } v)
            ProductViewer = NewViewer(v.Product);
    }

    /// <summary>A product's state in words, for tips and tiles.</summary>
    public static string Words(ProductState state) => state switch
    {
        ProductState.Built => "up to date",
        ProductState.OlderThanSave => "older than the last save",
        ProductState.Unfinished => "not finished",
        _ => "not built",
    };

    /// <summary>When the course file was last saved, or the distant past when it has gone.</summary>
    DateTime CourseSaved => File.Exists(Entry.Path) ? File.GetLastWriteTime(Entry.Path) : DateTime.MinValue;

    /// <summary>Publish readiness's open checks as a badge on its menu item, once its checks have run.</summary>
    void WatchReadiness(ReadinessViewModel readiness)
    {
        void Update()
        {
            if (Nav(ReadinessSection) is { } nav)
            {
                nav.Badge = readiness.OpenChecks > 0 ? readiness.OpenChecks.ToString() : "";
                nav.Detail = readiness.OpenChecks > 0 ? $"{readiness.OpenChecks} to fix or mark deliberate" : "";
            }
            RefreshNextSteps();
        }
        readiness.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ReadinessViewModel.OpenChecks) or nameof(ReadinessViewModel.HasReport) or nameof(ReadinessViewModel.Busy)) Update();
            // Typed there, so the box on Course setup follows: a later edit here must not put the old names back.
            if (e.PropertyName is nameof(ReadinessViewModel.TeeNames) && readiness.TeeNames != TeeNamesText) TeeNamesText = readiness.TeeNames;
        };
        Update();
    }
}

/// <summary>A heading in the workspace menu and the entries under it.</summary>
public sealed class NavGroupViewModel(string title, IReadOnlyList<NavItemViewModel> items)
{
    public string Title { get; } = title;
    public IReadOnlyList<NavItemViewModel> Items { get; } = items;
    /// <summary>A rule above the group in the rail, where there is no room for the heading.</summary>
    public bool HasRule => Title != "Home";
}

public partial class NavItemViewModel(MenuPage page, Action select) : ObservableObject
{
    public MenuPage Page { get; } = page;
    public string Label => Page.Title;
    public string Icon => Page.Icon;
    [ObservableProperty] private bool _isSelected;
    /// <summary>A quiet count on the right (measurements); for products, what is built, in the tooltip.</summary>
    [ObservableProperty] private string _detail = "";
    /// <summary>A highlighted count on the right (readiness checks open); empty for none.</summary>
    [ObservableProperty] private string _badge = "";
    /// <summary>Entries with products only: built, older than the last save, or not built (null for the rest).</summary>
    [ObservableProperty] private ProductState? _state;

    public bool HasBadge => Badge.Length > 0;
    public bool HasState => State is not null;
    public bool ShowsDetail => State is null && Badge.Length == 0 && Detail.Length > 0;
    public IBrush StateFill => StateLook.Fill(State);
    public IBrush StateEdge => StateLook.Edge(State);
    public bool NeedsAttention => HasBadge || State is ProductState.OlderThanSave or ProductState.Unfinished;
    public string Tip => Detail.Length == 0 ? Label : State is null && !HasBadge ? $"{Label} ({Detail})" : $"{Label}: {Detail}";

    partial void OnDetailChanged(string value) { OnPropertyChanged(nameof(ShowsDetail)); OnPropertyChanged(nameof(Tip)); }
    partial void OnBadgeChanged(string value) { OnPropertyChanged(nameof(HasBadge)); OnPropertyChanged(nameof(ShowsDetail)); OnPropertyChanged(nameof(Tip)); OnPropertyChanged(nameof(NeedsAttention)); }
    partial void OnStateChanged(ProductState? value)
    {
        foreach (var name in new[] { nameof(HasState), nameof(ShowsDetail), nameof(StateFill), nameof(StateEdge), nameof(Tip), nameof(NeedsAttention) }) OnPropertyChanged(name);
    }
    [RelayCommand] private void Select() => select();
}

/// <summary>The dot for a product's state: green built, amber behind the last save or half built, hollow not built.</summary>
public static class StateLook
{
    static readonly IBrush Built = Brush.Parse("#2D6A42"), Stale = Brush.Parse("#D9A033"), NotBuilt = Brush.Parse("#56605A");
    public static IBrush Fill(ProductState? s) => s switch { ProductState.Built => Built, ProductState.OlderThanSave or ProductState.Unfinished => Stale, _ => Brushes.Transparent };
    public static IBrush Edge(ProductState? s) => s == ProductState.NotBuilt ? NotBuilt : Brushes.Transparent;
}
