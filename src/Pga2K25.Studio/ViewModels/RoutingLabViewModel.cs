using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.Maps;
using Pga2K25.Routing;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// Routing Lab (4.6): the course's holes as a pool, played in other orders. Routings are saved by Studio in its own
/// folder; the course file is never written. Every edit recomputes the scorecard, walks, turn, clubhouse distances and
/// same-par runs, and (5.0) the exposure checks: low sun, wind, crossings and crowded corridors, each with a map layer.
/// The course order is fixed: editing it starts a new routing from it.
/// </summary>
public partial class RoutingLabViewModel : ObservableObject
{
    static readonly IBrush Gold = Brush.Parse("#D9A033"), GreenChip = Brush.Parse("#2D6A42"), GreyChip = Brush.Parse("#56605A"), Warn = Brush.Parse("#A32D2D");

    readonly string _coursePath, _outputDir, _credit;
    CourseModel? _course;
    CourseLayers? _layers;
    HolePool? _pool;
    RoutingFile _file = new();

    // ───────── Undo (6.1.0) ─────────

    /// <summary>How many changes Undo can step back through.</summary>
    public const int UndoDepth = 50;
    readonly List<(List<CourseRouting> Routings, int Selected, string What)> _undo = [];
    [ObservableProperty] private bool _canUndo;
    [ObservableProperty] private string _undoTip = "Nothing to undo";

    /// <summary>Everything a change can touch, as text: two equal signatures are the same routings.</summary>
    static string Signature(IEnumerable<CourseRouting> routings) => string.Join("|", routings.Select(r =>
        $"{r.Name}/{r.Tag}/{string.Join(',', r.Order)}/{string.Join(',', r.OutOfPlay.Select(o => $"{o.Id}{o.Kind}"))}/{r.TwoTeeStart}/{r.Notes}"));

    /// <summary>
    /// Runs a change to the routings and keeps what they were before it, for Undo. A change that leaves them as they
    /// were (a drop back where it started, a rename to the same name) keeps nothing.
    /// </summary>
    void Remembered(string what, Action edit)
    {
        var before = (_file.Routings.ToList(), _selected, what);
        string sig = Signature(_file.Routings);
        edit();
        if (Signature(_file.Routings) == sig) return;
        _undo.Add(before);
        if (_undo.Count > UndoDepth) _undo.RemoveAt(0);
        UndoChanged();
    }

    void UndoChanged()
    {
        CanUndo = _undo.Count > 0;
        UndoTip = CanUndo ? $"Undo {_undo[^1].What} (Ctrl+Z)" : "Nothing to undo";
    }

    /// <summary>Puts the routings back as they were before the last change, selects what was selected then, and saves.</summary>
    [RelayCommand] private void Undo()
    {
        if (_undo.Count == 0 || _pool is null) return;
        var (routings, selected, what) = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        Guarded("undoing", () =>
        {
            _preview = null;
            _file.Routings.Clear();
            _file.Routings.AddRange(routings);
            _selected = Math.Clamp(selected, 0, _file.Routings.Count - 1);
            _compare = Math.Clamp(_compare, 0, _file.Routings.Count - 1);
            Save(); Refresh();
            Show($"Undone: {what} · saved {DateTime.Now:HH:mm}");
        });
        UndoChanged();
    }
    IReadOnlyList<string> _teeNames = [];
    ExposureInputs _exposure = ExposureInputs.None;
    RoutingReport? _shown;
    int _selected, _compare, _teeSet;
    CourseRouting? _preview;

    /// <summary>Where routings are saved: Studio's own folder, or another for tests (<paramref name="routingsFolder"/>).</summary>
    readonly string? _routingsFolder;

    public RoutingLabViewModel(string coursePath, string courseName, string outputDir, string credit, string? routingsFolder = null)
    {
        _coursePath = coursePath; _outputDir = outputDir; _credit = credit; _routingsFolder = routingsFolder;
        CourseName = courseName;
        Load();
    }

    public string CourseName { get; }
    [ObservableProperty] private string _fileText = "";
    [ObservableProperty] private string _staleText = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private IBrush _statusInk = Brushes.Black;
    [ObservableProperty] private Bitmap? _map;
    [ObservableProperty] private string _mapTitle = "";
    [ObservableProperty] private string _routingNameText = "";
    [ObservableProperty] private string _routingTagText = "";
    [ObservableProperty] private bool _canEditName;
    [ObservableProperty] private string _compareName = "";
    [ObservableProperty] private string _runsText = "";
    [ObservableProperty] private bool _suggestOpen;
    [ObservableProperty] private bool _previewing;
    [ObservableProperty] private string _exposureNote = "";
    [ObservableProperty] private bool _twoTeeStart;
    [ObservableProperty] private bool _showSun = true;
    [ObservableProperty] private bool _showWind;
    [ObservableProperty] private bool _showCrossings = true;
    [ObservableProperty] private bool _showBuffers = true;
    string? _highlight;

