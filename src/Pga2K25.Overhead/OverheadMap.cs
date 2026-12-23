using System.Text.Json.Nodes;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.HoleSim;
using Pga2K25.Maps;
using Pga2K25.TerrainMap;
using SkiaSharp;

namespace Pga2K25.Overhead;

/// <summary>
/// The ground an overhead playthrough is played over: the course's surfaces as outlines, 2 ft contours, a shaded relief
/// picture and a coarse grid of heights, for a window round the holes played. Page axes are metres from the window's
/// north-west corner, x east and y south (game east is −X, north −Z).
/// </summary>
public sealed class OverheadMap
{
    const double Foot = 0.3048;

    readonly TerrainSurvey _survey;
    readonly CourseLayers _layers;
    readonly CourseModel _course;
    readonly Vec2 _min, _max;

    public double Width => _max.X - _min.X;
    public double Depth => _max.Z - _min.Z;

    OverheadMap(CourseModel course, CourseLayers layers, TerrainSurvey survey, Vec2 min, Vec2 max)
    {
        _course = course; _layers = layers; _survey = survey; _min = min; _max = max;
    }

    /// <summary>The window takes in every hole's tees, pins and line of play and every shot, plus the margin.</summary>
    public static OverheadMap Build(CourseModel course, IReadOnlyList<OverheadHole> holes, OverheadOptions options)
    {
        var layers = CourseLayers.From(course);
        var pts = holes.SelectMany(h => h.Ways.SelectMany(w => w.Plan.Shots.SelectMany(s => new[] { s.From, s.Land, s.Finish })))
            .Concat(layers.Holes.Where(l => holes.Any(h => h.Number == l.Hole.Number)).SelectMany(l => l.Route.Concat(l.Hole.Tees).Concat(l.Hole.Pins))).ToList();
        double m = options.MarginMetres;
        var min = new Vec2(pts.Min(p => p.X) - m, pts.Min(p => p.Z) - m);
        var max = new Vec2(pts.Max(p => p.X) + m, pts.Max(p => p.Z) + m);
        var survey = TerrainSurvey.Build(course, new TerrainMapOptions
        {
            Terrain = new TerrainModelOptions { CellMetres = options.CellMetres, LargeBrushHardness = 0.3 }, SmoothMetres = 0.8, MarginMetres = m,
            ShowSummits = false, MinContourSpacingPixels = 0, ContourIntervalFeet = 2,
        }, layers, min, max, _ => true, datumMetres: null);
        return new OverheadMap(course, layers, survey, min, max);
    }

    /// <summary>A world point on the page, to the centimetre.</summary>
    public (double X, double Y) ToPage(Vec2 p) => (Math.Round(_max.X - p.X, 2), Math.Round(p.Z - _min.Z, 2));

    public JsonArray Point(Vec2 p) { var (x, y) = ToPage(p); return [x, y]; }

    static JsonArray Points(OverheadMap map, IEnumerable<Vec2> pts, int digits)
    {
        var a = new JsonArray();
        foreach (var p in pts) { a.Add(Math.Round(map._max.X - p.X, digits)); a.Add(Math.Round(p.Z - map._min.Z, digits)); }
        return a;
    }

    /// <summary>Points as one flat list, x then y, to the centimetre (putts).</summary>
    public JsonArray Path(IEnumerable<Vec2> pts) => Points(this, pts, 2);

    JsonArray Outline(IReadOnlyList<Vec2> pts, double tolerance) => Points(this, Thin(pts, tolerance), 1);

    bool Inside(Vec2 p) => p.X > _min.X && p.X < _max.X && p.Z > _min.Z && p.Z < _max.Z;

    /// <summary>Fewer points for the same line: any left out lies within <paramref name="tolerance"/> metres of it (Douglas–Peucker).</summary>
    public static List<Vec2> Thin(IReadOnlyList<Vec2> line, double tolerance)
    {
        if (line.Count < 3) return [.. line];
        var keep = new bool[line.Count]; keep[0] = keep[^1] = true;
        var spans = new Stack<(int From, int To)>(); spans.Push((0, line.Count - 1));
        while (spans.Count > 0)
        {
            var (from, to) = spans.Pop();
            if (to - from < 2) continue;
            var a = line[from]; var d = line[to] - a; double len = d.Length, far = -1; int at = -1;
            for (int i = from + 1; i < to; i++)
            {
                var e = line[i] - a;
                double off = len < 1e-6 ? e.Length : Math.Abs(e.X * d.Z - e.Z * d.X) / len;   // a closed ring starts where it ends
                if (off > far) { far = off; at = i; }
            }
            if (far <= tolerance) continue;
            keep[at] = true; spans.Push((from, at)); spans.Push((at, to));
        }
        return line.Where((_, i) => keep[i]).ToList();
    }

