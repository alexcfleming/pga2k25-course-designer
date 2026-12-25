using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// San Isidro: a black ink and stipple plan, inspired by Dr. Alister MacKenzie's 1930 plan for San Isidro. Greens ringed by
/// spiky banks, bare sand, inked mounds where the ground is steep, planting as clumps of small rings, water as close even
/// dots, and one thin line of play a hole; the fairways are a pale see-through grey under the ink. 14 × 11 in landscape;
/// page units are 1/100 in. Everything is drawn from the course file, seeded from its name so a course draws the same way
/// every time; none of the plan's artwork or lettering is used. Laid out here, drawn in SanIsidroRenderer.Sheet.cs.
/// </summary>
public sealed partial class SanIsidroRenderer : IDisposable
{
    public const float PageW = 1400, PageH = 1100;
    public const string StyleCredit = "Inspired by San Isidro, Dr. A. MacKenzie, 1930";

    const int W = (int)PageW, H = (int)PageH;
    /// <summary>Gap (m) up to which bunker pieces join, unless the course's Bunker merge is smaller.</summary>
    const double BunkerMergeMetres = 4;
    /// <summary>The most page units to a metre, so a course of a few holes keeps its ink in proportion.</summary>
    const float LargestScale = 1.1f;
    /// <summary>Steep ground is inked within this many units of a line of play; bushes and trees are drawn within theirs.</summary>
    const float BankReach = 52, BushReach = 62, TreeReach = 130;
    /// <summary>Slopes under this (rise over run) are never inked, and only about the steepest tenth of the ground near play is.</summary>
    const float LeastSlope = 0.2f, SteepShare = 0.89f;
    /// <summary>Water is stippled this far from the shore on a wide sea, then left as bare paper with a few stray dots.</summary>
    const float WaterReach = 120;
    /// <summary>The most plants or grasses spread out for one scatter group or planted area, which store no positions.</summary>
    const int MaxScatter = 4000;
    const float Margin = 14;

    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly ScorecardMapOptions _o;
    readonly List<Hole> _holes;
    readonly SKTypeface _regular, _bold, _figures;
    readonly int _seed;

    public SKSize Page { get; } = new(PageW, PageH);
    public MapProjection Projection { get; }
    /// <summary>The scale printed on the sheet, to the nearest 10 ft.</summary>
    public int FeetPerInch => (int)Math.Round(100 / Projection.PointsPerMetre / 0.3048 / 10) * 10;
    public IReadOnlyDictionary<int, SKPoint> NumberSpots => _numbers;
    /// <summary>Trees and bushes drawn, thinned where they crowd. A bush is never drawn as a tree.</summary>
    public int TreeCount { get; private set; }
    public int BushCount { get; private set; }
    public int BankStrokes { get; private set; }
    public bool HasSea { get; }
    public bool HasWater { get; }

    // The drawing, laid out once in page units and shared by the PNG and the PDF.
    readonly List<SKPath> _paths = [];
    readonly SKPath _fairway, _water, _greens, _sand, _greenInk, _sandInk, _bankInk, _bushes, _bushShade, _trees, _treeShade, _treeTails;
    readonly SortedDictionary<float, List<SKPoint>> _dots = [];         // by dot size
    readonly SortedDictionary<float, SKPathBuilder> _shoreRuns = [], _crestRuns = [];
    readonly List<(SKPath Path, float Width)> _shore, _crests;
    readonly List<(int Number, List<SKPoint> Line, List<Vec2> Tees)> _play;
    readonly Dictionary<int, SKPoint> _numbers = [];
    readonly SKPoint? _house;

    // What lies under each square unit of the page.
    readonly float[] _height, _slope, _toPlay;
    readonly bool[] _lettering, _wet, _golf;    // _golf: greens and sand

    public SanIsidroRenderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options;
        _seed = HurdzanStyleRenderer.StableSeed(course.Name ?? "");
        _holes = course.Holes.OrderBy(h => h.Number).ToList();
        _regular = OcmPlanRenderer.Variable("plansheet", "JosefinSans[wght].ttf", 400, "Segoe UI", SKFontStyle.Normal);
        _bold = OcmPlanRenderer.Variable("plansheet", "JosefinSans[wght].ttf", 600, "Segoe UI", SKFontStyle.Bold);
        _figures = OcmPlanRenderer.Variable("sketches", "OldStandard-Regular.ttf", 400, "Georgia", SKFontStyle.Normal);
        SetTitle();
        Projection = Place();
        _play = layers.Holes.Where(h => h.Route.Count >= 2).OrderBy(h => h.Hole.Number).Select(LineOfPlay).ToList();

