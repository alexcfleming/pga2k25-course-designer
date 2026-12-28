using System.Globalization;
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

/// <summary>A line of the sketch colour key.</summary>
public sealed record SketchKeyEntry(string Name, IBrush Brush, bool IsLine = false)
{
    public double Tall => IsLine ? 3 : 14;
    public double Wide => IsLine ? 18 : 14;
    public CornerRadius Round => new(IsLine ? 1.5 : 3);
}

/// <summary>
/// The sketches' shapes on the live map: fairways, greens, bunkers, trees and tees filled by what they are, and a click
/// on one to say it is something else. The fairways are the course's, not a sheet's, so one that two holes share fills once.
/// </summary>
public partial class WorkspaceViewModel
{
    /// <summary>Kinds in the order they are laid down, with their fill and how solid it is.</summary>
    static readonly (string Kind, string Name, Color Colour, double Solid)[] ShapeFills =
    [
        (SketchKinds.Fairway, "Fairway", Color.Parse("#82C878"), 0.6),
        (SketchKinds.Water, "Water", Color.Parse("#5096C8"), 0.7),
        (SketchKinds.Tee, "Tee", Color.Parse("#3C6E96"), 0.7),
        (SketchKinds.Green, "Green", Color.Parse("#3C9646"), 0.75),
        (SketchKinds.Tree, "Trees", Color.Parse("#2D5F3C"), 0.7),
        (SketchKinds.Bunker, "Bunker", Color.Parse("#EBBE6E"), 0.85),
        (SketchKinds.Dot, "", Color.FromRgb(Graphite.Red, Graphite.Green, Graphite.Blue), 1),
    ];
    /// <summary>An open shape this large (square yards) is likelier a fairway than anything else.</summary>
    const double FairwayGuess = 700;
    const string NoFill = "Something else (no fill)";
    static Color Ink => Color.FromRgb(Graphite.Red, Graphite.Green, Graphite.Blue);

    public IReadOnlyList<string> SketchColourings { get; } = [TerrainSettings.ColourByType, TerrainSettings.ColourByHole, TerrainSettings.ColourPlain];
    public IReadOnlyList<SketchKeyEntry> SketchKey { get; } =
        ShapeFills.Where(f => f.Name.Length > 0).Select(f => new SketchKeyEntry(f.Name, new SolidColorBrush(f.Colour)))
            .Append(new SketchKeyEntry(OutOfBoundsName, new SolidColorBrush(BoundaryColour), IsLine: true)).ToList();
    static readonly string[] KindsOfShape = [.. ShapeFills.Where(f => f.Name.Length > 0).Select(f => f.Name), NoFill], KindsOfLine = [DrawnLine, OutOfBoundsName];
    /// <summary>What the shape or line picked on the map can be.</summary>
    public IReadOnlyList<string> ShapeKinds => _line is null ? KindsOfShape : KindsOfLine;

    /// <summary>The key shows while shapes are filled by type.</summary>
    public bool ShowSketchKey => FillingShapes && (_fairways.Count > 0 || _sketches.Any(s => HasShapes(s)));
    bool FillingShapes => SketchMode != TerrainSettings.SketchesOff && SketchColouring == TerrainSettings.ColourByType && !SketchRawPencil;

    /// <summary>The shape clicked on the map; hole 0 is one of the course's fairways.</summary>
    (int Hole, SketchShape Shape)? _shape;
    bool _settingShape;
    [ObservableProperty] private string? _selectedShapeKind;
    public bool HasSelectedShape => _shape is not null || _line is not null;
    /// <summary>The shape picked is one the import left open, shown as it would fill; nothing is saved yet.</summary>
    public bool ShapeIsOpen => _shape is { Shape: { Added: true, Picked: false } };
    public bool ShapeIsSet => HasSelectedShape && !ShapeIsOpen;
    public bool CanFillShape => ShapeIsOpen && SelectedShapeKind is not (null or NoFill);
    public bool ShowShapeHint => !HasSelectedShape && !DrawingShape;
    public string SelectedShapeHint => ShapeIsOpen ? "The dashed edge shows what will be filled. Small gaps in the pen line are bridged."
        : _line is not { } l ? "" : l.Line.Boundary ? "An out-of-bounds line is never used as the edge of a fairway."
        : "If this is a boundary, pick Out of bounds. The fairways are then found again without it.";
    public bool HasSelectedShapeHint => SelectedShapeHint.Length > 0;
    public string SelectedShapeText => _line is { } l ? LineText(l) : _shape is not { } s ? ""
        : $"{(ShapeIsOpen ? "Open shape" : NameOf(s.Shape.Kind))} · {(s.Hole == 0 ? HolesText(s.Shape.Holes ?? []) : $"hole {s.Hole}")} · {s.Shape.SquareYards.ToString("#,0", CultureInfo.InvariantCulture)} sq yd";

    /// <summary>A kind's fill on the map, for its button; grey for what isn't a shape.</summary>
    public static IBrush FillOf(string kind) => new SolidColorBrush(ShapeFills.FirstOrDefault(f => f.Kind == kind) is { Kind: not null } f ? f.Colour : Color.Parse("#9AA09B"));

