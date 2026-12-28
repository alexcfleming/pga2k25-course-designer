using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.Studio.Services;
using Pga2K25.Studio.Views;
using Pga2K25.TeeView;
using Pga2K25.TerrainMap;
using SkiaSharp;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// The map's two sketch checks (7.9.1): "Check the sketches", which asks about the shapes an import guessed at, and "Sketch
/// against built", the pen lines laid over the hole once it has been built, with what came out different.
/// </summary>
public partial class WorkspaceViewModel
{
    public const string ReviewCardKey = "review", BuiltCardKey = "built", SketchOnly = "Sketch", BuiltOnly = "Built", SketchAndBuilt = "Both";
    const string ReviewPin = "review", BuiltPin = "built:";
    static readonly Color AskedColour = Color.Parse("#D2480C"), DifferenceColour = Color.Parse("#C2410C");

    public PanelCardViewModel ReviewCard { get; private set; } = null!;
    public PanelCardViewModel BuiltCard { get; private set; } = null!;
    public SketchReviewViewModel Review { get; private set; } = null!;
    public SketchBuiltViewModel AgainstBuilt { get; private set; } = null!;

    /// <summary>Raised with a point on the map to look at close up.</summary>
    public event Action<Point>? ZoomTo;

    void InitSketchChecks()
    {
        Review = new(AnswerReview, LeaveReview, DrawReview, ReviewAsks);
        AgainstBuilt = new(PinDifferences, KeepDifference, d => { if (_projection is not null) ZoomTo?.Invoke(MapPx(d.At)); LayersChanged?.Invoke(); }, PutBackKept, d => IsPinned(_selectedHole, d));
    }

    // ───────────────────────────── check the sketches ─────────────────────────────

    int _reviewAsk;
    bool _reviewDrawing;
    public string ReviewLabel => $"Check sketches  {Review.Count}";
    public bool HasReview => Review.Count > 0;
    bool Reviewing => _panel.IsWorking(ReviewCardKey);

