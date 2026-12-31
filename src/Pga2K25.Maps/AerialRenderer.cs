using System.Numerics;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// The Aerial scorecard map, inspired by Dusenberry GC Design: the whole course from the air as a small, sharp model in low
/// sun, with long shadows, and everything round it pale and out of focus. The scorecard is a dark strip under it. A still
/// picture, 17 × 11 in landscape; page units are 1/100 in. The view is a true perspective one, drawn on the processor from
/// the course's own ground, surfaces, water and planting (<c>AerialRenderer.Scene.cs</c>); numbers and type are vector.
/// The land past the plot's edge is made up, and buildings and rocks aren't drawn. Every sheet prints <see cref="StyleCredit"/>.
/// </summary>
public sealed partial class AerialRenderer : IDisposable
{
    public const float PageW = 1700, PageH = 1100;
    /// <summary>The picture's height; the card is under it.</summary>
    public const float PictureH = 955;
    public const string StyleCredit = "Inspired by Dusenberry GC Design";
    /// <summary>The picture's most pixels per page unit: 3 is 300 dpi.</summary>
    public const float MaxArtScale = 3;

    /// <summary>Heights are drawn this many times true, so the rolls in the ground read.</summary>
    const float Relief = 1.5f;
    /// <summary>The view's height above the horizon and its field of view, up and down (degrees).</summary>
    public const double Elevation = 38, FieldOfView = 28;
    /// <summary>How far round from the sun the view stands (radians): light comes across the picture, so slopes and shadows show.</summary>
    const double OffTheSun = 0.45 + 2.2 / 54 * Math.Tau;
    /// <summary>The lowest the sun is drawn; lower and the shadows run together.</summary>
    const double LowestSun = 17;
    /// <summary>The plot runs ±1000 m. The ground is held on a grid of this many points a side, <see cref="Cell"/> m apart.</summary>
    const int N = 1001;
    const float Half = 1000, Cell = 2;
    /// <summary>Golf within this many metres of a line of play is in focus with the holes.</summary>
    const double PlayReach = 60;
    const double MinSeaCells = 2000;

    /// <summary>One thing to look down on, in the picture's own axes: X runs east, Z south, Y up (metres, heights times <see cref="Relief"/>).</summary>
    static Vector2 Flat(Vec2 p) => new(-(float)p.X, (float)p.Z);

    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly ScorecardMapOptions _o;
    readonly List<HoleLayout> _holes;
    readonly float[] _ground;       // N x N heights
    readonly float[] _zone;         // N x N metres past the edge of the golf; below 0 is in focus
    readonly Vector2[] _hull;
    readonly Vector3 _sun;
    readonly float _sea, _edge;
    readonly int _seed;
    readonly SKTypeface _bold, _semi, _text;
    readonly Camera _camera;
    SKImage? _art;
    float _artScale;

    public SKSize Page { get; } = new(PageW, PageH);
    public bool HasSea { get; }
    /// <summary>Which way the view looks, as a compass bearing in degrees.</summary>
    public double Bearing { get; }
    public int TreeCount { get; }
    public int BushCount { get; }
    /// <summary>Where each hole's number stands, in page units.</summary>
    public IReadOnlyList<(int Hole, SKPoint At)> NumberSpots { get; }

    public AerialRenderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options;
        _seed = HurdzanStyleRenderer.StableSeed(course.Name ?? "");
        _holes = layers.Holes.Where(h => h.Route.Count >= 2).OrderBy(h => h.Hole.Number).ToList();

        var field = TerrainReplay.Build(course, new Vec2(-Half - 4, -Half - 4), new Vec2(Half + 4, Half + 4), new TerrainModelOptions { CellMetres = 1, LargeBrushHardness = 0.3 });
        var ground = new float[N * N];
        Parallel.For(0, N, j => { for (int i = 0; i < N; i++) ground[j * N + i] = (float)field.Sample(new Vec2(Half - i * Cell, j * Cell - Half)); });
        double level = TerrainReplay.DetectSeaLevel(course) + 0.05;
        HasSea = ground.Count(y => y <= level) >= MinSeaCells;
        _sea = HasSea ? (float)level * Relief : float.NegativeInfinity;
        _ground = Array.ConvertAll(HurdzanStyleRenderer.Blur(ground, N, N, 0.7f), y => y * Relief);
        if (!HasSea) _edge = EaseEdges();
        else _edge = _sea - 30;
        FlattenWater();
        _zone = Zone();
        _hull = Hull();

