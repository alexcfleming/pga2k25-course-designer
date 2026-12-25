using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.HoleIllustrations;

/// <summary>
/// The Stone Eagle look, inspired by the hole illustrations of Stone Eagle Golf Club: ink and watercolour on cream paper.
/// One heavy plum-brown line runs where the turf meets the desert, with a strip of bare paper outside it; the turf is wet
/// green, darker where the paint pools at its edge, with the rough paler than the fairway; the green and tees are
/// chartreuse; bunkers are ragged yellow; rocks are inked boulders; and the desert is loose washes and stipple that die into
/// the paper. Nothing is lettered on the drawing: the hole's name, par and yards are vector type under it.
/// </summary>
public sealed class StoneEaglePlateRenderer : IPlateRenderer
{
    public const string StyleCredit = "Inspired by the hole illustrations of Stone Eagle Golf Club";

    /// <summary>The art fills the page's width down to here (page units); the caption is below it.</summary>
    public const float ArtHeight = 957;

    /// <summary>Sand over this many square yards is open waste, drawn pale and stippled.</summary>
    const double WasteSqYards = 1500;

    const float R = PlateLayout.RasterScale;
    const double Yd = HoleAnalysis.Yard;

    static readonly SKColor Paper = SKColor.Parse("#fffceb"), Ink = SKColor.Parse("#3c1b22"), Soft = SKColor.Parse("#6b665e");

    readonly IllustrationOptions _o;
    readonly SKTypeface _regular, _italic;

    public StoneEaglePlateRenderer(IllustrationOptions options, IProgress<string>? log = null)
    {
        _o = options;
        _regular = Face("Lora[wght].ttf", SKFontStyle.Normal, log);
        _italic = Face("Lora-Italic[wght].ttf", SKFontStyle.Italic, log);
    }