    /// <summary>Reads the questions again from the saved sketches: after an import, an answer, or any change made by hand on the map.</summary>
    void LoadReview()
    {
        if (_survey is not { } survey) return;   // asked for again once the course is read
        int ask = ++_reviewAsk;
        string folder = SketchFolder;
        Task.Run(() =>
        {
            SketchReviewList list;
            try { list = SketchReview.Load(folder, survey.Course); }
            catch (Exception ex) { Program.LogCrash(ex); return; }
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (ask != _reviewAsk) return;
                Review.Show(list);
                ReviewChanged();
            });
        });
    }

    void ReviewChanged()
    {
        OnPropertyChanged(nameof(ReviewLabel));
        OnPropertyChanged(nameof(HasReview));
        SyncPanel();
        LayersChanged?.Invoke();
    }

    [RelayCommand] private void CheckSketches()
    {
        DrawingShape = false;
        OpenTool(ReviewCardKey);
        ReviewAsks(Review.Question);
    }

    /// <summary>Turns the map to the hole a question is about, and cuts the pen drawing out of its scan.</summary>
    void ReviewAsks(SketchQuestion? question)
    {
        if (!Reviewing) return;
        LayersChanged?.Invoke();
        if (question is null) return;
        if (SketchMode == TerrainSettings.SketchesOff) SketchMode = TerrainSettings.SketchesAll;
        SketchView = SketchOnly;
        View3D = false; TeeViewOpen = false; HoleView = true;
        SelectHole(question.Hole, centre: true);
        if (_sketches.FirstOrDefault(s => s.Meta.Hole == question.Hole) is not { } sheet) return;
        string folder = SketchFolder;
        Task.Run(() =>
        {
            Bitmap? picture = null;
            try { if (SketchReview.Picture(folder, sheet.Meta, question, 536, 300) is { } png) picture = new Bitmap(new MemoryStream(png)); }
            catch (Exception ex) { Program.LogCrash(ex); }
            Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (Review.Question?.Key == question.Key) Review.Picture = picture; });
        });
    }

    void AnswerReview(SketchQuestion question, string kind)
    {
        ClearShape();
        foreach (var shape in question.Shapes)
            if (!SaveKind(question.Hole, shape, kind)) return;
        LoadReview();
    }

    void LeaveReview(SketchQuestion question)
    {
        if (question.Settle() is not { } answer) return;
        try { HoleSketches.SaveAnswer(SketchFolder, answer); }
        catch (Exception ex) { Status = $"Could not save the answer: {ex.Message}"; }
        LoadReview();
    }

    void DrawReview(SketchQuestion question)
    {
        DrawingShape = true;
        _reviewDrawing = true;
        DrawnKind = question.Missing?.About == SketchAnswer.NoGreen ? "Green" : "Fairway";
        ShowSketchesCard();
        if (question.Outline is { Count: > 0 } o) ZoomTo?.Invoke(MapPx(new Vec2(o.Average(p => p.X), o.Average(p => p.Z))));
    }

    /// <summary>A shape drawn for a question is done, or given up: back to the questions.</summary>
    void DrawingEnded()
    {
        if (!_reviewDrawing) return;
        _reviewDrawing = false;
        if (Reviewing) Work(ReviewCardKey, true);
    }

    /// <summary>What is asked about, outlined.</summary>
    IEnumerable<ShapeLayer> ReviewLayers()
    {
        if (!Reviewing || _projection is null || Review.Question is not { } q) yield break;
        foreach (var s in q.Shapes)
            using (var path = MapPath(s)) yield return new ShapeLayer(ToGeometry(path), AskedColour, 1, Selected: true) { Above = true };
        if (q.Outline.Count > 2)
            using (var path = MapPath(new SketchShape(SketchKinds.Other, q.Outline.SelectMany(p => new[] { p.X, p.Z }).ToArray(), 0)))
                yield return new ShapeLayer(ToGeometry(path), AskedColour, 1, Selected: true, Dashed: true) { Above = true };
    }

    IEnumerable<MapPin> ReviewPins()
    {
        if (!Reviewing || DrawingShape || Review.Question is not { } q) yield break;
        var points = q.Shapes.Count > 0 ? q.Shapes.MaxBy(s => s.SquareYards)!.Points().ToList() : q.Outline.ToList();
        if (points.Count == 0) yield break;
        // On the shape's left as the hole is played, which is the screen's left in the hole's own view.
        var left = _sheetLayouts.TryGetValue(q.Hole, out var layout) ? layout.Forward : new Vec2(0, -1);
        var at = points.MaxBy(p => MapPx(p) is var m && MapPx(p + left * 10) is var ahead ? (ahead.Y - m.Y) * m.X - (ahead.X - m.X) * m.Y : 0);
        yield return new MapPin(ReviewPin, MapPx(at), "", AskedColour, "") { Shift = new Vector(-46, 0), Words = SketchReviewViewModel.LabelOf(q) };
    }

    // ───────────────────────────── sketch against built ─────────────────────────────

    public IReadOnlyList<string> SketchViews { get; } = [SketchOnly, BuiltOnly, SketchAndBuilt];
    [ObservableProperty] private string _sketchView = SketchOnly;
    int _builtAsk;
    (int Hole, SketchComparison Result)? _against;
    (object Projection, Avalonia.Media.Geometry Fairway, Avalonia.Media.Geometry Sand, Avalonia.Media.Geometry Green)? _built;

    /// <summary>The toggle shows in the hole's own view, when the hole has a sketch with shapes on it.</summary>
    public bool ShowSketchViews => HoleView && !View3D && _sketches.Any(s => s.Meta.Hole == _selectedHole && HasShapes(s));
    /// <summary>The view in use: the sketch alone wherever the toggle isn't showing.</summary>
    string SketchViewNow => ShowSketchViews ? SketchView : SketchOnly;
    public IBrush BuiltFairwayFill { get; } = FillOf(SketchKinds.Fairway);
    public IBrush BuiltGreenFill { get; } = FillOf(SketchKinds.Green);
    public IBrush BuiltSandFill { get; } = FillOf(SketchKinds.Bunker);
    public bool ShowBuiltKey => SketchViewNow == SketchAndBuilt;

    partial void OnSketchViewChanged(string? oldValue, string newValue)
    {
        if (newValue is null) { SketchView = oldValue ?? SketchOnly; return; }   // the list being refilled
        if (newValue != SketchOnly) { DrawingShape = false; ClearShape(); }
        Work(BuiltCardKey, newValue == SketchAndBuilt);
        SketchViewsNow();
    }

    /// <summary>The hole, the view or the sketches changed: whether the toggle shows, and the comparison when it is wanted.</summary>
    void SketchViewsNow()
    {
        OnPropertyChanged(nameof(ShowSketchViews));
        OnPropertyChanged(nameof(ShowBuiltKey));
        SyncPanel();
        LayersChanged?.Invoke();
        if (SketchViewNow == SketchOnly || _survey is not { } survey) return;
        if (SketchViewNow == SketchAndBuilt && _against?.Hole != _selectedHole) { _against = null; AgainstBuilt.Clear($"Measuring hole {_selectedHole}…"); }
        int ask = ++_builtAsk, hole = _selectedHole;
        string folder = SketchFolder, path = Entry.Path;
        AgainstBuilt.Busy = true;
        Task.Run(() =>
        {
            try
            {
                survey.Layers.MergedBunkers(BuiltMerge);   // kept with the layers, for the map
                var result = SketchComparison.Load(folder, survey.Course, CourseFile.Load(path).Description, hole);
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (ask != _builtAsk) return;
                    AgainstBuilt.Busy = false;
                    _bunkersMerged = true;
                    if (result is null) AgainstBuilt.Clear($"Hole {hole} has no sketch to compare."); else { _against = (hole, result); AgainstBuilt.Show(hole, result); }
                    SyncPanel();
                    LayersChanged?.Invoke();
                });
            }
            catch (Exception ex)
            {
                Program.LogCrash(ex);
                Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (ask != _builtAsk) return; AgainstBuilt.Busy = false; AgainstBuilt.Clear($"The hole couldn't be measured: {ex.Message}"); });
            }
        });
    }

    const double BuiltMerge = 2;
    bool _bunkersMerged;

    /// <summary>The course's fairways, sand and greens as built, in the sketch key's colours.</summary>
    IReadOnlyList<ShapeLayer> BuiltLayers()
    {
        if (_projection is null || _survey is not { } survey || !_bunkersMerged) return [];
        if (_built is not { } b || !ReferenceEquals(b.Projection, _projection))
        {
            _built = b = (_projection, Filled(survey.Layers.Fairways), Filled(survey.Layers.MergedBunkers(BuiltMerge)), Filled(survey.Layers.Greens));
        }
        Color Of(string kind) => ShapeFills.First(f => f.Kind == kind).Colour;
        return [new(b.Fairway, Of(SketchKinds.Fairway), 0.7), new(b.Sand, Of(SketchKinds.Bunker), 0.95), new(b.Green, Of(SketchKinds.Green), 0.95)];
    }

    /// <summary>Outlines filled as one shape, so pieces that overlap don't darken: each is turned the same way round first.</summary>
    Avalonia.Media.Geometry Filled(IReadOnlyList<List<Vec2>> outlines)
    {
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();
        ctx.SetFillRule(FillRule.NonZero);
        foreach (var o in outlines.Where(o => o.Count > 2))
        {
            double area = 0;
            for (int i = 0; i < o.Count; i++) { Vec2 a = o[i], b = o[(i + 1) % o.Count]; area += a.X * b.Z - b.X * a.Z; }
            var ring = area < 0 ? Enumerable.Reverse(o) : o;
            bool first = true;
            foreach (var p in ring) { if (first) ctx.BeginFigure(MapPx(p), true); else ctx.LineTo(MapPx(p)); first = false; }
            ctx.EndFigure(true);
        }
        return geometry;
    }

    IEnumerable<MapPin> DifferencePins()
    {
        if (SketchViewNow != SketchAndBuilt || _against is not { } a || a.Hole != _selectedHole || !_sheetLayouts.TryGetValue(a.Hole, out var layout)) yield break;
        foreach (var row in AgainstBuilt.Rows)
        {
            var off = row.Difference.At - layout.BackTee;
            // Which side of the line from the tee it is on, as the screen shows it: the number stands off that way, clear of the hole.
            Point tee = MapPx(layout.BackTee), ahead = MapPx(layout.BackTee + layout.Forward * 100), at = MapPx(row.Difference.At);
            bool right = (ahead.X - tee.X) * (at.Y - tee.Y) - (ahead.Y - tee.Y) * (at.X - tee.X) > 0;
            yield return new MapPin($"{BuiltPin}{row.Number}", at, row.Number.ToString(), DifferenceColour, $"{row.Title}\n{row.Where}") { Shift = new Vector(right ? 62 : -62, 14) };
        }
    }

    bool IsPinned(int hole, SketchDifference d) => _notes.Any(n => n.Hole == hole && n.Text == d.Note);
    /// <summary>A note saying what a number in the list already says; it isn't shown twice.</summary>
    bool IsListed(CourseNote note) => SketchViewNow == SketchAndBuilt && note.Hole == _selectedHole && AgainstBuilt.Rows.Any(r => r.Difference.Note == note.Text);

    void PutBackKept()
    {
        try { HoleSketches.PutBack(SketchFolder, _selectedHole); }
        catch (Exception ex) { Status = $"Could not save that: {ex.Message}"; return; }
        SketchViewsNow();
    }

    void PinDifferences(IReadOnlyList<SketchDifference> differences)
    {
        var now = DateTime.Now; int hole = _selectedHole, n = 0;
        foreach (var d in differences)
            _notes.Add(new CourseNote { X = Math.Round(d.At.X, 2), Z = Math.Round(d.At.Z, 2), Kind = CourseNotes.Build, Text = d.Note, Hole = hole, Created = now.AddMilliseconds(n++), Modified = now });
        SaveNotesNow();
        RebuildNoteRows();
        Status = $"{differences.Count} build note{(differences.Count == 1 ? "" : "s")} pinned on hole {hole}. They are in Tools, Notes.";
    }

    void KeepDifference(SketchDifference d)
    {
        try { HoleSketches.Keep(SketchFolder, d.Keep(_selectedHole)); }
        catch (Exception ex) { Status = $"Could not save that: {ex.Message}"; return; }
        SketchViewsNow();
    }
}
