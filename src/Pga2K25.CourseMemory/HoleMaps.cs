using Pga2K25.CompareSaves;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;
using Pga2K25.TerrainMap;
using SkiaSharp;

namespace Pga2K25.CourseMemory;

/// <summary>What to point at on a map.</summary>
/// <param name="Rings">Where the change is: solid for where it is in this save, dashed for where it was or will be.</param>
/// <param name="Width">A fairway width to draw as a bar, edge to edge.</param>
public sealed record Pointers(IReadOnlyList<(Vec2 At, bool Solid)> Rings, (Vec2 Left, Vec2 Right, string Text)? Width = null)
{
    /// <summary>A green's edge: solid for this save, dashed for the earlier one.</summary>
    public IReadOnlyList<(IReadOnlyList<Vec2> Line, bool Solid)> Edges { get; init; } = [];
}

/// <summary>
/// One hole, or a piece of one, drawn in Studio's terrain-map ink and laid left to right as it plays. Two saves drawn
/// with one <see cref="View"/> share the window, the scale, the 0 ft level and the contour interval, so the maps lie over each other.
/// </summary>
sealed class HoleMaps : TerrainInk
{
    const double Yard = 0.9144;
    public const int Width = 1120;
    static readonly SKColor Fairway = SKColor.Parse("#a9c98f"), Mark = SKColor.Parse("#b3261e"), Sand = SKColor.Parse("#e9c46a"), SandEdge = SKColor.Parse("#8a6420");

    /// <param name="Turn">The rotation that lays the hole left to right.</param>
    public sealed record View(Vec2[] Corners, double Turn, int Height, Vec2 Min, Vec2 Max)
    {
        public static View Round(IReadOnlyList<Vec2> points, Vec2 along, double leastAlongYards, double marginYards, double shape)
        {
            var f = along.Normalized(); var side = new Vec2(-f.Z, f.X);
            double On(Vec2 p) => p.X * f.X + p.Z * f.Z; double Off(Vec2 p) => p.X * side.X + p.Z * side.Z;
            double a0 = points.Min(On), a1 = points.Max(On), b0 = points.Min(Off), b1 = points.Max(Off), m = 2 * marginYards * Yard;
            double w = Math.Max(Math.Max(a1 - a0 + m, leastAlongYards * Yard), (b1 - b0 + m) * shape), h = w / shape;
            Vec2 c = f * ((a0 + a1) / 2) + side * ((b0 + b1) / 2);
            Vec2[] corners = [c - f * (w / 2) - side * (h / 2), c + f * (w / 2) - side * (h / 2), c + f * (w / 2) + side * (h / 2), c - f * (w / 2) + side * (h / 2)];
            var pad = new Vec2(10, 10);
            return new(corners, -Math.Atan2(f.Z, f.X) * 180 / Math.PI, (int)Math.Round(Width / shape),
                new Vec2(corners.Min(q => q.X), corners.Min(q => q.Z)) - pad, new Vec2(corners.Max(q => q.X), corners.Max(q => q.Z)) + pad);
        }
    }

    HoleMaps(TerrainMapOptions o, float size) : base(o, size) { }
    protected override bool ShowBadges => false;

    /// <summary>The same view of several saves, as JPEGs in the order given. The last save sets the contours and the 0 ft level.</summary>
    /// <param name="tint">Show on the last map where the ground is higher (red) or lower (blue) than on the first.</param>
    public static List<byte[]> Draw(IReadOnlyList<CourseModel> saves, int hole, View view, Func<int, Pointers> pointers, bool tint = false, float size = 2.1f)
    {
        double ppm = Width / Vec2.Distance(view.Corners[0], view.Corners[1]);
        var o = new TerrainMapOptions
        {
            Terrain = new() { CellMetres = 1, LargeBrushHardness = 0.3 }, PixelsPerMetre = ppm, MinContourSpacingPixels = 7, MaxCorridorLevels = 24,
            ShowSummits = false, ShowDrawnGreenSites = false, TickYards = 50, Shading = ReliefShading.Relief,
        };
        bool Inside(Vec2 p) => Geometry.Contains(view.Corners, p);
        var layers = saves.Select(CourseLayers.From).ToList();
        var last = TerrainSurvey.Build(saves[^1], o, layers[^1], view.Min, view.Max, Inside, null);
        var same = o with { ContourIntervalFeet = last.IntervalFeet };
        var surveys = saves.SkipLast(1).Select((c, i) => TerrainSurvey.Build(c, same, layers[i], view.Min, view.Max, Inside, last.DatumMetres)).Append(last).ToList();
        using var ink = new HoleMaps(o, size);
        return surveys.Select((s, i) => ink.One(s, hole, view, pointers(i), tint && i == surveys.Count - 1 && i > 0 ? surveys[0] : null)).ToList();
    }

