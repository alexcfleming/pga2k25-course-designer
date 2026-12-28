using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// The order and the one open card of the map's side panel. The hole's card is always there; a tool opened from the
/// Tools menu goes to the top, open, the most recent first, and leaves when it is closed. The first card still showing
/// then opens. Clicking a folded card opens it in place. Every other card is a one-line summary.
/// </summary>
public sealed class PanelStack(IReadOnlyList<string> home, Func<string, bool> available)
{
    readonly List<string> _working = [];
    /// <summary>The user picked the open card; until then it follows the first card showing (the hole, once one is selected).</summary>
    bool _chosen;
    public string? Open { get; private set; } = home.FirstOrDefault();

    /// <summary>Worked-on cards (most recent first), then the rest in home order.</summary>
    public IReadOnlyList<string> Order => _working.Concat(home.Where(k => !_working.Contains(k))).ToList();
    public bool IsWorking(string key) => _working.Contains(key);

    /// <summary>A tool card switched on: to the top, open.</summary>
    public void Work(string key)
    {
        _working.Remove(key);
        _working.Insert(0, key);
        Open = key;
        _chosen = false;
    }

    /// <summary>A tool card switched off: it leaves the top, and if it was open the first card showing opens.</summary>
    public void Stop(string key)
    {
        _working.Remove(key);
        if (Open == key) { Open = null; _chosen = false; }
        Settle();
    }

    /// <summary>A folded card clicked: it opens where it is (or folds, when it was the open one).</summary>
    public void Toggle(string key) { Open = Open == key ? null : key; _chosen = true; }

    /// <summary>Opens <paramref name="key"/> without moving it (an import started, a note being placed).</summary>
    public void Show(string key) { Open = key; _chosen = true; }

    /// <summary>When the open card has gone (no hole selected, say), the first card showing opens.</summary>
    public void Settle()
    {
        var first = Order.FirstOrDefault(available);
        if (Open is not null && available(Open) && (_chosen || Open == first)) return;
        if (Open is null && _chosen) return;   // the user folded every card
        Open = first;
    }
}

/// <summary>One card of the right-hand panel: open (its full card) or folded to a one-line summary.</summary>
public partial class PanelCardViewModel(string key, string title, string icon, Action<string> toggle, Action<string>? close = null) : ObservableObject
{
    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Icon { get; } = icon;
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private bool _isAvailable;
    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private bool _isWorking;
    [ObservableProperty] private int _row;
    public bool ShowsFull => IsAvailable && IsOpen;
    public bool ShowsFolded => IsAvailable && !IsOpen;
    partial void OnIsAvailableChanged(bool value) { OnPropertyChanged(nameof(ShowsFull)); OnPropertyChanged(nameof(ShowsFolded)); }
    partial void OnIsOpenChanged(bool value) { OnPropertyChanged(nameof(ShowsFull)); OnPropertyChanged(nameof(ShowsFolded)); }
    [RelayCommand] private void Toggle() => toggle(Key);
    /// <summary>Puts a tool away: its card leaves the panel, and a map mode it turned on goes off.</summary>
    [RelayCommand] private void Close() => close?.Invoke(Key);
}

public partial class WorkspaceViewModel
{
    public const string HoleCardKey = "hole", RoutingCardKey = "routing", PlantingCardKey = "planting", NoteCardKey = "note",
        SketchesCardKey = "sketches", NotesCardKey = "notes", SurfacesCardKey = "surfaces", MapCardKey = "map";

    PanelStack _panel = null!;
    public PanelCardViewModel HoleCard { get; private set; } = null!;
    public PanelCardViewModel RoutingCard { get; private set; } = null!;
    public PanelCardViewModel PlantingCard { get; private set; } = null!;
    public PanelCardViewModel NoteCard { get; private set; } = null!;
    public PanelCardViewModel SketchesCard { get; private set; } = null!;
    public PanelCardViewModel NotesCard { get; private set; } = null!;
    public PanelCardViewModel SurfacesCard { get; private set; } = null!;
    public PanelCardViewModel MapCard { get; private set; } = null!;
    IEnumerable<PanelCardViewModel> Cards => [HoleCard, ReviewCard, BuiltCard, TeeViewCard, RoutingCard, PlantingCard, NoteCard, SketchesCard, NotesCard, SurfacesCard, MapCard];

    /// <summary>Workspace properties that change a card's summary or whether it shows.</summary>
    static readonly HashSet<string> PanelInputs =
    [
        nameof(HasHole), nameof(HoleTitle), nameof(HoleParYards), nameof(TeeFeet), nameof(GreenFeet),
        nameof(RoutingCount), nameof(RoutingTotalPar), nameof(RoutingTotalYards), nameof(PlantingTrees), nameof(HasPlanting),
        nameof(TeeViewIntro), nameof(SelectedNote), nameof(SketchSummary), nameof(NotesSummary), nameof(SurfacesSummaryText), nameof(OptSummary),
    ];