        var on = new PageShapes(layers, Projection, Page);
        var greens = on.MaskOf(layers.Greens.Where(g => on.Near(g, 60)));
        var merged = ShapeMerger.Merge(layers.Fairways.Where(f => on.Near(f, 40)).Select(f => (IReadOnlyList<Vec2>)f).ToList(), [], [], closeRadius: 0.3, smooth: 0.6, cell: 1);
        var fairway = on.MaskOf(merged, holes: true).Or(greens.Grow(U(4))).Smooth(U(2));
        var rings = layers.MergedBunkers(options.MergeBunkers ? Math.Min(BunkerMergeMetres, options.BunkerMergeMetres) : 1).Where(r => on.Near(r, 60)).ToList();
        // A gap in a bunker is sand too, unless fairway or green shows there.
        var sand = on.MaskOf(rings, holes: true).Or(on.MaskOf(rings).Without(fairway)).Without(greens);
        var ponds = on.Ponds(TreeReach / Projection.PointsPerMetre, leastCreek: 5);

        var field = OcmPlanRenderer.Ground(course, Projection, Page, out var heights);
        var salt = on.MaskOf(OcmPlanRenderer.SeaRings(field, heights, TerrainReplay.DetectSeaLevel(course) + 0.05), holes: true);
        HasSea = !salt.IsEmpty; HasWater = !ponds.IsEmpty;
        var water = salt.Or(ponds);

        var smooth = HurdzanStyleRenderer.Blur(Array.ConvertAll(heights, z => (float)z), field.Width, field.Height, 1.6f);
        _height = Raster(p => Sample(smooth, field, Projection.Unmap(p)));
        _slope = new float[W * H];
        Parallel.For(1, H - 1, y => { for (int x = 1; x < W - 1; x++) _slope[y * W + x] = Up(x, y).Length * Projection.PointsPerMetre; });
        _toPlay = DistanceToPlay();
        _wet = Array.ConvertAll(Raster(p => water.Has(p) ? 1 : 0), v => v > 0);
        _golf = Array.ConvertAll(Raster(p => greens.DistanceTo(p) < 1.5f || sand.DistanceTo(p) < 1 ? 1 : 0), v => v > 0);
        _lettering = Lettering();

