using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.CourseFormat;
using Pga2K25.Studio.Services;
using Pga2K25.Studio.Views;
using Pga2K25.TerrainMap;
using SkiaSharp;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// Setting the sketches right on the map where the ink isn't enough: saying a line is out of bounds, and drawing a shape's
/// outline by hand, its points snapping to the pen lines near them.
/// </summary>
public partial class WorkspaceViewModel
{
    const string DrawnLine = "Drawn line", OutOfBoundsName = "Out of bounds";
    static readonly Color BoundaryColour = ToColour(SketchColours.OutOfBounds), SelectedColour = Color.Parse("#E8590C");
    /// <summary>A click within this many screen pixels of a line picks it, if the line is at least so many metres long.</summary>
    const double LineWithin = 7, LineAtLeast = 40;
    /// <summary>How near a pen line a drawn point must be to snap to it (screen pixels, and never more than so many metres).</summary>
    const double SnapWithin = 10, SnapAtMost = 6;
    /// <summary>Metres to a screen pixel at the last click.</summary>
    double _clickMetres = 0.5;

    // ───────────────────────────── lines ─────────────────────────────

    (int Hole, SketchLine Line)? _line;

    static string LineText((int Hole, SketchLine Line) l) => $"Line · hole {l.Hole}";

    /// <summary>The nearest long line to a click; <paramref name="boundary"/>: only those already out of bounds.</summary>
    (int Hole, SketchLine Line)? LineAt(Vec2 at, bool boundary)
    {
        if (!FillingShapes) return null;
        bool one = SketchMode == TerrainSettings.SketchesThisHole;
        (int, SketchLine)? best = null;
        double within = LineWithin * _clickMetres;
        foreach (var s in _sketches.Where(s => s.Traced is not null && (!one || s.Meta.Hole == _selectedHole) && !(s.Meta.Hole == _selectedHole && SketchScan)))
            foreach (var line in s.Traced!.Lines.Where(l => l is { Construction: false, Fine: false } && (l.Boundary || !boundary)))
            {
                var alone = new SketchLines { Lines = [line] };
                var near = DrawnShape.Snap([alone], at, within);
                if (near == at || !Runs(line)) continue;
                within = Vec2.Distance(near, at);
                best = (s.Meta.Hole, line);
            }
        return best;
    }

    /// <summary>Whether a line goes somewhere, as a boundary does, rather than round something.</summary>
    static bool Runs(SketchLine l)
    {
        double length = 0, far = 0;
        Vec2 start = new(l.Xz[0], l.Xz[1]), before = start;
        for (int i = 3; i < l.Xz.Length; i += 2)
        {
            var p = new Vec2(l.Xz[i - 1], l.Xz[i]);
            length += Vec2.Distance(before, p);
            far = Math.Max(far, Vec2.Distance(start, p));
            before = p;
        }
        return far >= LineAtLeast && far >= 0.6 * length;
    }

    void ShowLine((int Hole, SketchLine Line) line)
    {
        _shape = null;
        _line = line;
        ShowPicked(line.Line.Boundary ? OutOfBoundsName : DrawnLine);
    }

    /// <summary>Saves what a line is, and finds the fairways again: a boundary is no fairway's edge.</summary>
    async Task SetLineAsync((int Hole, SketchLine Line) line, bool boundary)
    {
        if (Busy || boundary == line.Line.Boundary) return;
        Busy = true;
        Status = "Finding the fairways again…";
        string folder = SketchFolder, course = Entry.Path;
        try
        {
            bool set = await Task.Run(() =>
            {
                if (!HoleSketches.SetBoundary(folder, line.Hole, line.Line, boundary)) return false;
                HoleSketches.FindFairways(folder, course);
                return true;
            });
            Status = !set ? "That line has changed since it was shown; the sketches are being read again."
                : boundary ? "Marked out of bounds, and the fairways found again without it." : "No longer out of bounds, and the fairways found again.";
        }
        catch (Exception ex) { Status = $"Could not save the change: {ex.Message}"; }
        Busy = false;
        LoadSketches();
    }

    // ───────────────────────────── drawing a shape ─────────────────────────────

