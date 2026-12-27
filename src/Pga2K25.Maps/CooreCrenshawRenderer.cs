using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// The Coore &amp; Crenshaw scorecard map, inspired by their pencil routing plans: the course in grey pencil on white paper,
/// seen from about 45° above the horizon (<see cref="ObliqueView"/>). Each hole is a flat grey shape with a ragged ink edge,
/// darker greens and bare-paper sand; fine contours and loose grass strokes run off into the paper, trees stand upright, and
/// thin lines run from the tees to the turn and the green. The scorecard is a hand-lettered strip under it. 17 × 11 in
/// landscape; page units are 1/100 in. Everything is drawn from the course file, seeded from its name so a course draws the
/// same way every time; none of the firm's artwork, lettering or marks is used.
/// </summary>
public sealed partial class CooreCrenshawRenderer : IDisposable
{
    public const float PageW = 1700, PageH = 1100;
    public const string StyleCredit = "Inspired by the routing plans of Coore & Crenshaw";
    /// <summary>Sine of the view's elevation: about 44° above the horizon.</summary>
    public const double Foreshortening = 0.70;
    public const float NumberRadius = 7.6f;

    /// <summary>Gap (m) up to which bunker pieces join, unless the course's Bunker merge is smaller.</summary>
    const double BunkerMergeMetres = 4;
    /// <summary>Golf within this many metres of a line of play is drawn; practice golf within <see cref="PracticeReach"/> of the first tee or last green too.</summary>
    const double PlayReach = 60, PracticeReach = 160;
    /// <summary>The plot runs ±1000 m; past it the ground carries on at its edge height.</summary>
    const double PlotEdge = 990;
    const double GroundPad = 260, GroundCell = 2, MinSeaSquareMetres = 2000;
    /// <summary>The land starts to fade this far (m) from the golf, and is bare paper this much further on.</summary>
    const double FadeFrom = 60, FadeOver = 150;
    /// <summary>A course of a few holes isn't blown up past this many page units to a metre.</summary>
    const double LargestScale = 1.6;
    /// <summary>The most contour levels, grass strokes for one scatter group, and upright trees.</summary>
    const int MostLevels = 60, MaxScatter = 4000, MostTrees = 5000;
    /// <summary>With fewer grass strokes than this the steepest ground is stroked too, so the holes don't float on bare paper.</summary>
    const int FewStrokes = 400;
    /// <summary>The land is bare paper from here down, clear of the strip.</summary>
    const float Foot = 955;

    static readonly SKRect GolfBox = new(105, 72, 1595, 900);
    static readonly SKColor Paper = new(253, 253, 252);

    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly ScorecardMapOptions _o;
    readonly List<HoleLayout> _holes;
    readonly List<List<Vec2>> _fairways, _greens, _sand, _turf;
    readonly List<Vec2> _golf;
    readonly Heightfield _field;
    readonly float[] _heights, _slopes;       // the replayed ground, and the same smoothed for the strokes to follow
    readonly float[] _far, _fade;             // metres to the golf, and how strongly the land is drawn (0 to 1)
    readonly double _seaLevel, _base, _unit;  // _unit: metres to one page unit
    readonly int _seed;
    readonly SKTypeface _hand;

    public SKSize Page { get; } = new(PageW, PageH);
    public ObliqueView View { get; }
    /// <summary>The sea's outlines in the world (fill even-odd); empty inland.</summary>
    public IReadOnlyList<List<Vec2>> Sea { get; }
    /// <summary>Metres between contours.</summary>
    public double Interval { get; }
    /// <summary>Where each hole number is printed, in page units.</summary>
    public IReadOnlyDictionary<int, SKPoint> NumberSpots => _numbers;
    /// <summary>Upright trees on the map, thinned where they crowd. A bush is never drawn as a tree.</summary>
    public int TreeCount => _trees.Count;
    public int BushCount => _bushes.Count;
    public int StrokeCount { get; private set; }

    // The drawing, laid out once in page units and shared by the PNG and the PDF.
    readonly SortedDictionary<(int Tone, bool Heavy), SKPath> _contours = [];
    readonly SortedDictionary<(int Tone, bool Near), SKPath> _strokes = [];
    readonly List<(SKPoint From, SKPoint To, float Width, byte Alpha)> _bushes = [];
    readonly List<(SKPoint At, float Height, TreeForm Form, int Seed)> _trees = [];
    readonly Dictionary<int, SKPoint> _numbers = [];
    readonly SKPath _turfPath, _greenPath, _sandPath, _teePath, _rollPath;
    readonly List<SKPath> _waters = [];
    readonly List<SKPoint> _practice = [];

