using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.HoleIllustrations;

/// <summary>The shape a plate gives distances for: the biggest bunker in play, or a par 3's green.</summary>
/// <param name="FromTee">Yards from the back tee to its nearest edge, in a straight line.</param>
/// <param name="Depth">Its depth in yards, up the page.</param>
/// <param name="ToGreen">Yards from its far edge to the nearest edge of the green, when that is ahead of it.</param>
public sealed record HazardsBookMeasure(List<Vec2> Shape, bool IsGreen, int FromTee, int Depth, int? ToGreen);

/// <summary>One Hazards Book plate while it is being drawn, in pen units (200 to the inch): words are placed first, then the pen works round them.</summary>
public sealed class HazardsBookSheet : IDisposable
{
    /// <summary>Masks are kept per pen unit; ground heights and water on every fourth.</summary>
    const int W = 1700, H = (int)(HazardsBookPlateRenderer.ArtBottom * 2), Q = 4, Gw = W / Q, Gh = H / Q;
    const double Yd = HoleAnalysis.Yard;
    const float LabelSize = 35;

    /// <summary>The drawing's room inside the frame, and what the side with the distances needs.</summary>
    const float Left = 128, Right = W - 128, Top = 118, Bottom = H, MeasureRoom = 385, OtherRoom = 70;

    static readonly SKColor Ink = HazardsBookPlateRenderer.Ink;

    readonly HoleAnalysis _a;
    readonly SKTypeface _face;
    readonly Random _rng;
    readonly float _k;                       // pen units per yard
    readonly List<SKPoint> _route;
    readonly List<List<SKPoint>> _bunkers, _greens, _fairways, _rocks;
    readonly SKPath _pads;
    readonly HazardsBookMeasure? _measure;
    readonly int _side;                      // +1 when the distances stand on the right

    readonly float[] _mown, _toMown, _toSand, _offLine;   // mown mask, and the distance to mown ground, to sand and to the line of play
    readonly bool[] _block = new bool[W * H];    // where the texture may not go
    bool[] _solid = [];                          // the part of that which is greens, tees and sand
    readonly Heightfield _grid = new(new Vec2(0, 0), Q, Gw, Gh);
    readonly bool[] _known = new bool[Gw * Gh];  // cells the course's ground reaches
    readonly float[] _water, _ashore;            // water (over a half), and how far into it each cell is
    readonly bool _sea;

    readonly SKBitmap _art;
    readonly SKCanvas _c;
    readonly List<HazardsBookWord> _words = [];
    readonly List<SKRect> _taken = [];

    public HazardsBookLayout Layout { get; }

    // ───────────────────────── what is measured ─────────────────────────

    static double OffRoute(HoleAnalysis a, Vec2 p)
    {
        double best = double.MaxValue;
        for (int i = 1; i < a.Route.Count; i++)
        {
            var (s, e) = (a.Route[i - 1], a.Route[i]);
            double dx = e.X - s.X, dz = e.Z - s.Z, l = dx * dx + dz * dz, t = l == 0 ? 0 : Math.Clamp(((p.X - s.X) * dx + (p.Z - s.Z) * dz) / l, 0, 1);
            best = Math.Min(best, Vec2.Distance(p, new Vec2(s.X + t * dx, s.Z + t * dz)));
        }
        return best / Yd;
    }

    static List<List<Vec2>> Own(HoleAnalysis a, IEnumerable<List<Vec2>> shapes, double reachYards) =>
        shapes.Where(s => s.Count >= 3 && !a.Foreign.Contains(s) && s.Any(p => OffRoute(a, p) < reachYards)).ToList();

    /// <summary>
    /// The biggest bunker within 40 yards of the line of play, over 60 yards out and wholly short of the green; a par 3's
    /// own green; or nothing.
    /// </summary>
    public static HazardsBookMeasure? Measure(HoleAnalysis a)
    {
        var green = Own(a, a.Greens, 60).OrderBy(g => Vec2.Distance(new Vec2(g.Average(p => p.X), g.Average(p => p.Z)), a.Green)).FirstOrDefault();
        if (green is null) return null;
        (double Min, double Max) Along(List<Vec2> ring) { var v = ring.Select(p => HazardsBookLayout.Yards(a, p).V).ToList(); return (v.Min(), v.Max()); }
        int Whole(double yards) => (int)Math.Round(yards);
        if (a.Hole.Par <= 3)
        {
            var (near, far) = Along(green);
            return new HazardsBookMeasure(green, true, Whole(Geometry.DistanceToEdge(green, a.BackTee) / Yd), Whole(far - near), null);
        }
        double front = Along(green).Min;
        var bunker = Own(a, a.Bunkers, 40).Where(b => Along(b) is var (near, far) && near > 60 && far < front - 15).MaxBy(Geometry.Area);
        if (bunker is null) return null;
        var (from, to) = Along(bunker);
        var tip = bunker.MaxBy(p => HazardsBookLayout.Yards(a, p).V);
        return new HazardsBookMeasure(bunker, false, Whole(Geometry.DistanceToEdge(bunker, a.BackTee) / Yd), Whole(to - from), Whole(Geometry.DistanceToEdge(green, tip) / Yd));
    }

    // ───────────────────────── setting out ─────────────────────────