    public ObservableCollection<RoutingCardViewModel> Routings { get; } = [];
    public ObservableCollection<TabViewModel> RoutingPills { get; } = [];
    public ObservableCollection<TabViewModel> TeePills { get; } = [];
    public ObservableCollection<string> CompareNames { get; } = [];
    /// <summary>There is another routing to put beside the one shown.</summary>
    [ObservableProperty] private bool _canCompare;
    /// <summary>The map's key: the marks that can be on it now, drawn as the map draws them.</summary>
    public ObservableCollection<MapKeyViewModel> MapKey { get; } = [];
    public ObservableCollection<PoolRowViewModel> Pool { get; } = [];
    /// <summary>The pool's holes not played in the selected routing, listed under the sequence to drag in.</summary>
    public ObservableCollection<PoolRowViewModel> OutOfPlayHoles { get; } = [];
    [ObservableProperty] private bool _hasOutOfPlay;

    /// <summary>The map PNG's size in pixels; <see cref="Badges"/> are in these pixels.</summary>
    public const int MapWidth = 1300, MapHeight = 900;
    /// <summary>Where each hole's badge is on the map, for dragging on it.</summary>
    public IReadOnlyList<RoutingMap.BadgeSpot> Badges { get; private set; } = [];
    public ObservableCollection<CheckRowViewModel> Checks { get; } = [];
    public ObservableCollection<SequenceCardViewModel> Sequence { get; } = [];
    public ObservableCollection<SuggestionRowViewModel> Suggestions { get; } = [];
    public ObservableCollection<ExposureIssueViewModel> Issues { get; } = [];

    CourseRouting Current => _preview ?? _file.Routings[Math.Clamp(_selected, 0, _file.Routings.Count - 1)];

    void Load()
    {
        try
        {
            _course = CourseFile.Load(_coursePath).ReadModel(_outputDir);
            _layers = CourseLayers.From(_course);
            _pool = HolePool.From(_course);
            _teeNames = TeeSets.Labels(_course, CourseHolesFile.Load(_outputDir).Tees);
            _exposure = ExposureInputs.For(_course, _outputDir);
            _file = RoutingStore.Load(CourseName, _coursePath, _pool, out bool stale, _routingsFolder);
            _undo.Clear(); UndoChanged();
            StaleText = stale ? "The course file has changed since these routings were saved. Every figure is from the file as it is now; a routing naming a hole that's gone is marked invalid." : "";
            _teeSet = Math.Max(0, _pool.TeeSets - 1);
            FileText = $"{Path.GetFileName(_coursePath)} · {_pool.Holes.Count} holes in the file · read only · routings saved in {Path.GetDirectoryName(RoutingStore.PathFor(CourseName, _routingsFolder))}";
            BuildTeePills();
            Refresh();
        }
        catch (Exception ex) { Show($"Could not read the course: {ex.Message}", true); }
    }

    /// <summary>Each pool hole's tee-shot tag (D6): the Power golfer's calm types from the hole's back tee, read fresh so a sheet built meanwhile shows.</summary>
    public Func<int, HoleTypeTag?> TeeTypes { get; private set; } = _ => null;

    Func<int, HoleTypeTag?> ReadTeeTypes()
    {
        var types = StrategyTypes.ForCourse(_outputDir, _coursePath);
        if (types.Count == 0 || _pool is null) return _ => null;
        var tags = new Dictionary<int, HoleTypeTag>();
        foreach (var h in _pool.Holes)
            if (types.For(h.Id, "power", Math.Max(0, h.Tees.Count - 1)) is { } t)
                tags[h.Id] = ToTag(t);
        return id => tags.GetValueOrDefault(id);
    }

    /// <summary>A hole's simulator types as the Routing Lab's tag: the card's letters and the type names every pin has.</summary>
    public static HoleTypeTag ToTag(HoleShotTypes t) => new(HoleShotTypes.Letters(t), t.SharedNames);

    void Show(string text, bool warn = false) { Status = text; StatusInk = warn ? Warn : Brush.Parse("#1F4D30"); }

    string TeeName(int set) => set < _teeNames.Count ? _teeNames[set] : $"Tee {set + 1}";