        var light = course.Atmosphere?.Sun() ?? (Bearing: 300, Height: 0);
        double sun = light.Bearing * Math.PI / 180, up = Math.Max(LowestSun, Math.Min(90, light.Height)) * Math.PI / 180;
        _sun = new((float)(Math.Sin(sun) * Math.Cos(up)), (float)Math.Sin(up), (float)(-Math.Cos(sun) * Math.Cos(up)));

        // The angle is where the view stands, turned from due south of the course.
        double stand = options.AutoRotate ? OffTheSun - sun : 0;
        if (options.AutoRotate && HasSea && !SeaInFront(stand)) stand += Math.PI + 0.209;
        _camera = Camera.Fit(stand, _hull, Height, PageW / PictureH);
        Bearing = ((-stand * 180 / Math.PI) % 360 + 360) % 360;

        _plants = Plants();
        TreeCount = _plants.Count(p => p.Tree); BushCount = _plants.Count - TreeCount;
        NumberSpots = Numbers();

        _bold = Font(800); _semi = Font(600); _text = Font(400);
    }

    public void Dispose() { _art?.Dispose(); _bold.Dispose(); _semi.Dispose(); _text.Dispose(); }

    static SKTypeface Font(float weight)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", "aerial", "NationalPark[wght].ttf");
        return ScorecardMapRenderer.Weight(File.Exists(path) ? SKTypeface.FromFile(path) : null, weight)
            ?? SKTypeface.FromFamilyName("Trebuchet MS", weight >= 600 ? SKFontStyle.Bold : SKFontStyle.Normal);
    }

    // ---- the ground -----------------------------------------------------------------------------------------------

    static float Sample(float[] m, float x, float z)
    {
        float u = Math.Clamp((x + Half) / Cell, 0, N - 1.001f), v = Math.Clamp((z + Half) / Cell, 0, N - 1.001f);
        int i = (int)u, j = (int)v, q = j * N + i; float a = u - i, b = v - j;
        return (m[q] * (1 - a) + m[q + 1] * a) * (1 - b) + (m[q + N] * (1 - a) + m[q + N + 1] * a) * b;
    }

    float Height(Vector2 p) => Sample(_ground, p.X, p.Y);

    /// <summary>Inland, the plot's edge eases into the made-up land past it. Returns that land's height.</summary>
    float EaseEdges()
    {
        double sum = 0; int count = 0;
        for (int i = 0; i < N; i += 10) foreach (int q in new[] { i, (N - 1) * N + i, i * N, i * N + N - 1 }) { sum += _ground[q]; count++; }
        float middle = (float)(sum / count);
        Parallel.For(0, N, j =>
        {
            for (int i = 0; i < N; i++)
            {
                float e = Math.Min(Math.Min(i, j), Math.Min(N - 1 - i, N - 1 - j)) * Cell / 90;
                if (e < 1) _ground[j * N + i] = middle + (_ground[j * N + i] - middle) * e * e * (3 - 2 * e);
            }
        });
        return middle;
    }

    /// <summary>Ponds lie flat at their level rather than showing their beds.</summary>
    void FlattenWater()
    {
        foreach (var body in _layers.WaterBodies.Where(b => b.Count > 0 && b[0].Count >= 3))
        {
            var shore = body[0].Select(p => Height(Flat(p))).OrderBy(y => y).ToList(); float level = shore[shore.Count / 4];
            var ring = body.Select(r => r.Select(Flat).ToArray()).ToList();
            int i0 = Index(ring[0].Min(p => p.X)), i1 = Index(ring[0].Max(p => p.X)) + 1, j0 = Index(ring[0].Min(p => p.Y)), j1 = Index(ring[0].Max(p => p.Y)) + 1;
            for (int j = j0; j <= Math.Min(N - 1, j1); j++)
                for (int i = i0; i <= Math.Min(N - 1, i1); i++)
                {
                    var p = new Vec2(Half - i * Cell, j * Cell - Half);
                    if (Geometry.Contains(body[0], p) && !body.Skip(1).Any(island => Geometry.Contains(island, p))) _ground[j * N + i] = level;
                }
        }
        static int Index(float v) => Math.Clamp((int)((v + Half) / Cell), 0, N - 1);
    }

    // ---- what is in focus -------------------------------------------------------------------------------------------

    /// <summary>Coverage of flat shapes over the plot, <paramref name="size"/> pixels a side.</summary>
    static byte[] Cover(int size, Action<SKCanvas, SKPaint> draw)
    {
        using var bm = new SKBitmap(new SKImageInfo(size, size, SKColorType.Alpha8, SKAlphaType.Premul));
        using (var c = new SKCanvas(bm))
        {
            c.Clear(); float k = size / (2 * Half);
            // World to picture: east is −X in the game.
            c.SetMatrix(new SKMatrix(-k, 0, size / 2f, 0, k, size / 2f, 0, 0, 1));
            using var p = new SKPaint { IsAntialias = true, Color = SKColors.White, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
            draw(c, p);
        }
        var m = new byte[size * size]; var px = bm.GetPixelSpan();
        for (int y = 0; y < size; y++) px.Slice(y * bm.RowBytes, size).CopyTo(m.AsSpan(y * size));
        return m;
    }

    static void Areas(SKCanvas c, SKPaint p, IEnumerable<IReadOnlyList<Vec2>> rings, SKPathFillType fill = SKPathFillType.Winding)
    {
        using var b = new SKPathBuilder { FillType = fill };
        foreach (var r in rings.Where(r => r.Count >= 3)) b.AddPoly(r.Select(v => new SKPoint((float)v.X, (float)v.Z)).ToArray(), close: true);
        using var path = b.Detach(); p.Style = SKPaintStyle.Fill; c.DrawPath(path, p);
    }

    static void Lines(SKCanvas c, SKPaint p, IEnumerable<Ribbon> ribbons, double least = 0)
    {
        p.Style = SKPaintStyle.Stroke;
        foreach (var r in ribbons.Where(r => r.Points.Count >= 2))
        {
            using var b = new SKPathBuilder(); b.AddPoly(r.Points.Select(v => new SKPoint((float)v.X, (float)v.Z)).ToArray(), close: false);
            using var path = b.Detach(); p.StrokeWidth = (float)Math.Max(least, r.Width); c.DrawPath(path, p);
        }
        p.Style = SKPaintStyle.Fill;
    }

    static void Dabs(SKCanvas c, SKPaint p, IEnumerable<Disc> discs) { foreach (var d in discs) c.DrawCircle((float)d.Centre.X, (float)d.Centre.Z, (float)d.Radius, p); }

    bool Played(IEnumerable<Vec2> ring) => _holes.Count == 0 || ring.Any(p => _layers.DistanceToPlay(p) <= PlayReach);

    /// <summary>
    /// How far (m) each spot lies past the edge of the golf: the played grass, greens and sand with the gaps between the holes
    /// closed, grown by a margin. Below 0 is in focus.
    /// </summary>
    float[] Zone()
    {
        const int pad = 125; const double close = 176, margin = 38; int size = N - 1, w = size + 2 * pad;
        var cover = Cover(size, (c, p) =>
        {
            Areas(c, p, _layers.Grass.Concat(_layers.Greens).Concat(_layers.MergedBunkers()).Where(Played));
            Lines(c, p, _holes.Select(h => new Ribbon(h.Route, 16)));
        });
        var golf = new bool[w * w];
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) golf[(y + pad) * w + x + pad] = cover[y * size + x] > 60;
        if (!golf.Any(g => g)) for (int y = 0; y < w; y++) for (int x = 0; x < w; x++) golf[y * w + x] = Math.Pow(x - w / 2, 2) + Math.Pow(y - w / 2, 2) < 200 * 200;
        // Close the gaps: grow, then shrink by as much. Ground shut in by golf counts as golf.
        double cells = close / Cell;
        var near = DistanceTo(golf, w); var grown = Array.ConvertAll(near, d => d <= cells);
        var back = DistanceTo(Array.ConvertAll(grown, g => !g), w); var closed = Array.ConvertAll(back, d => d > cells);
        for (int i = 0; i < closed.Length; i++) closed[i] |= golf[i];
        FillHoles(closed, w);
        var outside = DistanceTo(closed, w); var inside = DistanceTo(Array.ConvertAll(closed, g => !g), w);
        var d = new float[w * w];
        for (int i = 0; i < d.Length; i++) d[i] = (float)((outside[i] - inside[i]) * Cell - margin);
        d = HurdzanStyleRenderer.Blur(d, w, w, 7);
        var zone = new float[N * N];
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) zone[y * N + x] = d[(y + pad) * w + x + pad];
        return zone;
    }

    static void FillHoles(bool[] m, int w)
    {
        var open = new bool[m.Length]; var todo = new Stack<int>();
        void Visit(int q) { if (!m[q] && !open[q]) { open[q] = true; todo.Push(q); } }
        for (int i = 0; i < w; i++) { Visit(i); Visit((w - 1) * w + i); Visit(i * w); Visit(i * w + w - 1); }
        while (todo.Count > 0)
        {
            int q = todo.Pop(), x = q % w, y = q / w;
            if (x > 0) Visit(q - 1); if (x < w - 1) Visit(q + 1); if (y > 0) Visit(q - w); if (y < w - 1) Visit(q + w);
        }
        for (int i = 0; i < m.Length; i++) m[i] = !open[i];
    }

    /// <summary>Straight-line distance, in cells, from every cell to the nearest set one (Felzenszwalb and Huttenlocher's transform).</summary>
    static float[] DistanceTo(bool[] set, int w)
    {
        const float far = 1e9f; var f = Array.ConvertAll(set, s => s ? 0f : far);
        void Pass(int start, int step)
        {
            var g = new float[w]; var v = new int[w]; var z = new float[w + 1];
            for (int i = 0; i < w; i++) g[i] = f[start + i * step];
            int k = 0; z[0] = float.NegativeInfinity; z[1] = float.PositiveInfinity;
            for (int q = 1; q < w; q++)
            {
                float s;
                while ((s = (float)((g[q] + (double)q * q - g[v[k]] - (double)v[k] * v[k]) / (2.0 * q - 2 * v[k]))) <= z[k]) k--;
                v[++k] = q; z[k] = s; z[k + 1] = float.PositiveInfinity;
            }
            k = 0;
            for (int q = 0; q < w; q++) { while (z[k + 1] < q) k++; f[start + q * step] = (float)(q - v[k]) * (q - v[k]) + g[v[k]]; }
        }
        Parallel.For(0, w, x => Pass(x, w));
        Parallel.For(0, w, y => Pass(y * w, 1));
        return Array.ConvertAll(f, MathF.Sqrt);
    }

    /// <summary>The outer corners of what is in focus, which the picture is fitted to.</summary>
    Vector2[] Hull()
    {
        var pts = new List<Vector2>();
        for (int j = 0; j < N; j++)
        {
            int a = -1, b = -1;
            for (int i = 0; i < N; i++) if (_zone[j * N + i] < 0) { if (a < 0) a = i; b = i; }
            if (a >= 0) { pts.Add(new(a * Cell - Half, j * Cell - Half)); if (b > a) pts.Add(new(b * Cell - Half, j * Cell - Half)); }
        }
        pts = [.. pts.OrderBy(p => p.X).ThenBy(p => p.Y)];
        if (pts.Count < 3) return [new(-300, -300), new(300, -300), new(300, 300), new(-300, 300)];
        static float Turn(Vector2 o, Vector2 a, Vector2 b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        List<Vector2> Side(IEnumerable<Vector2> order)
        {
            var s = new List<Vector2>();
            foreach (var p in order) { while (s.Count >= 2 && Turn(s[^2], s[^1], p) <= 0) s.RemoveAt(s.Count - 1); s.Add(p); }
            s.RemoveAt(s.Count - 1); return s;
        }
        return [.. Side(pts), .. Side(Enumerable.Reverse(pts))];
    }

    /// <summary>True when most of the sea near the golf is on the viewer's side of it, seen from <paramref name="stand"/>.</summary>
    bool SeaInFront(double stand)
    {
        var middle = new Vector2(_hull.Average(p => p.X), _hull.Average(p => p.Y)); var toward = new Vector2((float)Math.Sin(stand), (float)Math.Cos(stand)); double sum = 0;
        for (int j = 0; j < N; j += 4)
            for (int i = 0; i < N; i += 4)
                if (_ground[j * N + i] <= _sea && _zone[j * N + i] < 250) sum += Vector2.Dot(new Vector2(i * Cell - Half, j * Cell - Half) - middle, toward);
        return sum >= 0;
    }

    // ---- the view -------------------------------------------------------------------------------------------------

    /// <summary>A perspective view: where a spot falls in the picture (−1 to 1 across and up) and how far in front it is.</summary>
    internal sealed class Camera
    {
        public required Vector3 At { get; init; }
        public required Vector3 Right { get; init; }
        public required Vector3 Up { get; init; }
        public required Vector3 Ahead { get; init; }
        public required float Tall { get; init; }
        public required float Wide { get; init; }

        public Vector3 See(Vector3 p) { var d = p - At; float w = Vector3.Dot(d, Ahead); return new(Vector3.Dot(d, Right) / (w * Wide), Vector3.Dot(d, Up) / (w * Tall), w); }
        /// <summary>The way out from the eye through a spot in the picture, as long as one metre ahead.</summary>
        public Vector3 Out(float x, float y) => Ahead + Right * (x * Wide) + Up * (y * Tall);

        static Camera Stand(double a, double far, Vector3 on, float aspect)
        {
            double e = Elevation * Math.PI / 180; float s = (float)Math.Sin(a), c = (float)Math.Cos(a), ce = (float)Math.Cos(e), se = (float)Math.Sin(e), t = (float)Math.Tan(FieldOfView * Math.PI / 360);
            return new() { At = on + new Vector3(s * ce, se, c * ce) * (float)far, Ahead = -new Vector3(s * ce, se, c * ce), Right = new(c, 0, -s), Up = new(-s * se, ce, -c * se), Tall = t, Wide = t * aspect };
        }

        /// <summary>As close as the whole <paramref name="hull"/> allows from that side.</summary>
        public static Camera Fit(double stand, Vector2[] hull, Func<Vector2, float> height, float aspect)
        {
            float x0 = hull.Min(p => p.X), x1 = hull.Max(p => p.X), z0 = hull.Min(p => p.Y), z1 = hull.Max(p => p.Y);
            var on = new Vector3((x0 + x1) / 2, height(new((x0 + x1) / 2, (z0 + z1) / 2)), (z0 + z1) / 2); double far = Math.Max(300, new Vector2(x1 - x0, z1 - z0).Length() * 1.7);
            var spots = hull.Select(p => new Vector3(p.X, height(p), p.Y)).ToArray();
            for (int i = 0; i < 24; i++)
            {
                var c = Stand(stand, far, on, aspect); var seen = spots.Select(c.See).ToList();
                float l = seen.Min(p => p.X), r = seen.Max(p => p.X), b = seen.Min(p => p.Y), t = seen.Max(p => p.Y);
                float sx = (l + r) / 2 * c.Wide * (float)far, sy = (b + t) / 2 * c.Tall * (float)far / (float)Math.Sin(Elevation * Math.PI / 180);
                on += c.Right * sx - new Vector3((float)Math.Sin(stand), 0, (float)Math.Cos(stand)) * sy;
                far *= Math.Max((r - l) / 2 / 0.95, (t - b) / 2 / 0.93);
            }
            return Stand(stand, far, on, aspect);
        }
    }

    /// <summary>Where a spot on the ground shows, in page units.</summary>
    public SKPoint Map(Vec2 spot) { var p = Flat(spot); return Place(new(p.X, Height(p), p.Y)); }

    SKPoint Place(Vector3 p) { var s = _camera.See(p); return new((s.X + 1) / 2 * PageW, (1 - s.Y) / 2 * PictureH); }
}