        _fairway = Keep(fairway.Outline(4, 4));
        _water = Keep(water.Outline(6, 6));
        ScatterDots(fairway);
        StippleWater(water, ponds);
        InkShore(water);
        _bankInk = Keep(InkBanks());
        (_greens, _greenInk) = InkGreens(greens);
        (_sand, _sandInk) = InkSand(sand);
        (_bushes, _bushShade, _, _trees, _treeShade, _treeTails) = LayOutPlanting();
        _shore = Runs(_shoreRuns); _crests = Runs(_crestRuns);
        if (SitePlanRenderer.FindClubhouse(course, layers) is { } house)
        {
            var at = house.Select(Projection.Map).ToList();
            var mid = new SKPoint(at.Average(p => p.X), at.Average(p => p.Y));
            if (OnPage(mid, 30) && !_lettering[Cell(mid)]) _house = mid;
        }
        PlaceNumbers();
    }

    public void Dispose()
    {
        foreach (var p in _paths) p.Dispose();
        _regular.Dispose(); _bold.Dispose(); _figures.Dispose();
    }

    SKPath Keep(SKPath path) { _paths.Add(path); return path; }
    SKPath Keep(SKPathBuilder b) { var p = b.Detach(); b.Dispose(); return Keep(p); }
    List<(SKPath, float)> Runs(SortedDictionary<float, SKPathBuilder> runs) => runs.Select(r => (Keep(r.Value), r.Key)).ToList();
    double U(double metres) => metres * Projection.PointsPerMetre;

    // ---- fitting the course round the lettering -------------------------------------------------------------------

    MapProjection Place()
    {
        var points = OcmPlanRenderer.GolfPoints(_layers);
        var room = new SKRect(60, 60, PageW - 60, PageH - 60);
        SKRect[] boxes = [SKRect.Inflate(TitleBox, 24, 20), SKRect.Inflate(TableBox, 22, 22), SKRect.Inflate(CompassBox, 8, 8), SKRect.Inflate(ScaleBox, 12, 16)];
        var fit = CourseFit.Largest(points, room, p => room.Contains(p) && !boxes.Any(b => b.Contains(p)), _o.AutoRotate ? CourseFit.AllTurns : [0.0], LargestScale);
        if (fit is not null) return fit;
        // Nothing clears at any size: use the strip between the lettering on either side.
        var strip = new SKRect(Math.Max(TitleBox.Right, TableBox.Right) + 20, room.Top, CompassBox.Left - 10, room.Bottom);
        return CourseFit.Capped(MapProjection.Fit(points, strip, MapProjection.NorthUpRotation, 1.0), new SKPoint(strip.MidX, strip.MidY), LargestScale);
    }

    /// <summary>One line from the back tee by the turns to the green, and the longest and shortest tees, which the table lists.</summary>
    (int, List<SKPoint>, List<Vec2>) LineOfPlay(HoleLayout h)
    {
        var end = h.Route[^1];
        var line = h.Route.Skip(1).SkipLast(1).Where(p => h.Hole.Par > 3 && Vec2.Distance(p, end) > 30).Prepend(h.BackTee).Append(end).Select(Projection.Map).ToList();
        List<Vec2> tees = h.Hole.Tees.Count > 1 && Vec2.Distance(h.Hole.Tees[0], h.BackTee) >= 9 ? [h.BackTee, h.Hole.Tees[0]] : [h.BackTee];
        return (h.Hole.Number, line, tees);
    }

    // ---- the page by the square unit ------------------------------------------------------------------------------

    static float[] Raster(Func<SKPoint, float> at)
    {
        var o = new float[W * H];
        Parallel.For(0, H, y => { for (int x = 0; x < W; x++) o[y * W + x] = at(new SKPoint(x + 0.5f, y + 0.5f)); });
        return o;
    }

    static int Cell(SKPoint p) => Math.Clamp((int)p.Y, 0, H - 1) * W + Math.Clamp((int)p.X, 0, W - 1);
    static bool OnPage(SKPoint p, float margin) => p.X > margin && p.Y > margin && p.X < PageW - margin && p.Y < PageH - margin;

    static float Sample(float[] m, Heightfield f, Vec2 p)
    {
        double fx = Math.Clamp((p.X - f.Origin.X) / f.Cell - 0.5, 0, f.Width - 1.001), fz = Math.Clamp((p.Z - f.Origin.Z) / f.Cell - 0.5, 0, f.Height - 1.001);
        int i = (int)fx, j = (int)fz, q = j * f.Width + i; float a = (float)(fx - i), b = (float)(fz - j);
        return (m[q] * (1 - a) + m[q + 1] * a) * (1 - b) + (m[q + f.Width] * (1 - a) + m[q + f.Width + 1] * a) * b;
    }

    /// <summary>The way uphill on the page; its length is metres of rise to a page unit.</summary>
    SKPoint Up(int x, int y)
    {
        x = Math.Clamp(x, 1, W - 2); y = Math.Clamp(y, 1, H - 2); int i = y * W + x;
        return new SKPoint((_height[i + 1] - _height[i - 1]) / 2, (_height[i + W] - _height[i - W]) / 2);
    }

    float[] DistanceToPlay()
    {
        var on = new bool[W * H];
        foreach (var (_, line, _) in _play)
            for (int i = 1; i < line.Count; i++)
            {
                int n = Math.Max(1, (int)(SKPoint.Distance(line[i - 1], line[i]) * 2));
                for (int k = 0; k <= n; k++) on[Cell(Toward(line[i - 1], line[i], (float)k / n))] = true;
            }
        // With no holes to follow, whatever golf there is stands in for them.
        if (_play.Count == 0) foreach (var p in OcmPlanRenderer.GolfPoints(_layers)) on[Cell(Projection.Map(p))] = true;
        return Array.ConvertAll(ShapeMerger.DistanceTransform(on, W, H), d => (float)Math.Sqrt(d));
    }

    /// <summary>Where the lettering stands, with a wandering edge, so the dots stop round it as a cloud.</summary>
    bool[] Lettering()
    {
        var wander = Wander(35, 3); var o = new bool[W * H]; SKRect[] boxes = [TitleBox, CompassBox, ScaleBox];
        Parallel.For(0, H, y =>
        {
            for (int x = 0; x < W; x++) o[y * W + x] = boxes.Any(b => Outside(b, x, y) < 14 + wander[y * W + x] * 6);
        });
        return o;
    }

    static float Outside(SKRect b, float x, float y)
    {
        float dx = Math.Max(0, Math.Max(b.Left - x, x - b.Right)), dy = Math.Max(0, Math.Max(b.Top - y, y - b.Bottom));
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>Smooth noise over the page, mostly within ±1.5, with features about <paramref name="size"/> units across.</summary>
    float[] Wander(float size, int salt) => Array.ConvertAll(HurdzanStyleRenderer.Noise(W, H, size, size, 2, _seed + salt), v => (v - 0.5f) * 5);

    // ---- dots -----------------------------------------------------------------------------------------------------

    void Dot(SKPoint at, float size)
    {
        size = MathF.Round(size * 5) / 5;
        (_dots.TryGetValue(size, out var list) ? list : _dots[size] = []).Add(at);
    }

    /// <summary>A shaken six-sided grid over the page, bent a little so no rows show.</summary>
    IEnumerable<SKPoint> Grid(float step, float shake, float bend, Random rnd, int salt)
    {
        float[] bx = Wander(50, salt), by = Wander(50, salt + 1);
        float down = step * 0.866f;
        for (int j = 0; j * down < H; j++)
            for (int i = 0; i * step < W; i++)
            {
                var p = new SKPoint((i + j % 2 * 0.5f) * step + Bell(rnd) * shake * step, j * down + Bell(rnd) * shake * step);
                int c = Cell(p); p = new SKPoint(p.X + bx[c] * bend, p.Y + by[c] * bend);
                if (OnPage(p, Margin)) yield return p;
            }
    }

    /// <summary>A normal random number.</summary>
    static float Bell(Random rnd) => (float)(Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble()));

    /// <summary>Stray dots: thicker where grasses are placed, towards the paper's edge away from play, and down one side of the table.</summary>
    void ScatterDots(PageMask fairway)
    {
        var rnd = new Random(_seed + 11);
        var grass = new float[W * H];
        foreach (var (_, at, _) in Plants(PlantKind.Grass)) if (OnPage(at, 0)) grass[Cell(at)]++;
        grass = HurdzanStyleRenderer.Blur(grass, W, H, 9);
        float top = grass.Max(), full = top > 0 ? Share(grass.Where(v => v > top * 0.02f), 0.8f) : 1;
        var edge = Wander(150, 21);
        const float step = 3;
        foreach (var p in Grid(step, 0.24f, 2, rnd, 23))
        {
            int c = Cell(p); float thick;
            if (TableBox.Contains(p)) thick = 0.05f * Math.Clamp(1.05f - (p.X - TableBox.Left) / TableBox.Width, 0.08f, 1);
            else if (_lettering[c] || _wet[c] || _golf[c]) continue;
            else if (fairway.Has(p)) thick = 0.0008f;
            else
            {
                float rim = Math.Clamp(1 - (Math.Min(Math.Min(p.X, PageW - p.X), Math.Min(p.Y, PageH - p.Y)) + edge[c] * 28) / 150, 0, 1);
                thick = 0.0016f + 0.010f * Math.Min(1, grass[c] / full) + 0.05f * rim * rim * Math.Clamp((_toPlay[c] - 50) / 60, 0, 1);
            }
            if (rnd.NextDouble() < thick * step * step * 0.866) Dot(p, 0.9f + 0.5f * rnd.NextSingle());
        }
    }

    static float Share(IEnumerable<float> values, float share)
    {
        var v = values.Order().ToList();
        return v.Count == 0 ? 0 : v[Math.Min(v.Count - 1, (int)(v.Count * share))];
    }

    /// <summary>Close, even dots. On a wide sea they stop at a wandering edge with a few strays beyond; ponds and creeks are filled.</summary>
    void StippleWater(PageMask water, PageMask ponds)
    {
        if (water.IsEmpty) return;
        var rnd = new Random(_seed + 31); var wander = Wander(110, 33);
        var fromShore = Array.ConvertAll(ShapeMerger.DistanceTransform(Array.ConvertAll(_wet, w => !w), W, H), d => (float)Math.Sqrt(d));
        var open = new bool[W * H];
        for (int i = 0; i < open.Length; i++) open[i] = _wet[i] && fromShore[i] >= WaterReach + wander[i] * 26;
        // A small gap in the middle of a bay would read as an island.
        foreach (var piece in Pieces(open)) if (piece.Count < 45000) foreach (int i in piece) open[i] = false;
        foreach (var p in Grid(4.5f, 0.13f, 5, rnd, 35))
        {
            int c = Cell(p);
            if (!water.Has(p) || _lettering[c] || TableBox.Contains(p)) continue;
            if (!open[c] || ponds.Has(p)) Dot(p, 1.4f + 0.5f * rnd.NextSingle());
            else if (rnd.NextDouble() < 0.035) Dot(p, 0.9f + 0.4f * rnd.NextSingle());
        }
    }

    /// <summary>The separate pieces of a page raster, as lists of cells.</summary>
    static List<List<int>> Pieces(bool[] on)
    {
        var seen = new bool[on.Length]; var pieces = new List<List<int>>();
        for (int start = 0; start < on.Length; start++)
        {
            if (!on[start] || seen[start]) continue;
            var piece = new List<int> { start }; seen[start] = true;
            for (int k = 0; k < piece.Count; k++)
            {
                int i = piece[k], x = i % W;
                foreach (int n in new[] { x > 0 ? i - 1 : -1, x < W - 1 ? i + 1 : -1, i - W, i + W })
                    if (n >= 0 && n < on.Length && on[n] && !seen[n]) { seen[n] = true; piece.Add(n); }
            }
            pieces.Add(piece);
        }
        return pieces;
    }

    // ---- ink ------------------------------------------------------------------------------------------------------

    static SKPoint Toward(SKPoint a, SKPoint b, float t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
    static SKPoint Unit(SKPoint v) { float d = MathF.Max(1e-6f, v.Length); return new(v.X / d, v.Y / d); }

    /// <summary>
    /// A ring gone over by hand: resampled, pushed in and out by wander at two sizes, with the way out of the shape at each
    /// point. <paramref name="inside"/> tells the shape from an island in it.
    /// </summary>
    static (SKPoint[] Line, SKPoint[] Out) Ragged(List<SKPoint> ring, float reach, float step, Func<SKPoint, bool> inside, Random rnd)
    {
        float length = 0; for (int i = 0; i < ring.Count; i++) length += SKPoint.Distance(ring[i], ring[(i + 1) % ring.Count]);
        int n = Math.Max(8, (int)(length / step));
        var at = new SKPoint[n]; float gone = 0; int seg = 0; float here = SKPoint.Distance(ring[0], ring[1 % ring.Count]);
        for (int i = 0; i < n; i++)
        {
            float want = length * i / n;
            while (gone + here < want && seg < ring.Count - 1) { gone += here; seg++; here = SKPoint.Distance(ring[seg], ring[(seg + 1) % ring.Count]); }
            at[i] = Toward(ring[seg], ring[(seg + 1) % ring.Count], here < 1e-6f ? 0 : Math.Clamp((want - gone) / here, 0, 1));
        }
        var away = new SKPoint[n]; int right = 0;
        for (int i = 0; i < n; i++)
        {
            var t = Unit(at[(i + 1) % n] - at[(i + n - 1) % n]); away[i] = new SKPoint(t.Y, -t.X);
            if (inside(new SKPoint(at[i].X + away[i].X * 1.2f, at[i].Y + away[i].Y * 1.2f))) right++; else right--;
        }
        if (right > 0) for (int i = 0; i < n; i++) away[i] = new SKPoint(-away[i].X, -away[i].Y);
        float[] small = Sway(n, 0.8f, rnd), wide = Sway(n, 3.5f, rnd);
        float calm = Math.Min(1, n / 16f);   // a tiny ring has too few points to wander far
        return (at.Select((p, i) =>
        {
            float push = Math.Clamp(0.5f * small[i] + 0.8f * wide[i], -2.2f, 2.2f) * reach * calm;
            return new SKPoint(p.X + away[i].X * push, p.Y + away[i].Y * push);
        }).ToArray(), away);
    }

    /// <summary>Smoothed noise round a closed line, about ±1.</summary>
    static float[] Sway(int n, float sigma, Random rnd)
    {
        var raw = new float[n]; var o = new float[n]; for (int i = 0; i < n; i++) raw[i] = Bell(rnd);
        int r = (int)MathF.Ceiling(sigma * 3);
        for (int i = 0; i < n; i++) for (int j = -r; j <= r; j++) o[i] += raw[((i + j) % n + n) % n] * MathF.Exp(-j * j / (2 * sigma * sigma));
        float size = MathF.Sqrt(o.Sum(v => v * v) / n) + 1e-6f;
        for (int i = 0; i < n; i++) o[i] /= size;
        return o;
    }

    /// <summary>One flick of the pen: a thin wedge from a spot, wandering a little off its way.</summary>
    static void Spike(SKPathBuilder ink, SKPoint from, SKPoint way, float length, float width, Random rnd)
    {
        way = Unit(new SKPoint(way.X + Bell(rnd) * 0.28f, way.Y + Bell(rnd) * 0.28f));
        var side = new SKPoint(-way.Y * width / 2, way.X * width / 2); float bow = (rnd.NextSingle() - 0.5f) * 1.6f;
        var tip = new SKPoint(from.X + way.X * length + Bell(rnd) * 0.3f, from.Y + way.Y * length + Bell(rnd) * 0.3f);
        var mid = new SKPoint(from.X + way.X * length / 2 + side.X * bow, from.Y + way.Y * length / 2 + side.Y * bow);
        ink.AddPoly([from + side, new(mid.X + side.X * 0.7f, mid.Y + side.Y * 0.7f), tip, new(mid.X - side.X * 0.7f, mid.Y - side.Y * 0.7f), from - side], close: true);
    }

    static void Draw(SortedDictionary<float, SKPathBuilder> runs, SKPoint a, SKPoint b, float width)
    {
        width = MathF.Round(width * 4) / 4;
        if (!runs.TryGetValue(width, out var path)) runs[width] = path = new SKPathBuilder();
        path.MoveTo(a); path.LineTo(b);
    }

    /// <summary>The shoreline, in one hand-drawn line that thickens and thins.</summary>
    void InkShore(PageMask water)
    {
        var rnd = new Random(_seed + 41);
        foreach (var ring in SitePlanRenderer.RingsOf(_water))
        {
            var (line, _) = Ragged(ring, 0.55f, 1.7f, water.Has, rnd);
            var weight = Sway(line.Length, 6, rnd);
            for (int i = 0; i < line.Length; i++)
            {
                SKPoint a = line[i], b = line[(i + 1) % line.Length];
                if (!OnPage(a, Margin) || !OnPage(b, Margin) || _lettering[Cell(a)] || TableBox.Contains(a)) continue;
                Draw(_shoreRuns, a, b, Math.Clamp(1.5f + 0.55f * weight[i], 0.8f, 3));
            }
        }
    }

    /// <summary>The steepest ground near play as clumps of flicks running downhill, under a heavy crest line.</summary>
    SKPathBuilder InkBanks()
    {
        var rnd = new Random(_seed + 51); var ink = new SKPathBuilder();
        var near = new bool[W * H];
        var table = SKRect.Inflate(TableBox, 7, 7);
        for (int i = 0; i < near.Length; i++)
        {
            var p = new SKPoint(i % W + 0.5f, i / W + 0.5f);
            near[i] = _toPlay[i] < BankReach && !_wet[i] && !_lettering[i] && OnPage(p, Margin + 4) && !table.Contains(p);
        }
        float steep = Math.Max(LeastSlope, Share(_slope.Where((_, i) => near[i]), SteepShare));
        var gaps = Wander(22, 53); var bank = new bool[W * H];
        for (int i = 0; i < bank.Length; i++) bank[i] = near[i] && _slope[i] > steep && gaps[i] > -0.35f && !_golf[i];
        foreach (var piece in Pieces(bank)) if (piece.Count <= 26) foreach (int i in piece) bank[i] = false;

        foreach (var p in Grid(2.5f, 0.3f, 0, rnd, 55))
        {
            int c = Cell(p); if (!bank[c]) continue;
            float hard = Math.Min(1, (_slope[c] - steep) / (0.8f * steep));
            if (rnd.NextDouble() > 0.42 + 0.5 * hard) continue;
            var up = Up((int)p.X, (int)p.Y); BankStrokes++;
            Spike(ink, p, new SKPoint(-Unit(up).X, -Unit(up).Y), 2.2f + 2 * rnd.NextSingle() + 3 * hard, 0.7f + 0.5f * rnd.NextSingle() + 1.6f * hard * rnd.NextSingle(), rnd);
        }

        var soft = HurdzanStyleRenderer.Blur(Array.ConvertAll(bank, b => b ? 1f : 0), W, H, 1.5f);
        // The rim is emptied, so every outline closes.
        for (int x = 0; x < W; x++) soft[x] = soft[(H - 1) * W + x] = 0;
        for (int y = 0; y < H; y++) soft[y * W] = soft[y * W + W - 1] = 0;
        foreach (var loop in ShapeMerger.Contours(soft, W, H, 0.4f).Where(l => l.Count >= 16))
        {
            int start = rnd.Next(90);
            for (int i = 0; i < loop.Count; i++)
            {
                SKPoint a = loop[i], b = loop[(i + 1) % loop.Count]; int x = Math.Clamp((int)a.X, 1, W - 2), y = Math.Clamp((int)a.Y, 1, H - 2), c = y * W + x;
                var outward = Unit(new SKPoint(soft[c - 1] - soft[c + 1], soft[c - W] - soft[c + W])); var up = Unit(Up(x, y));
                // Only the uphill edge is a crest, with a break now and then.
                if (outward.X * up.X + outward.Y * up.Y <= 0.35f || (i + start) / 9 * 7919 % 5 == 0) continue;
                Draw(_crestRuns, new(a.X + 0.5f, a.Y + 0.5f), new(b.X + 0.5f, b.Y + 0.5f), 1 + 1.5f * MathF.Abs(MathF.Sin((i + start) * 0.21f)));
            }
        }
        return ink;
    }

    /// <summary>Greens: a fine uneven edge, with a spiky bank wherever the ground falls away or climbs beside it.</summary>
    (SKPath, SKPath) InkGreens(PageMask greens)
    {
        var rnd = new Random(_seed + 61); var edge = new SKPathBuilder { FillType = SKPathFillType.EvenOdd }; var ink = new SKPathBuilder();
        using var outline = greens.Outline(4, 4);
        foreach (var ring in SitePlanRenderer.RingsOf(outline))
        {
            var (line, away) = Ragged(ring, 0.55f, 1.7f, greens.Has, rnd);
            edge.AddPoly(line, close: true);
            var fall = line.Select((p, i) => _slope[Cell(new SKPoint(p.X + away[i].X * 3.5f, p.Y + away[i].Y * 3.5f))]).ToArray();
            float least = Math.Max(0.07f, Share(fall, 0.45f)); var gap = Sway(line.Length, 4, rnd);
            for (int i = 0; i < line.Length; i++)
            {
                if (fall[i] <= least || gap[i] < -0.7f) continue;
                float hard = Math.Min(1, fall[i] / 0.35f);
                Spike(ink, line[i], away[i], 1.6f + 1.6f * rnd.NextSingle() + 3.8f * hard, 1 + 0.8f * rnd.NextSingle() + 1.8f * hard, rnd);
                if (rnd.NextDouble() < 0.45) Spike(ink, new SKPoint(line[i].X + away[i].X * 2.6f, line[i].Y + away[i].Y * 2.6f), away[i], 2 + 2 * rnd.NextSingle(), 0.7f, rnd);
            }
        }
        return (Keep(edge), Keep(ink));
    }

    /// <summary>Bunkers: bare sand, with heavy spikes round the raised side of the lip and finer ones on the rest.</summary>
    (SKPath, SKPath) InkSand(PageMask sand)
    {
        var rnd = new Random(_seed + 71); var edge = new SKPathBuilder { FillType = SKPathFillType.EvenOdd }; var ink = new SKPathBuilder();
        using var outline = sand.Outline(2, 4);
        foreach (var ring in SitePlanRenderer.RingsOf(outline))
        {
            var (line, away) = Ragged(ring, 0.45f, 1.3f, sand.Has, rnd);
            edge.AddPoly(line, close: true);
            float At(int i, float off) => _height[Cell(new SKPoint(line[i].X + away[i].X * off, line[i].Y + away[i].Y * off))];
            var lip = Enumerable.Range(0, line.Length).Select(i => At(i, 3) - At(i, -2)).ToArray(); float middle = Share(lip, 0.5f); var gap = Sway(line.Length, 2, rnd);
            for (int i = 0; i < line.Length; i++)
            {
                bool raised = lip[i] >= middle;
                if (raised || gap[i] > 0.1f) Spike(ink, line[i], away[i], (1.8f + 1.6f * rnd.NextSingle()) * (raised ? 1.45f : 0.8f), raised ? 1.1f + 0.9f * rnd.NextSingle() : 0.7f, rnd);
            }
        }
        return (Keep(edge), Keep(ink));
    }

    // ---- planting -------------------------------------------------------------------------------------------------

    /// <summary>Every plant of some kinds, on the page. Scatter groups and planted areas store no positions: theirs are spread at random inside them.</summary>
    IEnumerable<(PlantKind Kind, SKPoint At, double Scale)> Plants(params PlantKind[] kinds)
    {
        var rnd = new Random(_seed + 81);
        foreach (var o in _course.PlacedObjects)
            if (PlantSpecies.Of(o.AssetPath) is { } s && kinds.Contains(s.Kind)) yield return (s.Kind, Projection.Map(o.Position), o.Scale);
        foreach (var g in _course.PlacedClusters)
        {
            if (PlantSpecies.Of(g.AssetPath) is not { } s || !kinds.Contains(s.Kind)) continue;
            for (int i = Math.Min(g.Count, MaxScatter); i > 0; i--)
            {
                double a = rnd.NextDouble() * Math.PI * 2, d = Math.Sqrt(rnd.NextDouble()) * g.Radius;
                yield return (s.Kind, Projection.Map(g.Centre + new Vec2(Math.Cos(a) * d, Math.Sin(a) * d)), 1);
            }
        }
        foreach (var area in _course.PlacedAreas)
        {
            if (PlantSpecies.Of(area.AssetPath) is not { } s || !kinds.Contains(s.Kind) || area.Outline.Count < 3) continue;
            double x0 = area.Outline.Min(p => p.X), x1 = area.Outline.Max(p => p.X), z0 = area.Outline.Min(p => p.Z), z1 = area.Outline.Max(p => p.Z);
            for (int want = Math.Min(area.EstimatedCount, MaxScatter), tries = want * 4; want > 0 && tries > 0; tries--)
            {
                var p = new Vec2(x0 + rnd.NextDouble() * (x1 - x0), z0 + rnd.NextDouble() * (z1 - z0));
                if (Geometry.Contains(area.Outline, p)) { yield return (s.Kind, Projection.Map(p), 1); want--; }
            }
        }
    }

    /// <summary>
    /// Bushes and trees as small uneven rings, dark on their lower right, that run together into clumps; a tree is larger, with
    /// a short tail of shade. Both keep off the golf, the water, the lettering, the lines of play and the back tees.
    /// </summary>
    (SKPath, SKPath, SKPath, SKPath, SKPath, SKPath) LayOutPlanting()
    {
        var rnd = new Random(_seed + 91);
        var tees = _play.Select(h => Projection.Map(h.Tees[0])).ToList();
        (SKPath, SKPath, SKPath) Rings(PlantKind kind, float apart, float least, float most, float reach)
        {
            SKPathBuilder rings = new(), shade = new(), tails = new(); var taken = new Dictionary<(int, int), SKPoint>(); int count = 0;
            var plants = Plants(kind).Where(p => OnPage(p.At, 18)).ToArray(); rnd.Shuffle(plants);
            foreach (var (_, at, scale) in plants)
            {
                int c = Cell(at);
                if (_toPlay[c] >= reach || _toPlay[c] < most + 0.8f && _play.Count > 0 || _lettering[c] || _wet[c] || _golf[c]) continue;
                if (SKRect.Inflate(TableBox, 6, 6).Contains(at) || tees.Any(t => SKPoint.Distance(t, at) < 9)) continue;
                var (i, j) = ((int)(at.X / apart), (int)(at.Y / apart)); bool crowded = false;
                for (int a = -1; a <= 1 && !crowded; a++) for (int b = -1; b <= 1 && !crowded; b++)
                    crowded = taken.TryGetValue((i + a, j + b), out var q) && SKPoint.Distance(q, at) < apart * 0.82f;
                if (crowded) continue;
                taken[(i, j)] = at; count++;
                float r = least + (most - least) * rnd.NextSingle(); if (kind == PlantKind.Tree) r *= (float)Math.Clamp(scale, 0.8, 1.25);
                var ring = Enumerable.Range(0, 10).Select(k => { float t = k * MathF.Tau / 10, s = r * (0.78f + 0.4f * rnd.NextSingle()); return new SKPoint(at.X + s * MathF.Cos(t), at.Y + s * MathF.Sin(t)); }).ToArray();
                rings.AddPoly(ring, close: true);
                // The shade is the ring's lower right, from about four o'clock round to eight, back along a shallower curve.
                if (rnd.NextDouble() < 0.25) shade.AddPoly(ring, close: true);
                else
                {
                    var side = new[] { 9, 0, 1, 2, 3, 4 }.Select(k => ring[k]);
                    shade.AddPoly([.. side, new(at.X - r * 0.1f, at.Y + r * 0.3f), new(at.X + r * 0.3f, at.Y - r * 0.1f)], close: true);
                }
                if (kind == PlantKind.Tree) { tails.MoveTo(at.X + r * 0.6f, at.Y + r * 0.8f); tails.LineTo(at.X + r * 1.7f, at.Y + r * 1.35f); }
            }
            if (kind == PlantKind.Tree) TreeCount = count; else BushCount = count;
            return (Keep(rings), Keep(shade), Keep(tails));
        }
        var (b1, b2, b3) = Rings(PlantKind.Bush, 3.3f, 0.9f, 1.5f, BushReach);
        var (t1, t2, t3) = Rings(PlantKind.Tree, 4.4f, 1.7f, 2.5f, TreeReach);
        return (b1, b2, b3, t1, t2, t3);
    }

    // ---- hole numbers ---------------------------------------------------------------------------------------------

    /// <summary>Each number stands beside its own line where the least ink lies, clear of tees, other lines and other numbers.</summary>
    void PlaceNumbers()
    {
        using var map = new SKBitmap(new SKImageInfo(W, H, SKColorType.Gray8, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(map)) DrawGround(canvas);
        var px = map.GetPixelSpan(); var ink = new float[W * H];
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) ink[y * W + x] = 255 - px[y * map.RowBytes + x];
        var tees = _play.SelectMany(h => h.Tees).Select(Projection.Map).ToList();
        foreach (var (number, line, _) in _play)
        {
            double least = double.MaxValue; SKPoint best = line[0];
            for (int k = 0; k <= 36; k++)
            {
                float share = 0.2f + 0.6f * k / 36;
                SKPoint on = OcmPlanRenderer.Along(line, share), way = Unit(OcmPlanRenderer.Along(line, share + 0.01f) - OcmPlanRenderer.Along(line, share - 0.01f));
                foreach (float off in new[] { 12f, -12, 15, -15, 19, -19 })
                {
                    var p = new SKPoint(on.X - way.Y * off, on.Y + way.X * off);
                    if (!OnPage(p, 20)) continue;
                    double dark = 0;
                    for (int y = -8; y < 8; y++) for (int x = -8; x < 8; x++) dark += ink[Cell(new SKPoint(p.X + x, p.Y + y))];
                    double cost = dark / 256 * 1.2 + Math.Abs(share - 0.5) * 12 + (Math.Abs(off) - 12) * 1.2;
                    cost += 120 * _numbers.Values.Count(q => SKPoint.Distance(p, q) < 26) + 60 * _play.Count(h => h.Number != number && Nearest(p, h.Line) < 11) + 60 * tees.Count(t => SKPoint.Distance(p, t) < 16);
                    if (Nearest(p, line) < 10) cost += 60;   // the far side of a turn
                    if (cost < least) (least, best) = (cost, p);
                }
            }
            _numbers[number] = best;
        }
    }

    static float Nearest(SKPoint p, List<SKPoint> pts) => pts.Zip(pts.Skip(1)).Min(s => StrantzPlanRenderer.ToSegment(p, s.First, s.Second));
}