    void BuildTeePills()
    {
        TeePills.Clear();
        for (int s = _pool!.TeeSets - 1; s >= 0; s--) { int set = s; TeePills.Add(new TabViewModel(TeeName(s), s == _teeSet, () => { _teeSet = set; BuildTeePills(); Refresh(); })); }
    }

    /// <summary>
    /// Recomputes everything from the current routing. An error here is shown on the page and written to the crash
    /// log rather than taken to the top: a preview that fails is dropped, and the saved routings are left as they are.
    /// </summary>
    void Refresh()
    {
        try { RefreshCore(); }
        catch (Exception ex)
        {
            Program.LogCrash(ex);
            bool wasPreview = _preview is not null;
            _preview = null;
            Show($"Routing Lab hit an error{(wasPreview ? " previewing that suggestion" : "")}: {ex.Message} (details in the crash log).", true);
            if (wasPreview) { try { RefreshCore(); } catch (Exception again) { Program.LogCrash(again); } }
        }
    }

    void RefreshCore()
    {
        if (_course is null || _pool is null || _layers is null) return;
        _selected = Math.Clamp(_selected, 0, _file.Routings.Count - 1);
        // A routing is never compared with itself: another stands in while the one picked is the one open.
        _compare = Math.Clamp(_compare, 0, _file.Routings.Count - 1);
        if (_preview is null && _compare == _selected && _file.Routings.Count > 1) _compare = _selected == 0 ? 1 : 0;
        CanCompare = _preview is not null || _file.Routings.Count > 1;
        var cur = Current;
        TeeTypes = ReadTeeTypes();
        var report = RoutingMetrics.Report(_course, _pool, cur, _teeSet, _exposure, TeeTypes);
        var other = RoutingMetrics.Report(_course, _pool, _file.Routings[_compare], _teeSet, _exposure, TeeTypes);

        Routings.Clear();
        RoutingPills.Clear();
        for (int i = 0; i < _file.Routings.Count; i++)
        {
            int idx = i; var r = _file.Routings[i];
            var rep = RoutingMetrics.Report(_course, _pool, r, _teeSet);
            Routings.Add(new RoutingCardViewModel(r, rep, r.IsCourseOrder ? null : r.Problem(_pool), i == _selected && _preview is null, () => Select(idx)));
            RoutingPills.Add(new TabViewModel(r.Name, i == _selected && _preview is null, () => Select(idx)));
        }
        CompareNames.Clear();
        for (int i = 0; i < _file.Routings.Count; i++)
            if (_preview is not null || i != _selected) CompareNames.Add(_file.Routings[i].Name);
        _compareName = _file.Routings[_compare].Name; OnPropertyChanged(nameof(CompareName));

        _routingNameText = cur.Name; _routingTagText = cur.Tag;
        OnPropertyChanged(nameof(RoutingNameText)); OnPropertyChanged(nameof(RoutingTagText));
        CanEditName = _preview is null && !cur.IsCourseOrder;
        _twoTeeStart = cur.TwoTeeStart; OnPropertyChanged(nameof(TwoTeeStart));

        Pool.Clear();
        var slotOf = cur.Order.Select((id, i) => (id, i)).ToDictionary(t => t.id, t => t.i + 1);
        foreach (var h in _pool.Holes)
        {
            var oop = cur.OutOfPlay.FirstOrDefault(o => o.Id == h.Id);
            string chip = slotOf.TryGetValue(h.Id, out var slot) ? $"Plays {slot}" : oop?.Kind == "rested" ? "Rested" : "Spare";
            var ink = slotOf.TryGetValue(h.Id, out var sl) ? sl == h.Id ? GreenChip : Gold : GreyChip;
            Pool.Add(new PoolRowViewModel(h, h.YardsAt(_teeSet), chip, ink, !slotOf.ContainsKey(h.Id), TeeTypes(h.Id)?.Letters ?? "—"));
        }
        OutOfPlayHoles.Clear();
        foreach (var row in Pool.Where(r => r.OutOfPlay)) OutOfPlayHoles.Add(row);
        HasOutOfPlay = OutOfPlayHoles.Count > 0;

        Checks.Clear();
        Issues.Clear();
        // With nothing to compare with, the second column stays empty.
        void Check(string label, string mineText, string theirsText, bool head) => Checks.Add(new CheckRowViewModel(label, mineText, CanCompare ? theirsText : "", head));
        var mine = RoutingCardExport.Checks(report).ToList();
        var theirs = RoutingCardExport.Checks(other).ToList();
        Check("", cur.Name, _file.Routings[_compare].Name, true);
        Check($"Yards from {TeeName(_teeSet)}", report.YardsTotal[_teeSet].ToString("N0", CultureInfo.InvariantCulture), other.YardsTotal[_teeSet].ToString("N0", CultureInfo.InvariantCulture), false);
        for (int i = 0; i < mine.Count - 1; i++) Check(mine[i].Label, mine[i].Value, theirs[i].Value, false);
        if (report.Exposure is { } me && other.Exposure is { } them)
        {
            Check("Exposure", "", "", true);
            var a = RoutingExposure.Rows(me).ToList(); var b = RoutingExposure.Rows(them).ToList();
            for (int i = 0; i < a.Count; i++) Check(a[i].Label, a[i].Value, i < b.Count ? b[i].Value : "", false);
            ExposureNote = RoutingExposure.SunNote(me) + " Corridors and crossings use the lines of play, tee to green; walks run green to the next back tee.";
            BuildIssues(me);
        }
        RunsText = report.Runs.Count == 0 ? "No same-par runs of three or more."
            : "Same-par runs to review: " + string.Join("; ", report.Runs.Select(x => $"slots {x.FromSlot}–{x.ToSlot}, {x.Count} par {x.Par}s, {x.SpreadYards} yd spread"))
              + ". Whether they play differently is a design call; the lab only flags them.";

        Sequence.Clear();
        foreach (var s in report.Slots)
            Sequence.Add(new SequenceCardViewModel(s, s.Hole.YardsAt(_teeSet), RoutingMap.ParColour(s.Hole.Par), s.Slot == 9 && report.Slots.Count > 9, this)
                { TeeShot = "Tee shot " + RoutingCardExport.TypeLetters(report, s.Hole.Id) });

        MapTitle = $"{cur.Name}{(_preview is not null ? " (preview, not saved)" : "")} · par {report.Par} · {report.YardsTotal[_teeSet]:N0} yds from {TeeName(_teeSet)} · clubhouse: {report.Clubhouse.Label}";
        _shown = report;
        RenderMap();
        Previewing = _preview is not null;
    }