    public HazardsBookSheet(HoleAnalysis a, WasteShapes waste, SKTypeface face, int seedOffset)
    {
        _a = a; _face = face; _rng = new Random(a.Hole.Number * 131 + 2006 + seedOffset * 7919);
        _measure = Measure(a);
        var fairways = Own(a, a.Fairways, 25); var greens = Own(a, a.Greens, 60); var bunkers = Own(a, a.Bunkers, 70);
        bunkers.AddRange(waste.Areas.Where(w => w.Count >= 3 && w.Any(p => OffRoute(a, p) < 60)).Select(w => w.ToList()));

        // The page is fitted to the turf near play, the tees and the green, with room for the distances on one side.
        var ground = fairways.SelectMany(f => f).Where(p => OffRoute(a, p) < 60).Concat(greens.SelectMany(g => g)).Concat(a.Route).Concat(a.TeeSets.Select(t => t.Tee))
            .Concat(_measure?.Shape ?? []).Select(p => HazardsBookLayout.Yards(a, p)).ToList();
        double u0 = ground.Min(p => p.U), u1 = ground.Max(p => p.U), v0 = Math.Min(0, ground.Min(p => p.V)), v1 = ground.Max(p => p.V);
        _side = MeasuresSide(a, _measure);
        float sideRoom = _measure is null ? OtherRoom : MeasureRoom;
        float high = Bottom - 100 - (Top + 85), wide = Right - Left - sideRoom - OtherRoom;
        _k = (float)Math.Min(Math.Min(high / (v1 - v0), wide / Math.Max(1, u1 - u0)), 4.6);
        float half = (float)(u1 - u0) * _k / 2;
        float lo = Left + (_side < 0 ? sideRoom : OtherRoom) + half, hi = Right - (_side > 0 ? sideRoom : OtherRoom) - half;
        float centre = lo > hi ? (lo + hi) / 2 : Math.Clamp(W / 2f, lo, hi);
        float foot = Bottom - 100 - (high - (float)(v1 - v0) * _k) / 2 + (float)v0 * _k;
        Layout = new HazardsBookLayout(a, (u0 + u1) / 2, centre, foot, _k);

        List<SKPoint> Pen(IReadOnlyList<Vec2> ring) => ring.Select(Layout.At).ToList();
        var pin = a.Hole.Pins.Count > 0 ? a.Hole.Pins[0] : a.Green;
        // An aim point on or just short of the green would put a kink in the last yards of the line.
        _route = [Layout.At(a.Route[0]), .. a.Route.Skip(1).SkipLast(1).Where(p => Vec2.Distance(p, pin) > 40 * Yd).Select(Layout.At), Layout.At(pin)];
        (_fairways, _greens, _bunkers) = (fairways.Select(Pen).ToList(), greens.Select(Pen).ToList(), bunkers.Select(Pen).ToList());
        _rocks = StoneEaglePlateRenderer.ShowingRocks(a).Outcrops.Select(Pen).ToList();
        _pads = Pads(a);

        _mown = Mask((c, p) => { foreach (var f in _fairways.Concat(_greens)) Fill(c, f, p); p.BlendMode = SKBlendMode.Clear; foreach (var b in _bunkers) Fill(c, b, p); });
        _toMown = Distance(_mown);
        _toSand = Distance(Mask((c, p) => { foreach (var b in _bunkers) Fill(c, b, p); }));
        _offLine = Distance(Mask((c, p) => { p.Style = SKPaintStyle.Stroke; p.StrokeWidth = 2; for (int i = 1; i < _route.Count; i++) c.DrawLine(_route[i - 1], _route[i], p); }));

        // Ground heights in feet, and the water: the sea, ponds, and bunker walls that hold water.
        var ponds = Mask((c, p) =>
        {
            foreach (var body in a.WaterBodies)
            {
                using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
                foreach (var shore in body.Where(r => r.Count >= 3)) PlateProjection.AddPixels(b, Pen(shore));
                using var path = b.Detach(); c.DrawPath(path, p);
            }
            foreach (var wall in a.Water.Where(w => w.Count >= 3)) Fill(c, Pen(wall), p);
            p.BlendMode = SKBlendMode.Clear;
            foreach (var over in a.WaterWallOver.SelectMany(o => o).Where(o => o.Count >= 3)) Fill(c, Pen(over), p);
        });
        var (sea, pond) = (new float[Gw * Gh], new float[Gw * Gh]);
        Parallel.For(0, Gh, y =>
        {
            for (int x = 0; x < Gw; x++)
            {
                int i = y * Gw + x; var w = Layout.World((x + 0.5) * Q, (y + 0.5) * Q);
                pond[i] = ponds[(y * Q + Q / 2) * W + x * Q + Q / 2];
                if (a.Field is not { } field) continue;
                double fx = (w.X - field.Origin.X) / field.Cell, fz = (w.Z - field.Origin.Z) / field.Cell;
                _known[i] = fx >= 0 && fz >= 0 && fx < field.Width && fz < field.Height;
                double metres = field.Sample(w);
                _grid.Values[i] = metres / HoleAnalysis.Foot;
                sea[i] = _known[i] && a.SeaLevelMetres is { } level && metres <= level + 0.05 ? 1 : 0;
            }
        });
        _sea = KeepLarge(sea, 560, drop: patch => patch.All(c => _offLine[Spot(c)] > 330));
        sea = WatercolourCanvas.Blur(sea, Gw, Gh, 2); pond = WatercolourCanvas.Blur(pond, Gw, Gh, 0.8f);
        _water = sea.Zip(pond, Math.Max).ToArray();
        _ashore = WatercolourCanvas.DistanceTransform(_water, Gw, Gh, v => v <= 0.5f).Select(d => d * Q).ToArray();
        TerrainReplay.Smooth(_grid, 8);

        _art = new SKBitmap(new SKImageInfo((int)(PlateLayout.PageWidth * PlateLayout.RasterScale), (int)(PlateLayout.PageHeight * PlateLayout.RasterScale), SKColorType.Bgra8888, SKAlphaType.Opaque));
        _art.Erase(SKColors.White);
        _c = new SKCanvas(_art);
        _c.Scale(PlateLayout.RasterScale / HazardsBookLayout.Pen);
        _c.ClipRect(new SKRect(Left, Top, Right, Bottom + 20));
    }

    /// <summary>The caller owns the bitmap <see cref="Draw"/> returns; everything else goes here.</summary>
    public void Dispose() { _c.Dispose(); _pads.Dispose(); }

    /// <summary>The distances stand away from the sea, else across the hole from the bunker.</summary>
    static int MeasuresSide(HoleAnalysis a, HazardsBookMeasure? m)
    {
        if (m is null) return 1;
        if (a.Field is { } f && a.SeaLevelMetres is { } level)
        {
            var up = (a.Green - a.BackTee).Normalized(); var right = new Vec2(up.Z, -up.X); double length = Vec2.Distance(a.BackTee, a.Green);
            int Wet(int side) => (from v in Enumerable.Range(0, 30) from u in Enumerable.Range(2, 14) select a.BackTee + up * (length * v / 29) + right * (side * u * 10 * Yd)).Count(p => f.Sample(p) <= level + 0.05);
            int l = Wet(-1), r = Wet(1);
            if (Math.Abs(l - r) > 20) return l > r ? 1 : -1;
        }
        return m.Shape.Average(p => HazardsBookLayout.Yards(a, p).U) > a.Route.Average(p => HazardsBookLayout.Yards(a, p).U) && !m.IsGreen ? -1 : 1;
    }

    /// <summary>A pad of one size at each tee, since the file has no tee shapes; pads that touch share one outline.</summary>
    SKPath Pads(HoleAnalysis a)
    {
        var pads = a.TeeSets.Select(t => t.Tee).Append(a.BackTee).Distinct().Select(t =>
        {
            var p = Layout.At(t); using var b = new SKPathBuilder();
            b.AddRoundRect(new SKRoundRect(new SKRect(p.X - 11, p.Y - 20, p.X + 11, p.Y + 20), 11));
            return b.Detach();
        }).ToList();
        var all = InkLines.Union(pads);
        foreach (var p in pads) p.Dispose();
        return all;
    }

    // ───────────────────────── masks ─────────────────────────

    static void Fill(SKCanvas c, IReadOnlyList<SKPoint> ring, SKPaint p) { using var path = PlateProjection.PixelPath(ring); c.DrawPath(path, p); }