    public CooreCrenshawRenderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options;
        _seed = HurdzanStyleRenderer.StableSeed(course.Name ?? "");
        _holes = layers.Holes.Where(h => h.Route.Count >= 2).OrderBy(h => h.Hole.Number).ToList();
        _fairways = layers.Fairways.Where(OnTheCourse).ToList();
        _greens = layers.Greens.Where(OnTheCourse).ToList();
        _sand = layers.MergedBunkers(options.MergeBunkers ? Math.Min(BunkerMergeMetres, options.BunkerMergeMetres) : 1).Where(OnTheCourse).ToList();
        _golf = _holes.SelectMany(h => h.Route.Concat(h.Hole.Tees)).Concat(_fairways.SelectMany(f => f)).Concat(_greens.SelectMany(g => g)).ToList();
        if (_golf.Count == 0) _golf.AddRange(layers.Grass.SelectMany(g => g));
        if (_golf.Count == 0) _golf.AddRange([new Vec2(-500, -300), new Vec2(500, 300)]);

        _field = TerrainReplay.Build(course, new Vec2(_golf.Min(p => p.X) - GroundPad, _golf.Min(p => p.Z) - GroundPad),
            new Vec2(_golf.Max(p => p.X) + GroundPad, _golf.Max(p => p.Z) + GroundPad), new TerrainModelOptions { CellMetres = GroundCell, LargeBrushHardness = 0.3 });
        int w = _field.Width, h = _field.Height;
        var raw = new float[w * h];
        Parallel.For(0, h, z =>
        {
            for (int x = 0; x < w; x++)
            {
                var c = _field.CellCentre(x, z);
                raw[z * w + x] = (float)_field.Sample(new Vec2(Math.Clamp(c.X, -PlotEdge, PlotEdge), Math.Clamp(c.Z, -PlotEdge, PlotEdge)));
            }
        });
        _heights = HurdzanStyleRenderer.Blur(raw, w, h, 1.5f);
        _slopes = HurdzanStyleRenderer.Blur(raw, w, h, 3);
        _seaLevel = TerrainReplay.DetectSeaLevel(course) + 0.05;
        Sea = SeaRings(raw);
        (_far, _fade) = Fade();

        var along = (_holes.Count > 0 ? _holes.SelectMany(x => x.Route) : _golf).Select(Height).Order().ToList();
        _base = along[along.Count / 2];
        View = ObliqueView.Place(_golf, Lifted, GolfBox, options.AutoRotate ? BestTurn() : 0, Foreshortening);
        if (View.PointsPerMetre > LargestScale)
            View = ObliqueView.Place(_golf, Lifted, GolfBox, View.RotationDegrees, Foreshortening, 1.05 * View.PointsPerMetre / LargestScale);
        _unit = 1 / View.PointsPerMetre;

        // A green's surround and its fairway are one shape, as on the plans.
        var collars = _greens.Select(g => new Ribbon([.. g, g[0]], 10)).Concat(_fairways.Select(f => new Ribbon([.. f, f[0]], 2))).ToList();
        _turf = ShapeMerger.Merge([.. _fairways, .. _greens], collars, [], closeRadius: 3, smooth: 0.6, cell: 0.6);
        _turfPath = Shape(_turf.Select((r, i) => Ragged(r, 1.8, 2.1, _seed + i)));
        _greenPath = Shape(_greens.Select((r, i) => Ragged(r, 0.33, 1.7, _seed + 500 + i)));
        _sandPath = Shape(_sand.Select((r, i) => Ragged(r, 0.75, 1.6, _seed + 900 + i)));
        _teePath = Shape(TeePads().Select((r, i) => Ragged(r, 0.6, 1.5, _seed + 1500 + i)), SKPathFillType.Winding);

