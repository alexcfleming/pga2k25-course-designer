using System.Globalization;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// The OCM Style scorecard map (6.5), inspired by OCM Golf's construction plans: a full-bleed plan with the scorecard laid
/// on top. Flat colour inside a fine ink line, woods as one mass with a hard black shadow, and contours in feet running over
/// turf, woods and water alike. An off-white card and a white title plate, both edged with a comb of short ticks, sit in the
/// corners the golf leaves free. 17 × 11 in landscape; page units are 1/100 in. Every sheet prints
/// "Inspired by OCM Golf"; none of OCM's artwork, lettering or marks is used.
/// </summary>
public sealed class OcmPlanRenderer : IDisposable
{
    public const float PageW = 1700, PageH = 1100;
    public const string StyleCredit = "Inspired by OCM Golf";
    const double FeetPerMetre = 1 / 0.3048, YardsPerMetre = 1 / 0.9144;

    // Measured from the reference sheets.
    public static readonly SKColor Native = SKColor.Parse("#DACFB9"), Fairway = SKColor.Parse("#81BF8C"), Rough = SKColor.Parse("#7DA886"),
        Green = SKColor.Parse("#C5E0B5"), Sand = SKColor.Parse("#F3F0DD"), Wood = SKColor.Parse("#617F3B"), Water = SKColor.Parse("#AEE0DF"),
        Scrub = SKColor.Parse("#A79F92"), Panel = SKColor.Parse("#EDECE8"), Road = SKColor.Parse("#EEEEEC"), Roof = SKColor.Parse("#D3D3D1"),
        Ink = SKColors.Black, Muted = SKColor.Parse("#6B665E");

    /// <summary>With fewer trees than this in view, the bushes are drawn as woods too.</summary>
    public const int FewTrees = 300;
    /// <summary>Painted waste covering more than this share of the land in view is the site's ground, not scrub on it.</summary>
    public const double ScrubShareLimit = 0.35;
    /// <summary>Waste within this many metres of a line of play is drawn as scrub.</summary>
    const double ScrubReachMetres = 25;
    /// <summary>Gap (m) up to which bunker pieces join, unless the course's Bunker merge is smaller: this style shows ragged sand edges.</summary>
    const double BunkerMergeMetres = 4;
    /// <summary>Islands in the sand under this many square metres are filled.</summary>
    const double SandIslandSquareMetres = 90;
    /// <summary>The plot runs ±1000 m; past it the ground carries on at its edge height.</summary>
    const double PlotEdge = 990;
    /// <summary>Closed contours shorter than this (m) are specks and are left out.</summary>
    const double SpeckMetres = 45;
    const double MinSeaSquareMetres = 2000;
    const float Margin = 12, BoxGap = 26, BoxClear = 14;

    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly ScorecardMapOptions _o;
    readonly SKTypeface _black, _swash, _italic;
    readonly List<Hole> _holes;

    public SKSize Page { get; } = new(PageW, PageH);
    public SKRect Frame { get; } = new(Margin, Margin, PageW - Margin, PageH - Margin);
    public SKRect CardBox { get; }
    public SKRect TitleBox { get; }
    public MapProjection Projection { get; }
    /// <summary>The contour interval in feet; every fifth line is heavier and labelled.</summary>
    public double IntervalFeet { get; }
    /// <summary>Contour lines in world metres with their height in feet.</summary>
    public IReadOnlyList<(List<Vec2> Line, double Feet, bool Major)> Contours { get; }
    /// <summary>The sea's outlines (fill even-odd); empty inland.</summary>
    public IReadOnlyList<List<Vec2>> Sea { get; }
    /// <summary>The line under the course name: the subtitle when one is set, else what kind of course it is.</summary>
    public string CourseLine { get; }
    /// <summary>Dotted lines of play, as OCM draws a short course; solid on 18 holes.</summary>
    public bool Dotted => _holes.Count < 18;

    public OcmPlanRenderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options;
        _holes = course.Holes.OrderBy(h => h.Number).ToList();
        CourseLine = string.IsNullOrWhiteSpace(options.Subtitle) || options.Subtitle == new ScorecardMapOptions().Subtitle
            ? DefaultCourseLine(_holes) : options.Subtitle.Trim();
        (Projection, CardBox, TitleBox) = Place();

        var field = Ground(course, Projection, Page, out var heights);
        double sea = TerrainReplay.DetectSeaLevel(course) + 0.05;
        Sea = SeaRings(field, heights, sea);
        (Contours, IntervalFeet) = TraceContours(field, heights, sea);