    void Select(int index) { _preview = null; _selected = index; _highlight = null; Refresh(); }

    /// <summary>Redraws the map alone, with the exposure layers ticked and the picked issue made bigger.</summary>
    void RenderMap()
    {
        if (_shown is null || _pool is null || _layers is null) return;
        var show = new ExposureLayers(ShowSun, ShowWind, ShowCrossings, ShowBuffers, _highlight);
        Map = new Bitmap(new MemoryStream(RoutingMap.RenderPng(_layers, _pool, _shown, MapWidth, MapHeight, show)));
        Badges = RoutingMap.Badges(_layers, _pool, _shown, MapWidth, MapHeight);
        MapKey.Clear();
        foreach (var (mark, text) in RoutingMapKey.For(show, HasOutOfPlay)) MapKey.Add(new MapKeyViewModel(mark, text));
    }

    partial void OnShowSunChanged(bool value) => RenderMap();
    partial void OnShowWindChanged(bool value) => RenderMap();
    partial void OnShowCrossingsChanged(bool value) => RenderMap();
    partial void OnShowBuffersChanged(bool value) => RenderMap();

    /// <summary>One row per flagged item; clicking one picks it out on the map (and turns its layer on).</summary>
    void BuildIssues(ExposureReport e)
    {
        Issues.Clear();
        void Add(string key, IBrush ink, string text, Action layerOn) => Issues.Add(new ExposureIssueViewModel(text, ink, key == _highlight, () =>
        {
            _highlight = _highlight == key ? null : key;
            layerOn();
            foreach (var i in Issues) i.Picked = i.Key == _highlight;
            RenderMap();
        }) { Key = key });
        var sunInk = PoolRowViewModel.ToBrush(RoutingMap.Sun); var red = PoolRowViewModel.ToBrush(RoutingMap.Red); var amber = PoolRowViewModel.ToBrush(RoutingMap.Amber);
        foreach (var h in e.MorningSun) Add(ExposureLayers.SunKey(h.Slot), sunInk, $"Slot {h.Slot} (club {h.HoleId}) tees off at {h.Bearing}°, into the morning sun", () => ShowSun = true);
        foreach (var h in e.EveningSun) Add(ExposureLayers.SunKey(h.Slot), sunInk, $"Slot {h.Slot} (club {h.HoleId}) tees off at {h.Bearing}°, into the evening sun", () => ShowSun = true);
        foreach (var h in e.GameSunHits) Add(ExposureLayers.SunKey(h.Slot), sunInk, $"Slot {h.Slot} (club {h.HoleId}) tees off at {h.Bearing}°, into the course file's low sun", () => ShowSun = true);
        foreach (var c in e.Crossings) Add(ExposureLayers.Key(c), red, $"Slot {c.SlotA}'s line of play crosses slot {c.SlotB}'s", () => ShowCrossings = true);
        foreach (var c in e.WalkCrossings) Add(ExposureLayers.Key(c), amber, $"The walk after slot {c.AfterSlot} crosses slot {c.Slot}'s line of play", () => ShowCrossings = true);
        foreach (var b in e.Buffers) Add(ExposureLayers.Key(b), b.Overlap ? red : amber, $"Slots {b.SlotA} and {b.SlotB}: corridors ≈{b.Yards} yds apart ({(b.Overlap ? "overlap" : "tight")})", () => ShowBuffers = true);
    }