    [ObservableProperty] private bool _drawingShape;
    readonly List<Vec2> _drawn = [];
    public bool CanFinishShape => DrawnShape.Make(_drawn) is not null;
    public bool CanUndoPoint => _drawn.Count > 0;
    public string DrawnText => DrawnShape.Make(_drawn) is { } s ? $"Drawn by you · hole {DrawnHole()} · {s.SquareYards:#,0} sq yd" : "Click round the edge of the shape on the map";
    /// <summary>What the shape being drawn is.</summary>
    [ObservableProperty] private string? _drawnKind = "Fairway";
    public IReadOnlyList<string> DrawnKinds { get; } = ShapeFills.Where(f => f.Name.Length > 0).Select(f => f.Name).ToList();

    partial void OnDrawingShapeChanged(bool value)
    {
        _drawn.Clear();
        if (value)
        {
            PlacingNote = false; PlacingTeeMark = null; MarkingNotWater = false; SetRoutingTool(0);
            ClearShape();
            DrawnKind = "Fairway";
            HoverText = "Click round the edge of the shape; points snap to your pen lines";
        }
        else DrawingEnded();
        OnPropertyChanged(nameof(PlacingOnMap));
        OnPropertyChanged(nameof(ShowShapeHint));
        DrawnChanged();
    }

    void DrawnChanged()
    {
        OnPropertyChanged(nameof(CanFinishShape));
        OnPropertyChanged(nameof(CanUndoPoint));
        OnPropertyChanged(nameof(DrawnText));
        LayersChanged?.Invoke();
    }

    void AddDrawnPoint(Point px)
    {
        if (_projection is null || !_mapRect.Contains(new SKPoint((float)px.X, (float)px.Y))) return;
        var at = _projection.Unmap(new SKPoint((float)px.X, (float)px.Y));
        bool one = SketchMode == TerrainSettings.SketchesThisHole;
        _drawn.Add(DrawnShape.Snap(_sketches.Where(s => s.Traced is not null && (!one || s.Meta.Hole == _selectedHole)).Select(s => s.Traced!), at, Math.Min(SnapWithin * _clickMetres, SnapAtMost)));
        DrawnChanged();
    }

    /// <summary>The hole whose sheet a drawn shape is kept with: the one it is on, or the nearest that is sketched.</summary>
    int DrawnHole()
    {
        var holes = _sketches.Where(s => s.Traced is not null).ToList();
        if (_drawn.Count == 0 || holes.Count == 0) return _selectedHole;
        var middle = new Vec2(_drawn.Average(p => p.X), _drawn.Average(p => p.Z));
        if (NearestHole(middle) is { } near && holes.Any(s => s.Meta.Hole == near)) return near;
        return holes.MinBy(s => s.Meta.FrameCorners() is { Length: 4 } c ? Vec2.Distance(middle, (c[0] + c[2]) * 0.5) : double.MaxValue)!.Meta.Hole;
    }

    [RelayCommand] private void DrawShape() => DrawingShape = true;
    [RelayCommand] private void CancelDrawing() => DrawingShape = false;

    [RelayCommand] private void UndoPoint()
    {
        if (_drawn.Count > 0) _drawn.RemoveAt(_drawn.Count - 1);
        DrawnChanged();
    }

    [RelayCommand] private void FinishShape()
    {
        if (DrawnShape.Make(_drawn) is not { } shape) return;
        int hole = DrawnHole();
        string kind = ShapeFills.FirstOrDefault(f => f.Name == DrawnKind).Kind ?? SketchKinds.Fairway;
        if (!SaveKind(hole, shape, kind)) return;
        bool forReview = _reviewDrawing;
        DrawingShape = false;
        if (!forReview) ShowShape((hole, shape with { Kind = kind, Picked = true }));
        LoadReview();
        Status = "Shape added. It stays when you import the same sheets again.";
    }

    /// <summary>The outline being drawn, and a ring at each of its points.</summary>
    IEnumerable<ShapeLayer> DrawingLayers()
    {
        if (!DrawingShape || _drawn.Count == 0 || _projection is null) yield break;
        var points = _drawn.Select(MapPx).ToList();
        var outline = new StreamGeometry();
        using (var ctx = outline.Open())
        {
            ctx.BeginFigure(points[0], points.Count > 2);
            foreach (var p in points.Skip(1)) ctx.LineTo(p);
            ctx.EndFigure(points.Count > 2);
        }
        if (points.Count > 2) yield return new ShapeLayer(outline, ShapeFills[0].Colour, 0.45);
        yield return new ShapeLayer(outline, SelectedColour, 1, Selected: true);
        yield return new ShapeLayer(new GeometryGroup(), SelectedColour, 1, Points: points);
    }
}