    static float[] Mask(Action<SKCanvas, SKPaint> draw)
    {
        using var bmp = new SKBitmap(new SKImageInfo(W, H, SKColorType.Alpha8, SKAlphaType.Premul));
        bmp.Erase(SKColors.Transparent);
        using (var c = new SKCanvas(bmp))
        using (var p = new SKPaint { Color = SKColors.White }) draw(c, p);
        var bytes = bmp.GetPixelSpan();
        var m = new float[W * H];
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) m[y * W + x] = bytes[y * bmp.RowBytes + x] > 127 ? 1 : 0;
        return m;
    }

    static float[] Distance(float[] mask) => WatercolourCanvas.DistanceTransform(mask, W, H, v => v > 0.5f);

    /// <summary>Keeps the texture off a shape and <paramref name="margin"/> round it.</summary>
    void Block(float[] mask, float margin)
    {
        var d = margin > 0 ? Distance(mask) : null;
        for (int i = 0; i < _block.Length; i++) if (d is null ? mask[i] > 0.5f : d[i] <= margin) _block[i] = true;
    }

    void Block(SKRect r)
    {
        for (int y = Math.Max(0, (int)r.Top); y < Math.Min(H, r.Bottom); y++) for (int x = Math.Max(0, (int)r.Left); x < Math.Min(W, r.Right); x++) _block[y * W + x] = true;
    }

    static bool On(float x, float y) => x >= 0 && y >= 0 && x < W && y < H;
    static int Pixel(float x, float y) => Math.Clamp((int)y, 0, H - 1) * W + Math.Clamp((int)x, 0, W - 1);
    static int Cell(float x, float y) => Math.Clamp((int)y / Q, 0, Gh - 1) * Gw + Math.Clamp((int)x / Q, 0, Gw - 1);
    /// <summary>The pen unit in the middle of a cell.</summary>
    static int Spot(int cell) => (cell / Gw * Q + Q / 2) * W + cell % Gw * Q + Q / 2;
    bool Wet(float x, float y) => _water[Cell(x, y)] > 0.5f;
    float OffLine(float x, float y) => _offLine[Pixel(x, y)];

    /// <summary>Clears patches under so many cells, and those to <paramref name="drop"/>; true when any are left.</summary>
    static bool KeepLarge(float[] m, int cells, Func<List<int>, bool>? drop = null)
    {
        var seen = new bool[m.Length]; bool any = false; var patch = new List<int>();
        for (int s = 0; s < m.Length; s++)
        {
            if (m[s] == 0 || seen[s]) continue;
            patch.Clear(); patch.Add(s); seen[s] = true;
            for (int i = 0; i < patch.Count; i++)
            {
                int c = patch[i], x = c % Gw, y = c / Gw;
                void Go(int n) { if (m[n] > 0 && !seen[n]) { seen[n] = true; patch.Add(n); } }
                if (x > 0) Go(c - 1); if (x < Gw - 1) Go(c + 1); if (y > 0) Go(c - Gw); if (y < Gh - 1) Go(c + Gw);
            }
            if (patch.Count < cells || drop?.Invoke(patch) == true) foreach (int c in patch) m[c] = 0; else any = true;
        }
        return any;
    }

    List<List<SKPoint>> Trace(float[] cells, float level) =>
        MarchingSquares.Trace(_grid, cells.Select(v => (double)v).ToArray(), Enumerable.Repeat(true, cells.Length).ToArray(), level)
            .Select(l => l.Select(p => new SKPoint((float)p.X, (float)p.Z)).ToList()).ToList();

    // ───────────────────────── the drawing ─────────────────────────

    public SKBitmap Draw()
    {
        foreach (var g in _greens) Block(Mask((c, p) => Fill(c, g, p)), 7);
        Block(Mask((c, p) => c.DrawPath(_pads, p)), 7);
        Block(Mask((c, p) => { foreach (var b in _bunkers) Fill(c, b, p); }), 4);

        _solid = (bool[])_block.Clone();
        var marks = PlaceMeasures();
        PlaceWords(marks);

        SeaLines();
        Shore();
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (_water[Cell(x, y)] > 0.35f) _block[y * W + x] = true;
        foreach (var r in _rocks) if (r.Any(p => On(p.X, p.Y) && OffLine(p.X, p.Y) < 400)) Block(Mask((c, p) => Fill(c, r, p)), 4);
        var scrub = Scrub();
        Trees();
        Ticks(scrub);
        Rough();
        Rocks();
        foreach (var b in _bunkers) { Outline(b, Math.Clamp(MathF.Sqrt(InkLines.Area(b)) * 0.17f, 5.5f, 9), fill: true); Sand(b); }
        foreach (var g in _greens) Outline(g, 8.5f, fill: true);
        using (var pen = InkLines.Stroke(Ink, 7.5f)) _c.DrawPath(_pads, pen);
        LineOfPlay();
        foreach (var mark in marks) mark();
        _c.Flush();
        Layout.Words = _words;
        return _art;
    }

    // ── the pen ──

    static float Gauss(Random r) => (float)(Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble()));
    float Between(double a, double b) => (float)(a + (b - a) * _rng.NextDouble());

    /// <summary>A curve through the points.</summary>
    void Curve(IReadOnlyList<SKPoint> a, float width, bool closed = true, bool fill = false)
    {
        int n = a.Count; if (n < 3) return;
        using var b = new SKPathBuilder(); b.MoveTo(a[0]);
        for (int i = 0; i < (closed ? n : n - 1); i++)
        {
            var p0 = closed ? a[(i - 1 + n) % n] : a[Math.Max(0, i - 1)]; var p1 = a[i]; var p2 = a[(i + 1) % n]; var p3 = closed ? a[(i + 2) % n] : a[Math.Min(n - 1, i + 2)];
            b.CubicTo(new SKPoint(p1.X + (p2.X - p0.X) / 6, p1.Y + (p2.Y - p0.Y) / 6), new SKPoint(p2.X - (p3.X - p1.X) / 6, p2.Y - (p3.Y - p1.Y) / 6), p2);
        }
        if (closed) b.Close();
        using var path = b.Detach();
        if (fill) { using var white = InkLines.Fill(SKColors.White); _c.DrawPath(path, white); }
        using var pen = InkLines.Stroke(Ink, width); _c.DrawPath(path, pen);
    }

    /// <summary>Points evenly spaced along a line, about <paramref name="step"/> apart.</summary>
    static List<SKPoint> Spaced(IReadOnlyList<SKPoint> line, float step, bool closed, int least = 8)
    {
        using var path = PlateProjection.PixelPath(line, closed); using var m = new SKPathMeasure(path, closed);
        int n = Math.Max(least, (int)(m.Length / step)); var pts = new List<SKPoint>(n);
        for (int i = 0; i < n; i++) if (m.GetPosition(m.Length * i / (closed ? n : n - 1), out var p)) pts.Add(p);
        return pts;
    }

    /// <summary>A heavy outline with the slight shake of a hand.</summary>
    void Outline(List<SKPoint> ring, float width, bool fill)
    {
        var pts = Spaced(ring, 9, true, 24); int n = pts.Count;
        var (dx, dy) = (Shake(n), Shake(n));
        Curve(pts.Select((p, i) => new SKPoint(p.X + dx[i], p.Y + dy[i])).ToList(), width, fill: fill);
    }

    float[] Shake(int n)
    {
        var a = Enumerable.Range(0, n).Select(_ => Gauss(_rng) * 2.6f).ToArray();
        for (int pass = 0; pass < 6; pass++) a = a.Select((v, i) => (a[(i - 1 + n) % n] + 2 * v + a[(i + 1) % n]) / 4).ToArray();
        return a;
    }

    /// <summary>Draws the stretches of a line that lie where <paramref name="keep"/> holds.</summary>
    void Stretches(List<SKPoint> pts, bool closed, float width, Func<SKPoint, bool> keep)
    {
        var on = pts.Select(keep).ToList();
        if (closed && on.All(v => v)) { Curve(pts, width); return; }
        int start = closed ? Math.Max(0, on.IndexOf(false)) : 0; var run = new List<SKPoint>();
        for (int k = 0; k <= pts.Count; k++)
        {
            int i = (start + k) % pts.Count;
            if (k < pts.Count && on[i]) { run.Add(pts[i]); continue; }
            if (run.Count > 5) Curve(run, width, closed: false);
            run = [];
        }
    }

    bool OnWord(SKPoint p, float margin) => _taken.Any(r => p.X > r.Left - margin && p.X < r.Right + margin && p.Y > r.Top - margin && p.Y < r.Bottom + margin);

    static bool Closed(IReadOnlyList<SKPoint> line) => SKPoint.Distance(line[0], line[^1]) < Q;

    // ── stipple ──

    /// <summary>Dots no closer together than the wanted spacing at each spot (0 for none).</summary>
    void Dots(Func<int, int, float> spacing, SKRectI area, float r = 2.7f)
    {
        const int cell = 5; int gw = W / cell + 1, gh = H / cell + 1;
        var taken = new (short X, short Y)[gw * gh]; var spots = new List<int>();
        for (int y = Math.Max(0, area.Top); y < Math.Min(H, area.Bottom); y++) for (int x = Math.Max(0, area.Left); x < Math.Min(W, area.Right); x++) if (spacing(x, y) > 0) spots.Add(y * W + x);
        int tries = Math.Min(spots.Count, 500_000);
        using var ink = InkLines.Fill(Ink);
        for (int t = 0; t < tries; t++)
        {
            int j = _rng.Next(t, spots.Count); (spots[t], spots[j]) = (spots[j], spots[t]);
            int x = spots[t] % W, y = spots[t] / W, gx = x / cell, gy = y / cell; float s = spacing(x, y); int reach = (int)(s / cell) + 1; bool free = true;
            for (int b = Math.Max(0, gy - reach); free && b <= Math.Min(gh - 1, gy + reach); b++)
                for (int a = Math.Max(0, gx - reach); a <= Math.Min(gw - 1, gx + reach); a++)
                {
                    var q = taken[b * gw + a]; if (q.X == 0) continue;
                    int dx = q.X - x, dy = q.Y - y; if (dx * dx + dy * dy < s * s) { free = false; break; }
                }
            if (!free || x == 0) continue;
            taken[gy * gw + gx] = ((short)x, (short)y);
            _c.DrawOval(x, y, r * Between(0.8, 1.25), r * Between(0.75, 1.1), ink);
        }
    }

    /// <summary>Stipple over the ground round the mown grass, close beside it and thinning out.</summary>
    void Rough()
    {
        const int cols = 9, rows = 12; var drift = Enumerable.Range(0, (cols + 1) * (rows + 1)).Select(_ => Math.Clamp(Gauss(_rng), -1.5f, 1.6f)).ToArray();
        float Drift(float x, float y)
        {
            float fx = x / W * (cols - 0.01f), fy = y / H * (rows - 0.01f); int i = (int)fx, j = (int)fy; fx -= i; fy -= j; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            float At(int a, int b) => drift[b * (cols + 1) + a];
            return (At(i, j) * (1 - fx) + At(i + 1, j) * fx) * (1 - fy) + (At(i, j + 1) * (1 - fx) + At(i + 1, j + 1) * fx) * fy;
        }
        Dots((x, y) =>
        {
            int i = y * W + x; if (_block[i] || _mown[i] > 0.5f) return 0;
            float t = _toMown[i] / (182 * (1 + 0.38f * Drift(x, y)));
            return t > 1 ? 0 : 8.8f + 49 * MathF.Pow(t, 1.45f);
        }, new SKRectI((int)Left, (int)Top, (int)Right, H));
    }

    /// <summary>An open scatter of dots inside a bunker.</summary>
    void Sand(List<SKPoint> ring)
    {
        var box = new SKRect(ring.Min(p => p.X), ring.Min(p => p.Y), ring.Max(p => p.X), ring.Max(p => p.Y));
        if (box.Right < 0 || box.Left > W || box.Bottom < 0 || box.Top > H) return;
        var outside = Distance(Mask((c, p) => { c.Clear(SKColors.White); p.BlendMode = SKBlendMode.Clear; Fill(c, ring, p); foreach (var g in _greens) { p.BlendMode = SKBlendMode.Src; Fill(c, g, p); } }));
        Dots((x, y) => outside[y * W + x] is var d && d > 9 ? 16 * (0.8f + Math.Min(d / 40, 0.6f)) : 0, SKRectI.Ceiling(box));
    }

    // ── banks ──

    /// <summary>
    /// Rows of short strokes down the banks. Each row follows a contour, where the ground falls steeply enough; the
    /// steepness that counts rises until the page isn't crowded.
    /// </summary>
    void Ticks(float[] scrub)
    {
        if (_a.Field is null) return;
        float toPercent = _k / 3 * 100 / (2 * Q);   // feet per pen unit → percent
        (float X, float Y, float Grade) Fall(float x, float y)
        {
            int i = Math.Clamp((int)x / Q, 1, Gw - 2), j = Math.Clamp((int)y / Q, 1, Gh - 2);
            float gx = (float)(_grid[i + 1, j] - _grid[i - 1, j]) * toPercent, gy = (float)(_grid[i, j + 1] - _grid[i, j - 1]) * toPercent, v = MathF.Sqrt(gx * gx + gy * gy);
            return v < 1e-4f ? (0, 0, 0) : (-gx / v, -gy / v, v);
        }
        bool Free(float x, float y) => On(x, y) && !_block[Pixel(x, y)] && _mown[Pixel(x, y)] < 0.5f && OffLine(x, y) < 325 + 30 * MathF.Sin(y * 0.021f + x * 0.007f) + 22 * MathF.Sin(y * 0.047f + 2) && scrub[Cell(x, y)] < 0.5f && _known[Cell(x, y)];

        const float pitch = 10, longest = 35, shortestRow = 70;
        double lo = _grid.Values.Where((_, i) => _known[i]).DefaultIfEmpty(0).Min(), hi = _grid.Values.Where((_, i) => _known[i]).DefaultIfEmpty(0).Max();
        List<(SKPoint A, SKPoint B)> Rows(double gap, float steep)
        {
            var rng = new Random(_a.Hole.Number * 17 + 5); var strokes = new List<(SKPoint, SKPoint)>(); var used = new int[W * H]; int row = 0;
            for (double z = Math.Ceiling(lo / gap) * gap; z < hi; z += gap)
                foreach (var line in MarchingSquares.Trace(_grid, _grid.Values, _known, z))
                {
                    if (line.Count < 4) continue;
                    var pts = line.Select(p => new SKPoint((float)p.X, (float)p.Z)).ToList();
                    using var path = PlateProjection.PixelPath(pts, false); using var m = new SKPathMeasure(path, false);
                    if (m.Length < shortestRow) continue;
                    var spots = new List<(SKPoint P, SKPoint Down, float Grade)>();
                    for (float t = 0; t < m.Length; t += pitch)
                    {
                        if (!m.GetPosition(Math.Clamp(t + (float)(rng.NextDouble() * 3 - 1.5), 0, m.Length), out var p)) continue;
                        var f = Fall(p.X, p.Y); spots.Add((p, new SKPoint(f.X, f.Y), f.Grade));
                    }
                    for (int k = 0; k < spots.Count; k++)
                    {
                        if (spots[k].Grade < steep * 0.75f) continue;
                        int e = k; while (e < spots.Count && spots[e].Grade >= steep * 0.75f) e++;
                        var run = spots.GetRange(k, e - k); k = e; row++;
                        if (run.Max(s => s.Grade) < steep || run.Count * pitch < shortestRow) continue;
                        int first = strokes.Count;
                        for (int j = 0; j < run.Count; j++)
                        {
                            var (p, d, grade) = run[j];
                            float taper = Math.Min(1, Math.Min((j + 0.5f) / 5, (run.Count - j - 0.5f) / 5));
                            float length = Math.Max(3, Math.Min(longest, longest * MathF.Pow(grade / (steep * 2.4f), 1.1f)) * taper * (float)(0.82 + 0.33 * rng.NextDouble()));
                            // Every part of the stroke needs open ground that no other row has taken.
                            bool free = true; int steps = Math.Max(1, (int)(length / 3));
                            for (int s = 0; free && s <= steps; s++)
                            {
                                float x = p.X + d.X * length * s / steps, y = p.Y + d.Y * length * s / steps;
                                free = Free(x, y) && used[Pixel(x, y)] is var by && (by == 0 || by == row);
                            }
                            var tip = new SKPoint(p.X + d.X * length, p.Y + d.Y * length);
                            // Strokes fan together on a knob or in a notch: the ones that would touch are left out.
                            if (!free || strokes.Skip(first).Any(o => Touch(o.Item1, o.Item2, p, tip))) continue;
                            for (int s = 0; s <= steps; s++)
                                for (int q = 0; q < 121; q++) { float x = p.X + d.X * length * s / steps + q % 11 - 5, y = p.Y + d.Y * length * s / steps + q / 11 - 5; if (On(x, y) && used[Pixel(x, y)] == 0) used[Pixel(x, y)] = row; }
                            strokes.Add((p, tip));
                        }
                    }
                }
            return strokes;
        }

        List<(SKPoint A, SKPoint B)> drawn = [];
        foreach (var (gap, steep) in new[] { (8.0, 17f), (8.0, 21f), (9.0, 26f), (9.0, 32f), (10.0, 40f), (12.0, 50f) })
        {
            drawn = Rows(gap, steep);
            if (drawn.Count <= 1100) break;
        }
        using var pen = InkLines.Stroke(Ink, 3.6f);
        foreach (var (a, b) in drawn) { _c.DrawLine(a, b, pen); Block(new SKRect(Math.Min(a.X, b.X) - 4, Math.Min(a.Y, b.Y) - 4, Math.Max(a.X, b.X) + 5, Math.Max(a.Y, b.Y) + 5)); }
    }

    /// <summary>True when two strokes cross or come within a pen's width of each other.</summary>
    static bool Touch(SKPoint a, SKPoint b, SKPoint c, SKPoint d)
    {
        static float Side(SKPoint p, SKPoint q, SKPoint r) => (q.X - p.X) * (r.Y - p.Y) - (q.Y - p.Y) * (r.X - p.X);
        if (Side(a, b, c) * Side(a, b, d) < 0 && Side(c, d, a) * Side(c, d, b) < 0) return true;
        static float Off(SKPoint p, SKPoint s, SKPoint e)
        {
            float dx = e.X - s.X, dy = e.Y - s.Y, l = dx * dx + dy * dy, t = l == 0 ? 0 : Math.Clamp(((p.X - s.X) * dx + (p.Y - s.Y) * dy) / l, 0, 1);
            return SKPoint.Distance(p, new SKPoint(s.X + t * dx, s.Y + t * dy));
        }
        return Math.Min(Math.Min(Off(a, c, d), Off(b, c, d)), Math.Min(Off(c, a, b), Off(d, a, b))) < 5.5f;
    }

    // ── water ──

    /// <summary>Broken level lines, fraying to dots a good way off shore.</summary>
    void SeaLines()
    {
        using var pen = InkLines.Stroke(Ink, 3.8f);
        for (float y = Top + 12; y < H - 24; y += 27 * Between(0.9, 1.1))
            for (float x = Left + Between(4, 14); x < Right - 6;)
            {
                if (!Wet(x, y) || _ashore[Cell(x, y)] < 7) { x += 3; continue; }
                float reach = 230 * (1 + 0.45f * MathF.Sin(y * 0.031f + 1) + Between(-0.3, 0.3)), f = _ashore[Cell(x, y)] / reach;
                if (f > 1.12f || OffLine(x, y) > 530) { x += 24; continue; }
                float length = f < 0.72f ? new[] { 60, 85, 110, 45, 30 }[_rng.Next(5)] : new[] { 2, 2, 14, 26, 40 }[_rng.Next(5)], gap = Between(13, 24);
                float end = x; while (end < x + length && end < Right - 8 && Wet(end + 7, y) && !_block[Pixel(end + 4, y)]) end += 3;
                if (end - x >= 1 && !_block[Pixel(x, y)])
                {
                    float yo = y + Between(-2, 2); using var b = new SKPathBuilder(); b.MoveTo(x, yo); b.QuadTo(new SKPoint((x + end) / 2, yo + Between(-2, 2)), new SKPoint(end, yo + Between(-1.5, 1.5)));
                    using var path = b.Detach(); _c.DrawPath(path, pen);
                }
                x = end + gap;
            }
    }

    void Shore()
    {
        foreach (var line in Trace(_water, 0.5f).Where(l => l.Count > 8))
        {
            bool closed = Closed(line); var pts = Spaced(closed ? line.SkipLast(1).ToList() : line, 9, closed, 12); var (dx, dy) = (Shake(pts.Count), Shake(pts.Count));
            Stretches(pts.Select((p, i) => new SKPoint(p.X + dx[i], p.Y + dy[i])).ToList(), closed, 4.2f,
                p => p.X > Left + 4 && p.X < Right - 4 && p.Y > Top + 4 && p.Y < H - 22 && OffLine(p.X, p.Y) < 540 && !_block[Pixel(p.X, p.Y)]
                    && new[] { -18, 0, 18 }.All(d => _known[Cell(p.X + d, p.Y)] && _known[Cell(p.X, p.Y + d)]));
        }
    }

    // ── plants and rocks ──

    /// <summary>Scrub as ragged outlines round the placed bushes, off the mown grass, sand and water. Returns where it is.</summary>
    float[] Scrub()
    {
        var bushes = Mask((c, p) =>
        {
            foreach (var s in _a.Scrub) { var q = Layout.At(s.Position); if (On(q.X, q.Y) && OffLine(q.X, q.Y) < 330) c.DrawCircle(q, 19, p); }
            foreach (var g in _a.PlantGroups.Where(g => g.Species?.Kind == PlantKind.Bush)) c.DrawCircle(Layout.At(g.Centre), Math.Max(19, (float)(g.Radius / Yd * _k)), p);
            foreach (var area in _a.PlantedAreas.Where(g => g.Species?.Kind == PlantKind.Bush && g.Outline.Count >= 3)) Fill(c, area.Outline.Select(Layout.At).ToList(), p);
        });
        var m = new float[Gw * Gh];
        for (int y = 0; y < Gh; y++) for (int x = 0; x < Gw; x++) m[y * Gw + x] = bushes[(y * Q + 2) * W + x * Q + 2];
        m = WatercolourCanvas.Blur(m, Gw, Gh, 2.2f);
        for (int y = 0; y < Gh; y++) for (int x = 0; x < Gw; x++)
        {
            int i = (y * Q + 2) * W + x * Q + 2;
            m[y * Gw + x] = m[y * Gw + x] > 0.45f && _toMown[i] > 9 && !_solid[i] && _water[y * Gw + x] < 0.3f && OffLine(x * Q, y * Q) < 345 ? 1 : 0;
        }
        KeepLarge(m, 110, drop: patch => patch.Any(c => _toSand[Spot(c)] < 14));
        var soft = WatercolourCanvas.Blur(m, Gw, Gh, 1);
        foreach (var line in Trace(soft, 0.5f))
        {
            // A small gap inside a clump would read as a star.
            float length = 0; for (int i = 1; i < line.Count; i++) length += SKPoint.Distance(line[i - 1], line[i]);
            if (length < 300 && line.Count > 0 && m[Cell(line.Average(p => p.X), line.Average(p => p.Y))] < 0.5f) continue;
            Ragged(line);
        }
        return soft;
    }

    void Ragged(List<SKPoint> line)
    {
        if (line.Count < 8) return;
        bool closed = Closed(line); var pts = Spaced(closed ? line.SkipLast(1).ToList() : line, 10, closed, 12); int n = pts.Count;
        var rough = pts.Select((p, i) =>
        {
            var a = pts[closed ? (i - 1 + n) % n : Math.Max(0, i - 1)]; var b = pts[closed ? (i + 1) % n : Math.Min(n - 1, i + 1)]; float tx = b.X - a.X, ty = b.Y - a.Y, l = Math.Max(1, MathF.Sqrt(tx * tx + ty * ty));
            float k = Between(0.2, 1) * 7 * (i % 2 == 1 ? 1 : -0.55f);
            return new SKPoint(p.X - ty / l * k + Between(-3, 3), p.Y + tx / l * k + Between(-3, 3));
        }).ToList();
        Stretches(rough, closed, 4, p => p.X > Left + 4 && p.X < Right - 4 && p.Y > Top + 2 && p.Y < H - 12 && !OnWord(p, 5));
    }

    /// <summary>A star for each placed tree the page has room for; a wood is a ragged outline with stars spread through it.</summary>
    void Trees()
    {
        const float reach = 430;
        var wood = Mask((c, p) =>
        {
            foreach (var w in _a.Woods.Where(w => w.Count >= 3 && Geometry.Area(w) / (Yd * Yd) > 900)) Fill(c, w.Select(Layout.At).ToList(), p);
        });
        var m = new float[Gw * Gh];
        for (int y = 0; y < Gh; y++) for (int x = 0; x < Gw; x++) { int i = (y * Q + 2) * W + x * Q + 2; m[y * Gw + x] = wood[i] > 0 && _toMown[i] > 8 && !_solid[i] && _water[y * Gw + x] < 0.3f ? 1 : 0; }
        foreach (var line in Trace(WatercolourCanvas.Blur(m, Gw, Gh, 1.2f), 0.5f).Where(l => l.Count > 20))
        {
            // The outline stops where the drawing does, rather than run round woods far from the hole.
            bool closed = Closed(line); var pts = Spaced(closed ? line.SkipLast(1).ToList() : line, 11, closed, 12);
            Stretches(pts.Select((p, i) => new SKPoint(p.X + Between(-5, 5), p.Y + Between(-5, 5))).ToList(), closed, 4,
                p => p.X > Left + 4 && p.X < Right - 4 && p.Y > Top + 2 && p.Y < H - 12 && OffLine(p.X, p.Y) < reach && !OnWord(p, 5));
        }
        var done = new List<SKPoint>();
        bool Room(SKPoint p, float apart) => p.X > Left + 24 && p.X < Right - 24 && p.Y > Top + 22 && p.Y < H - 24 && OffLine(p.X, p.Y) < reach && _toMown[Pixel(p.X, p.Y)] > 12
            && !_block[Pixel(p.X, p.Y)] && !_block[Pixel(p.X - 14, p.Y)] && !_block[Pixel(p.X + 14, p.Y)] && done.All(q => SKPoint.Distance(p, q) >= apart);
        foreach (var p in _a.Trees.Select(t => Layout.At(t.Position))) if (On(p.X, p.Y) && wood[Pixel(p.X, p.Y)] == 0 && Room(p, 27)) done.Add(p);
        for (int i = 0; i < 9000; i++) { var p = new SKPoint(Between(Left, Right), Between(Top, H)); if (wood[Pixel(p.X, p.Y)] > 0 && Room(p, 58)) done.Add(p); }
        foreach (var p in done)
        {
            float r = Between(15, 21); int points = _rng.Next(6, 9); double turn = _rng.NextDouble() * 6;
            Curve(Enumerable.Range(0, points * 2).Select(i => { float q = r * (i % 2 == 1 ? Between(0.95, 1.15) : Between(0.7, 0.8)); double t = turn + i * Math.PI / points; return new SKPoint(p.X + q * (float)Math.Cos(t), p.Y + q * (float)Math.Sin(t)); }).ToList(), 3.8f, fill: true);
        }
        foreach (var p in done) Block(new SKRect(p.X - 21, p.Y - 21, p.X + 21, p.Y + 21));
    }

    /// <summary>Two or three white stones with a dark, hatched lower left side, a cluster for each part of an outcrop.</summary>
    void Rocks()
    {
        foreach (var ring in _rocks)
        {
            using var path = PlateProjection.PixelPath(ring); var box = path.Bounds; int clusters = Math.Clamp((int)(InkLines.Area(ring) / 2600), 1, 14); var at = new List<SKPoint>();
            for (int i = 0; i < clusters; i++)
                for (int t = 0; t < 50; t++)
                {
                    var p = new SKPoint(Between(box.Left, box.Right), Between(box.Top, box.Bottom));
                    if (!InkLines.Contains(ring, p) || !On(p.X, p.Y) || OffLine(p.X, p.Y) > 400 || _mown[Pixel(p.X, p.Y)] > 0.5f || p.Y > H - 40 || at.Any(q => SKPoint.Distance(p, q) < 34) || OnWord(p, 30)) continue;
                    at.Add(p); break;
                }
            foreach (var p in at) Stones(p, 24);
        }
    }

    void Stones(SKPoint at, float r)
    {
        using (var dark = InkLines.Stroke(Ink, 4.4f))
            for (int i = 0; i < r * 1.1f; i++)
            {
                double t = Math.Atan2(0.66, -0.75) + Between(-1.2, 1.2); float q = r * Between(0.5, 0.92), l = r * Between(0.3, 0.55);
                var p = new SKPoint(at.X + q * (float)Math.Cos(t), at.Y + q * 0.9f * (float)Math.Sin(t)); _c.DrawLine(p, new SKPoint(p.X - 0.75f * l, p.Y + 0.66f * l), dark);
            }
        for (int s = _rng.Next(2, 4); s > 0; s--)
        {
            float cx = at.X + Between(-0.35, 0.45) * r, cy = at.Y + Between(-0.5, 0.3) * r, size = r * Between(0.48, 0.7), flat = Between(0.62, 0.95), lean = Between(-0.6, 0.6); int n = _rng.Next(5, 8); double turn = _rng.NextDouble() * 6;
            var pts = Enumerable.Range(0, n).Select(i =>
            {
                double t = turn + i * 2 * Math.PI / n + Between(-0.25, 0.25); float q = size * Between(0.82, 1.12), x = q * (float)Math.Cos(t), y = q * flat * (float)Math.Sin(t);
                return new SKPoint(cx + x * MathF.Cos(lean) - y * MathF.Sin(lean), cy + x * MathF.Sin(lean) + y * MathF.Cos(lean));
            }).ToList();
            using var path = PlateProjection.PixelPath(pts); using var white = InkLines.Fill(SKColors.White); using var pen = InkLines.Stroke(Ink, 4); using var fine = InkLines.Stroke(Ink, 2.8f);
            _c.DrawPath(path, white); _c.DrawPath(path, pen);
            int k = _rng.Next(n); var mid = new SKPoint(cx + Between(-0.2, 0.2) * size, cy + Between(-0.2, 0.2) * size); _c.DrawLine(pts[k], mid, fine); _c.DrawLine(mid, pts[(k + 2) % n], fine);
        }
    }

    void LineOfPlay()
    {
        using var pen = InkLines.Stroke(Ink, 4); using var ink = InkLines.Fill(Ink);
        for (int i = 1; i < _route.Count; i++) _c.DrawLine(_route[i - 1], _route[i], pen);
        foreach (var p in _route) _c.DrawCircle(p, 7, ink);
    }

    // ───────────────────────── words and distances ─────────────────────────

    float Wide(string text) { using var f = new SKFont(_face, LabelSize); return f.MeasureText(text); }

    /// <summary>The room a word takes, its middle at x and its baseline at y.</summary>
    SKRect Room(string text, float x, float y) { float w = Wide(text); return new SKRect(x - w / 2 - 8, y - LabelSize * 0.86f, x + w / 2 + 8, y + LabelSize * 0.32f); }

    /// <summary>True when a word there stays inside the drawing and off the hole, its bunkers and every other word.</summary>
    bool Fits(SKRect r)
    {
        if (r.Left < Left + 14 || r.Right > Right - 14 || r.Top < Top + 12 || r.Bottom > H - 10 || _taken.Any(t => t.IntersectsWith(r))) return false;
        for (float y = r.Top; y <= r.Bottom; y += 4) for (float x = r.Left; x <= r.Right; x += 4) { int i = Pixel(x, y); if (_toMown[i] < 10 || _offLine[i] < 10 || _block[i]) return false; }
        return true;
    }

    bool TouchesWater(SKRect r)
    {
        for (float y = r.Top; y <= r.Bottom; y += 6) for (float x = r.Left; x <= r.Right; x += 6) if (Wet(x, y)) return true;
        return false;
    }

    /// <summary>Letters the lines one under the other when they all fit.</summary>
    bool Say(float x, float y, params string[] lines)
    {
        var rooms = lines.Select((t, i) => Room(t, x, y + i * LabelSize * 1.06f)).ToList();
        var all = rooms.Aggregate(SKRect.Union);
        if (!Fits(all)) return false;
        for (int i = 0; i < lines.Length; i++) _words.Add(Word(lines[i], x, y + i * LabelSize * 1.06f, rooms[i]));
        _taken.Add(all); Block(all);
        return true;
    }

    static HazardsBookWord Word(string text, float x, float y, SKRect r) =>
        new(text, x / 2, y / 2, LabelSize / 2, new SKRect(r.Left / 2, r.Top / 2, r.Right / 2, r.Top / 2 + LabelSize * 0.5f));

    void Dashed(SKPoint a, SKPoint b)
    {
        using var pen = InkLines.Stroke(Ink, 3.2f); using var dash = SKPathEffect.CreateDash([13, 9], 0); pen.PathEffect = dash; pen.StrokeCap = SKStrokeCap.Butt; _c.DrawLine(a, b, pen);
    }

    void Arrow(SKPoint a, SKPoint b)
    {
        using var pen = InkLines.Stroke(Ink, 3.2f); using var ink = InkLines.Fill(Ink); double t = Math.Atan2(b.Y - a.Y, b.X - a.X);
        SKPoint Barb(double q) => new(b.X - 17 * (float)Math.Cos(t + q), b.Y - 17 * (float)Math.Sin(t + q));
        _c.DrawLine(a, new SKPoint((a.X + 11 * b.X) / 12, (a.Y + 11 * b.Y) / 12), pen); Fill(_c, [b, Barb(0.3), Barb(-0.3)], ink);
    }

    /// <summary>
    /// The distances, on the page's clear side: dashed guides from the near and far edges, the depth between them, the
    /// yards from the back tee below, and the yards on to the green above. Each is left out where it has no room.
    /// </summary>
    List<Action> PlaceMeasures()
    {
        var marks = new List<Action>();
        if (_measure is not { } m) return marks;
        var shape = m.Shape.Select(Layout.At).ToList();
        var near = shape.MaxBy(p => p.Y); var far = shape.MinBy(p => p.Y);
        float edge = _side > 0 ? Right : Left, column = edge - _side * 290, bar = edge - _side * 178;
        void Guide(SKPoint from, float to)
        {
            var (a, b) = (new SKPoint(from.X + _side * 14, from.Y), new SKPoint(to, from.Y));
            if ((b.X - a.X) * _side < 30) return;
            marks.Add(() => Dashed(a, b)); Block(new SKRect(Math.Min(a.X, b.X), a.Y - 7, Math.Max(a.X, b.X), a.Y + 8));
        }

        // The depth: in the gap of its own bar, or beside the bar when the two guides are close together.
        string depth = $"{m.Depth} yds."; float middle = (near.Y + far.Y) / 2; bool tall = near.Y - far.Y > 104;
        bool told = tall ? Say(bar, middle + 12, depth) : Say(bar + _side * (Wide(depth) / 2 + 24), middle + 12, depth);
        if (told)
        {
            marks.Add(() =>
            {
                using var pen = InkLines.Stroke(Ink, 3.2f);
                if (tall) { _c.DrawLine(bar, near.Y, bar, middle + 30, pen); _c.DrawLine(bar, middle - 30, bar, far.Y, pen); } else _c.DrawLine(bar, near.Y, bar, far.Y, pen);
                foreach (float y in new[] { near.Y, far.Y }) _c.DrawLine(bar - 11, y - 5, bar + 11, y + 5, pen);
            });
            Block(new SKRect(bar - 14, far.Y, bar + 14, near.Y));
        }

        bool from = near.Y + 200 < H && Say(column, near.Y + 132, $"{m.FromTee} yds.", "from Tee");
        if (from) { marks.Add(() => Arrow(new SKPoint(column, near.Y + 88), new SKPoint(column, near.Y + 9))); Block(new SKRect(column - 11, near.Y, column + 11, near.Y + 92)); }
        float past = _side * (tall ? 34 : 12);
        if (told || from) { Guide(near, told ? bar + past : column + _side * 34); if (told) Guide(far, bar + past); }

        if (m.ToGreen is { } yards && _greens.Count > 0)
        {
            var green = _greens.MinBy(g => SKPoint.Distance(InkLines.Centroid(g), _route[^1]))!; var front = green.MaxBy(p => p.Y);
            float between = (far.Y + front.Y) / 2;
            if (far.Y - front.Y > 210 && Say(column, between - 2, $"{yards} yds.", "to Green"))
            {
                marks.Add(() => Arrow(new SKPoint(column, between - 46), new SKPoint(column, front.Y + 9)));
                Block(new SKRect(column - 11, front.Y, column + 11, between - 40));
                var start = new SKPoint(column - _side * 110, front.Y);
                if ((start.X - front.X) * _side < 20) start = new SKPoint(front.X, front.Y);
                Guide(start, column + _side * 50);
            }
        }
        return marks;
    }

    /// <summary>Names what the page shows: the measured bunker, the water and the largest wood, where each has room.</summary>
    void PlaceWords(List<Action> marks)
    {
        if (_measure is { IsGreen: false } m)
        {
            // Beside the bunker, away from the distances, joined to it by a line that keeps off the grass where it can.
            var ring = m.Shape.Select(Layout.At).ToList(); var mid = InkLines.Centroid(ring); float half = Wide("Bunker") / 2;
            (float Cost, SKPoint At, SKPoint From, SKPoint To)? best = null;
            for (int t = 0; t < 32; t++)
                for (float d = 90; d <= 420; d += 22)
                {
                    double angle = t * Math.PI / 16; var at = new SKPoint(mid.X + d * (float)Math.Cos(angle), mid.Y + d * (float)Math.Sin(angle));
                    var room = Room("Bunker", at.X, at.Y + 12); if (!Fits(room) || TouchesWater(room)) continue;
                    float side = Math.Sign(mid.X - at.X); if (Math.Abs(mid.X - at.X) < half + 16) continue;
                    var start = new SKPoint(at.X + side * (half + 14), at.Y); var end = ring.MinBy(p => SKPoint.Distance(p, start));
                    end = new SKPoint(end.X + (mid.X - end.X) * 0.45f, end.Y + (mid.Y - end.Y) * 0.45f);
                    float length = SKPoint.Distance(start, end), over = 0;
                    for (float s = 0; s < 1; s += 0.04f) { int i = Pixel(start.X + (end.X - start.X) * s, start.Y + (end.Y - start.Y) * s); if (_mown[i] > 0.5f) over += 30; if (_offLine[i] < 12) over += 80; if (_toSand[i] == 0 && !InkLines.Contains(ring, new SKPoint(i % W, i / W))) over += 120; }
                    float cost = Math.Abs(length - 150) + over + (side == _side ? 0 : 90) + Math.Abs(end.Y - start.Y) * 0.2f;
                    if (best is not { } b || cost < b.Cost) best = (cost, at, start, end);
                }
            if (best is { } w && Say(w.At.X, w.At.Y + 12, "Bunker"))
            {
                marks.Add(() => { using var pen = InkLines.Stroke(Ink, 3.2f); _c.DrawLine(w.From, w.To, pen); });
                for (float s = 0; s <= 1; s += 0.01f) { float x = w.From.X + (w.To.X - w.From.X) * s, y = w.From.Y + (w.To.Y - w.From.Y) * s; Block(new SKRect(x - 6, y - 6, x + 7, y + 7)); }
            }
        }
        // In the widest open water near the hole.
        string name = _sea ? "Ocean" : "Water";
        (float Score, float X, float Y)? spot = null;
        for (float y = Top + 60; y < H - 60; y += 12)
            for (float x = Left + 80; x < Right - 80; x += 12)
            {
                if (!Wet(x, y) || OffLine(x, y) > 500) continue;
                var r = Room(name, x, y + 12);
                if (!Wet(r.Left, r.Top) || !Wet(r.Right, r.Top) || !Wet(r.Left, r.Bottom) || !Wet(r.Right, r.Bottom) || !Fits(r)) continue;
                float score = Math.Min(_ashore[Cell(x, y)], 150) - Math.Max(0, OffLine(x, y) - 330) * 0.4f - Math.Abs(y - H * 0.4f) * 0.05f;
                if (spot is not { } s || score > s.Score) spot = (score, x, y);
            }
        if (spot is { } o) Say(o.X, o.Y + 12, name);
    }
}