    /// <summary>A two-tee start adds slots 10–12 to the morning sun check and 7–9 to the evening one. The course order can't change, so ticking it there starts a new routing.</summary>
    partial void OnTwoTeeStartChanged(bool value)
    {
        if (_pool is null || _preview is not null) return;
        var r = _file.Routings[Math.Clamp(_selected, 0, _file.Routings.Count - 1)];
        if (r.TwoTeeStart == value) return;
        Guarded("changing the start", () => Remembered("the two-tee start", () => Replace(Editable() with { TwoTeeStart = value })));
    }

    partial void OnCompareNameChanged(string value)
    {
        int i = _file.Routings.FindIndex(r => r.Name == value);
        if (i >= 0 && i != _compare) { _compare = i; Refresh(); }
    }

    /// <summary>Saves when every routing is valid; otherwise says what's wrong and keeps the edit unsaved.</summary>
    void Save()
    {
        try { RoutingStore.Save(_file, _coursePath, _pool!, _routingsFolder); Show($"Saved · {DateTime.Now:HH:mm}"); }
        catch (Exception ex) { Show(ex.Message, true); }
    }

    /// <summary>The routing to edit: the selected one, or a new copy when it's the fixed course order.</summary>
    CourseRouting Editable()
    {
        _preview = null;
        var cur = _file.Routings[_selected];
        if (!cur.IsCourseOrder) return cur;
        var copy = cur with { Name = NextName("Routing"), Tag = "", OutOfPlay = [.. cur.OutOfPlay] };
        _file.Routings.Add(copy);
        _selected = _file.Routings.Count - 1;
        return copy;
    }

    void Replace(CourseRouting r) { _file.Routings[_selected] = r.WithOutOfPlay(_pool!); Save(); Refresh(); }

    string NextName(string stem) { int n = 1; while (_file.Routings.Any(r => r.Name == $"{stem} {n}")) n++; return $"{stem} {n}"; }

    /// <summary>Moves the hole in slot <paramref name="from"/> to slot <paramref name="to"/> (1-based); the others shift.</summary>
    public void MoveSlot(int from, int to) => Guarded("moving that hole", () => Remembered($"moving slot {from} to {to}", () => MoveSlotCore(from, to)));

    /// <summary>Puts pool hole <paramref name="id"/> into slot <paramref name="slot"/>; the hole there goes out of play.</summary>
    public void SwapIn(int id, int slot) => Guarded("swapping that hole in", () => Remembered($"playing club {id} in slot {slot}", () => SwapInCore(id, slot)));

    /// <summary>The holes in slots <paramref name="a"/> and <paramref name="b"/> change places (a drop of one map badge on another).</summary>
    public void SwapSlots(int a, int b) => Guarded("swapping those holes", () => Remembered($"swapping slots {a} and {b}", () =>
    {
        if (a == b || a < 1 || b < 1) return;
        var r = Editable();
        var order = r.Order.ToList();
        if (a > order.Count || b > order.Count) return;
        (order[a - 1], order[b - 1]) = (order[b - 1], order[a - 1]);
        Replace(r with { Order = order });
    }));

    /// <summary>
    /// The slot a hole dragged from <paramref name="from"/> lands in when dropped on the line above row
    /// <paramref name="before"/> (1-based; one past the last row for the end). The holes in between shift up or down one.
    /// </summary>
    public static int DropSlot(int from, int before) => before > from ? before - 1 : before;

    /// <summary>Runs an edit; an error is shown on the page and written to the crash log instead of closing Studio.</summary>
    void Guarded(string what, Action edit)
    {
        try { edit(); }
        catch (Exception ex) { Program.LogCrash(ex); Show($"Routing Lab hit an error {what}: {ex.Message} (details in the crash log).", true); }
    }