        _black = Variable("artisan", "Montserrat[wght].ttf", 900, "Arial Black", SKFontStyle.Bold);
        _swash = Bundled("ocm", "BerkshireSwash-Regular.ttf") ?? SKTypeface.FromFamilyName("Georgia", SKFontStyle.BoldItalic);
        _italic = Variable("ocm", "Gelasio-Italic[wght].ttf", 700, "Georgia", SKFontStyle.BoldItalic);
    }

    public void Dispose() { _black.Dispose(); _swash.Dispose(); _italic.Dispose(); }

    static SKTypeface? Bundled(string family, string file)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", family, file);
        return File.Exists(path) ? SKTypeface.FromFile(path) : null;
    }

    internal static SKTypeface Variable(string family, string file, float weight, string fallback, SKFontStyle style) =>
        ScorecardMapRenderer.Weight(Bundled(family, file), weight) ?? SKTypeface.FromFamilyName(fallback, style);

    static string DefaultCourseLine(List<Hole> holes) =>
        holes.Count == 18 ? "Full Course"
        : holes.Count > 0 && holes.Average(h => h.Par) < 3.5 ? "Short Course"
        : holes.Count > 0 ? $"{holes.Count}-Hole Course" : "Site Plan";

    // ---- fitting the course round the boxes -----------------------------------------------------------------------

    bool TwoColumns => _holes.Count > 10;
    SKSize CardSize => new(TwoColumns ? 400 : 250, 160 + 21 * (TwoColumns ? Math.Max(10, _holes.Count - 9 + 2) : _holes.Count + 1) - (_holes.Count == 0 ? 71 : 0));
    static readonly SKSize TitleSize = new(290, 96);

    /// <summary>Corner 0 bottom left, 1 bottom right, 2 top left, 3 top right.</summary>
    SKRect Corner(int corner, SKSize size)
    {
        float x = corner is 0 or 2 ? Frame.Left + BoxGap : Frame.Right - BoxGap - size.Width;
        float y = corner is 2 or 3 ? Frame.Top + BoxGap : Frame.Bottom - BoxGap - size.Height;
        return SKRect.Create(x, y, size.Width, size.Height);
    }

    /// <summary>What must stay clear of the boxes: lines of play, tees, and the greens, fairways and bunkers near play.</summary>
    internal static List<Vec2> GolfPoints(CourseLayers layers)
    {
        const double step = 15;
        var pts = new List<Vec2>();
        void Along(Vec2 a, Vec2 b)
        {
            int n = Math.Max(1, (int)Math.Ceiling(Vec2.Distance(a, b) / step));
            for (int i = 0; i <= n; i++) pts.Add(a + (b - a) * (i / (double)n));
        }
        foreach (var h in layers.Holes)
        {
            for (int i = 1; i < h.Route.Count; i++) Along(h.Route[i - 1], h.Route[i]);
            pts.AddRange(h.Hole.Tees);
        }
        foreach (var ring in layers.Greens.Concat(layers.Fairways).Concat(layers.BunkerAreas).Where(r => r.Count >= 3))
        {
            if (layers.Holes.Count > 0 && !ring.Any(p => layers.DistanceToPlay(p) <= 40)) continue;
            for (int i = 0; i < ring.Count; i++)
                if (Vec2.Distance(ring[i], ring[(i + 1) % ring.Count]) > step) Along(ring[i], ring[(i + 1) % ring.Count]); else pts.Add(ring[i]);
        }
        if (pts.Count == 0) pts.AddRange(layers.Grass.SelectMany(g => g));
        if (pts.Count == 0) pts.AddRange([new Vec2(-500, -300), new Vec2(500, 300)]);
        // One point per 8 m square is plenty to keep a box clear.
        return pts.GroupBy(p => ((int)Math.Floor(p.X / 8), (int)Math.Floor(p.Z / 8))).Select(g => g.First()).ToList();
    }

    /// <summary>
    /// The largest scale, over every turn within 90° of north-up and every pair of corners, at which no golf lies under a
    /// box; at that scale, the most central position. A course that can't clear them at 60% keeps its full size.
    /// </summary>
    (MapProjection, SKRect Card, SKRect Title) Place()
    {
        var pts = GolfPoints(_layers);
        var play = SKRect.Inflate(Frame, -40, -40);
        (int Card, int Title)[] corners = [(0, 3), (1, 2), (0, 2), (1, 3), (2, 3), (3, 2), (2, 1), (3, 0)];
        var mid = new SKPoint(PageW / 2, PageH / 2);
        IEnumerable<double> turns = _o.AutoRotate ? Enumerable.Range(-9, 19).Select(i => i * 10.0).OrderBy(Math.Abs) : new[] { 0.0 };
        float bestScale = 0; double bestTurn = 0; Vec2 bestCentre = default; var bestAt = mid; var bestCorners = corners[0];
        foreach (double turn in turns)
        {
            var full = MapProjection.Fit(pts, play, MapProjection.NorthUpRotation + turn, 1.0);
            var centre = full.Unmap(mid);
            var page = pts.Select(full.Map).ToArray();
            for (float s = 1; s > 0.6f && full.PointsPerMetre * s > bestScale * 1.001f; s -= 0.02f)
            {
                var at = page.Select(p => new SKPoint(mid.X + (p.X - mid.X) * s, mid.Y + (p.Y - mid.Y) * s)).ToArray();
                float left = play.Left - at.Min(p => p.X), right = play.Right - at.Max(p => p.X);
                float top = play.Top - at.Min(p => p.Y), bottom = play.Bottom - at.Max(p => p.Y);
                float nearest = float.MaxValue;
                foreach (var pair in corners)
                {
                    var a = SKRect.Inflate(Corner(pair.Card, CardSize), BoxClear, BoxClear);
                    var b = SKRect.Inflate(Corner(pair.Title, TitleSize), BoxClear, BoxClear);
                    for (float dx = left; dx <= right + 0.5f; dx += 12)
                        for (float dy = top; dy <= bottom + 0.5f; dy += 12)
                        {
                            float off = dx * dx + dy * dy;
                            if (off >= nearest || !Clear(at, dx, dy, a, b)) continue;
                            nearest = off;
                            (bestScale, bestTurn, bestCentre, bestAt, bestCorners) = (full.PointsPerMetre * s, turn, centre, new SKPoint(mid.X + dx, mid.Y + dy), pair);
                        }
                }
                if (nearest < float.MaxValue) break;
            }
        }
        var projection = bestScale > 0
            ? MapProjection.Place(MapProjection.NorthUpRotation + bestTurn, bestCentre, bestScale, bestAt)
            : MapProjection.Fit(pts, play, _o.AutoRotate ? MapProjection.BestRotation(pts, play) : MapProjection.NorthUpRotation, 1.0);
        return (projection, Corner(bestCorners.Card, CardSize), Corner(bestCorners.Title, TitleSize));
    }

    static bool Clear(SKPoint[] pts, float dx, float dy, SKRect a, SKRect b)
    {
        foreach (var p in pts)
        {
            float x = p.X + dx, y = p.Y + dy;
            if (a.Contains(x, y) || b.Contains(x, y)) return false;
        }
        return true;
    }

    // ---- the ground -----------------------------------------------------------------------------------------------

    /// <summary>The replayed ground under the whole page, with 40 m to spare, held at the plot's edge height past the plot.</summary>
    internal static Heightfield Ground(CourseModel course, MapProjection projection, SKSize page, out double[] heights)
    {
        var corners = new[] { new SKPoint(0, 0), new SKPoint(page.Width, 0), new SKPoint(0, page.Height), new SKPoint(page.Width, page.Height) }.Select(projection.Unmap).ToList();
        var min = new Vec2(corners.Min(c => c.X) - 40, corners.Min(c => c.Z) - 40);
        var max = new Vec2(corners.Max(c => c.X) + 40, corners.Max(c => c.Z) + 40);
        var field = TerrainReplay.Build(course, min, max, new TerrainModelOptions { CellMetres = 2, LargeBrushHardness = 0.3 });
        var z = new double[field.Width * field.Height];
        Parallel.For(0, field.Height, iz =>
        {
            for (int ix = 0; ix < field.Width; ix++)
            {
                var c = field.CellCentre(ix, iz);
                z[iz * field.Width + ix] = field.Sample(new Vec2(Math.Clamp(c.X, -PlotEdge, PlotEdge), Math.Clamp(c.Z, -PlotEdge, PlotEdge)));
            }
        });
        heights = z;
        return field;
    }

    internal static List<List<Vec2>> SeaRings(Heightfield field, double[] heights, double sea)
    {
        if (!heights.Any(h => h <= sea)) return [];
        // The rim (off the page) is raised, so sea that runs off the sheet still closes into a ring.
        var z = (double[])heights.Clone();
        int w = field.Width, h = field.Height;
        for (int x = 0; x < w; x++) z[x] = z[(h - 1) * w + x] = sea + 1;
        for (int y = 0; y < h; y++) z[y * w] = z[y * w + w - 1] = sea + 1;
        return MarchingSquares.Trace(field, z, Everywhere(z.Length), sea).Where(r => r.Count >= 4 && Geometry.Area(r) >= MinSeaSquareMetres).ToList();
    }

    static bool[] Everywhere(int n) { var m = new bool[n]; Array.Fill(m, true); return m; }

    /// <summary>Contours in feet. The interval gives no more than 40 lines over the relief along the holes.</summary>
    (List<(List<Vec2>, double, bool)>, double) TraceContours(Heightfield field, double[] heights, double sea)
    {
        var along = _layers.Holes.SelectMany(h => h.Route.Concat(h.Hole.Tees)).Select(field.Sample).ToList();
        double relief = (along.Count > 0 ? along.Max() - along.Min() : heights.Max() - heights.Min()) * FeetPerMetre;
        double step = new double[] { 1, 2, 5, 10, 20 }.FirstOrDefault(s => relief / s <= 40, 40);
        double lo = Math.Max(heights.Min(), sea) * FeetPerMetre, hi = heights.Max() * FeetPerMetre;
        var all = Everywhere(heights.Length);
        int first = (int)Math.Floor(lo / step) + 1, count = Math.Max(0, (int)Math.Floor(hi / step) - first + 1);
        var levels = new List<(List<Vec2>, double, bool)>[count];
        Parallel.For(0, count, i =>
        {
            int n = first + i;
            levels[i] = MarchingSquares.Trace(field, heights, all, n * step / FeetPerMetre).Where(l => !IsSpeck(l)).Select(l => (l, n * step, n % 5 == 0)).ToList();
        });
        return (levels.SelectMany(l => l).ToList(), step);
    }

    static bool IsSpeck(List<Vec2> line)
    {
        if (line.Count < 2) return true;
        if (Vec2.Distance(line[0], line[^1]) > 0.01) return false;
        double length = 0;
        for (int i = 1; i < line.Count && length < SpeckMetres; i++) length += Vec2.Distance(line[i - 1], line[i]);
        return length < SpeckMetres;
    }

    // ---- drawing --------------------------------------------------------------------------------------------------

    static SKPaint Fill(SKColor c) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Fill };
    static SKPaint Stroke(SKColor c, float w) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = w, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };

    SKPath PathOf(IEnumerable<IReadOnlyList<Vec2>> rings, bool evenOdd = true)
    {
        using var b = new SKPathBuilder { FillType = evenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding };
        foreach (var r in rings.Where(r => r.Count >= 3)) Projection.AddPolyline(b, r, true);
        return b.Detach();
    }

    static void Shape(SKCanvas canvas, SKPath path, SKColor fill, float edge)
    {
        using (var f = Fill(fill)) canvas.DrawPath(path, f);
        using var e = Stroke(Ink, edge); canvas.DrawPath(path, e);
    }

    static List<List<Vec2>> Smooth(IEnumerable<List<Vec2>> shapes) =>
        ShapeMerger.Merge(shapes.Where(s => s.Count >= 3).Select(s => (IReadOnlyList<Vec2>)s).ToList(), [], [], closeRadius: 0.3, smooth: 1.2, cell: 0.5);

    public void Draw(SKCanvas canvas)
    {
        canvas.Clear(SKColors.White);
        canvas.Save();
        canvas.ClipRect(Frame);
        using (var f = Fill(Native)) canvas.DrawRect(Frame, f);

        using var greens = PathOf(_layers.Greens, evenOdd: false);
        using var sand = PathOf(WithoutIslands(_layers.MergedBunkers(_o.MergeBunkers ? Math.Min(BunkerMergeMetres, _o.BunkerMergeMetres) : 1), SandIslandSquareMetres));
        using (var sea = PathOf(Sea)) Shape(canvas, sea, Water, 1.3f);
        DrawScrub(canvas);
        using (var rough = PathOf(Smooth(_layers.Grass))) Shape(canvas, rough, Rough, 0.5f);
        using (var fairways = PathOf(Smooth(_layers.Fairways))) Shape(canvas, fairways, Fairway, 0.9f);
        DrawWater(canvas);
        DrawTees(canvas);
        Shape(canvas, greens, Green, 0.9f);
        Shape(canvas, sand, Sand, 0.7f);
        DrawWoods(canvas, greens, sand);
        DrawContours(canvas);
        if (_o.ShowPaths) DrawPaths(canvas);
        DrawBuildings(canvas);
        DrawContourLabels(canvas);
        DrawPlay(canvas);
        canvas.Restore();

        DrawFrame(canvas);
        DrawCard(canvas);
        DrawTitle(canvas);
    }

    void DrawContours(SKCanvas canvas)
    {
        using var minorLines = new SKPathBuilder(); using var majorLines = new SKPathBuilder();
        foreach (var (line, _, isMajor) in Contours) Projection.AddPolyline(isMajor ? majorLines : minorLines, line, false, tolerance: 0.2f);
        using var minor = minorLines.Detach(); using var major = majorLines.Detach();
        using (var s = Stroke(Ink.WithAlpha(62), 0.45f)) canvas.DrawPath(minor, s);
        using (var s = Stroke(Ink.WithAlpha(130), 0.65f)) canvas.DrawPath(major, s);
    }

    /// <summary>Painted waste as warm grey scrub, unless it covers so much that it is the site's ground.</summary>
    void DrawScrub(SKCanvas canvas)
    {
        if (_layers.WasteAreas.Count + _layers.WasteRibbons.Count + _layers.WasteBrushes.Count == 0) return;
        // Only the waste by the holes: designers also dab it round roads and the plot's edges, which reads as stray blobs here.
        var near = _layers.RoutedOnly(ScrubReachMetres);
        var rings = WithoutIslands(ShapeMerger.Merge(near.WasteAreas, near.WasteRibbons, near.WasteBrushes, closeRadius: 12, smooth: 4, cell: 1), 400)
            .Where(r => Geometry.Area(r) >= 150).ToList();
        using var path = PathOf(rings);
        const float grid = 10;
        int land = 0, waste = 0;
        using (var sea = PathOf(Sea))
            for (float y = Frame.Top; y < Frame.Bottom; y += grid)
                for (float x = Frame.Left; x < Frame.Right; x += grid)
                    if (!sea.Contains(x, y)) { land++; if (path.Contains(x, y)) waste++; }
        if (waste <= land * ScrubShareLimit) Shape(canvas, path, Scrub, 0.6f);
    }

    void DrawWater(SKCanvas canvas)
    {
        using (var water = PathOf(_layers.WaterAreas.Concat(_layers.WaterWalls).Concat(_layers.WaterBodies.SelectMany(b => b)))) Shape(canvas, water, Water, 1.1f);
        foreach (var r in _layers.TrimToPlay(_layers.WaterRibbons, 60))
        {
            using var path = Projection.Path(r.Points, false);
            float w = Math.Max(1.5f, (float)r.Width * Projection.PointsPerMetre);
            using (var bank = Stroke(Ink, w + 1.8f)) canvas.DrawPath(path, bank);
            using (var fill = Stroke(Water, w)) canvas.DrawPath(path, fill);
        }
    }

    /// <summary>A rectangle at every tee spot, turned to face the hole's first aim point.</summary>
    void DrawTees(SKCanvas canvas)
    {
        float k = Projection.PointsPerMetre, a = Math.Max(6 * k, 5), b = Math.Max(4 * k, 3.4f);
        using var fill = Fill(Fairway); using var edge = Stroke(Ink, 0.6f);
        var pad = new SKRect(-a, -b, a, b);
        foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2))
            foreach (var tee in h.Hole.Tees)
            {
                var at = Projection.Map(tee); var aim = Projection.Map(h.Route[1]);
                canvas.Save();
                canvas.Translate(at.X, at.Y);
                canvas.RotateRadians(MathF.Atan2(aim.Y - at.Y, aim.X - at.X));
                canvas.DrawRect(pad, fill); canvas.DrawRect(pad, edge);
                canvas.Restore();
            }
    }

    /// <summary>White roads and cart paths with a black casing. Every casing goes down first, so junctions stay open.</summary>
    void DrawPaths(SKCanvas canvas)
    {
        foreach (var (ribbons, least, casing) in new[] { (_layers.Paths, 2.2f, 1.3f), (_layers.Roads, 4.5f, 2.2f) })
        {
            var drawn = _layers.TrimToPlay(ribbons, 400).Select(r => (Path: Projection.Path(r.Points, false), Width: Math.Max(least, (float)r.Width * Projection.PointsPerMetre * 0.8f))).ToList();
            foreach (var (path, width) in drawn) { using var s = Stroke(Ink, width + casing); canvas.DrawPath(path, s); }
            foreach (var (path, width) in drawn) { using var s = Stroke(Road, width); canvas.DrawPath(path, s); path.Dispose(); }
        }
    }

    /// <summary>Roof length and depth (m) by kind of building. The file holds no sizes, so these are stand-ins; null draws nothing.</summary>
    static (double Length, double Depth)? RoofOf(string asset) =>
        !asset.Contains("/Buildings/") ? null
        : asset.Contains("/Clubhouses/") ? (40, 22)
        : asset.Contains("/Washrooms/") ? (9, 6)
        : asset.Contains("/Shelters/") ? (7, 7)
        : asset.Contains("RangeShelter") ? (26, 7)
        : asset.Contains("MaintenanceBuildings") && !asset.Contains("DirtPiles") ? (26, 14)
        : null;

    void DrawBuildings(SKCanvas canvas)
    {
        float k = Projection.PointsPerMetre;
        using var fill = Fill(Roof); using var shadow = Fill(Ink); using var edge = Stroke(Ink, 0.8f); using var ridge = Stroke(Ink.WithAlpha(150), 0.5f);
        edge.StrokeJoin = SKStrokeJoin.Miter;
        foreach (var o in _course.PlacedObjects)
        {
            if (RoofOf(o.AssetPath) is not { } size) continue;
            var at = Projection.Map(o.Position);
            float a = Math.Max(2.5f, (float)(size.Length * o.Scale * k / 2)), b = Math.Max(2.5f, (float)(size.Depth * o.Scale * k / 2));
            double yaw = o.Yaw * Math.PI / 180;
            var along = Projection.MapDirection(new Vec2(Math.Cos(yaw), -Math.Sin(yaw)));
            var roof = new SKRect(-a, -b, a, b);
            void Turned(float dx, float dy, Action draw)
            {
                canvas.Save(); canvas.Translate(at.X + dx, at.Y + dy); canvas.RotateRadians(MathF.Atan2(along.Y, along.X)); draw(); canvas.Restore();
            }
            Turned(0.8f, 1.8f, () => canvas.DrawRect(roof, shadow));
            Turned(0, 0, () => { canvas.DrawRect(roof, fill); canvas.DrawLine(-a, 0, a, 0, ridge); canvas.DrawRect(roof, edge); });
        }
    }

    /// <summary>
    /// The canopies fused into masses (in page units, so the drawing reads the same at any scale): flat olive, an ink edge,
    /// and a solid black shadow dropped down and slightly right, shorter under small clumps. Plants on greens, sand and
    /// tees are left out so the plan reads.
    /// </summary>
    void DrawWoods(SKCanvas canvas, SKPath greens, SKPath sand)
    {
        using var scenery = Scenery.Build(_course, Projection, Frame);
        var tees = _layers.Holes.SelectMany(h => h.Hole.Tees).Select(Projection.Map).ToList();
        bool Open(SKPoint p) => !greens.Contains(p.X, p.Y) && !sand.Contains(p.X, p.Y) && !tees.Any(t => SKPoint.Distance(t, p) < 9);
        static Disc Canopy(SKPoint p, double r) => new(new Vec2(p.X, p.Y), r);
        var canopies = scenery.Trees.Where(t => Open(t.At)).Select(t => Canopy(t.At, Math.Max(3.2, t.Radius * 1.15))).ToList();
        if (scenery.Trees.Count < FewTrees) canopies.AddRange(scenery.Bushes.Where(b => Open(b.At)).Select(b => Canopy(b.At, Math.Max(2.2, b.Radius))));
        if (canopies.Count == 0) return;

        const double smallClump = 250, clearing = 240, dot = 20;
        var masses = Nested(ShapeMerger.Merge([], [], canopies, closeRadius: 3.2, smooth: 0.5, cell: 0.5))
            .Where(m => m.Area >= (m.IsHole ? clearing : dot)).ToList();
        SKPath Page(IEnumerable<List<Vec2>> rings)
        {
            using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
            foreach (var r in rings)
            {
                // The merged outlines carry a point every eighth of a unit; one per 0.7 looks the same and keeps the PDF small.
                var kept = new List<SKPoint>();
                foreach (var v in r)
                {
                    var q = new SKPoint((float)v.X, (float)v.Z);
                    if (kept.Count == 0 || SKPoint.Distance(kept[^1], q) >= 0.7f) kept.Add(q);
                }
                b.AddPoly(kept.ToArray(), close: true);
            }
            return b.Detach();
        }
        canvas.Save();
        canvas.ClipPath(greens, SKClipOperation.Difference, antialias: true);
        using (var black = Fill(Ink))
            foreach (bool large in new[] { false, true })
            {
                using var path = Page(masses.Where(m => (m.IsHole || m.Area > smallClump) == large).Select(m => m.Ring));
                for (float t = large ? 5f : 2.6f; t > 0; t -= 0.8f)
                {
                    canvas.Save(); canvas.Translate(0.43f * t, t); canvas.DrawPath(path, black); canvas.Restore();
                }
            }
        using var woods = Page(masses.Select(m => m.Ring));
        Shape(canvas, woods, Wood, 1.25f);
        canvas.Restore();
    }

    /// <summary>Each outline with its area and whether it is a hole (inside an odd number of larger ones).</summary>
    internal static List<(List<Vec2> Ring, double Area, bool IsHole)> Nested(List<List<Vec2>> rings)
    {
        var all = rings.Where(r => r.Count >= 3).Select(r => (Ring: r, Area: Geometry.Area(r),
            Box: (MinX: r.Min(p => p.X), MaxX: r.Max(p => p.X), MinZ: r.Min(p => p.Z), MaxZ: r.Max(p => p.Z)))).ToList();
        return all.Select(m =>
        {
            var p = m.Ring[0];
            int around = all.Count(o => o.Area > m.Area && p.X >= o.Box.MinX && p.X <= o.Box.MaxX && p.Z >= o.Box.MinZ && p.Z <= o.Box.MaxZ && Geometry.Contains(o.Ring, p));
            return (m.Ring, m.Area, around % 2 == 1);
        }).ToList();
    }

    internal static List<List<Vec2>> WithoutIslands(List<List<Vec2>> rings, double least) =>
        Nested(rings).Where(m => !m.IsHole || m.Area >= least).Select(m => m.Ring).ToList();

    /// <summary>Heights in feet on the heavier contours, well apart and clear of the play and the boxes.</summary>
    void DrawContourLabels(SKCanvas canvas)
    {
        const float apart = 210, fromPlay = 28;
        using var font = new SKFont(_black, 5.6f) { Subpixel = true };
        using var patch = Fill(Panel.WithAlpha(225)); using var ink = Fill(Ink);
        var play = _layers.Holes.SelectMany(h => h.Route.Zip(h.Route.Skip(1)).SelectMany(s => Enumerable.Range(0, 13).Select(i => Projection.Map(s.First + (s.Second - s.First) * (i / 12.0))))).ToList();
        var area = SKRect.Inflate(Frame, -20, -20);
        SKRect card = SKRect.Inflate(CardBox, 14, 10), title = SKRect.Inflate(TitleBox, 14, 10);
        var used = new List<SKPoint>();
        // One label a line in each round, longest first, so every height gets its turn before any repeats.
        var lines = Contours.Where(c => c.Major).OrderByDescending(c => c.Line.Count).ToList();
        for (int round = 0; round < 3; round++)
            foreach (var (line, feet, _) in lines)
                for (int i = 8; i + 2 < line.Count; i += 12)
                    if (Label(line, i, feet)) break;

        bool Label(List<Vec2> line, int i, double feet)
        {
            var at = Projection.Map(line[i]);
            if (!area.Contains(at) || card.Contains(at) || title.Contains(at)) return false;
            if (used.Any(u => SKPoint.Distance(u, at) < apart) || play.Any(p => SKPoint.Distance(p, at) < fromPlay)) return false;
            used.Add(at);
            SKPoint before = Projection.Map(line[i - 2]), after = Projection.Map(line[i + 2]);
            float turn = MathF.Atan2(after.Y - before.Y, after.X - before.X);
            if (turn > MathF.PI / 2) turn -= MathF.PI; else if (turn < -MathF.PI / 2) turn += MathF.PI;
            string text = feet.ToString("0", CultureInfo.InvariantCulture);
            float w = font.MeasureText(text);
            canvas.Save();
            canvas.Translate(at.X, at.Y); canvas.RotateRadians(turn);
            canvas.DrawRect(new SKRect(-w / 2 - 1.2f, -3, w / 2 + 1.2f, 3), patch);
            canvas.DrawText(text, 0, 2, SKTextAlign.Center, font, ink);
            canvas.Restore();
            return true;
        }
    }

    /// <summary>Lines of play: a dot at the tee and each turn, an open arrowhead at the pin, the number in a white disc.</summary>
    void DrawPlay(SKCanvas canvas)
    {
        var lines = new List<(int Number, List<SKPoint> Points)>();
        foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2))
        {
            var pts = h.Route.Select(Projection.Map).ToList();
            if (h.Hole.Pins.Count > 0) pts[^1] = Projection.Map(h.Hole.Pins[0]);
            lines.Add((h.Hole.Number, pts));
        }
        using var line = Stroke(Ink, Dotted ? 1.5f : 1f); using var head = Stroke(Ink, 1.4f); using var dot = Fill(Ink);
        if (Dotted) line.PathEffect = SKPathEffect.CreateDash([0.01f, 3.4f], 0);
        foreach (var (_, pts) in lines)
        {
            using var b = new SKPathBuilder();
            b.AddPoly(pts.ToArray(), close: false);
            using var path = b.Detach();
            canvas.DrawPath(path, line);
            foreach (var p in pts.SkipLast(1)) canvas.DrawCircle(p, 2.6f, dot);
            var end = pts[^1];
            float angle = MathF.Atan2(end.Y - pts[^2].Y, end.X - pts[^2].X);
            foreach (float side in new[] { 2.6f, -2.6f }) canvas.DrawLine(end, new SKPoint(end.X + 5.5f * MathF.Cos(angle + side), end.Y + 5.5f * MathF.Sin(angle + side)), head);
        }

        const float r = 10.5f;
        var discs = new List<SKPoint>();
        using var white = Fill(SKColors.White); using var ring = Stroke(Ink, 1f); using var font = new SKFont(_black, 11.5f) { Subpixel = true };
        foreach (var (number, pts) in lines)
        {
            // The middle of the line, else the nearest spot clear of the other discs, the greens and the tees.
            bool Free(SKPoint p) => !discs.Any(d => SKPoint.Distance(d, p) < 26) && !lines.Any(l => SKPoint.Distance(l.Points[^1], p) < 18 || SKPoint.Distance(l.Points[0], p) < 16);
            var spots = new[] { 0.5f, 0.44f, 0.56f, 0.38f, 0.62f, 0.32f, 0.68f, 0.26f, 0.74f }.Select(t => Along(pts, t)).ToList();
            var at = spots.Where(Free).DefaultIfEmpty(spots[0]).First();
            discs.Add(at);
            canvas.DrawCircle(at, r, white); canvas.DrawCircle(at, r, ring);
            canvas.DrawText(number.ToString(CultureInfo.InvariantCulture), at.X, at.Y + 4.1f, SKTextAlign.Center, font, dot);
        }
    }

    internal static SKPoint Along(List<SKPoint> pts, float share)
    {
        float want = share * pts.Zip(pts.Skip(1), SKPoint.Distance).Sum();
        for (int i = 1; i < pts.Count; i++)
        {
            float leg = SKPoint.Distance(pts[i - 1], pts[i]);
            if (want <= leg && leg > 0) return new SKPoint(pts[i - 1].X + (pts[i].X - pts[i - 1].X) * want / leg, pts[i - 1].Y + (pts[i].Y - pts[i - 1].Y) * want / leg);
            want -= leg;
        }
        return pts[^1];
    }

    // ---- frame, card and title ------------------------------------------------------------------------------------

    void DrawFrame(SKCanvas canvas)
    {
        using (var gap = Stroke(SKColors.White, 3)) canvas.DrawRect(SKRect.Inflate(Frame, 1, 1), gap);
        using (var inner = Stroke(Ink, 1)) canvas.DrawRect(Frame, inner);
        using var outer = Stroke(Ink, 4.2f);
        outer.StrokeJoin = SKStrokeJoin.Miter;
        canvas.DrawRect(SKRect.Inflate(Frame, 5.5f, 5.5f), outer);
    }

    /// <summary>A plain box whose only border is a comb of short ticks across its edge.</summary>
    static void Comb(SKCanvas canvas, SKRect box, SKColor fill, float length, float gap, float width)
    {
        using (var f = Fill(fill)) canvas.DrawRect(box, f);
        using var b = new SKPathBuilder();
        void Tick(float x0, float y0, float x1, float y1) { b.MoveTo(x0, y0); b.LineTo(x1, y1); }
        int nx = (int)Math.Round(box.Width / gap), ny = (int)Math.Round(box.Height / gap);
        float half = length / 2;
        for (int i = 0; i <= nx; i++)
        {
            float x = box.Left + box.Width * i / nx;
            Tick(x, box.Top - half, x, box.Top + half); Tick(x, box.Bottom - half, x, box.Bottom + half);
        }
        for (int i = 0; i <= ny; i++)
        {
            float y = box.Top + box.Height * i / ny;
            Tick(box.Left - half, y, box.Left + half, y); Tick(box.Right - half, y, box.Right + half, y);
        }
        using var ticks = b.Detach(); using var s = Stroke(Ink, width);
        s.StrokeCap = SKStrokeCap.Butt;
        canvas.DrawPath(ticks, s);
    }

    static void Text(SKCanvas canvas, string text, float x, float y, SKTypeface face, float size, SKTextAlign align = SKTextAlign.Center, float width = float.MaxValue, SKColor? colour = null)
    {
        using var font = new SKFont(face, size) { Subpixel = true };
        while (font.MeasureText(text) > width && font.Size > 4) font.Size *= 0.96f;
        using var ink = Fill(colour ?? Ink);
        canvas.DrawText(text, x, y, align, font, ink);
    }

    /// <summary>The card's rows: hole, par and length from the back tees; totals carry "out", "in" or "total".</summary>
    public IReadOnlyList<(string Hole, int Par, int Yards, bool Total)> CardRows()
    {
        static int Yards(Hole h) => (int)Math.Round(h.TeeSetLength(h.Tees.Count - 1) * YardsPerMetre);
        (string, int, int, bool) Sum(string label, IEnumerable<Hole> hs) { var l = hs.ToList(); return (label, l.Sum(h => h.Par), l.Sum(Yards), true); }
        var rows = new List<(string, int, int, bool)>();
        if (_holes.Count == 0) return rows;
        void Add(IEnumerable<Hole> hs) => rows.AddRange(hs.Select(h => ($"{h.Number}.", h.Par, Yards(h), false)));
        if (!TwoColumns) { Add(_holes); rows.Add(Sum("total", _holes)); return rows; }
        Add(_holes.Take(9)); rows.Add(Sum("out", _holes.Take(9)));
        Add(_holes.Skip(9)); rows.Add(Sum("in", _holes.Skip(9))); rows.Add(Sum("total", _holes));
        return rows;
    }

    void DrawCard(SKCanvas canvas)
    {
        var box = CardBox;
        Comb(canvas, box, Panel, 8, 4.2f, 1.5f);
        string name = string.IsNullOrWhiteSpace(_o.Title) ? (_course.Name ?? "").Trim() : _o.Title.Trim();
        Text(canvas, name.ToUpperInvariant(), box.MidX, box.Top + 42, _black, 24, width: box.Width - 50);
        Text(canvas, CourseLine, box.MidX, box.Top + 70, _swash, 20, width: box.Width - 50);
        var rows = CardRows();
        void Column(IEnumerable<(string Hole, int Par, int Yards, bool Total)> part, float x, float width)
        {
            float hole = x + width * 0.16f, par = x + width * 0.42f, length = x + width * 0.88f, y = box.Top + 112;
            Text(canvas, "HOLE", hole, y, _black, 10.5f); Text(canvas, "PAR", par, y, _black, 10.5f); Text(canvas, "LENGTH", length, y, _black, 10.5f, SKTextAlign.Right);
            y += 23;
            foreach (var row in part)
            {
                if (row.Total) Text(canvas, row.Hole, hole, y, _italic, 13); else Text(canvas, row.Hole, hole + 8, y, _italic, 13, SKTextAlign.Right);
                Text(canvas, row.Par.ToString(CultureInfo.InvariantCulture), par, y, _italic, 13);
                Text(canvas, row.Yards.ToString(CultureInfo.InvariantCulture) + "y", length, y, _italic, 13, SKTextAlign.Right);
                y += 21;
            }
        }
        if (TwoColumns) { Column(rows.Take(10), box.Left + 18, box.Width / 2 - 22); Column(rows.Skip(10), box.MidX + 4, box.Width / 2 - 22); }
        else if (rows.Count > 0) Column(rows, box.Left + 25, box.Width - 50);
        Text(canvas, Attribution.Text, box.MidX, box.Bottom - 11, _italic, 6.5f, width: box.Width - 24, colour: Muted);
    }

    void DrawTitle(SKCanvas canvas)
    {
        var box = TitleBox;
        Comb(canvas, box, SKColors.White, 4, 2.2f, 0.8f);
        float left = box.Left + 22, right = box.Right - 20;
        if (_o.Logos?.Get(LogoKind.Seal, LogoTone.Colour)?.Image is { } seal)
        {
            const float size = 52;
            float s = size / Math.Max(seal.Width, seal.Height);
            canvas.DrawImage(seal, SKRect.Create(right - seal.Width * s, box.Top + 11 + (size - seal.Height * s) / 2, seal.Width * s, seal.Height * s), new SKSamplingOptions(SKCubicResampler.Mitchell));
            right -= size + 8;
        }
        DrawNorth(canvas, new SKPoint(right - 24, box.Top + 37));
        var date = _o.PlanDate ?? DateOnly.FromDateTime(DateTime.Today);
        Text(canvas, CourseLine, left, box.Top + 36, _swash, 21, SKTextAlign.Left, right - 56 - left);
        Text(canvas, date.ToString("MMMM yyyy", CultureInfo.InvariantCulture), left, box.Top + 56, _swash, 13, SKTextAlign.Left);
        Text(canvas, StyleCredit, left, box.Top + 80, _italic, 9.5f, SKTextAlign.Left);
        if (!string.IsNullOrWhiteSpace(_o.Credit)) Text(canvas, _o.Credit.Trim(), box.Right - 20, box.Top + 80, _black, 9.5f, SKTextAlign.Right, box.Width - 42 - 118);
    }

    void DrawNorth(SKCanvas canvas, SKPoint c)
    {
        var n = Projection.MapDirection(MapProjection.North);
        SKPoint P(float along, float across) => new(c.X + n.X * along - n.Y * across, c.Y + n.Y * along + n.X * across);
        using (var s = Stroke(Ink, 1.6f)) canvas.DrawLine(P(-16, 0), P(6, 0), s);
        using var b = new SKPathBuilder();
        b.AddPoly([P(15, 0), P(3, 5.5f), P(3, -5.5f)], close: true);
        using var head = b.Detach(); using var f = Fill(Ink);
        canvas.DrawPath(head, f);
        var label = P(22, 0);
        Text(canvas, "N", label.X, label.Y + 3.3f, _black, 9);
    }
}