    /// <summary>The hole a surface belongs to: the one whose line of play most of its outline is nearest.</summary>
    int Owner(IReadOnlyList<Vec2> ring) => _layers.Holes.Where(h => h.Route.Count > 1)
        .MinBy(h => ring.Average(p => Off(h.Route, p)))?.Hole.Number ?? 0;

    static double Off(IReadOnlyList<Vec2> route, Vec2 p)
    {
        double best = double.MaxValue;
        for (int i = 1; i < route.Count; i++)
        {
            var d = route[i] - route[i - 1]; var e = p - route[i - 1];
            double t = Math.Clamp((e.X * d.X + e.Z * d.Z) / Math.Max(1e-9, d.X * d.X + d.Z * d.Z), 0, 1);
            best = Math.Min(best, Vec2.Distance(p, route[i - 1] + d * t));
        }
        return best;
    }

    /// <summary>The map's data for the page.</summary>
    public JsonObject Json(IReadOnlySet<int> played)
    {
        var shapes = new JsonArray();
        void Shape(string kind, int hole, IEnumerable<IReadOnlyList<Vec2>> rings, double tolerance)
        {
            var parts = new JsonArray(rings.Select(r => (JsonNode)Outline(r, tolerance)).ToArray());
            shapes.Add(new JsonObject { ["k"] = kind, ["h"] = hole, ["p"] = parts });
        }
        bool Shows(IReadOnlyList<Vec2> ring) => ring.Count >= 3 && ring.Any(Inside);
        void Each(string kind, IEnumerable<IReadOnlyList<Vec2>> rings, double tolerance) { foreach (var r in rings.Where(Shows)) Shape(kind, Owner(r), [r], tolerance); }

        // Fairway pieces that touch are one fairway, hole by hole, as the Field Guide maps draw them.
        foreach (var hole in _layers.Fairways.Where(Shows).GroupBy(Owner))
            Shape("fairway", hole.Key, ShapeMerger.Merge(hole.Select(f => (IReadOnlyList<Vec2>)f).ToList(), [], [], closeRadius: 0.3, smooth: 0.4, cell: 0.5), 0.12);
        var fairways = _layers.Fairways.ToHashSet();
        Each("rough", _layers.Grass.Where(g => !fairways.Contains(g)), 0.3);
        Each("green", _layers.Greens, 0.12);
        // Bunkers merge into rings with islands, so each hole's go together and fill even-odd.
        foreach (var hole in _layers.MergedBunkers(10).Where(Shows).GroupBy(Owner)) Shape("bunker", hole.Key, hole, 0.12);
        Each("waste", _layers.WasteAreas, 0.3);
        foreach (var area in _layers.WaterAreas.Concat(_layers.WaterWalls).Where(Shows)) Shape("water", 0, [area], 0.2);
        foreach (var body in _survey.InlandWater?.Bodies ?? []) if (body.Shores.Any(Shows)) Shape("water", 0, body.Shores.Where(s => s.Count >= 3), 0.2);

        JsonArray Ribbons(IEnumerable<Ribbon> ribbons) => new(ribbons.Where(r => r.Points.Count > 1 && r.Points.Any(Inside))
            .Select(r => (JsonNode)new JsonObject { ["w"] = Math.Round(r.Width, 1), ["p"] = Outline(r.Points, 0.2) }).ToArray());

        var trees = new JsonArray();
        foreach (var o in _course.PlacedObjects.Where(o => Inside(o.Position)))
        {
            bool tree = Landscape.IsTree(o);
            if (!tree && !Landscape.IsBush(o)) continue;
            trees.Add(Math.Round(_max.X - o.Position.X, 1)); trees.Add(Math.Round(o.Position.Z - _min.Z, 1));
            trees.Add(Math.Round(Math.Clamp(o.Scale * 1.8, tree ? 2.4 : 1.1, 6), 1));
        }

        var others = new JsonArray(_layers.Holes.Where(h => !played.Contains(h.Hole.Number) && h.Route.Count > 0 && Inside(h.Route[^1]))
            .Select(h => (JsonNode)new JsonObject { ["n"] = h.Hole.Number, ["green"] = Point(h.Route[^1]) }).ToArray());

        return new JsonObject
        {
            ["w"] = Math.Round(Width, 2), ["h"] = Math.Round(Depth, 2), ["shapes"] = shapes, ["paths"] = Ribbons(_layers.Paths.Concat(_layers.Roads)),
            ["streams"] = Ribbons(_layers.WaterRibbons), ["trees"] = trees, ["contours"] = Contours(), ["others"] = others,
            ["grid"] = Heights(), ["picture"] = Picture(),
        };
    }