    void MoveSlotCore(int from, int to)
    {
        if (from == to || from < 1 || to < 1) return;
        var r = Editable();
        var order = r.Order.ToList();
        if (from > order.Count || to > order.Count) return;
        int id = order[from - 1]; order.RemoveAt(from - 1); order.Insert(to - 1, id);
        Replace(r with { Order = order });
    }

    void SwapInCore(int id, int slot)
    {
        var r = Editable();
        var order = r.Order.ToList();
        if (slot < 1 || slot > order.Count) return;
        int at = order.IndexOf(id);
        if (at >= 0) { (order[at], order[slot - 1]) = (order[slot - 1], order[at]); }   // already playing: swap the two slots
        else order[slot - 1] = id;
        Replace(r with { Order = order });
    }

    [RelayCommand] private void Duplicate()
    {
        Remembered("duplicating the routing", () =>
        {
            _preview = null;
            var cur = _file.Routings[_selected];
            _file.Routings.Add(cur with { Name = NextName(cur.IsCourseOrder ? "Routing" : cur.Name + " copy"), OutOfPlay = [.. cur.OutOfPlay] });
            _selected = _file.Routings.Count - 1;
            Save(); Refresh();
        });
    }

    [RelayCommand] private void NewRouting()
    {
        Remembered("the new routing", () =>
        {
            _preview = null;
            _file.Routings.Add(CourseRouting.CourseOrder(_pool!) with { Name = NextName("Routing"), Tag = "" });
            _selected = _file.Routings.Count - 1;
            Save(); Refresh();
        });
    }

    [RelayCommand] private void DeleteRouting()
    {
        Remembered("deleting the routing", () =>
        {
            if (_preview is not null || _file.Routings[_selected].IsCourseOrder) return;
            _file.Routings.RemoveAt(_selected);
            _selected = Math.Max(0, _selected - 1); _compare = 0;
            Save(); Refresh();
        });
    }

    [RelayCommand] private void Rename()
    {
        Remembered("the rename", () =>
        {
            if (!CanEditName) return;
            string name = RoutingNameText.Trim();
            if (name.Length == 0 || name == CourseRouting.CourseOrderName || _file.Routings.Where((_, i) => i != _selected).Any(r => r.Name == name))
            { Show("Choose a name no other routing has.", true); return; }
            _file.Routings[_selected] = _file.Routings[_selected] with { Name = name, Tag = RoutingTagText.Trim() };
            Save(); Refresh();
        });
    }

    [RelayCommand] private void ExportCard()
    {
        if (_course is null || _pool is null || _layers is null) return;
        var report = RoutingMetrics.Report(_course, _pool, Current, _teeSet, _exposure);
        string safe = string.Concat(Current.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        string path = Path.Combine(_outputDir, $"{CourseName} - Routing Card ({safe}).pdf");
        try
        {
            RoutingCardExport.WritePdf(path, CourseName, _layers, _pool, report, _teeNames, _credit);
            Show($"Wrote {path}");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) { Show($"Could not write the routing card: {ex.Message}", true); }
    }

    // ───────── suggester (only when asked) ─────────
    [ObservableProperty] private string _sMustPlay = "";
    [ObservableProperty] private string _sMustRest = "";
    [ObservableProperty] private string _sParOut = "";
    [ObservableProperty] private string _sParIn = "";
    [ObservableProperty] private string _sFirst = "";
    [ObservableProperty] private string _sLast = "";
    [ObservableProperty] private string _sTurnWithin = "";
    [ObservableProperty] private string _sMaxWalk = "";
    [ObservableProperty] private string _sMaxRun = "2";
    [ObservableProperty] private string _sResults = "5";
    [ObservableProperty] private string _sSaveName = "";
    [ObservableProperty] private string _suggestStatus = "";

    [RelayCommand] private void OpenSuggest()
    {
        SuggestOpen = !SuggestOpen;
        if (SuggestOpen && SParOut.Length == 0 && _course is not null && _pool is not null)
        {
            var rep = RoutingMetrics.Report(_course, _pool, Current, _teeSet);
            SParOut = rep.ParOut.ToString(); SParIn = rep.ParIn.ToString();
        }
    }

    static HashSet<int> Ids(string text) => text.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries).Select(t => int.TryParse(t, out var v) ? v : -1).Where(v => v > 0).ToHashSet();
    static int? Num(string text) => int.TryParse(text.Trim(), out var v) ? v : null;

    [ObservableProperty] private bool _searching;

