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
public sealed record SketchKeyEntry(string Name, IBrush Brush);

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
    const string NoFill = "Something else (no fill)";
    static Color Ink => Color.FromRgb(Graphite.Red, Graphite.Green, Graphite.Blue);

    public IReadOnlyList<string> SketchColourings { get; } = [TerrainSettings.ColourByType, TerrainSettings.ColourByHole, TerrainSettings.ColourPlain];
    public IReadOnlyList<SketchKeyEntry> SketchKey { get; } =
        ShapeFills.Where(f => f.Name.Length > 0).Select(f => new SketchKeyEntry(f.Name, new SolidColorBrush(f.Colour))).ToList();
    public IReadOnlyList<string> ShapeKinds { get; } = [.. ShapeFills.Where(f => f.Name.Length > 0).Select(f => f.Name), NoFill];

    /// <summary>The key shows while shapes are filled by type.</summary>
    public bool ShowSketchKey => FillingShapes && (_fairways.Count > 0 || _sketches.Any(s => HasShapes(s)));
    bool FillingShapes => SketchMode != TerrainSettings.SketchesOff && SketchColouring == TerrainSettings.ColourByType && !SketchRawPencil;

    /// <summary>The shape clicked on the map; hole 0 is one of the course's fairways.</summary>
    (int Hole, SketchShape Shape)? _shape;
    bool _settingShape;
    [ObservableProperty] private string? _selectedShapeKind;
    public bool HasSelectedShape => _shape is not null;
    public string SelectedShapeText => _shape is not { } s ? ""
        : $"{NameOf(s.Shape.Kind)} · {(s.Hole == 0 ? HolesText(s.Shape.Holes ?? []) : $"hole {s.Hole}")} · {s.Shape.SquareYards.ToString("#,0", CultureInfo.InvariantCulture)} sq yd";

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
            using (var path = MapPath(s.Shape)) layers.Add(new ShapeLayer(ToGeometry(path), Color.Parse("#E8590C"), 1, Selected: true));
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
        var at = _projection is null ? default : _projection.Unmap(new SKPoint((float)px.X, (float)px.Y));
        var under = ShownShapes().Where(s => s.Shape.Kind != SketchKinds.Dot && s.Shape.Contains(at)).OrderBy(s => s.Shape.SquareYards).ToList();
        if ((under.Count == 0 || under[0].Shape.Kind == SketchKinds.Fairway) && OpenShapeAt(at) is { } open && (under.Count == 0 || open.Shape.SquareYards < 0.5 * under[0].Shape.SquareYards)) under.Insert(0, open);
        if (under.Count == 0) { ClearShape(); return; }
        ShowShape(under[0]);
        ShowSketchesCard();
    }

    /// <summary>The smallest open shape round a point on the sheets being shown, the selected hole's first.</summary>
    (int Hole, SketchShape Shape)? OpenShapeAt(Vec2 at)
    {
        if (_projection is null || !FillingShapes) return null;
        bool one = SketchMode == TerrainSettings.SketchesThisHole;
        foreach (var sheets in _sketches.Where(s => HasShapes(s) && !(s.Meta.Hole == _selectedHole && SketchScan)).GroupBy(s => s.Meta.Hole == _selectedHole).OrderByDescending(g => g.Key))
        {
            if (one && !sheets.Key) continue;
            var found = sheets.Select(s => (s.Meta.Hole, Shape: OpenShapes.Find(s.Traced!, at))).Where(f => f.Shape is not null).OrderBy(f => f.Shape!.SquareYards).FirstOrDefault();
            if (found.Shape is { } shape) return (found.Hole, shape);
        }
        return null;
    }

    void ClearShape()
    {
        if (_shape is not null) ShowShape(null);
    }

    void ShowShape((int Hole, SketchShape Shape)? shape)
    {
        _shape = shape;
        _settingShape = true;
        SelectedShapeKind = shape is not { } s ? null : ShapeFills.FirstOrDefault(f => f.Kind == s.Shape.Kind).Name is { Length: > 0 } name ? name : NoFill;
        _settingShape = false;
        OnPropertyChanged(nameof(HasSelectedShape));
        OnPropertyChanged(nameof(SelectedShapeText));
        OnPropertyChanged(nameof(ShowSketchKey));
        LayersChanged?.Invoke();
    }

    partial void OnSelectedShapeKindChanged(string? value)
    {
        if (_settingShape || value is null || _shape is not { } s) return;
        string kind = ShapeFills.FirstOrDefault(f => f.Name == value).Kind ?? SketchKinds.Other;
        if (kind == s.Shape.Kind) return;
        try
        {
            if (!HoleSketches.SetKind(SketchFolder, s.Hole, s.Shape, kind)) { Status = "That shape has changed since it was shown; the sketches are being read again."; LoadSketches(); return; }
        }
        catch (Exception ex) { Status = $"Could not save the change: {ex.Message}"; return; }
        var changed = s.Shape with { Kind = kind, Picked = true };
        var list = s.Hole == 0 ? _fairways : _sketches.First(k => k.Meta.Hole == s.Hole).Traced!.Shapes;
        if (list.IndexOf(s.Shape) is >= 0 and var i) list[i] = changed;
        else list.Add(changed);
        ShowShape((s.Hole, changed));
    }

    [RelayCommand] private void DoneShape() => ClearShape();
}