    void InitPanel()
    {
        void Toggle(string key) { _panel.Toggle(key); SyncPanel(); }
        HoleCard = new(HoleCardKey, "Hole", "", Toggle, CloseTool);
        TeeViewCard = new(TeeViewCardKey, "View from the tee", "", Toggle, CloseTool);
        InitSketchChecks();
        ReviewCard = new(ReviewCardKey, "Check the sketches", "\uE9D5", Toggle, CloseTool);
        BuiltCard = new(BuiltCardKey, "Sketch against built", "\uE8F4", Toggle, CloseTool);
        RoutingCard = new(RoutingCardKey, "Quick routing", "", Toggle, CloseTool);
        PlantingCard = new(PlantingCardKey, "Planting", "", Toggle, CloseTool);
        NoteCard = new(NoteCardKey, "Note", "", Toggle, CloseTool);
        SketchesCard = new(SketchesCardKey, "Hole sketches", "", Toggle, CloseTool);
        NotesCard = new(NotesCardKey, "Notes", "", Toggle, CloseTool);
        SurfacesCard = new(SurfacesCardKey, "Surfaces", "", Toggle, CloseTool);
        MapCard = new(MapCardKey, "Map options", "", Toggle, CloseTool);
        _panel = new PanelStack([HoleCardKey], CardShows);
        if (RoutingTestOn) _panel.Work(RoutingCardKey);
        if (ShowPlanting) _panel.Work(PlantingCardKey);
        PropertyChanged += OnPanelInput;
        SyncPanel();
    }

    bool CardShows(string key) => key switch
    {
        HoleCardKey => HasHole,
        RoutingCardKey => RoutingTestOn,
        PlantingCardKey => ShowPlanting,
        NoteCardKey => HasSelectedNote,
        BuiltCardKey => _panel.IsWorking(key) && ShowBuiltKey,
        _ => _panel.IsWorking(key),
    };

    void OnPanelInput(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(RoutingTestOn): Work(RoutingCardKey, RoutingTestOn); return;
            case nameof(ShowPlanting): Work(PlantingCardKey, ShowPlanting); return;
            case nameof(SelectedNote): Work(NoteCardKey, HasSelectedNote); return;
            case nameof(PlacingNote): if (PlacingNote) Work(NotesCardKey, true); return;
        }
        if (e.PropertyName is { } name && PanelInputs.Contains(name)) SyncPanel();
    }

    void Work(string key, bool on)
    {
        if (on) _panel.Work(key); else _panel.Stop(key);
        SyncPanel();
    }

    /// <summary>Opens the sketches card (an import has started).</summary>
    void ShowSketchesCard() => Work(SketchesCardKey, true);

    /// <summary>A line in the Tools menu: opens that tool's card at the top of the panel, with whatever the tool turns on.</summary>
    [RelayCommand] private void OpenTool(string key)
    {
        HoleDetailsOpen = true;   // in a small window the panel is put away until it is asked for
        switch (key)
        {
            case RoutingCardKey when !RoutingTestOn: RoutingTestOn = true; break;
            case PlantingCardKey when !ShowPlanting: ShowPlanting = true; break;
            case NoteCardKey: PlacingNote = true; break;
            case TeeViewCardKey: Work(key, true); LayersChanged?.Invoke(); break;   // its marks show with it
            default: Work(key, true); break;
        }
    }

    void CloseTool(string key)
    {
        switch (key)
        {
            case RoutingCardKey: RoutingTestOn = false; break;
            case PlantingCardKey: ShowPlanting = false; break;
            case BuiltCardKey: SketchView = SketchOnly; break;
            case NoteCardKey: SelectedNote = null; break;
            default:
                if (key == NotesCardKey) PlacingNote = false;
                if (key == TeeViewCardKey) { PlacingTeeMark = null; TeeViewOpen = false; }
                Work(key, false);
                if (key is TeeViewCardKey or ReviewCardKey) LayersChanged?.Invoke();   // its marks leave the map
                break;
        }
    }

    /// <summary>In a small window the side panel opens over the map, from "Hole details" or a tool; otherwise it is always there.</summary>
    [ObservableProperty] private bool _holeDetailsOpen;
    partial void OnHoleDetailsOpenChanged(bool value) => OnPropertyChanged(nameof(ShowPanel));
    public bool ShowPanel => !IsNarrow || HoleDetailsOpen;
    [RelayCommand] private void ToggleHoleDetails() => HoleDetailsOpen = !HoleDetailsOpen;

    void SyncPanel()
    {
        _panel.Settle();
        var order = _panel.Order.ToList();
        foreach (var c in Cards)
        {
            c.IsAvailable = CardShows(c.Key);
            c.IsOpen = _panel.Open == c.Key;
            c.IsWorking = _panel.IsWorking(c.Key);
            int i = order.IndexOf(c.Key);
            c.Row = i >= 0 ? i : order.Count;   // a tool card that's off sits below the rest, hidden
        }
        HoleCard.Summary = HasHole ? $"{HoleTitle} · {HoleParYards} · tee {TeeFeet} → green {GreenFeet}" : "";
        RoutingCard.Summary = $"{RoutingCount} · par {RoutingTotalPar} · ≈ {RoutingTotalYards} yds";
        PlantingCard.Summary = HasPlanting ? PlantingTrees : "Nothing planted yet";
        NoteCard.Summary = SelectedNote is { } n ? (n.Text.Length > 60 ? n.Text[..57] + "…" : n.Text.Length > 0 ? n.Text : "New note") : "";
        SketchesCard.Summary = SketchSummary;
        ReviewCard.Summary = Review.HasQuestion ? Review.ProgressText : "Nothing left to check";
        BuiltCard.Summary = AgainstBuilt.Summary;
        TeeViewCard.Summary = HasTeeViewResult ? TeeViewResultTitle : TeeViewIntro;
        NotesCard.Summary = NotesSummary;
        SurfacesCard.Summary = SurfacesSummaryText;
        MapCard.Summary = OptSummary;
    }
}