    /// <summary>
    /// Runs the suggester in the background, one search at a time. Any error comes back as a message on the page and
    /// in the crash log; it never escapes the task.
    /// </summary>
    [RelayCommand] private void RunSuggest()
    {
        if (_course is null || _pool is null || Searching) return;
        var o = new SuggestOptions
        {
            MustPlay = Ids(SMustPlay), MustRest = Ids(SMustRest), ParOut = Num(SParOut), ParIn = Num(SParIn),
            FirstHole = Num(SFirst), LastHole = Num(SLast), TurnWithinYards = Num(STurnWithin), MaxWalkYards = Num(SMaxWalk),
            MaxParRun = Num(SMaxRun), Results = Math.Clamp(Num(SResults) ?? 5, 1, 20),
            Latitude = _exposure.Latitude ?? RoutingExposure.DefaultLatitude,
        };
        var course = _course; var pool = _pool;
        SuggestStatus = "Searching…"; Suggestions.Clear(); Searching = true;
        Task.Run(() =>
        {
            try
            {
                var results = SequenceSuggester.Suggest(course, pool, o);
                Dispatcher.UIThread.Post(() =>
                {
                    try
                    {
                        Suggestions.Clear();
                        foreach (var s in results) Suggestions.Add(new SuggestionRowViewModel(s, this));
                        SuggestStatus = results.Count == 0 ? "No order meets those constraints. Loosen one (a longer walk, a longer run, no turn distance) and try again." : "";
                    }
                    catch (Exception ex) { Program.LogCrash(ex); SuggestStatus = $"Couldn't show the suggestions: {ex.Message} (details in the crash log)."; }
                    finally { Searching = false; }
                });
            }
            catch (Exception ex)
            {
                Program.LogCrash(ex);
                Dispatcher.UIThread.Post(() => { Searching = false; SuggestStatus = $"The search failed: {ex.Message} (details in the crash log)."; });
            }
        });
    }

    public void Preview(Suggestion s) => Guarded("previewing that suggestion", () => PreviewCore(s));

    public void SaveSuggestion(Suggestion s) => Guarded("saving that suggestion", () => Remembered("saving the suggestion", () => SaveSuggestionCore(s)));

    void PreviewCore(Suggestion s)
    {
        _preview = new CourseRouting { Name = "Suggestion", Tag = "Preview", Order = [.. s.Order] }.WithOutOfPlay(_pool!);
        Refresh();
    }

    void SaveSuggestionCore(Suggestion s)
    {
        string name = SSaveName.Trim().Length > 0 ? SSaveName.Trim() : NextName("Suggested");
        if (_file.Routings.Any(r => r.Name == name)) { SuggestStatus = $"A routing called \"{name}\" exists already."; return; }
        _preview = null;
        _file.Routings.Add(new CourseRouting { Name = name, Tag = "Suggested", Order = [.. s.Order] }.WithOutOfPlay(_pool!));
        _selected = _file.Routings.Count - 1;
        SSaveName = "";
        Save(); Refresh();
    }

    [RelayCommand] private void EndPreview() { _preview = null; Refresh(); }
}

public sealed class RoutingCardViewModel(CourseRouting r, RoutingReport rep, string? problem, bool selected, Action select)
{
    public string Name { get; } = r.Name;
    public string Tag { get; } = r.Tag;
    public string Line { get; } = $"Par {rep.Par} · {rep.YardsTotal.LastOrDefault():N0} yds · walks ≈{rep.TotalWalk:N0}";
    public string OutOfPlay { get; } = r.OutOfPlay.Count == 0 ? "All holes play" : "Out of play: " + string.Join(", ", r.OutOfPlay.Select(o => $"{RoutingMap.Ordinal(o.Id)} ({o.Kind})"));
    public string Problem { get; } = problem ?? "";
    public bool HasProblem => Problem.Length > 0;
    public IBrush Border { get; } = selected ? Brush.Parse("#18211C") : Brush.Parse("#DDE1DA");
    public Thickness BorderWidth { get; } = new(selected ? 2 : 1);
    public IRelayCommand SelectCommand { get; } = new RelayCommand(select);
}

public sealed class PoolRowViewModel(PoolHole h, int yards, string chip, IBrush chipInk, bool outOfPlay, string teeShot = "—")
{
    public int Id { get; } = h.Id;
    public string Club { get; } = h.Id.ToString();
    /// <summary>Its name for screen readers and UI Automation.</summary>
    public string Name { get; } = $"Out of play hole {h.Id}";
    public IBrush ParBar { get; } = ToBrush(RoutingMap.ParColour(h.Par));
    public string Line { get; } = $"Par {h.Par} · {yards} yds · tee shot {teeShot}";
    public string Chip { get; } = chip;
    public IBrush ChipInk { get; } = chipInk;
    public bool OutOfPlay { get; } = outOfPlay;
    internal static IBrush ToBrush(SkiaSharp.SKColor c) => new SolidColorBrush(Color.FromRgb(c.Red, c.Green, c.Blue));
}