    static string NameOf(string kind) => ShapeFills.FirstOrDefault(f => f.Kind == kind).Name is { Length: > 0 } name ? name : "Not filled";
    static string HolesText(int[] holes) => holes.Length == 1 ? $"hole {holes[0]}" : $"shared by holes {string.Join(", ", holes[..^1])} and {holes[^1]}";
    static bool HasShapes(LoadedSketch s) => s.Traced is { Shapes.Count: > 0 };

    /// <summary>A sheet's own colour, or null for plain ink. By type, sheets with no shapes (pencil, older imports) keep their hole's colour.</summary>
    Color? SketchColour(LoadedSketch s) =>
        SketchColouring == TerrainSettings.ColourByHole || SketchColouring == TerrainSettings.ColourByType && !HasShapes(s) ? HoleColour(s.Meta.Hole) : null;

    /// <summary>The shapes being shown, each with its sheet's hole (0: the course's fairways).</summary>
    IEnumerable<(int Hole, SketchShape Shape)> ShownShapes()
    {
        if (_projection is null || !FillingShapes) yield break;
        bool one = SketchMode == TerrainSettings.SketchesThisHole;
        foreach (var f in _fairways)
            if (!one || f.Holes?.Contains(_selectedHole) == true) yield return (0, f);
        foreach (var s in _sketches)
        {
            bool selected = s.Meta.Hole == _selectedHole;
            if (s.Traced is null || one && !selected || selected && SketchScan) continue;
            foreach (var shape in s.Traced.Shapes) yield return (s.Meta.Hole, shape);
        }
    }

    /// <summary>The fills, one layer a kind, so shapes drawn on two sheets don't darken where they overlap.</summary>
    public IReadOnlyList<ShapeLayer> CurrentShapeLayers()
    {
        if (SketchViewNow != SketchOnly) return BuiltLayers();
        var shown = ShownShapes().ToList();
        var layers = new List<ShapeLayer>();
        foreach (var (kind, _, colour, solid) in ShapeFills)
        {
            var all = new SKPath();
            foreach (var (_, shape) in shown.Where(s => s.Shape.Kind == kind))
            {
                using var path = MapPath(shape);
                if (all.Op(path, SKPathOp.Union) is not { } both) continue;
                all.Dispose();
                all = both;
            }
            if (!all.IsEmpty) layers.Add(new ShapeLayer(ToGeometry(all), colour, solid * SketchOpacity));
            all.Dispose();
        }
        if (_shape is { } s)
            using (var path = MapPath(s.Shape))
            {
                if (ShapeIsOpen) layers.Add(new ShapeLayer(ToGeometry(path), ShapeFills.FirstOrDefault(f => f.Name == SelectedShapeKind) is { Name: not null } f ? f.Colour : Colors.White, 0.45));
                layers.Add(new ShapeLayer(ToGeometry(path), SelectedColour, 1, Selected: true, Dashed: ShapeIsOpen));
            }
        if (_line is { } l && _projection is not null) layers.Add(new ShapeLayer(LineGeometry(new SketchLines { Lines = [l.Line] }, _ => true), SelectedColour, 0.45, Selected: true, Wide: true));
        layers.AddRange(ReviewLayers());
        layers.AddRange(DrawingLayers());
        return layers;
    }

    SKPath MapPath(SketchShape shape)
    {
        using var builder = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
        foreach (var ring in new[] { shape.Xz }.Concat(shape.Islands ?? []))
        {
            var points = new SKPoint[ring.Length / 2];
            for (int i = 0; i < points.Length; i++)
            {
                var p = MapPx(new Vec2(ring[2 * i], ring[2 * i + 1]));
                points[i] = new SKPoint((float)p.X, (float)p.Y);
            }
            builder.AddPoly(points, true);
        }
        return builder.Detach();
    }

    static Avalonia.Media.Geometry ToGeometry(SKPath path)
    {
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();
        ctx.SetFillRule(path.FillType == SKPathFillType.EvenOdd ? FillRule.EvenOdd : FillRule.NonZero);
        using var it = path.CreateRawIterator();
        var p = new SKPoint[4];
        bool open = false;
        for (var verb = it.Next(p); verb != SKPathVerb.Done; verb = it.Next(p))
            switch (verb)
            {
                case SKPathVerb.Move:
                    if (open) ctx.EndFigure(true);
                    ctx.BeginFigure(new Point(p[0].X, p[0].Y), true);
                    open = true;
                    break;
                case SKPathVerb.Line: ctx.LineTo(new Point(p[1].X, p[1].Y)); break;
                case SKPathVerb.Close when open: ctx.EndFigure(true); open = false; break;
            }
        if (open) ctx.EndFigure(true);
        return geometry;
    }