        // By the relief round the golf: a mountain at the plot's edge shouldn't cost the course its contours.
        var near = _heights.Where((z, i) => _fade[i] > 0.4f && z > _seaLevel).DefaultIfEmpty((float)_base).ToList();
        Interval = new[] { 1.0, 2, 5, 10 }.First(step => step == 10 || (near.Max() - near.Min()) / step <= MostLevels);
        TraceContours();
        LayOutWater();
        LayOutPlanting();
        _rollPath = Rolls();
        PlaceNumbers();
        PlacePractice();
        _hand = LoadFont();
    }

    public void Dispose()
    {
        foreach (var p in _contours.Values.Concat(_strokes.Values).Concat(_waters).Concat([_turfPath, _greenPath, _sandPath, _teePath, _rollPath])) p.Dispose();
        _hand.Dispose();
    }

    static SKTypeface LoadFont()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", "sketches", "ArchitectsDaughter-Regular.ttf");
        return (File.Exists(path) ? SKTypeface.FromFile(path) : null) ?? SKTypeface.FromFamilyName("Segoe Print", SKFontStyle.Normal);
    }

    bool OnTheCourse(List<Vec2> ring)
    {
        if (ring.Count < 3) return false;
        if (_holes.Count == 0) return true;
        var first = _holes[0].BackTee; var last = _holes[^1].Route[^1];
        return ring.Any(p => _layers.DistanceToPlay(p) <= PlayReach || Vec2.Distance(p, first) <= PracticeReach || Vec2.Distance(p, last) <= PracticeReach);
    }

    // ---- the ground -----------------------------------------------------------------------------------------------

    double Height(Vec2 p) => Bilinear(_heights, p);
    /// <summary>What the view lifts a point by: its true height over the course's middle height. The sea lies flat.</summary>
    double Lifted(Vec2 p) => Math.Max(Height(p), _seaLevel) - _base;
    SKPoint Map(Vec2 p) => View.Map(p);
    bool Dry(Vec2 p) => Height(p) > _seaLevel;

    float Bilinear(float[] m, Vec2 p)
    {
        int w = _field.Width, h = _field.Height;
        double fx = Math.Clamp((p.X - _field.Origin.X) / _field.Cell - 0.5, 0, w - 1.001), fz = Math.Clamp((p.Z - _field.Origin.Z) / _field.Cell - 0.5, 0, h - 1.001);
        int i = (int)fx, j = (int)fz, q = j * w + i; float a = (float)(fx - i), b = (float)(fz - j);
        return (m[q] * (1 - a) + m[q + 1] * a) * (1 - b) + (m[q + w] * (1 - a) + m[q + w + 1] * a) * b;
    }

    /// <summary>The way uphill and how steep (rise over run), on the smoothed ground.</summary>
    Vec2 Slope(Vec2 p)
    {
        const double d = GroundCell;
        return new Vec2((Bilinear(_slopes, p + new Vec2(d, 0)) - Bilinear(_slopes, p - new Vec2(d, 0))) / (2 * d),
                        (Bilinear(_slopes, p + new Vec2(0, d)) - Bilinear(_slopes, p - new Vec2(0, d))) / (2 * d));
    }

    List<List<Vec2>> SeaRings(float[] ground)
    {
        if (!ground.Any(z => z <= _seaLevel)) return [];
        // The rim is raised, so sea that runs off the ground still closes into a ring.
        int w = _field.Width, h = _field.Height;
        var z = Array.ConvertAll(ground, v => (double)v);
        for (int x = 0; x < w; x++) z[x] = z[(h - 1) * w + x] = _seaLevel + 1;
        for (int y = 0; y < h; y++) z[y * w] = z[y * w + w - 1] = _seaLevel + 1;
        var all = new bool[z.Length]; Array.Fill(all, true);
        return MarchingSquares.Trace(_field, z, all, _seaLevel).Where(r => r.Count >= 4 && Geometry.Area(r) >= MinSeaSquareMetres).ToList();
    }

    /// <summary>The land is drawn round the golf and fades into the paper, at a distance that wanders.</summary>
    (float[] Far, float[] Fade) Fade()
    {
        int w = _field.Width, h = _field.Height;
        using var map = new SKBitmap(new SKImageInfo(w, h, SKColorType.Gray8, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(map))
        {
            canvas.Clear(SKColors.Black);
            canvas.Scale((float)(1 / _field.Cell)); canvas.Translate((float)-_field.Origin.X, (float)-_field.Origin.Z);
            using var fill = new SKPaint { Color = SKColors.White, StrokeWidth = 4 }; using var line = new SKPaint { Color = SKColors.White, StrokeWidth = 4, Style = SKPaintStyle.Stroke };
            void Draw(IReadOnlyList<Vec2> pts, bool area)
            {
                using var b = new SKPathBuilder(); b.AddPoly(pts.Select(p => new SKPoint((float)p.X, (float)p.Z)).ToArray(), close: area);
                using var path = b.Detach(); canvas.DrawPath(path, area ? fill : line);
            }
            foreach (var hole in _holes) Draw(hole.Route, false);
            foreach (var f in _fairways.Concat(_greens)) Draw(f, true);
            if (_holes.Count == 0) foreach (var g in _layers.Grass) Draw(g, true);
        }
        var golf = new bool[w * h]; var px = map.GetPixelSpan();
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) golf[y * w + x] = px[y * map.RowBytes + x] >= 128;
        if (!golf.Contains(true)) golf[h / 2 * w + w / 2] = true;
        var far = Array.ConvertAll(ShapeMerger.DistanceTransform(golf, w, h), d => (float)(Math.Sqrt(d) * _field.Cell));
        var wander = HurdzanStyleRenderer.Noise(w, h, 60, 60, 2, _seed + 1);
        var fade = new float[w * h];
        for (int i = 0; i < fade.Length; i++) fade[i] = Smooth((float)(1 - (far[i] + (wander[i] - 0.5f) * 130 - FadeFrom) / FadeOver));
        return (far, fade);
    }

    static float Smooth(float t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>How strongly the land is drawn at a spot: less far from the golf, and nothing at the paper's edge, in the strip or in the sea.</summary>
    float Tone(Vec2 p, SKPoint at)
    {
        float edge = Math.Min(Math.Min(at.X, PageW - at.X), Math.Min(at.Y, Foot - at.Y));
        return edge <= 14 || !Dry(p) ? 0 : Bilinear(_fade, p) * Smooth((edge - 14) / 62);
    }

    /// <summary>The turn that draws the course largest, in 3° steps, leaning a little towards north-up when it's close.</summary>
    double BestTurn()
    {
        // A few thousand points are plenty to measure the bounds by.
        var pts = _golf.Where((_, i) => i % Math.Max(1, _golf.Count / 3000) == 0).ToList();
        return Enumerable.Range(0, 120).Select(i => i * 3.0).MaxBy(turn =>
            ObliqueView.Place(pts, Lifted, GolfBox, turn, Foreshortening).PointsPerMetre * (1 - Math.Min(turn, 360 - turn) * 4e-4));
    }

    // ---- hand lines ----------------------------------------------------------------------------------------------

    /// <summary>
    /// A drawn edge: the outline pushed in and out by wander at two sizes, rougher in some stretches than others, with a
    /// notch now and then. <paramref name="reach"/> and <paramref name="step"/> are in page units.
    /// </summary>
    List<Vec2> Ragged(IReadOnlyList<Vec2> ring, double reach, double step, int seed)
    {
        double length = Geometry.Perimeter(ring);
        int n = Math.Max(8, (int)(length / (step * _unit)));
        var pts = Geometry.ResampleClosed(ring, n);
        n = pts.Count;
        var rnd = new Random(seed);
        double[] small = Wander(n, 1, rnd), wide = Wander(n, 4, rnd), rough = Wander(n, 14, rnd), push = new double[n];
        for (int i = 0; i < n; i++) push[i] = (0.55 * small[i] + 0.75 * wide[i]) * Math.Clamp(rough[i] * 0.6 + 0.55, 0.1, 1.5);
        for (int k = (int)(length / (66 * _unit)); k > 0; k--)
        {
            int at = rnd.Next(n), half = rnd.Next(2, 4); double deep = 1.2 + rnd.NextDouble() * 1.4;
            for (int j = -half; j <= half; j++) push[((at + j) % n + n) % n] -= deep * (0.5 + 0.5 * Math.Cos(Math.PI * j / (half + 1)));
        }
        double turn = 0;
        for (int i = 0; i < n; i++) { var a = pts[i]; var b = pts[(i + 1) % n]; turn += a.X * b.Z - b.X * a.Z; }
        double outward = turn > 0 ? 1 : -1;
        return pts.Select((p, i) =>
        {
            var t = (pts[(i + 1) % n] - pts[(i + n - 1) % n]).Normalized();
            return p + new Vec2(t.Z, -t.X) * (push[i] * reach * _unit * outward);
        }).ToList();
    }

    /// <summary>Smoothed noise round a closed line, about ±1.</summary>
    static double[] Wander(int n, double sigma, Random rnd)
    {
        var raw = new double[n]; var o = new double[n];
        for (int i = 0; i < n; i++) raw[i] = rnd.NextDouble() * 2 - 1;
        int r = (int)Math.Ceiling(sigma * 3);
        var kernel = Enumerable.Range(-r, 2 * r + 1).Select(j => Math.Exp(-j * j / (2 * sigma * sigma))).ToArray();
        for (int i = 0; i < n; i++) for (int j = -r; j <= r; j++) o[i] += raw[((i + j) % n + n) % n] * kernel[j + r];
        double size = Math.Sqrt(o.Sum(v => v * v) / n) + 1e-9;
        for (int i = 0; i < n; i++) o[i] /= size;
        return o;
    }

    SKPath Shape(IEnumerable<IReadOnlyList<Vec2>> rings, SKPathFillType fill = SKPathFillType.EvenOdd)
    {
        using var b = new SKPathBuilder { FillType = fill };
        foreach (var r in rings.Where(r => r.Count >= 3)) b.AddPoly(r.Select(Map).ToArray(), close: true);
        return b.Detach();
    }

    /// <summary>A loose stroke that follows the contour from a spot, wandering a little. In page units it runs about <paramref name="length"/>.</summary>
    List<SKPoint> Stroke(Vec2 from, double length, double wander, Random rnd)
    {
        double step = 3 * _unit; int side = rnd.Next(2) * 2 - 1;
        var pts = new List<SKPoint> { View.Map(from) }; var p = from;
        for (int i = Math.Max(3, (int)(length / 3)); i > 0; i--)
        {
            var up = Slope(p); var t = up.Length > 0.01 ? new Vec2(-up.Z, up.X).Normalized() : new Vec2(1, 0);
            p += t * (side * step) + new Vec2(rnd.NextDouble() - 0.5, rnd.NextDouble() - 0.5) * (wander * 3.4 * _unit);
            pts.Add(View.Map(p));
        }
        return pts;
    }

    // ---- laying the drawing out ----------------------------------------------------------------------------------

    void TraceContours()
    {
        int w = _field.Width, h = _field.Height;
        var ground = Array.ConvertAll(_slopes, z => (double)z);
        var drawn = Array.ConvertAll(_fade, f => f > 0.01f);
        int from = (int)Math.Ceiling(Math.Max(ground.Min(), _seaLevel) / Interval), to = (int)Math.Floor(ground.Max() / Interval);
        if (to < from) return;
        var levels = new List<List<Vec2>>[to - from + 1];
        Parallel.For(0, levels.Length, i => levels[i] = MarchingSquares.Trace(_field, ground, drawn, (from + i) * Interval).Where(l => l.Count >= 14).ToList());
        var runs = new Dictionary<(int, bool), SKPathBuilder>();
        for (int i = 0; i < levels.Length; i++)
        {
            double lift = (from + i) * Interval - _base; bool heavy = (from + i) % 5 == 0;
            foreach (var line in levels[i])
            {
                var at = line.Select(p => View.Map(p, lift)).ToList();
                var tone = line.Select((p, k) => (int)(Tone(p, at[k]) * 5)).ToList();
                for (int a = 0; a < line.Count - 1;)
                {
                    int b = a + 1;
                    while (b < line.Count - 1 && tone[b] == tone[a]) b++;
                    if (tone[a] > 0)
                    {
                        if (!runs.TryGetValue((tone[a], heavy), out var path)) runs[(tone[a], heavy)] = path = new SKPathBuilder();
                        path.AddPoly(at.GetRange(a, b - a + 1).ToArray(), close: false);
                    }
                    a = b;
                }
            }
        }
        foreach (var (key, b) in runs) { _contours[key] = b.Detach(); b.Dispose(); }
    }

    /// <summary>Ponds, creeks and walled water: bare paper inside an ink bank. Each body's shores fill even-odd, so islands stay land.</summary>
    void LayOutWater()
    {
        foreach (var body in _layers.WaterBodies) _waters.Add(Shape(body));
        foreach (var ring in _layers.WaterAreas.Where(OnTheCourse)) _waters.Add(Shape([ring]));
        foreach (var r in _layers.TrimToPlay(_layers.WaterRibbons, FadeFrom + FadeOver / 2).Where(r => r.Points.Count >= 2))
            _waters.Add(Shape(ShapeMerger.Merge([], [r with { Width = Math.Max(2, r.Width) }], [], closeRadius: 0.5, smooth: 0.5, cell: 0.5)));
    }

    void LayOutPlanting()
    {
        var rnd = new Random(_seed + 9);
        var grasses = new List<Vec2>(); var bushes = new List<Vec2>(); var trees = new List<(Vec2 At, double Scale, TreeForm Form)>();
        void Add(PlantSpecies s, Vec2 at, double scale)
        {
            if (s.Kind == PlantKind.Tree) trees.Add((at, scale, s.Form));
            else if (s.Kind == PlantKind.Bush) bushes.Add(at);
            else if (s.Kind == PlantKind.Grass) grasses.Add(at);
        }
        foreach (var o in _course.PlacedObjects)
            if (PlantSpecies.Of(o.AssetPath) is { } s) Add(s, o.Position, o.Scale);
        // Scatter groups and planted areas store no positions: their plants are spread at random inside them.
        foreach (var g in _course.PlacedClusters)
        {
            if (PlantSpecies.Of(g.AssetPath) is not { } s) continue;
            for (int i = Math.Min(g.Count, MaxScatter); i > 0; i--)
            {
                double a = rnd.NextDouble() * Math.PI * 2, d = Math.Sqrt(rnd.NextDouble()) * g.Radius;
                Add(s, g.Centre + new Vec2(Math.Cos(a) * d, Math.Sin(a) * d), 1);
            }
        }
        foreach (var area in _course.PlacedAreas)
        {
            if (PlantSpecies.Of(area.AssetPath) is not { } s || area.Outline.Count < 3) continue;
            double x0 = area.Outline.Min(p => p.X), x1 = area.Outline.Max(p => p.X), z0 = area.Outline.Min(p => p.Z), z1 = area.Outline.Max(p => p.Z);
            for (int want = Math.Min(area.EstimatedCount, MaxScatter), tries = want * 4; want > 0 && tries > 0; tries--)
            {
                var p = new Vec2(x0 + rnd.NextDouble() * (x1 - x0), z0 + rnd.NextDouble() * (z1 - z0));
                if (Geometry.Contains(area.Outline, p)) { Add(s, p, 1); want--; }
            }
        }

        // Grass strokes, close together beside the golf and sparse further out.
        var spread = grasses.ToArray(); rnd.Shuffle(spread);
        var runs = new Dictionary<(int, bool), SKPathBuilder>(); var taken = new HashSet<(int, int, int)>();
        void Lay(Vec2 p, bool sparse)
        {
            double far = Bilinear(_far, p) / _unit;
            int gap = far < 21 ? 6 : far < 42 ? 9 : 18;
            if (sparse) gap = gap * 3 / 2;
            var cell = ((int)Math.Floor(p.X / (gap * _unit)), (int)Math.Floor(p.Z / (gap * _unit)), gap);
            if (taken.Contains(cell)) return;
            var at = View.Map(p); int tone = (int)Math.Ceiling(Tone(p, at) * 4);
            if (tone < 1 || OnGolf(at)) return;
            taken.Add(cell); StrokeCount++;
            var key = (tone, far < 25);
            if (!runs.TryGetValue(key, out var path)) runs[key] = path = new SKPathBuilder();
            path.AddPoly(Stroke(p, far < 42 ? 7 + rnd.NextDouble() * 11 : 5 + rnd.NextDouble() * 5, 0.75, rnd).ToArray(), close: false);
        }
        foreach (var p in spread) Lay(p, sparse: false);
        if (StrokeCount < FewStrokes)
            for (int i = 0; i < 60000; i++)
            {
                var p = new Vec2(_field.Origin.X + rnd.NextDouble() * _field.Width * _field.Cell, _field.Origin.Z + rnd.NextDouble() * _field.Height * _field.Cell);
                if (Slope(p).Length > 0.16) Lay(p, sparse: true);
            }
        foreach (var (key, b) in runs) { _strokes[key] = b.Detach(); b.Dispose(); }

        // A short dash for a bush, one to a spot.
        var spots = new HashSet<(int, int)>();
        foreach (var p in bushes)
        {
            var at = View.Map(p); float tone = Tone(p, at);
            if (tone < 0.08f || OnGolf(at) || !spots.Add(((int)Math.Floor(p.X / (4.7 * _unit)), (int)Math.Floor(p.Z / (4.7 * _unit))))) continue;
            double turn = -0.7 + rnd.NextDouble() * 0.95, half = 0.5 + rnd.NextDouble() * 1.6;
            var d = new SKPoint((float)(half * Math.Cos(turn)), (float)(half * Math.Sin(turn)));
            _bushes.Add((at - d, at + d, 0.6f + (float)rnd.NextDouble() * 0.55f, (byte)(60 + 110 * tone)));
        }

        // Upright trees. They stand as close as they were planted, so a wood is a dark mass and an open stand stays open.
        var standing = trees.Select(t => (At: View.Map(t.At), World: t.At, t.Scale, t.Form)).Where(t => Tone(t.World, t.At) > 0.1f && !InWater(t.At) && !HidesAGreen(t.At))
            .OrderBy(t => t.At.Y).ThenBy(t => t.At.X).ToList();
        foreach (var (across, down) in new[] { (3.4f, 2.6f), (5f, 5f), (8f, 11f), (11f, 15f), (15f, 20f) })
        {
            _trees.Clear();
            var near = new Dictionary<(int, int), List<SKPoint>>();
            foreach (var t in standing)
            {
                var (i, j) = ((int)(t.At.X / across), (int)(t.At.Y / down)); bool crowded = false;
                for (int a = -1; a <= 1 && !crowded; a++) for (int b = -1; b <= 1 && !crowded; b++)
                    crowded = near.TryGetValue((i + a, j + b), out var there) && there.Any(q => Math.Abs(q.X - t.At.X) <= across && Math.Abs(q.Y - t.At.Y) <= down);
                if (crowded) continue;
                (near.TryGetValue((i, j), out var mine) ? mine : near[(i, j)] = []).Add(t.At);
                _trees.Add((t.At, (float)((9 + rnd.NextDouble() * 4.5) * Math.Clamp(t.Scale, 0.75, 1.3)), t.Form, rnd.Next()));
            }
            if (_trees.Count <= MostTrees) break;
        }
    }

    bool OnGolf(SKPoint at) => _turfPath.Contains(at.X, at.Y) || _sandPath.Contains(at.X, at.Y) || InWater(at);
    bool InWater(SKPoint at) => _waters.Any(w => w.Bounds.Contains(at) && w.Contains(at.X, at.Y));
    bool HidesAGreen(SKPoint at) => new[] { 0f, 4, 8, 12 }.Any(up => _greenPath.Contains(at.X, at.Y - up));

    /// <summary>A few faint strokes on the fairways where the ground breaks.</summary>
    SKPath Rolls()
    {
        using var b = new SKPathBuilder(); var rnd = new Random(_seed + 21);
        if (_turf.Count == 0) return b.Detach();
        double x0 = _turf.Min(r => r.Min(p => p.X)), x1 = _turf.Max(r => r.Max(p => p.X)), z0 = _turf.Min(r => r.Min(p => p.Z)), z1 = _turf.Max(r => r.Max(p => p.Z));
        for (int i = 0, drawn = 0; i < 26000 && drawn < 520; i++)
        {
            var p = new Vec2(x0 + rnd.NextDouble() * (x1 - x0), z0 + rnd.NextDouble() * (z1 - z0));
            if (Bilinear(_far, p) > 0 || Slope(p).Length < 0.13) continue;
            b.AddPoly(Stroke(p, 8 + rnd.NextDouble() * 8, 0.5, rnd).ToArray(), close: false); drawn++;
        }
        return b.Detach();
    }

    /// <summary>A small pad at each tee set, turned along the line of play; spots within 9 m share one.</summary>
    List<List<Vec2>> TeePads()
    {
        var pads = new List<List<Vec2>>(); double l = Math.Max(6.5, 6 * _unit), w = Math.Max(5.7, 5.2 * _unit);
        foreach (var h in _holes)
        {
            var used = new List<Vec2>();
            foreach (var t in h.Hole.Tees.Prepend(h.BackTee))
            {
                if (used.Any(q => Vec2.Distance(q, t) < 9)) continue;
                used.Add(t);
                var a = (h.Route[1] - t).Normalized(); var s = new Vec2(-a.Z, a.X);
                pads.Add([t + a * l + s * (w * 0.6), t + a * (l * 0.6) + s * w, t - a * (l * 0.6) + s * w, t - a * l + s * (w * 0.6),
                          t - a * l - s * (w * 0.6), t - a * (l * 0.6) - s * w, t + a * (l * 0.6) - s * w, t + a * l - s * (w * 0.6)]);
            }
        }
        return pads;
    }

    /// <summary>The lines of play for a hole: from the back tee and the front one (the plans show two), each to the turn and the green.</summary>
    static IEnumerable<List<Vec2>> LinesOfPlay(HoleLayout h)
    {
        var rest = h.Route.Skip(1).ToList();
        yield return [h.BackTee, .. rest];
        if (h.Hole.Tees.Count > 1 && Vec2.Distance(h.Hole.Tees[0], h.BackTee) >= 9) yield return [h.Hole.Tees[0], .. rest];
    }

    static double DistanceTo(IReadOnlyList<SKPoint> line, SKPoint p)
    {
        double best = double.MaxValue;
        for (int i = 1; i < line.Count; i++)
        {
            float dx = line[i].X - line[i - 1].X, dy = line[i].Y - line[i - 1].Y, len = dx * dx + dy * dy;
            float t = len < 1e-6f ? 0 : Math.Clamp(((p.X - line[i - 1].X) * dx + (p.Y - line[i - 1].Y) * dy) / len, 0, 1);
            best = Math.Min(best, SKPoint.Distance(p, new SKPoint(line[i - 1].X + dx * t, line[i - 1].Y + dy * t)));
        }
        return best;
    }

    /// <summary>A line or outline on the page with the box round it: most spots tried are nowhere near most lines, and the box says so at once.</summary>
    sealed class PageLine
    {
        readonly IReadOnlyList<SKPoint> _points;
        readonly SKRect _box;

        public PageLine(IEnumerable<SKPoint> points, bool closed = false)
        {
            var list = points.ToList();
            if (closed && list.Count > 0) list.Add(list[0]);
            _points = list;
            if (list.Count > 0) _box = new SKRect(list.Min(p => p.X), list.Min(p => p.Y), list.Max(p => p.X), list.Max(p => p.Y));
        }

        /// <summary>True within <paramref name="room"/> of the line.</summary>
        public bool Within(SKPoint p, double room) => Close(p, room) && DistanceTo(_points, p) < room;

        /// <summary>True inside the outline.</summary>
        public bool Holds(SKPoint p) => Close(p, 0) && Inside(_points, p);

        public bool Near(SKPoint p, double room) => Holds(p) || Within(p, room);

        // A hair of slack, so rounding never turns away a point the full measure would have taken.
        bool Close(SKPoint p, double room) => _points.Count > 1
            && p.X >= _box.Left - room - 0.01 && p.X <= _box.Right + room + 0.01 && p.Y >= _box.Top - room - 0.01 && p.Y <= _box.Bottom + room + 0.01;
    }

    static bool Inside(IReadOnlyList<SKPoint> ring, SKPoint p)
    {
        bool inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            if (ring[i].Y > p.Y != ring[j].Y > p.Y && p.X < (ring[j].X - ring[i].X) * (p.Y - ring[i].Y) / (ring[j].Y - ring[i].Y) + ring[i].X) inside = !inside;
        return inside;
    }

    /// <summary>Each number goes on or beside its own line, clear of greens, sand, tees, other lines and other numbers.</summary>
    void PlaceNumbers()
    {
        var lines = _holes.Select(h => h.Route.Select(Map).ToList()).ToList();
        var beside = lines.Select(l => new PageLine(l)).ToList();
        var keepOff = _greens.Concat(_sand).Select(r => new PageLine(r.Select(Map), closed: true)).ToList();
        var turf = _turf.Select(r => new PageLine(r.Select(Map), closed: true)).ToList();
        var tees = _holes.SelectMany(h => h.Hole.Tees.Append(h.BackTee)).Select(Map).ToList();
        for (int i = 0; i < _holes.Count; i++)
        {
            double best = double.MaxValue; SKPoint spot = lines[i][0];
            for (int k = 0; k <= 40; k++)
            {
                double share = 0.18 + 0.64 * k / 40; var (on, t) = Along(lines[i], share);
                foreach (float off in new[] { 0f, 11, -11, 15, -15, 20, -20 })
                {
                    var p = new SKPoint(on.X - t.Y * off, on.Y + t.X * off);
                    double cost = Math.Abs(share - 0.5) * 6 + Math.Abs(Math.Abs(off) - 11) * 0.35;
                    cost += 60 * keepOff.Count(r => r.Near(p, NumberRadius + 1.5)) + 80 * _numbers.Values.Count(q => SKPoint.Distance(p, q) < 2.6 * NumberRadius);
                    cost += 50 * tees.Count(q => SKPoint.Distance(p, q) < NumberRadius + 7) + 40 * beside.Where((l, j) => j != i && l.Within(p, NumberRadius + 2)).Count();
                    if (turf.Any(r => r.Within(p, NumberRadius + 1))) cost += 9;
                    if (!turf.Any(r => r.Holds(p))) cost += 5;
                    if (cost < best) { best = cost; spot = p; }
                }
            }
            _numbers[_holes[i].Hole.Number] = spot;
        }
    }

    static (SKPoint At, SKPoint Along) Along(IReadOnlyList<SKPoint> line, double share)
    {
        double left = share * line.Zip(line.Skip(1), SKPoint.Distance).Sum(d => d);
        for (int i = 1; i < line.Count; i++)
        {
            float d = SKPoint.Distance(line[i - 1], line[i]);
            if ((left > d && i < line.Count - 1) || d < 1e-3f) { left -= d; continue; }
            var t = new SKPoint((line[i].X - line[i - 1].X) / d, (line[i].Y - line[i - 1].Y) / d);
            float far = (float)Math.Min(left, d);
            return (new SKPoint(line[i - 1].X + t.X * far, line[i - 1].Y + t.Y * far), t);
        }
        return (line[0], new SKPoint(1, 0));
    }

    /// <summary>The word PRACTICE beside up to two greens that no hole plays to, in the quietest spot near each.</summary>
    void PlacePractice()
    {
        if (_holes.Count == 0) return;
        var spare = _greens.Where(g => !_holes.Any(h => Geometry.Contains(g, h.Route[^1]) || Geometry.DistanceToEdge(g, h.Route[^1]) < 12)).Take(2);
        var greens = _greens.Select(g => new PageLine(g.Select(Map), closed: true)).ToList();
        var edges = _turf.Concat(_sand).Select(r => new PageLine(r.Select(Map), closed: true)).ToList();
        var lines = _holes.SelectMany(LinesOfPlay).Select(l => new PageLine(l.Select(Map))).ToList();
        var dots = _numbers.Values.Select(p => (p, NumberRadius + 2f)).Concat(_holes.SelectMany(h => h.Hole.Tees).Select(t => (View.Map(t), 6f)))
            .Concat(_trees.Select(t => (new SKPoint(t.At.X, t.At.Y - 5), 5f))).ToList();
        foreach (var g in spare)
        {
            var on = View.Map(new Vec2(g.Average(p => p.X), g.Average(p => p.Z)));
            double best = double.MaxValue; SKPoint spot = on;
            for (int dx = -60; dx <= 60; dx += 4)
                for (int dy = -40; dy <= 44; dy += 3)
                {
                    double cost = Math.Sqrt(dx * dx + 1.7 * dy * dy) * 0.6;
                    for (float x = -20; x <= 20; x += 8)
                    {
                        var p = new SKPoint(on.X + dx + x, on.Y + dy - 3);
                        cost += 25 * dots.Count(d => SKPoint.Distance(d.Item1, p) < d.Item2 + 2) + 25 * greens.Count(r => r.Near(p, 5)) + 15 * lines.Count(l => l.Within(p, 4)) + 8 * edges.Count(l => l.Within(p, 5));
                    }
                    foreach (var q in _practice) if (Math.Abs(q.X - on.X - dx) < 50 && Math.Abs(q.Y - on.Y - dy) < 12) cost += 200;
                    if (cost < best) { best = cost; spot = new SKPoint(on.X + dx, on.Y + dy); }
                }
            _practice.Add(spot);
        }
    }
}