public sealed class CheckRowViewModel(string label, string mine, string theirs, bool head)
{
    public string Label { get; } = label;
    public string Mine { get; } = mine;
    public string Theirs { get; } = theirs;
    public FontWeight Weight { get; } = head ? FontWeight.SemiBold : FontWeight.Normal;
}

/// <summary>One flagged exposure item: click to pick it out on the map.</summary>
public sealed partial class ExposureIssueViewModel(string text, IBrush ink, bool picked, Action pick) : ObservableObject
{
    public string Key { get; init; } = "";
    public string Text { get; } = text;
    public IBrush Ink { get; } = ink;
    [ObservableProperty] private bool _picked = picked;
    public static readonly Avalonia.Data.Converters.IValueConverter Bold =
        new Avalonia.Data.Converters.FuncValueConverter<bool, FontWeight>(b => b ? FontWeight.SemiBold : FontWeight.Normal);
    [RelayCommand] private void Pick() => pick();
}

/// <summary>One slot in the sequence strip. Moved cards (playing another club number) get a gold edge.</summary>
public sealed class MapKeyViewModel(RoutingMark mark, string text)
{
    static readonly Dictionary<RoutingMark, Bitmap> Drawn = [];
    public string Text { get; } = text;
    public Bitmap Picture { get; } = Drawn.TryGetValue(mark, out var known) ? known : Drawn[mark] = new Bitmap(new MemoryStream(RoutingMapKey.RenderPng(mark)));
}

public sealed partial class SequenceCardViewModel(SlotInfo s, int yards, SkiaSharp.SKColor par, bool turnAfter, RoutingLabViewModel lab) : ObservableObject
{
    public int Slot { get; } = s.Slot;
    public string SlotText { get; } = s.Slot.ToString();
    public string From { get; } = $"club {s.Hole.Id}";
    /// <summary>Its name for screen readers and UI Automation.</summary>
    public string SlotName { get; } = $"Slot {s.Slot}";
    public IBrush ParBar { get; } = PoolRowViewModel.ToBrush(par);
    public string Line { get; } = $"Par {s.Hole.Par} · {yards}";
    public string Walk { get; } = s.WalkAfter is { } w ? $"walk ≈{w}" + (w > RoutingMetrics.LongWalkYards ? " !" : "") : "";
    /// <summary>"Tee shot" and the hole's letters from the hole simulator, "—" when not analysed (D6).</summary>
    public string TeeShot { get; init; } = "Tee shot —";
    public IBrush Edge { get; } = s.Moved ? Brush.Parse("#D9A033") : Brush.Parse("#DDE1DA");
    public Thickness EdgeWidth { get; } = new(s.Moved ? 2 : 1);
    /// <summary>The turn: a gap under the 9th slot.</summary>
    public Thickness Gap { get; } = new(0, 0, 0, turnAfter ? 14 : 0);
    public bool TurnAfter { get; } = turnAfter;
    [RelayCommand] private void Left() => lab.MoveSlot(Slot, Slot - 1);
    [RelayCommand] private void Right() => lab.MoveSlot(Slot, Slot + 1);
}

public sealed class SuggestionRowViewModel(Suggestion s, RoutingLabViewModel lab)
{
    public string Order { get; } = string.Join(" ", s.Order);
    public string Line { get; } = $"pars {s.ParString} · walks ≈{s.Report.TotalWalk:N0} · turn ≈{s.Report.TurnWalk} · longest ≈{s.Report.LongestWalk}" +
        (s.Report.Runs.Count > 0 ? " · runs " + string.Join(" ", s.Report.Runs.Select(r => $"{r.FromSlot}–{r.ToSlot}")) : "") +
        TypeRunsNote(RoutingMetrics.TypeRuns(s.Report.Slots, lab.TeeTypes));

    /// <summary>A suggestion's same tee-shot runs, listed but not scored (Alex, 9 Dec 2026).</summary>
    static string TypeRunsNote(List<TypeRun> runs) =>
        runs.Count == 0 ? "" : " · tee-shot runs " + string.Join(" ", runs.Select(r => $"{r.FromSlot}–{r.ToSlot} {r.Types}"));
    public IRelayCommand PreviewCommand { get; } = new RelayCommand(() => lab.Preview(s));
    public IRelayCommand SaveCommand { get; } = new RelayCommand(() => lab.SaveSuggestion(s));
}