    /// <summary>
    /// Picks the smallest shape under a click, or clears the pick. Where nothing but a fairway is, or nothing at all, a
    /// shape drawn there with gaps in its outline is closed and picked instead.
    /// </summary>
    void SelectShapeAt(Point px)
    {
        if (SketchViewNow != SketchOnly) return;   // the built hole is showing: there is no shape to pick
        var at = _projection is null ? default : _projection.Unmap(new SKPoint((float)px.X, (float)px.Y));
        var under = ShownShapes().Where(s => s.Shape.Kind != SketchKinds.Dot && s.Shape.Contains(at)).OrderBy(s => s.Shape.SquareYards).ToList();
        // A long line clicked on: a boundary always, another only where no shape is.
        if ((under.Count == 0 || under[0].Shape.Kind == SketchKinds.Fairway) && LineAt(at, boundary: under.Count > 0) is { } line) { ShowLine(line); ShowSketchesCard(); return; }
        if ((under.Count == 0 || under[0].Shape.Kind == SketchKinds.Fairway) && OpenShapeAt(at, large: under.Count == 0) is { } open && (under.Count == 0 || open.Shape.SquareYards < 0.5 * under[0].Shape.SquareYards)) under.Insert(0, open);
        if (under.Count == 0) { ClearShape(); return; }
        ShowShape(under[0]);
        ShowSketchesCard();
    }

    /// <summary>The smallest open shape round a point on the sheets being shown, the selected hole's first.</summary>
    (int Hole, SketchShape Shape)? OpenShapeAt(Vec2 at, bool large)
    {
        if (_projection is null || !FillingShapes) return null;
        bool one = SketchMode == TerrainSettings.SketchesThisHole;
        foreach (var sheets in _sketches.Where(s => HasShapes(s) && !(s.Meta.Hole == _selectedHole && SketchScan)).GroupBy(s => s.Meta.Hole == _selectedHole).OrderByDescending(g => g.Key))
        {
            if (one && !sheets.Key) continue;
            var found = sheets.AsParallel().Select(s => (s.Meta.Hole, Shape: OpenShapes.Find(s.Traced!, at, large))).Where(f => f.Shape is not null).OrderBy(f => f.Shape!.SquareYards).FirstOrDefault();
            // One as large as a fairway is taken for one until it is said otherwise.
            if (found.Shape is { } shape) return (found.Hole, shape.SquareYards >= FairwayGuess ? shape with { Kind = SketchKinds.Fairway } : shape);
        }
        return null;
    }

    void ClearShape()
    {
        if (HasSelectedShape) ShowShape(null);
    }

    void ShowShape((int Hole, SketchShape Shape)? shape)
    {
        _shape = shape;
        _line = null;
        ShowPicked(shape is not { } s ? null : ShapeFills.FirstOrDefault(f => f.Kind == s.Shape.Kind).Name is { Length: > 0 } name ? name : NoFill);
    }

    /// <summary>Shows what is picked, a shape or a line, and what it is.</summary>
    void ShowPicked(string? kind)
    {
        _settingShape = true;
        OnPropertyChanged(nameof(ShapeKinds));
        SelectedShapeKind = null;
        SelectedShapeKind = kind;
        _settingShape = false;
        foreach (string name in new[] { nameof(HasSelectedShape), nameof(SelectedShapeText), nameof(ShapeIsOpen), nameof(ShapeIsSet), nameof(CanFillShape), nameof(ShowShapeHint), nameof(SelectedShapeHint), nameof(HasSelectedShapeHint) })
            OnPropertyChanged(name);
        OnPropertyChanged(nameof(ShowSketchKey));
        LayersChanged?.Invoke();
    }

    partial void OnSelectedShapeKindChanged(string? value)
    {
        if (_settingShape || value is null) return;
        if (_line is { } line) { _ = SetLineAsync(line, value == OutOfBoundsName); return; }
        if (_shape is not { } s) return;
        string kind = ShapeFills.FirstOrDefault(f => f.Name == value).Kind ?? SketchKinds.Other;
        if (kind == s.Shape.Kind) return;
        if (SaveKind(s.Hole, s.Shape, kind)) { ShowShape((s.Hole, s.Shape with { Kind = kind, Picked = true })); LoadReview(); }
    }

    /// <summary>Saves what a shape is, and puts it among those shown. False, having said why, when it couldn't.</summary>
    bool SaveKind(int hole, SketchShape shape, string kind)
    {
        try
        {
            if (!HoleSketches.SetKind(SketchFolder, hole, shape, kind)) { Status = "That shape has changed since it was shown; the sketches are being read again."; LoadSketches(); return false; }
        }
        catch (Exception ex) { Status = $"Could not save the change: {ex.Message}"; return false; }
        var changed = shape with { Kind = kind, Picked = true };
        var list = hole == 0 ? _fairways : _sketches.First(k => k.Meta.Hole == hole).Traced!.Shapes;
        if (list.FindIndex(o => o.Xz.AsSpan().SequenceEqual(shape.Xz)) is >= 0 and var i) list[i] = changed;
        else list.Add(changed);
        return true;
    }

    /// <summary>Fills the open shape as it is shown.</summary>
    [RelayCommand] private void FillShape()
    {
        if (_shape is { } s && CanFillShape && SaveKind(s.Hole, s.Shape, s.Shape.Kind)) { ShowShape((s.Hole, s.Shape with { Picked = true })); LoadReview(); }
    }

    [RelayCommand] private void DoneShape() => ClearShape();
}