    static SKTypeface Face(string file, SKFontStyle style, IProgress<string>? log)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", "lora", file);
        if (File.Exists(path) && SKTypeface.FromFile(path) is { } t) return t;
        log?.Report($"Hole illustrations: {file} isn't bundled; lettering the Stone Eagle plates in Georgia.");
        return SKTypeface.FromFamilyName("Georgia", style);
    }

    public void Dispose() { _regular.Dispose(); _italic.Dispose(); }

    // ───────────────────────── projection ─────────────────────────

    /// <summary>World → art: the back tee to the green runs straight up the page, and the hole's own ground is fitted to it.</summary>
    public sealed class UprightProjection : IPlateProjection
    {
        readonly Vec2 _tee, _up, _right;
        readonly double _u, _v;

        /// <summary>Raster pixels per yard.</summary>
        public float PixelsPerYard { get; }
        public float PixelsPerMetre => (float)(PixelsPerYard / Yd);
        public int Width { get; } = (int)(PlateLayout.PageWidth * R);
        public int Height { get; } = (int)(ArtHeight * R);

        /// <summary>The drawing's middle, a little below the art's, so the fading ground has room above the green.</summary>
        const float CentreY = 1520;

        public UprightProjection(Vec2 tee, Vec2 green, IEnumerable<Vec2> ground)
        {
            _tee = tee;
            _up = (green - tee).Normalized();
            _right = new Vec2(_up.Z, -_up.X);
            var pts = ground.Append(tee).Append(green).Select(Yards).ToList();
            double u0 = pts.Min(p => p.U), u1 = pts.Max(p => p.U), v0 = pts.Min(p => p.V) - 18, v1 = pts.Max(p => p.V) + 26;
            PixelsPerYard = (float)Math.Min(2440 / (v1 - v0), 1750 / (u1 - u0 + 70));
            (_u, _v) = ((u0 + u1) / 2, (v0 + v1) / 2);
        }

        (double U, double V) Yards(Vec2 w)
        {
            var d = w - _tee;
            return ((d.X * _right.X + d.Z * _right.Z) / Yd, (d.X * _up.X + d.Z * _up.Z) / Yd);
        }

        public SKPoint Pixel(Vec2 w)
        {
            var (u, v) = Yards(w);
            return new SKPoint((float)(Width / 2.0 + (u - _u) * PixelsPerYard), (float)(CentreY - (v - _v) * PixelsPerYard));
        }

        public SKPoint Page(Vec2 w) { var p = Pixel(w); return new SKPoint(p.X / R, p.Y / R); }

        public Vec2 World(double x, double y) =>
            _tee + _right * (((x - Width / 2.0) / PixelsPerYard + _u) * Yd) + _up * (((CentreY - y) / PixelsPerYard + _v) * Yd);

        public SKPath Path(IReadOnlyList<Vec2> ring) => PlateProjection.PixelPath(ring.Select(Pixel).ToList());
    }

    // ───────────────────────── plate and page ─────────────────────────

    public Plate Render(HoleAnalysis a, string? holeName = null, WasteShapes? waste = null)
    {
        var painting = new Painting(a, waste ?? WasteShapes.None, _o.SeedOffset);
        var canvas = painting.Paint();
        return new Plate
        {
            Analysis = a, Projection = painting.Projection, RulerTop = a.LengthYards, UnitsPerYard = painting.Projection.PixelsPerYard / R, HoleName = holeName,
            Art = canvas.ToImage(), Darkness = canvas.Darkness,
        };
    }

    public void DrawPage(SKCanvas canvas, string courseName, Plate plate)
    {
        var a = plate.Analysis;
        canvas.Clear(Paper);
        canvas.DrawImage(plate.Art, new SKRect(0, 0, PlateLayout.PageWidth, ArtHeight), new SKSamplingOptions(SKFilterMode.Linear));
        string title = string.IsNullOrWhiteSpace(plate.HoleName) ? $"Hole {a.Hole.Number}" : $"{a.Hole.Number}  ·  {plate.HoleName.Trim()}";
        Centred(canvas, title, 995, 29, _regular, Ink);
        Centred(canvas, $"Par {a.Hole.Par}   ·   {a.LengthYards} yards", 1017, 15, _italic, Ink);
        string credit = string.IsNullOrWhiteSpace(_o.Credit) ? "" : $"   ·   Designed by {_o.Credit.Trim()}, {_o.Year}";
        Centred(canvas, courseName + credit, 1052, 11, _regular, Soft);
        Centred(canvas, $"{StyleCredit}   ·   {Attribution.Text}", 1068, 9.5f, _italic, Soft);
    }

    /// <summary>A caption line in the middle of the page, set smaller when it would run into the margins.</summary>
    static void Centred(SKCanvas canvas, string text, float baseline, float size, SKTypeface face, SKColor colour)
    {
        using var font = new SKFont(face, size) { Subpixel = true };
        using var ink = new SKPaint { IsAntialias = true, Color = colour };
        float width = font.MeasureText(text), room = PlateLayout.PageWidth - 120;
        if (width > room) font.Size *= room / width;
        canvas.DrawText(text, PlateLayout.PageWidth / 2, baseline, SKTextAlign.Center, font, ink);
    }

    /// <summary>
    /// The rocks to draw: those that show above the ground. An outcrop shape can also hold only scrub (a clump in the
    /// fairway), so an outcrop counts as rock only when a placed rock is on it.
    /// </summary>
    public static (List<PlacedObject> Rocks, List<List<Vec2>> Outcrops) ShowingRocks(HoleAnalysis a)
    {
        const double reach = 3 * Yd;
        bool On(List<Vec2> ring, Vec2 p) => ring.Count >= 3 && (Geometry.Contains(ring, p) || EdgeDistance(ring, p) < reach);
        var rocks = a.Rocks.Where(r => a.Outcrops.Any(o => On(o, r.Position))).ToList();
        return (rocks, a.Outcrops.Where(o => rocks.Any(r => On(o, r.Position))).ToList());
    }

    static double EdgeDistance(IReadOnlyList<Vec2> ring, Vec2 p) => ring.Select((s, i) => SegmentDistance(p, s, ring[(i + 1) % ring.Count])).Min();

    static double SegmentDistance(Vec2 p, Vec2 a, Vec2 b)
    {
        double dx = b.X - a.X, dz = b.Z - a.Z, l = dx * dx + dz * dz;
        double t = l == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Z - a.Z) * dz) / l, 0, 1);
        return Vec2.Distance(p, new Vec2(a.X + t * dx, a.Z + t * dz));
    }

    static float Smooth(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }

    // ───────────────────────── the painting ─────────────────────────

    /// <summary>One hole's art while it is being painted, from the ground up: desert, turf, sand, trees, rocks, green and tees.</summary>
    sealed class Painting
    {
        /// <summary>Distances, wide blurs and noise are kept on every third pixel.</summary>
        const int Q = 3;

        readonly HoleAnalysis _a;
        readonly WasteShapes _waste;
        readonly Random _rng;
        readonly int _w, _h, _qw, _qh;
        readonly float _k;                       // pixels per yard
        readonly WatercolourCanvas _c;
        readonly float[] _n0, _n1, _n2, _n3, _n4;   // noise, widest to finest, and a second wide one
        readonly Heightfield? _ground;
        readonly List<PlacedObject> _rocks;
        readonly List<List<Vec2>> _outcrops;

        // Set as the painting goes: how near the hole's own ground, how much of the turf and desert shows there.
        float[] _fromHole = [], _show = [], _desert = [], _bare = [], _turf = [], _fairway = [], _greens = [], _water = [], _sand = [];

        public UprightProjection Projection { get; }

        public Painting(HoleAnalysis a, WasteShapes waste, int seedOffset)
        {
            _a = a; _waste = waste;
            int seed = a.Hole.Number + seedOffset * 100;
            _rng = new Random(seed * 131 + 7);
            var fairways = a.Fairways.Where(f => f.Count >= 3 && !a.Foreign.Contains(f)).ToList();
            var ground = fairways.SelectMany(f => f).Where(p => OffLine(p) < 75).Concat(a.TeeSets.Select(t => t.Tee)).Concat(a.GreenOutline ?? []);
            Projection = new UprightProjection(a.BackTee, a.Green, ground);
            (_w, _h, _k) = (Projection.Width, Projection.Height, Projection.PixelsPerYard);
            (_qw, _qh) = ((_w + Q - 1) / Q, (_h + Q - 1) / Q);
            _c = new WatercolourCanvas(_w, _h, seed, (520, 3), (230, 3), (6, 2));
            (_n0, _n1) = (_c.N1, _c.N2);
            _n2 = Up(WatercolourCanvas.Noise(_qw, _qh, 90 / Q, 3, seed * 7919 + 4));
            _n3 = Up(WatercolourCanvas.Noise(_qw, _qh, 24 / Q, 2, seed * 7919 + 5));
            _n4 = Up(WatercolourCanvas.Noise(_qw, _qh, 380 / Q, 3, seed * 7919 + 6));
            _ground = ReadGround(a, Projection);
            (_rocks, _outcrops) = ShowingRocks(a);
        }

        /// <summary>Yards from a point to the line of play.</summary>
        double OffLine(Vec2 p) => Enumerable.Range(1, _a.Route.Count - 1).Min(i => SegmentDistance(p, _a.Route[i - 1], _a.Route[i])) / Yd;

        public WatercolourCanvas Paint()
        {
            _c.Cover(_c.Map(_ => 1), Paper);
            Masks();
            Desert();
            Reveal();
            Turf();
            Water();
            Sand();
            Trees();
            Rocks();
            Green();
            Tees();
            Flag();
            _c.Grain(0.018f);
            return _c;
        }

        // ── fields ──

        /// <summary>A coarse field at full size (bilinear).</summary>
        float[] Up(float[] q)
        {
            var full = new float[_w * _h];
            Parallel.For(0, _h, y =>
            {
                float fy = Math.Clamp((y + 0.5f) / Q - 0.5f, 0, _qh - 1.001f); int j = (int)fy; float ty = fy - j;
                for (int x = 0; x < _w; x++)
                {
                    float fx = Math.Clamp((x + 0.5f) / Q - 0.5f, 0, _qw - 1.001f); int i = (int)fx; float tx = fx - i;
                    int o = j * _qw + i;
                    full[y * _w + x] = (q[o] * (1 - tx) + q[o + 1] * tx) * (1 - ty) + (q[o + _qw] * (1 - tx) + q[o + _qw + 1] * tx) * ty;
                }
            });
            return full;
        }

        /// <summary>A full-size field averaged down to the coarse grid.</summary>
        float[] Down(float[] full)
        {
            var q = new float[_qw * _qh];
            Parallel.For(0, _qh, j =>
            {
                for (int i = 0; i < _qw; i++)
                {
                    float sum = 0; int n = 0;
                    for (int y = j * Q; y < Math.Min(_h, j * Q + Q); y++)
                        for (int x = i * Q; x < Math.Min(_w, i * Q + Q); x++) { sum += full[y * _w + x]; n++; }
                    q[j * _qw + i] = sum / n;
                }
            });
            return q;
        }

        float[] WideBlur(float[] full, float sigma) => Up(WatercolourCanvas.Blur(Down(full), _qw, _qh, sigma / Q));

        /// <summary>Yards from each pixel to the mask, or with <paramref name="inside"/> from inside it to its edge.</summary>
        float[] Yards(float[] mask, bool inside = false)
        {
            var d = WatercolourCanvas.DistanceTransform(Down(mask), _qw, _qh, v => inside ? v < 0.5f : v >= 0.5f);
            float s = Q / _k;
            for (int i = 0; i < d.Length; i++) d[i] *= s;
            return Up(d);
        }

        float[] Mask(IEnumerable<IReadOnlyList<Vec2>> rings, float blur = 0) => _c.Mask((cv, p) =>
        {
            foreach (var r in rings.Where(r => r.Count >= 3)) { using var path = Projection.Path(r); cv.DrawPath(path, p); }
        }, blur);

        float At(float[] f, SKPoint p) => f[Math.Clamp((int)p.Y, 0, _h - 1) * _w + Math.Clamp((int)p.X, 0, _w - 1)];

        bool OnPaper(SKPoint p, float margin) => p.X > margin && p.X < _w - margin && p.Y > margin && p.Y < _h - margin;

        float Next(float lo, float hi) => lo + (hi - lo) * (float)_rng.NextDouble();

        void Masks()
        {
            bool Own(List<Vec2> s) => !_a.Foreign.Contains(s);
            // A fairway counted as this hole's can still lie mostly along another part of the course.
            var own = _a.Fairways.Where(f => f.Count >= 3 && Own(f) && f.Count(p => OffLine(p) < 75) > f.Count * 0.4).ToList();
            _fairway = Mask(_a.Fairways);
            _greens = Mask(_a.Greens);
            var rough = Mask(_a.Rough);

            _water = _c.Mask((cv, p) =>
            {
                foreach (var body in _a.WaterBodies) { using var path = Shores(body); cv.DrawPath(path, p); }
                foreach (var wall in _a.Water.Where(w => w.Count >= 3)) { using var path = Projection.Path(wall); cv.DrawPath(path, p); }
                p.BlendMode = SKBlendMode.Clear;   // turf laid over walled water stays dry
                foreach (var over in _a.WaterWallOver.SelectMany(o => o).Where(o => o.Count >= 3)) { using var path = Projection.Path(over); cv.DrawPath(path, p); }
            }, 0);

            // This hole's own ground: its fairways, green and tees, and the line of play between them.
            var hole = _c.Mask((cv, p) =>
            {
                foreach (var r in own.Concat(_a.GreenOutline is { } g ? [g] : [])) { using var path = Projection.Path(r); cv.DrawPath(path, p); }
                foreach (var t in _a.TeeSets) cv.DrawCircle(Projection.Pixel(t.Tee), 9 * _k, p);
                using var line = PlateProjection.PixelPath(_a.Route.Select(Projection.Pixel).ToList(), close: false);
                using var pen = InkLines.Stroke(SKColors.White, 8 * _k);
                cv.DrawPath(line, pen);
                // Where the mown way from a tee swings wide of the line, that ground is the hole's too.
                foreach (var way in MownWays(_c.Map(i => _water[i] < 0.5f ? Math.Max(rough[i], _fairway[i]) : 0), own))
                {
                    using var walk = PlateProjection.PixelPath(way, close: false);
                    cv.DrawPath(walk, pen);
                }
            }, 0);
            _fromHole = Yards(hole);
            // Everything fades out before the paper's edges.
            float Edge(int i)
            {
                int x = i % _w, y = i / _w;
                return Math.Clamp((Math.Min(Math.Min(x, _w - x), Math.Min(y, _h - y)) - 70) / 110f, 0, 1);
            }
            _show = _c.Map(i => (1 - Smooth(24, 46, _fromHole[i] + (_n1[i] - 0.5f) * 26)) * Edge(i));

            // One body of turf with small gaps closed; rock and water cut their own shores in it.
            var turf = _c.Blur(_c.Map(i => Math.Max(Math.Max(rough[i], _fairway[i]), _greens[i])), 2.2f);
            var rock = Mask(_outcrops, 4);
            _turf = _c.Blur(_c.Map(i => turf[i] > 0.5f && rock[i] < 0.4f && _water[i] < 0.5f ? 1 : 0), 1.2f);
            FillSlits(rock);

            // The desert reaches 10 to 46 yards from the hole, and round nearby rocks and bunkers.
            var clumps = _c.Mask((cv, p) =>
            {
                foreach (var r in _rocks.Select(r => Projection.Pixel(r.Position)).Where(p => At(_fromHole, p) < 62)) cv.DrawCircle(r, 17 * _k, p);
                foreach (var q in _a.Bunkers.SelectMany(b => b.Where((_, i) => i % 4 == 0)).Select(Projection.Pixel).Where(p => OnPaper(p, 0) && At(_fromHole, p) < 60))
                    cv.DrawCircle(q, 9 * _k, p);
            }, 0);
            clumps = WideBlur(clumps, 7 * _k);
            // Beside turf that has faded out, the desert fades too.
            var gone = WideBlur(_c.Map(i => _turf[i] * (1 - _show[i])), 9 * _k);
            _desert = _c.Map(i =>
            {
                float near = 1 - Smooth(10, 46, _fromHole[i] + (_n0[i] - 0.5f) * 30 + (_n2[i] - 0.5f) * 14);
                float round = Smooth(0.12f, 0.75f, clumps[i] + (_n2[i] - 0.5f) * 0.35f) * 0.95f;
                return Math.Max(near, round) * Edge(i) * (1 - 0.95f * Smooth(0.04f, 0.5f, gone[i]));
            });
            _bare = _c.Map(i => _desert[i] * (1 - _turf[i]) * (1 - _water[i]));
        }

        /// <summary>
        /// From each tee, the shortest way over mown ground to this hole's fairway (or its green, when there is no fairway), in
        /// raster pixels. None when the tee isn't on turf, or when the way is over twice the straight distance: that is a walk
        /// round by another hole.
        /// </summary>
        List<List<SKPoint>> MownWays(float[] mown, List<List<Vec2>> fairways)
        {
            var open = Down(mown);
            var goal = Down(Mask(fairways.Count > 0 ? fairways : _a.GreenOutline is { } g ? [g] : []));
            var ways = new List<List<SKPoint>>();
            foreach (var tee in _a.TeeSets.Select(t => Projection.Pixel(t.Tee)).Where(p => OnPaper(p, Q)))
            {
                int start = (int)(tee.Y / Q) * _qw + (int)(tee.X / Q);
                if (open[start] < 0.5f) continue;
                var from = new int[open.Length]; Array.Fill(from, -1);
                var queue = new Queue<int>(); queue.Enqueue(start); from[start] = start;
                int end = -1;
                while (queue.TryDequeue(out int at))
                {
                    if (goal[at] >= 0.5f) { end = at; break; }
                    int x = at % _qw, y = at / _qw;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx, ny = y + dy, to = ny * _qw + nx;
                            if (nx < 0 || ny < 0 || nx >= _qw || ny >= _qh || from[to] >= 0 || open[to] < 0.5f && goal[to] < 0.5f) continue;
                            from[to] = at; queue.Enqueue(to);
                        }
                }
                if (end < 0) continue;
                var way = new List<SKPoint>();
                for (int at = end; ; at = from[at]) { way.Add(new SKPoint((at % _qw + 0.5f) * Q, (at / _qw + 0.5f) * Q)); if (at == start) break; }
                float length = 0;
                for (int i = 1; i < way.Count; i++) length += SKPoint.Distance(way[i - 1], way[i]);
                if (length <= 2 * SKPoint.Distance(way[0], way[^1])) ways.Add(way);
            }
            return ways;
        }

        /// <summary>Gaps the turf outlines leave inside the turf, smaller than 40 square yards, are turf: the heavy line would make a blot of them.</summary>
        void FillSlits(float[] rock)
        {
            var slits = Outlines(_turf, 0.5f, shortest: 0).Where(o => o.Closed && o.Points.Count >= 3 && InkLines.Area(o.Points) < 40 * _k * _k
                && InkLines.Centroid(o.Points) is var c && At(_turf, c) < 0.5f && At(rock, c) < 0.4f && At(_water, c) < 0.5f).ToList();
            if (slits.Count == 0) return;
            var fill = _c.Mask((cv, p) =>
            {
                using var rim = InkLines.Stroke(SKColors.White, 8);
                foreach (var (pts, _) in slits) { using var path = PlateProjection.PixelPath(pts); cv.DrawPath(path, p); cv.DrawPath(path, rim); }
            }, 0);
            _turf = _c.Map(i => Math.Max(_turf[i], fill[i]));
        }

        SKPath Shores(IReadOnlyList<List<Vec2>> body)
        {
            using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
            foreach (var shore in body.Where(r => r.Count >= 3)) PlateProjection.AddPixels(b, shore.Select(Projection.Pixel).ToList());
            return b.Detach();
        }

        // ── pen lines ──

        static List<SKPoint> Resample(IReadOnlyList<SKPoint> pts, float step, bool closed)
        {
            using var path = PlateProjection.PixelPath(pts, closed);
            using var m = new SKPathMeasure(path, false);
            int n = Math.Max(4, (int)(m.Length / step));
            var result = new List<SKPoint>(n);
            for (int i = 0; i < n; i++)
                if (m.GetPosition(m.Length * i / (closed ? n : n - 1), out var p)) result.Add(p);
            return result;
        }

        /// <summary>The slow drift of a hand: points (5 px apart) moved by smooth noise with the given reach and wavelength in px.</summary>
        List<SKPoint> Drift(List<SKPoint> pts, float reach, float wave, bool closed)
        {
            int n = pts.Count, m = Math.Max(3, (int)(n * 5 / wave));
            var f = Enumerable.Range(0, m).Select(_ => new SKPoint(Next(-1.7f, 1.7f), Next(-1.7f, 1.7f))).ToArray();
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n * m; int j = (int)t; t -= j; t = t * t * (3 - 2 * t);
                var a = f[j % m]; var b = f[closed ? (j + 1) % m : Math.Min(j + 1, m - 1)];
                pts[i] = new SKPoint(pts[i].X + reach * (a.X * (1 - t) + b.X * t), pts[i].Y + reach * (a.Y * (1 - t) + b.Y * t));
            }
            return pts;
        }

        /// <summary>A pen line that swells and thins, drawn where <paramref name="where"/> holds; dash and gap give the shortest and longest runs in 5 px steps.</summary>
        void Pen(SKCanvas cv, IReadOnlyList<SKPoint> pts, float width, SKColor colour, bool closed, (int Lo, int Hi)? dash = null, (int Lo, int Hi)? gap = null, Func<SKPoint, bool>? where = null)
        {
            using var pen = InkLines.Stroke(colour, width);
            float phase = Next(0, 9); bool on = true; int left = 0;
            for (int i = 0; i < (closed ? pts.Count : pts.Count - 1); i++)
            {
                if (dash is { } d && gap is { } g)
                {
                    if (--left <= 0) { on = !on; left = on ? _rng.Next(d.Lo, d.Hi) : _rng.Next(g.Lo, g.Hi); }
                    if (!on) continue;
                }
                if (where is not null && (!OnPaper(pts[i], 1) || !where(pts[i]))) continue;
                pen.StrokeWidth = width * (1 + 0.2f * MathF.Sin(i / 17f + phase) + 0.12f * MathF.Sin(i / 6.3f + phase * 2));
                cv.DrawLine(pts[i], pts[(i + 1) % pts.Count], pen);
            }
        }

        /// <summary>Lines drawn solid, then laid down at <paramref name="opacity"/>, so strokes don't darken where they overlap.</summary>
        void Lines(float opacity, Action<SKCanvas> draw) => _c.Ink(cv =>
        {
            using var p = new SKPaint { Color = SKColors.White.WithAlpha((byte)(opacity * 255)) };
            cv.SaveLayer(p);
            draw(cv);
            cv.Restore();
        });

        /// <summary>The outlines of a full-size field at a level, smoothed and 5 px apart; scraps under <paramref name="shortest"/> px round are dropped.</summary>
        List<(List<SKPoint> Points, bool Closed)> Outlines(float[] field, float level, float shortest = 60)
        {
            var q = Down(field);
            var grid = new Heightfield(new Vec2(0, 0), Q, _qw, _qh);
            for (int i = 0; i < q.Length; i++) grid.Values[i] = q[i];
            return Traced(grid, level, shortest);
        }

        static List<(List<SKPoint> Points, bool Closed)> Traced(Heightfield grid, double level, float shortest)
        {
            var all = new bool[grid.Values.Length]; Array.Fill(all, true);
            var result = new List<(List<SKPoint>, bool)>();
            foreach (var line in MarchingSquares.Trace(grid, grid.Values, all, level))
            {
                if (line.Count < 4) continue;
                bool closed = Vec2.Distance(line[0], line[^1]) < grid.Cell * 1.5;
                var pts = line.Select(p => new SKPoint((float)p.X, (float)p.Z)).ToList();
                float length = 0;
                for (int i = 1; i < pts.Count; i++) length += SKPoint.Distance(pts[i - 1], pts[i]);
                if (length < shortest) continue;
                var r = Resample(pts, 5, closed);
                for (int pass = 0; pass < 2; pass++)
                    r = r.Select((p, i) =>
                    {
                        if (!closed && (i == 0 || i == r.Count - 1)) return p;
                        var (a, b) = (r[(i + r.Count - 1) % r.Count], r[(i + 1) % r.Count]);
                        return new SKPoint((a.X + 2 * p.X + b.X) / 4, (a.Y + 2 * p.Y + b.Y) / 4);
                    }).ToList();
                result.Add((r, closed));
            }
            return result;
        }

        /// <summary>
        /// The ground's contours as broken pencil lines where <paramref name="where"/> holds, from terrain smoothed
        /// over a few yards, so the lines follow the roll of the ground and not every bump.
        /// </summary>
        void Contours(double metres, float opacity, SKColor colour, float width, (int, int) dash, (int, int) gap, Func<SKPoint, bool> where)
        {
            if (_ground is not { } ground) return;
            double lo = ground.Values.Min(), hi = ground.Values.Max();
            while ((hi - lo) / metres > 90) metres *= 2;
            Lines(opacity, cv =>
            {
                for (int i = (int)Math.Ceiling(lo / metres); i <= (int)Math.Floor(hi / metres); i++)
                    foreach (var (pts, closed) in Traced(ground, i * metres + 1e-4, 200))
                        Pen(cv, Drift(pts, 1.4f, 60, closed), width, colour, closed, dash, gap, where);
            });
        }

        /// <summary>The terrain over the art in raster pixels, read every two yards and smoothed; heights are from the green.</summary>
        static Heightfield? ReadGround(HoleAnalysis a, UprightProjection projection)
        {
            if (a.Field is null) return null;
            double cell = 2 * projection.PixelsPerYard;
            int w = (int)(projection.Width / cell) + 2, h = (int)(projection.Height / cell) + 2;
            var ground = new Heightfield(new Vec2(0, 0), cell, w, h);
            var z = new float[w * h];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    var c = ground.CellCentre(i, j);
                    z[j * w + i] = (float)(a.Field.Sample(projection.World(c.X, c.Z)) - a.GreenHeightMetres);
                }
            z = WatercolourCanvas.Blur(z, w, h, 1.6f);
            for (int i = 0; i < z.Length; i++) ground.Values[i] = z[i];
            return ground;
        }

        static SKColor Hex(string s) => SKColor.Parse(s);

        void Wash(Func<int, float> amount, string colour, float strength = 1) => _c.Wash(_c.Map(amount), Hex(colour), strength, edge: 0, grain: 0);

        /// <summary>Dots of 1 to 3 px, tried <paramref name="tries"/> times and kept by the chance at each spot.</summary>
        void Stipple(int tries, float[] chance, string colour, float opacity) => Lines(opacity, cv =>
        {
            using var dot = InkLines.Fill(Hex(colour));
            for (int i = 0; i < tries; i++)
            {
                var p = new SKPoint(Next(5, _w - 5), Next(5, _h - 5)); float r = Next(1.1f, 3.1f);
                if (_rng.NextDouble() < At(chance, p)) cv.DrawCircle(p, r, dot);
            }
        });

        // ── the desert ──

        void Desert()
        {
            Wash(i => _bare[i] * Smooth(0.2f, 0.6f, _n0[i] * 0.6f + _n2[i] * 0.4f + 0.12f), "#f3d795", 0.95f);
            Wash(i => _bare[i] * Smooth(0.46f, 0.62f, _n1[i] * 0.65f + _n3[i] * 0.35f), "#d3c98a", 0.8f);
            Wash(i => _bare[i] * Smooth(0.52f, 0.64f, _n4[i] * 0.6f + _n2[i] * 0.4f), "#efc389", 0.6f);
            Wash(i => _bare[i] * Smooth(0.55f, 0.66f, _n2[i] * 0.7f + _n3[i] * 0.3f), "#b0bb8c", 0.7f);
            int last = _w * _h - 1;   // the same noise turned round, for a wash of its own
            Wash(i => _bare[i] * Smooth(0.60f, 0.68f, _n2[last - i] * 0.6f + _n3[i] * 0.4f), "#a5cc68", 0.75f);
            Wash(i => _bare[i] * Smooth(0.57f, 0.70f, _n1[last - i] * 0.6f + _n3[i] * 0.4f), "#b3aaa0", 0.5f);
            // Bare paper glints through.
            _c.Cover(_c.Map(i => 0.26f + 0.3f * Smooth(0.5f, 0.64f, _n4[last - i] * 0.4f + _n2[last - i] * 0.4f + _n3[i] * 0.2f)), Paper);

            var chance = _c.Map(i => Math.Clamp(_bare[i] * 1.25f - 0.25f, 0, 1) * (1 - 0.7f * Smooth(8, 34, _fromHole[i])) * (0.25f + 1.1f * Smooth(0.42f, 0.68f, _n2[i])));
            Stipple(78_000, chance, "#5a4030", 0.75f);
            Stipple(51_000, chance, "#8a7a3c", 0.7f);
            Stipple(21_000, chance, "#6f9440", 0.8f);
            WasteGround();

            // The course's bushes: small olive tufts with dots.
            var tufts = Plants(PlantKind.Bush).Where(p => OnPaper(p.At, 20) && At(_bare, p.At) is > 0.12f and var b && _rng.NextDouble() < b * 1.3).ToList();
            var tuft = _c.Mask((cv, p) =>
            {
                foreach (var (at, scale, _) in tufts)
                {
                    float r = Math.Max(3, (1 + 0.5f * scale) * _k * 0.75f);
                    cv.Save(); cv.Translate(at.X, at.Y); cv.RotateDegrees(Next(0, 180)); cv.DrawOval(0, 0, r * 1.2f, r * 0.9f, p); cv.Restore();
                }
            }, 2);
            _c.Wash(tuft, Hex("#a5b758"), 0.9f, edge: 0, grain: 0);
            Lines(0.85f, cv =>
            {
                using var dot = InkLines.Fill(Hex("#4c4a22"));
                foreach (var (at, scale, _) in tufts)
                    for (int i = 0; i < 5; i++) cv.DrawCircle(Round(at, (1 + 0.5f * scale) * _k * 0.75f * Next(0.5f, 1.5f)), Next(1.2f, 2.6f), dot);
            });
            Contours(0.9, 0.6f, Hex("#8a6a3e"), 2.4f, (18, 70), (14, 60), p => At(_bare, p) > 0.35f);
        }

        /// <summary>A point <paramref name="r"/> px from <paramref name="at"/>, in any direction.</summary>
        SKPoint Round(SKPoint at, float r) { float t = Next(0, MathF.Tau); return new SKPoint(at.X + r * MathF.Cos(t), at.Y + r * MathF.Sin(t)); }

        /// <summary>Open sand: big bunkers, and the course's waste areas when they are asked for, as a pale stippled wash.</summary>
        void WasteGround()
        {
            var big = _a.Bunkers.Where(b => b.Count >= 3 && Geometry.Area(b) > WasteSqYards * Yd * Yd).ToList();
            if (big.Count == 0 && _waste.Areas.Count + _waste.Ribbons.Count + _waste.Brushes.Count == 0) return;
            var open = _c.Mask((cv, p) =>
            {
                foreach (var r in big.Concat(_waste.Areas).Where(r => r.Count >= 3)) { using var path = Projection.Path(r); cv.DrawPath(path, p); }
                foreach (var d in _waste.Brushes) cv.DrawCircle(Projection.Pixel(d.Centre), (float)d.Radius * Projection.PixelsPerMetre, p);
                foreach (var r in _waste.Ribbons.Where(r => r.Points.Count >= 2))
                {
                    using var pen = InkLines.Stroke(SKColors.White, (float)r.Width * Projection.PixelsPerMetre);
                    using var path = PlateProjection.PixelPath(r.Points.Select(Projection.Pixel).ToList(), close: false);
                    cv.DrawPath(path, pen);
                }
            }, 3);
            _c.Cover(_c.Map(i => open[i] * _bare[i] * 0.85f), Paper);
            Wash(i => open[i] * _bare[i], "#f7e29a", 0.95f);
            Wash(i => open[i] * _bare[i] * Smooth(0.5f, 0.62f, _n2[i] * 0.5f + _n3[i] * 0.5f), "#f2cf78", 0.6f);
            Stipple(24_000, _c.Map(i => open[i] * _bare[i] * 0.6f), "#a8803c", 0.8f);
            Lines(0.7f, cv =>
            {
                foreach (var (pts, closed) in Outlines(open, 0.5f)) Pen(cv, Drift(pts, 2, 40, closed), 2.8f, Hex("#8a5a2c"), closed, (6, 26), (3, 9), p => At(_bare, p) > 0.4f);
            });
        }

        /// <summary>The strip of bare paper outside the turf, a fine broken line beyond it, and the paths.</summary>
        void Reveal()
        {
            var off = Yards(_turf);
            _c.Cover(_c.Map(i => (1 - Smooth(2.1f, 2.1f + 4 / _k, off[i] + (_n3[i] - 0.5f) * 10 / _k)) * (1 - _turf[i]) * Smooth(0.3f, 0.6f, _show[i])), Paper);
            Lines(0.8f, cv =>
            {
                foreach (var (pts, closed) in Outlines(off, 2.1f + 7 / _k)) Pen(cv, Drift(pts, 1.4f, 50, closed), 2.6f, Hex("#6b4a3a"), closed, (2, 14), (2, 5), p => At(_show, p) > 0.45f && At(_turf, p) < 0.1f);
            });
            foreach (var path in _a.Paths.Where(p => p.Points.Count >= 2))
            {
                var line = Resample(path.Points.Select(Projection.Pixel).ToList(), 5, closed: false);
                bool Shown(SKPoint p) => OnPaper(p, 5) && At(_desert, p) > 0.25f && At(_water, p) < 0.5f;
                if (!line.Any(Shown)) continue;
                float half = Math.Max(4, 1.1f * _k);
                _c.Ink(cv =>
                {
                    using var fill = InkLines.Stroke(Paper, 2 * half + 6);
                    using var edge = InkLines.Stroke(Hex("#6b4a3a").WithAlpha(190), 2.6f);
                    for (int i = 1; i < line.Count; i++) if (Shown(line[i])) cv.DrawLine(line[i - 1], line[i], fill);
                    for (int i = 1; i < line.Count; i += 2)
                    {
                        if (!Shown(line[i])) continue;
                        var d = line[i] - line[i - 1]; float l = Math.Max(0.1f, d.Length);
                        var side = new SKPoint(-d.Y / l * (half + 1), d.X / l * (half + 1));
                        cv.DrawLine(line[i - 1] + side, line[i] + side, edge); cv.DrawLine(line[i - 1] - side, line[i] - side, edge);
                    }
                });
            }
        }

        // ── the turf ──

        float LineWidth => Math.Clamp(2 * _k, 8.5f, 12);

        void Turf()
        {
            var wet = _c.Map(i => _turf[i] * _show[i]);
            _c.Cover(wet, Paper);
            var inside = Yards(_turf, inside: true);
            var cut = _c.Blur(_fairway, 3);
            (float, float, float) C(string s) { var c = Hex(s); return (c.Red / 255f, c.Green / 255f, c.Blue / 255f); }
            var (mid, pale, yellow, cool, rough, deep, rim) = (C("#7fc764"), C("#b9df8c"), C("#c6dc6e"), C("#93d08c"), C("#cbd889"), C("#36a04a"), C("#1f8445"));
            _c.Cover(_c.Map(i => wet[i] * (0.96f - 0.1f * _n3[i])), i =>
            {
                var g = mid;
                void Mix((float R, float G, float B) c, float t) => g = (g.Item1 + (c.R - g.Item1) * t, g.Item2 + (c.G - g.Item2) * t, g.Item3 + (c.B - g.Item3) * t);
                float d = inside[i];
                Mix(pale, Smooth(0.40f, 0.58f, _n1[i] * 0.7f + _n2[i] * 0.3f) * Smooth(4, 16, d) * 0.95f);
                Mix(yellow, Smooth(0.54f, 0.68f, _n0[i] * 0.7f + _n2[i] * 0.3f) * 0.7f);
                Mix(cool, Smooth(0.55f, 0.70f, _n4[i] * 0.7f + _n2[i] * 0.3f) * 0.18f);
                Mix(rough, (1 - cut[i]) * (1 - _greens[i]) * 0.72f);
                Mix(deep, (1 - Smooth(0, 7.5f, d + (_n2[i] - 0.5f) * 7)) * 0.85f);
                Mix(rim, (1 - Smooth(0, 1.6f, d)) * 0.35f);
                float shade = 1 + (_n3[i] - 0.5f) * 0.1f;
                return (g.Item1 * shade, g.Item2 * shade, g.Item3 * shade);
            });

            // Where the fairway is cut out of the rough, a light broken line.
            Lines(0.8f, cv =>
            {
                foreach (var (pts, closed) in Outlines(_c.Map(i => _fairway[i] * _turf[i]), 0.5f))
                    Pen(cv, Drift(pts, 1.4f, 60, closed), 2.8f, Hex("#2f6b3a"), closed, (6, 34), (3, 9), p => At(inside, p) > 1.2f && At(_show, p) > 0.45f && At(_greens, p) < 0.3f);
            });
            Contours(0.6, 0.62f, Hex("#3a6f3c"), 2.6f, (22, 90), (16, 70), p => At(inside, p) > 2 && At(_show, p) > 0.5f && At(_greens, p) < 0.3f);
            Lines(1, cv =>
            {
                foreach (var (pts, closed) in Outlines(_turf, 0.5f)) Pen(cv, Drift(pts, 1.4f, 70, closed), LineWidth, Ink, closed, where: p => At(_show, p) > 0.62f && At(_water, p) < 0.5f);
            });
        }

        // ── water ──

        /// <summary>Ponds and streams: pale blue, darker where it pools at the shore, a brown line round it and a broken ripple inside.</summary>
        void Water()
        {
            if (!_water.Any(v => v > 0.5f)) return;
            var seen = _c.Map(i => _water[i] * Math.Max(_show[i], _desert[i]));
            var inside = Yards(_water, inside: true);
            _c.Cover(seen, Paper);
            _c.Wash(seen, Hex("#b8dbec"), 1, edge: 0, grain: 0);
            Wash(i => seen[i] * Smooth(0.44f, 0.62f, _n1[i] * 0.6f + _n2[i] * 0.4f), "#97c8e0", 0.8f);
            Wash(i => seen[i] * (1 - Smooth(0, 6, inside[i] + (_n2[i] - 0.5f) * 6)), "#7db9d6", 0.85f);
            bool Seen(SKPoint p) => Math.Max(At(_show, p), At(_desert, p)) > 0.5f;
            Lines(0.75f, cv =>
            {
                foreach (var (pts, closed) in Outlines(inside, 3)) Pen(cv, Drift(pts, 4, 45, closed), 2.8f, Hex("#3f7896"), closed, (6, 30), (4, 14), Seen);
            });
            Lines(1, cv =>
            {
                foreach (var (pts, closed) in Outlines(_water, 0.5f)) Pen(cv, Drift(pts, 1.4f, 70, closed), LineWidth * 0.62f, Ink, closed, where: Seen);
            });
        }

        // ── sand ──

        /// <summary>Bunkers: yellow sand with a ragged inked edge. The bunker's own outline is true; the fingers along it are drawn.</summary>
        void Sand()
        {
            var edges = new List<List<SKPoint>>();
            foreach (var b in _a.Bunkers.Where(b => b.Count >= 3 && Geometry.Area(b) <= WasteSqYards * Yd * Yd))
            {
                var ring = b.Select(Projection.Pixel).ToList();
                var c = InkLines.Centroid(ring);
                if (!ring.All(p => OnPaper(p, 40)) || At(_fromHole, c) > 60 || At(_desert, c) + At(_show, c) < 0.55f) continue;
                var q = Resample(ring, 5, closed: true); int n = q.Count;
                var push = new float[n];
                for (int i = 0; i < n;)
                {
                    int run = Math.Max(3, (int)(_rng.Next(4, 10) * Math.Max(1, _k / 5.5f))), end = Math.Min(n, i + run);
                    float reach = new[] { -1.3f, 2.3f, 0.5f, -0.7f, 3f }[_rng.Next(5)] * Math.Max(_k * 0.8f, 4.6f) * Next(0.6f, 1.1f);
                    for (int j = i; j < end; j++) push[j] = reach * MathF.Pow(MathF.Max(0, MathF.Sin(MathF.PI * (j - i) / run)), 0.6f);
                    i = end;
                }
                float turn = Turn(ring);
                edges.Add(q.Select((p, i) =>
                {
                    var t = q[(i + 3) % n] - q[(i + n - 3) % n]; float l = Math.Max(0.1f, t.Length);
                    return new SKPoint(p.X + t.Y / l * push[i] * turn, p.Y - t.X / l * push[i] * turn);
                }).ToList());
            }
            if (edges.Count == 0) return;
            _sand = _c.Mask((cv, p) => { foreach (var e in edges) { using var path = PlateProjection.PixelPath(e); cv.DrawPath(path, p); } }, 0.6f);
            var halo = _c.Blur(_sand, 0.9f * _k);
            var inside = Yards(_sand, inside: true);
            Wash(i => Math.Clamp(halo[i] * 1.2f - _sand[i], 0, 1) * _turf[i], "#8fbf7e", 0.55f);
            _c.Cover(_sand, Paper);
            _c.Wash(_sand, Hex("#f7dc52"), 1, edge: 0, grain: 0);
            Wash(i => _sand[i] * (1 - Smooth(0, 2.6f, inside[i] + (_n3[i] - 0.5f) * 3)), "#e8b53c", 0.75f);
            Wash(i => _sand[i] * Smooth(0.5f, 0.62f, _n3[i] * 0.5f + _n2[i] * 0.5f), "#f0c244", 0.6f);
            Lines(0.95f, cv => { foreach (var e in edges) Pen(cv, e, 4.8f, Hex("#4a2a1c"), closed: true); });
        }

        /// <summary>+1 for a ring drawn one way round, −1 for the other, so a push along the normal is always outward.</summary>
        static float Turn(IReadOnlyList<SKPoint> ring)
        {
            double s = 0;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++) s += (double)ring[j].X * ring[i].Y - (double)ring[i].X * ring[j].Y;
            return s >= 0 ? 1 : -1;
        }

        // ── plants and rocks ──

        /// <summary>
        /// Trees or bushes on the page. Placed plants stand where they are; the game fills scatter groups and planted areas
        /// itself, so theirs get made-up spots inside the group.
        /// </summary>
        List<(SKPoint At, float Scale, TreeForm Form)> Plants(PlantKind kind)
        {
            var plants = (kind == PlantKind.Tree ? _a.Trees : _a.Scrub).Select(p => (Projection.Pixel(p.Position), (float)p.Scale, Form(p.AssetPath))).ToList();
            static TreeForm Form(string path) => PlantSpecies.Of(path)?.Form ?? TreeForm.Broadleaf;
            bool Kind(string path) => PlantSpecies.Of(path)?.Kind == kind;
            void Fill(Vec2 at, TreeForm form)
            {
                var p = Projection.Pixel(at); float scale = Next(0.8f, 1.3f);
                if (OnPaper(p, 0) && At(_turf, p) < 0.1f && At(_water, p) < 0.1f) plants.Add((p, scale, form));
            }
            foreach (var g in _a.PlantGroups.Where(g => Kind(g.AssetPath)))
                for (int i = 0; i < Math.Min(g.Count, 5000); i++)
                {
                    double turn = _rng.NextDouble() * Math.Tau, r = g.Radius * Math.Sqrt(_rng.NextDouble());
                    Fill(g.Centre + new Vec2(Math.Cos(turn) * r, Math.Sin(turn) * r), Form(g.AssetPath));
                }
            foreach (var area in _a.PlantedAreas.Where(g => Kind(g.AssetPath)))
            {
                double x0 = area.Outline.Min(p => p.X), x1 = area.Outline.Max(p => p.X), z0 = area.Outline.Min(p => p.Z), z1 = area.Outline.Max(p => p.Z);
                int n = (int)Math.Min(20000, (x1 - x0) * (z1 - z0) * Math.Min(area.FillPerSquareMetre, 1 / 9.0));
                for (int i = 0; i < n; i++)
                {
                    var p = new Vec2(x0 + _rng.NextDouble() * (x1 - x0), z0 + _rng.NextDouble() * (z1 - z0));
                    if (Geometry.Contains(area.Outline, p)) Fill(p, Form(area.AssetPath));
                }
            }
            return plants;
        }

        /// <summary>Trees, which the Stone Eagle drawings don't have, as small olive crowns in the same pen: loose and lobed, or a ring of points for a conifer. They thin out over the bare paper.</summary>
        void Trees()
        {
            var kept = new List<(SKPoint At, float R, TreeForm Form)>(); var squares = new Dictionary<(int, int), List<(SKPoint At, float R)>>();
            const int cell = 150;   // px: wider than any two crowns' reach on a page of ordinary scale
            foreach (var (at, scale, form) in Plants(PlantKind.Tree).OrderByDescending(p => p.Scale))
            {
                float far = At(_fromHole, at);
                if (!OnPaper(at, 90) || far > 50 + 22 * _rng.NextDouble() || far <= 50 && At(_desert, at) + At(_show, at) < 0.25f && !OnPaper(at, 150) || At(_greens, at) > 0.5f) continue;
                float r = Math.Clamp((2.4f + 1.1f * Math.Min(scale, 2)) * _k * 0.8f * Next(0.85f, 1.3f), 17, 64);
                var (i, j) = ((int)at.X / cell, (int)at.Y / cell);
                bool clear = true;
                for (int di = -1; di <= 1 && clear; di++)
                    for (int dj = -1; dj <= 1 && clear; dj++)
                        if (squares.TryGetValue((i + di, j + dj), out var near)) clear = near.All(q => SKPoint.Distance(q.At, at) > (q.R + r) * 0.5f);
                if (!clear) continue;
                kept.Add((at, r, form));
                if (!squares.TryGetValue((i, j), out var here)) squares[(i, j)] = here = [];
                here.Add((at, r));
            }
            if (kept.Count == 0) return;
            // Trees past the desert carry a little of its ground out with them.
            var ground = WideBlur(_c.Mask((cv, p) => { foreach (var (at, r, _) in kept.Where(t => At(_desert, t.At) < 0.5f)) cv.DrawCircle(at.X, at.Y, r * 2.6f, p); }, 0), 11 * _k);
            _c.Wash(_c.Map(i => Math.Clamp(ground[i] * 1.5f, 0, 1) * (1 - _desert[i]) * (1 - _turf[i]) * (1 - _show[i] * 0.5f)), Hex("#f0dca6"), 0.8f, edge: 0, grain: 0.4f);
            var shadow = _c.Mask((cv, p) => { foreach (var (at, r, _) in kept) cv.DrawCircle(at.X + r * 0.35f, at.Y + r * 0.4f, r * 1.08f, p); }, 5);
            _c.Wash(shadow, Hex("#8f8a63"), 0.55f, edge: 0, grain: 0);
            _c.Ink(cv =>
            {
                string[] leaves = ["#a9bf5e", "#9db357", "#b4c26c", "#93ab5b"];
                using var body = new SKPaint { IsAntialias = true }; using var shade = new SKPaint { IsAntialias = true };
                using var pen = InkLines.Stroke(Ink.WithAlpha(242), 4f); using var fine = InkLines.Stroke(Ink.WithAlpha(150), 2.4f);
                foreach (var (at, r, form) in kept.OrderBy(t => t.At.Y))
                {
                    bool conifer = form == TreeForm.Conifer; float turn = Next(0, 6);
                    body.Color = Hex(conifer ? "#7d9a5c" : leaves[_rng.Next(leaves.Length)]); shade.Color = Hex(conifer ? "#56743f" : "#7f9142");
                    List<SKPoint> ring;
                    if (conifer)
                    {
                        int points = _rng.Next(9, 13);
                        ring = Enumerable.Range(0, points * 2).Select(i => Out(i * MathF.PI / points + turn, r * (i % 2 == 0 ? Next(0.98f, 1.16f) : Next(0.66f, 0.76f)))).ToList();
                    }
                    else
                    {
                        // Lobes of unequal width round a crown that is never quite a circle.
                        var ends = new List<float> { 0 }; int lobes = _rng.Next(6, 10);
                        for (int i = 0; i < lobes; i++) ends.Add(ends[^1] + Next(0.6f, 1.4f));
                        float squash = Next(0.86f, 1), lean = Next(0, 3); ring = [];
                        for (int i = 0; i < lobes; i++)
                        {
                            float reach = r * Next(0.86f, 1.06f);
                            for (int k = 0; k < 8; k++)
                            {
                                float t = (ends[i] + (ends[i + 1] - ends[i]) * k / 8) / ends[^1] * MathF.Tau;
                                float q = reach * (0.9f + 0.2f * MathF.Sin(MathF.PI * k / 8)) * (1 - (1 - squash) * MathF.Pow(MathF.Sin(t - lean), 2));
                                ring.Add(Out(t + turn, q));
                            }
                        }
                    }
                    SKPoint Out(float t, float q) => new(at.X + q * MathF.Cos(t), at.Y + q * MathF.Sin(t));
                    using var crown = PlateProjection.PixelPath(ring);
                    cv.DrawPath(crown, body);
                    cv.Save(); cv.ClipPath(crown, antialias: true); cv.DrawCircle(at.X + r * 0.42f, at.Y + r * 0.42f, r * 0.95f, shade); cv.Restore();
                    cv.DrawPath(crown, pen);
                    if (conifer) for (int i = 0; i < ring.Count; i += 2) cv.DrawLine(at.X, at.Y, at.X + (ring[i].X - at.X) * 0.7f, at.Y + (ring[i].Y - at.Y) * 0.7f, fine);
                    else for (int i = 0; i < 4; i++)
                    {
                        // A few loose curls of leaf inside the crown.
                        var c = Out(Next(0, 6.28f), r * Next(0.1f, 0.6f)); float q = r * Next(0.16f, 0.27f);
                        cv.DrawArc(new SKRect(c.X - q, c.Y - q, c.X + q, c.Y + q), Next(150, 230), Next(110, 170), false, fine);
                    }
                }
            });
        }

        /// <summary>
        /// Rocks: one to three inked boulders for each rock that shows in the course, at its place but larger than life, so they
        /// read at this scale. They keep off the green, and off the turf unless the outcrop stands in it.
        /// </summary>
        void Rocks()
        {
            var on = Mask(_outcrops);
            var stones = new List<(SKPoint At, float R)>();
            foreach (var rock in _rocks)
            {
                var p = Projection.Pixel(rock.Position);
                if (!OnPaper(p, 90) || At(_fromHole, p) > 62 || At(_desert, p) + At(_show, p) < 0.3f) continue;
                float size = Math.Clamp((1.5f + (float)Math.Min(rock.Scale, 4)) * _k * 0.85f, 25, 70);
                int family = _rng.Next(1, 4);
                for (int j = 0; j < family; j++)
                {
                    float r = j == 0 ? size : size * Next(0.45f, 0.8f);
                    for (int attempt = 0; attempt < 14; attempt++)
                    {
                        var at = Round(p, j == 0 ? size * 0.12f * attempt : size * Next(1, 2.1f));
                        if (!OnPaper(at, 60) || At(_greens, at) > 0.1f || At(on, at) < 0.4f && (j == 0 ? At(_turf, at) > 0.5f : OnTurf(at, r)) || stones.Any(s => SKPoint.Distance(s.At, at) < (s.R + r) * 0.95f)) continue;
                        stones.Add((at, r));
                        break;
                    }
                }
            }
            bool OnTurf(SKPoint at, float r) => Enumerable.Range(0, 8).Any(i => At(_turf, new SKPoint(at.X + r * MathF.Cos(i * MathF.PI / 4), at.Y + r * MathF.Sin(i * MathF.PI / 4))) > 0.5f);
            if (stones.Count == 0) return;
            var shadow = _c.Mask((cv, p) => { foreach (var (at, r) in stones) cv.DrawCircle(at.X + r * 0.4f, at.Y + r * 0.5f, r * 1.15f, p); }, 6);
            _c.Wash(shadow, Hex("#a89c80"), 0.8f, edge: 0, grain: 0);
            Lines(0.8f, cv =>
            {
                using var dot = InkLines.Fill(Hex("#4a3428"));
                foreach (var (at, r) in stones)
                    for (int i = 0; i < 26; i++) cv.DrawCircle(Round(at, r * (1.15f + 1.6f * Next(0, 1) * Next(0, 1))), Next(1, 2.5f), dot);
            });
            _c.Ink(cv => { foreach (var (at, r) in stones.OrderBy(s => s.At.Y)) Boulder(cv, at, r); });
        }

        void Boulder(SKCanvas cv, SKPoint at, float r)
        {
            int n = _rng.Next(6, 9); float squash = Next(0.72f, 1), turn = Next(0, MathF.PI);
            var ring = new List<SKPoint>();
            for (int i = 0; i < n; i++)
            {
                float t = (i + Next(-0.28f, 0.28f)) / n * MathF.Tau, q = r * Next(0.82f, 1.12f);
                float x = q * MathF.Cos(t), y = q * MathF.Sin(t) * squash;
                ring.Add(new SKPoint(at.X + x * MathF.Cos(turn) - y * MathF.Sin(turn), at.Y + x * MathF.Sin(turn) + y * MathF.Cos(turn)));
            }
            for (int pass = 0; pass < 2; pass++)   // corners cut twice: a worn stone
                ring = ring.SelectMany((p, i) => { var b = ring[(i + 1) % ring.Count]; return new[] { new SKPoint(p.X * 0.75f + b.X * 0.25f, p.Y * 0.75f + b.Y * 0.25f), new SKPoint(p.X * 0.25f + b.X * 0.75f, p.Y * 0.25f + b.Y * 0.75f) }; }).ToList();
            using var stone = PlateProjection.PixelPath(ring);
            using var top = InkLines.Fill(Hex("#faf6ea"));
            cv.DrawPath(stone, top);
            // Shade on the lower right: everything outside a lit copy of the stone moved up and left.
            using var lit = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
            lit.AddRect(new SKRect(at.X - 3 * r, at.Y - 3 * r, at.X + 3 * r, at.Y + 3 * r));
            PlateProjection.AddPixels(lit, ring.Select(p => new SKPoint(at.X + (p.X - at.X) * 0.92f - r * 0.3f, at.Y + (p.Y - at.Y) * 0.92f - r * 0.32f)).ToList());
            using var dark = lit.Detach();
            using var soft = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, r * 0.1f + 0.8f);
            using var shade = InkLines.Fill(Hex(new[] { "#a99a96", "#b8a184", "#9aa196" }[_rng.Next(3)]));
            shade.MaskFilter = soft;
            cv.Save(); cv.ClipPath(stone, antialias: true); cv.DrawPath(dark, shade); cv.Restore();
            using var pen = InkLines.Stroke(Ink, Math.Clamp(r * 0.21f, 4.5f, 8));
            cv.DrawPath(stone, pen);
        }

        // ── green and tees ──

        /// <summary>The green over everything under it: chartreuse, the heavy line, and a fine broken ring round it. Another green is drawn the same way when all of it is on this hole's ground.</summary>
        void Green()
        {
            var rings = _a.Greens.Where(g => g.Count >= 3)
                .Where(g => ReferenceEquals(g, _a.GreenOutline) || g.Select(Projection.Pixel).All(p => OnPaper(p, 0) && At(_show, p) > 0.35f))
                .Select(g => g.Select(Projection.Pixel).ToList()).Select(g => Drift(Resample(g, 5, closed: true), 1.3f, 80, closed: true)).ToList();
            if (rings.Count == 0) return;
            var green = _c.Mask((cv, p) => { foreach (var r in rings) { using var path = PlateProjection.PixelPath(r); cv.DrawPath(path, p); } }, 0.6f);
            var outside = Yards(green);
            var inside = Yards(green, inside: true);
            _c.Cover(_c.Map(i => (1 - Smooth(1.2f, 1.2f + 3 / _k, outside[i])) * (1 - green[i]) * 0.6f), Hex("#d9e8b0"));
            Lines(0.8f, cv =>
            {
                foreach (var (pts, closed) in Outlines(outside, 2.1f)) Pen(cv, Drift(pts, 1.2f, 50, closed), 2.6f, Hex("#2f5b33"), closed, (8, 30), (3, 8), p => At(_sand.Length > 0 ? _sand : _water, p) < 0.5f);
            });
            _c.Cover(green, Paper);
            _c.Wash(green, Hex("#cfe24c"), 1, edge: 0, grain: 0);
            Wash(i => green[i] * (1 - Smooth(0, 3.6f, inside[i] + (_n2[i] - 0.5f) * 4)), "#a9cf45", 0.75f);
            Wash(i => green[i] * Smooth(0.5f, 0.64f, _n2[i]), "#d8e070", 0.7f);
            Lines(1, cv => { foreach (var r in rings) Pen(cv, r, LineWidth, Ink, closed: true); });
        }

        /// <summary>A chartreuse pad at each tee, the same size at every one: the file has the spots, not the tees' shapes. It points where play goes.</summary>
        void Tees()
        {
            var first = _a.Hole.Par > 3 && _a.Route.Count > 2 ? _a.Route[1] : _a.Green;
            var pads = new List<List<SKPoint>>();
            foreach (var tee in _a.TeeSets.Select(t => t.Tee).Distinct())
            {
                var at = Projection.Pixel(tee); var d = Projection.Pixel(first) - at; float l = Math.Max(1, d.Length);
                (float dx, float dy) = (d.X / l, d.Y / l);
                float length = Math.Max(34, 6.2f * _k), width = Math.Max(22, 3.8f * _k);
                var ring = Enumerable.Range(0, 40).Select(i =>
                {
                    float t = MathF.Tau * i / 40, c = MathF.Cos(t), s = MathF.Sin(t);
                    float u = MathF.Sign(c) * MathF.Pow(MathF.Abs(c), 0.75f) * length, v = MathF.Sign(s) * MathF.Pow(MathF.Abs(s), 0.75f) * width;
                    return new SKPoint(at.X + u * dx - v * dy, at.Y + u * dy + v * dx);
                }).ToList();
                pads.Add(Drift(Resample(ring, 5, closed: true), 2, 60, closed: true));
            }
            var pad = _c.Mask((cv, p) => { foreach (var r in pads) { using var path = PlateProjection.PixelPath(r); cv.DrawPath(path, p); } }, 0.6f);
            _c.Cover(pad, Hex("#f1f2c8"));
            _c.Wash(pad, Hex("#cfe24c"), 1, edge: 0, grain: 0);
            Wash(i => pad[i] * Smooth(0.45f, 0.6f, _n3[i]), "#b4d34a", 0.6f);
            Lines(1, cv => { foreach (var (r, closed) in Outlines(pad, 0.5f)) Pen(cv, r, LineWidth * 0.85f, Ink, closed); }); // one line round pads that touch
        }

        void Flag()
        {
            var p = Projection.Pixel(_a.Hole.Pins.Count > 0 ? _a.Hole.Pins[0] : _a.Green);
            _c.Ink(cv =>
            {
                using var fill = InkLines.Fill(Ink); using var pen = InkLines.Stroke(Ink, 4);
                cv.DrawLine(p.X, p.Y, p.X + 3, p.Y - 46, pen);
                using var cloth = PlateProjection.PixelPath([new(p.X + 3, p.Y - 48), new(p.X - 22, p.Y - 38), new(p.X + 2, p.Y - 27)]);
                cv.DrawPath(cloth, fill); cv.DrawCircle(p, 4, fill);
            });
        }
    }
}