    /// <summary>
    /// The contours. On steep ground the relief already tells the story and the lines would run together, so they are left
    /// out there: 2 ft lines where the ground is steeper than 42%, every fifth line where it is steeper than 85%.
    /// </summary>
    JsonArray Contours()
    {
        var lines = new JsonArray();
        foreach (var c in _survey.Contours.Where(c => c.Points.Count > 5))
        {
            double steepest = c.Index ? 0.85 : 0.42; var run = new List<Vec2>();
            foreach (var p in c.Points)
                if (_survey.Field.Gradient(p).Length > steepest || _survey.IsWater(_survey.Field.Sample(p) - 0.05)) End(); else run.Add(p);
            End();
            void End()
            {
                if (run.Count > 16) lines.Add(new JsonObject { ["i"] = c.Index ? 1 : 0, ["p"] = Outline(run, 0.2) });
                run = [];
            }
        }
        return lines;
    }

    /// <summary>Ground heights every 4 m, feet, for the ball's readout.</summary>
    JsonObject Heights()
    {
        const double step = 4;
        int w = (int)(Width / step) + 1, h = (int)(Depth / step) + 1; var z = new JsonArray();
        for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) z.Add(Math.Round(_survey.Feet(new Vec2(_max.X - i * step, _min.Z + j * step)), 1));
        return new JsonObject { ["w"] = w, ["h"] = h, ["step"] = step, ["z"] = z };
    }

    /// <summary>Ground height along a hole's line of play, every 4 yds, feet above its first point.</summary>
    public JsonArray Profile(IReadOnlyList<Vec2> route)
    {
        var line = new RouteFrame(route); double start = _survey.Field.Sample(route[0]); var z = new JsonArray();
        for (double y = 0; y <= line.LengthMetres / 0.9144; y += 4) z.Add(Math.Round((_survey.Field.Sample(line.PointAt(y * 0.9144)) - start) / Foot, 1));
        return z;
    }

    /// <summary>Where the relief and sea pictures lie on the page: the replayed ground reaches a little past the window.</summary>
    JsonArray Picture()
    {
        var f = _survey.Field; var first = f.CellCentre(0, 0); var last = f.CellCentre(f.Width - 1, f.Height - 1);
        return [Math.Round(_max.X - last.X - f.Cell / 2, 2), Math.Round(first.Z - f.Cell / 2 - _min.Z, 2), Math.Round(f.Width * f.Cell, 2), Math.Round(f.Height * f.Cell, 2)];
    }

    /// <summary>
    /// The shaded relief, one pixel a cell with north up: brown shade and warm light as see-through colour, lit from the
    /// page's upper left, with heights exaggerated 2.6 times so that gentle golf ground reads.
    /// </summary>
    public byte[] ReliefWebp()
    {
        const double exaggerate = 2.6;
        var f = _survey.Field; int w = f.Width, h = f.Height;
        double lz = Math.Sin(Math.PI / 4), lx = -Math.Cos(Math.PI / 4) / Math.Sqrt(2), ly = lx;
        return Paint(w, h, (i, j) =>
        {
            if (_survey.IsWater(f[i, j])) return SKColors.Transparent;
            int a = Math.Max(0, i - 1), b = Math.Min(w - 1, i + 1), c = Math.Max(0, j - 1), d = Math.Min(h - 1, j + 1);
            double gx = -(f[b, j] - f[a, j]) / ((b - a) * f.Cell) * exaggerate, gy = (f[i, d] - f[i, c]) / ((d - c) * f.Cell) * exaggerate;
            double shade = (-gx * lx - gy * ly + lz) / Math.Sqrt(gx * gx + gy * gy + 1) / lz - 1;
            return shade < 0 ? new SKColor(70, 58, 38, (byte)Math.Clamp(-shade * 210, 0, 150)) : new SKColor(255, 253, 244, (byte)Math.Clamp(shade * 300, 0, 170));
        }, 82);
    }

    /// <summary>The sea as a flat picture, or null when it doesn't reach the window.</summary>
    public byte[]? SeaWebp()
    {
        var f = _survey.Field; bool any = false;
        var picture = Paint(f.Width, f.Height, (i, j) => { bool wet = _survey.IsWater(f[i, j]); any |= wet; return wet ? new SKColor(186, 202, 195) : SKColors.Transparent; }, 82);
        return any ? picture : null;
    }

    static byte[] Paint(int w, int h, Func<int, int, SKColor> colour, int quality)
    {
        var pixels = new SKColor[w * h];
        for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) pixels[j * w + w - 1 - i] = colour(i, j);
        using var bitmap = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Unpremul)) { Pixels = pixels };
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Webp, quality);
        return data.ToArray();
    }
}