    byte[] One(TerrainSurvey s, int hole, View view, Pointers point, TerrainSurvey? against)
    {
        var box = new SKRect(0, 0, Width, view.Height);
        var p = MapProjection.Fit(view.Corners, box, view.Turn, padding: 1.0);
        using var page = new SKBitmap(Width, view.Height);
        using (var canvas = new SKCanvas(page))
        {
            canvas.Clear(Paper);
            DrawShading(canvas, s, p);
            using (var turf = Fill(Fairway.WithAlpha(120)))
                foreach (var f in s.Layers.Fairways) { using var path = p.Path(f, true); canvas.DrawPath(path, turf); }
            DrawFeatures(canvas, s, p);
            DrawShoreline(canvas, s, p);
            if (against is not null) Tint(canvas, s, against, p);
            var here = s.Holes.Where(h => h.Hole.Number == hole).ToList();
            var routes = here.Select(h => h.Route.Select(p.Map).ToArray()).ToList();
            var taken = new List<SKRect>();
            DrawContours(canvas, s, p, box, routes, taken, labelSpacing: 130);
            DrawPaintedWater(canvas, s, p);
            using (var sand = Fill(Sand)) using (var lip = Stroke(SandEdge, 0.7f * _u))
                foreach (var b in s.Layers.MergedBunkers(1)) { using var path = p.Path(b, true); canvas.DrawPath(path, sand); canvas.DrawPath(path, lip); }
            DrawRouting(canvas, here, p, routes, taken);
            foreach (var t in here.SelectMany(h => h.Hole.Tees)) { using var dot = Fill(Ink); canvas.DrawCircle(p.Map(t), 2.2f * _u, dot); }
            DrawPointers(canvas, p, point);
        }
        using var image = SKImage.FromBitmap(page);
        using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 84);
        return jpeg.ToArray();
    }

    void DrawPointers(SKCanvas canvas, MapProjection p, Pointers point)
    {
        using var halo = Stroke(SKColors.White.WithAlpha(210), 3.4f * _u);
        foreach (var (at, solid) in point.Rings)
        {
            using var ring = Stroke(Mark, 1.5f * _u); using var dash = SKPathEffect.CreateDash([4 * _u, 3 * _u], 0);
            if (!solid) ring.PathEffect = dash;
            float r = Math.Max(15 * _u, (float)(12 * p.PointsPerMetre));
            canvas.DrawCircle(p.Map(at), r, halo); canvas.DrawCircle(p.Map(at), r, ring);
        }
        foreach (var (line, solid) in point.Edges)
        {
            using var edge = Stroke(Mark, 1.5f * _u); using var dash = SKPathEffect.CreateDash([4 * _u, 3 * _u], 0);
            if (!solid) edge.PathEffect = dash;
            using var path = p.Path(line, true);
            if (solid) canvas.DrawPath(path, halo);
            canvas.DrawPath(path, edge);
        }
        if (point.Width is not { } w) return;
        SKPoint a = p.Map(w.Left), b = p.Map(w.Right);
        using var bar = Stroke(Mark, 1.6f * _u);
        canvas.DrawLine(a, b, halo); canvas.DrawLine(a, b, bar);
        foreach (var e in new[] { a, b }) canvas.DrawLine(e.X - 5 * _u, e.Y, e.X + 5 * _u, e.Y, bar);
        using var font = new SKFont(_sansBold, 9 * _u) { Subpixel = true }; using var text = Fill(Mark);
        var at2 = new SKPoint(Math.Max(a.X, b.X) + 8 * _u, (a.Y + b.Y) / 2 - 5 * _u);
        canvas.DrawText(w.Text, at2.X, at2.Y, SKTextAlign.Left, font, halo); canvas.DrawText(w.Text, at2.X, at2.Y, SKTextAlign.Left, font, text);
    }

    /// <summary>Ground raised or lowered between the two, in the colours Compare saves uses.</summary>
    static void Tint(SKCanvas canvas, TerrainSurvey s, TerrainSurvey was, MapProjection p)
    {
        var f = s.Field; var px = new SKColor[f.Width * f.Height];
        for (int i = 0; i < px.Length; i++)
        {
            double d = (f.Values[i] - was.Field.Values[i]) * TerrainSurvey.FeetPerMetre;
            px[i] = Math.Abs(d) < SaveComparison.LeastFeet ? SKColors.Transparent : (d > 0 ? SavePictures.Raised : SavePictures.Lowered).WithAlpha((byte)(60 + 110 * Math.Min(1, Math.Abs(d) / SavePictures.FullFeet)));
        }
        using var cells = new SKBitmap(new SKImageInfo(f.Width, f.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul)) { Pixels = px };
        using var image = SKImage.FromBitmap(cells);
        SKPoint o = p.Map(f.Origin), x = p.Map(f.Origin + new Vec2(f.Cell, 0)), z = p.Map(f.Origin + new Vec2(0, f.Cell));
        canvas.Save();
        canvas.Concat(new SKMatrix(x.X - o.X, z.X - o.X, o.X, x.Y - o.Y, z.Y - o.Y, o.Y, 0, 0, 1));
        canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear));
        canvas.Restore();
    }

    // ───────────────────────────── the two pages' views ─────────────────────────────

    /// <summary>The earlier and later map for one question, and what its marks mean.</summary>
    public static (byte[] Before, byte[] After, string Key) ForQuestion(CourseModel before, CourseModel after, Question q)
    {
        var c = q.Lead;
        // A hole that is gone from the later save still has its line in the earlier one.
        var hole = after.Holes.FirstOrDefault(h => h.Number == c.Hole) ?? before.Holes.First(h => h.Number == c.Hole);
        var layout = CourseLayers.From(after.Holes.Contains(hole) ? after : before).Holes.First(h => h.Hole.Number == c.Hole);
        var all = new[] { c }.Concat(q.Also).ToList();
        var points = all.SelectMany(x => x.From is { } f ? new[] { x.At, f } : [x.At]).ToList();
        bool whole = c.Feature == "tee";
        var view = whole ? Whole(layout, points) : View.Round(points, Leg(layout.Route, c.At), 190, 35, 1.55);

        bool width = c.Feature == "fairway";
        bool green = c.Feature == "green";
        var edges = green ? new[] { before, after }.Select(m => GreenOutline.Resolve(m, m.Holes.First(h => h.Number == c.Hole)).Points).ToArray() : [];
        var fairways = new[] { FairwayArea.From(before), FairwayArea.From(after) };
        Pointers Point(int i)
        {
            if (width) return new([], Bar(fairways[i], layout.Route, c.At));
            if (c.Kind == ChangeKind.Ground) return new([]);
            if (green) return new([]) { Edges = i == 0 ? [(edges[0], true)] : [(edges[0], false), (edges[1], true)] };
            var rings = new List<(Vec2, bool)>();
            if (c.From is { } f && Vec2.Distance(f, c.At) > 2) { rings.Add((f, i == 0)); if (i == 1) rings.Add((c.At, true)); }
            else rings.Add((c.At, c.Kind switch { ChangeKind.BunkerAdded => i == 1, ChangeKind.BunkerRemoved => i == 0, _ => true }));
            return new(rings);
        }
        bool ground = all.Any(x => x.Kind == ChangeKind.Ground);
        var maps = Draw([before, after], c.Hole, view, Point, ground, whole ? 2.1f : 2.9f);
        var key = new List<string>();
        if (width) key.Add("The red bar is the fairway width at the same spot in both saves.");
        else if (green) key.Add("Solid line: the edge of the green in that save. Dashed line: the old edge.");
        else if (c.Kind != ChangeKind.Ground) key.Add(c.From is not null && Vec2.Distance(c.From.Value, c.At) > 2 ? "Solid ring: where it is in that save. Dashed ring: where it was." : c.Kind is ChangeKind.BunkerAdded or ChangeKind.BunkerRemoved ? "Solid ring: the bunker. Dashed ring: the same spot without it." : "The ring marks the change.");
        if (ground) key.Add("On the later map, red ground was raised and blue ground was lowered.");
        return (maps[0], maps[1], string.Join(" ", key));
    }

    /// <summary>A whole hole in each save, one window for all.</summary>
    public static List<byte[]> ForMakingOf(IReadOnlyList<CourseModel> saves, int hole, Func<int, IEnumerable<Vec2>> marks)
    {
        var layouts = saves.Select(s => CourseLayers.From(s).Holes.First(h => h.Hole.Number == hole)).ToList();
        return Draw(saves, hole, Whole(layouts[^1], layouts.SelectMany(l => l.Route.Concat(l.Hole.Tees)).ToList()), i => new(marks(i).Select(at => (at, true)).ToList()));
    }

    static View Whole(HoleLayout layout, IReadOnlyList<Vec2> more) =>
        View.Round(layout.Route.Concat(layout.Hole.Tees).Concat(more).ToList(), layout.Route[^1] - layout.Route[0], 120, 35, 2.1);

    static Vec2 Leg(IReadOnlyList<Vec2> line, Vec2 at)
    {
        int best = 1; double d = double.MaxValue;
        for (int i = 1; i < line.Count; i++) if (ChangeFinder.Apart([line[i - 1], line[i]], at) is var e && e < d) { d = e; best = i; }
        return line[best] - line[best - 1];
    }

    static (Vec2, Vec2, string)? Bar(FairwayArea f, IReadOnlyList<Vec2> line, Vec2 at)
    {
        var dir = Leg(line, at).Normalized(); var across = new Vec2(-dir.Z, dir.X);
        return f.RunAcross(at, across) is { } r ? (at + across * r.Lo, at + across * r.Hi, $"{(r.Hi - r.Lo) / Yard:0} yds") : null;
    }
}
