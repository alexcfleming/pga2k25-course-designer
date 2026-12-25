using System.Globalization;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// The Hurdzan Style scorecard map, inspired by Michael Hurdzan's routing plan for Erin Hills: the whole course as a painted
/// landscape seen from about 35° above the horizon (<see cref="ObliqueView"/>). Lit turf inside a dark halo on gold native
/// ground, cream sand, thin red lines of play, white numbers beside the tees and a red script title; the land has no border
/// and dissolves into mist. The scorecard is one quiet strip under it. 17 × 11 in landscape; page units are 1/100 in.
/// The art is a raster (at up to 200 dpi); lines, numbers and type are vector. Every sheet prints
/// <see cref="StyleCredit"/>; none of the plan's artwork, lettering or marks is used. Seeded from the course's name, so a
/// course paints the same way every time.
/// </summary>
public sealed class HurdzanStyleRenderer : IDisposable
{
    public const float PageW = 1700, PageH = 1100;
    public const string StyleCredit = "Inspired by Michael Hurdzan's Erin Hills routing plan";
    /// <summary>The art's most pixels per page unit: 2 is 200 dpi. Type and lines follow the print's own resolution.</summary>
    public const float MaxArtScale = 2;
    /// <summary>Sine of the view's elevation: about 35° above the horizon.</summary>
    public const double Foreshortening = 0.57;

    /// <summary>Heights are drawn this many times true, so the rolls in the ground read.</summary>
    const double Relief = 1.5;
    /// <summary>Gap (m) up to which bunker pieces join, unless the course's Bunker merge is smaller: this style shows ragged sand edges.</summary>
    const double BunkerMergeMetres = 4;
    /// <summary>Golf within this many metres of a line of play is drawn; practice golf within <see cref="PracticeReach"/> of the first tee or last green too.</summary>
    const double PlayReach = 60, PracticeReach = 160;
    /// <summary>The plot runs ±1000 m; past it the ground carries on at its edge height.</summary>
    const double PlotEdge = 990;
    const double MinSeaSquareMetres = 2000;
    /// <summary>Ground modelled past the golf, and the part of it that holds shapes and planting (m).</summary>
    const double GroundPad = 420, MaskPad = 170;
    const double MaskCell = 0.5, GroundCell = 2;
    /// <summary>A planted bush's radius at scale 1 (as on <see cref="Scenery"/>), and the least space between two drawn trees (m).</summary>
    const double BushRadiusMetres = 1.4, TreeSpacingMetres = 5;
    /// <summary>Plants drawn for one scatter group at most.</summary>
    const int MaxScatter = 400;

    static readonly SKRect GolfBox = new(150, 190, 1550, 790);
    static readonly SKColor LineRed = SKColor.Parse("#98382C"), TitleRed = SKColor.Parse("#A83C39"), CardInk = SKColor.Parse("#3A3F33"), CreditInk = SKColor.Parse("#55594B");

    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly ScorecardMapOptions _o;
    readonly List<HoleLayout> _holes;
    readonly List<List<Vec2>> _fairways, _greens, _sand;
    readonly List<Vec2> _golf;
    readonly Heightfield _field;
    readonly Vec2 _min, _max;
    readonly float[] _heights;      // the replayed ground, held at the plot's edge height past the plot
    readonly double _seaLevel, _base;
    readonly int _seed;
    readonly SKTypeface _script, _bold, _text;
    SKImage? _art;
    float _artScale;

    public SKSize Page { get; } = new(PageW, PageH);
    public ObliqueView View { get; }
    /// <summary>The sea's outlines in the world (fill even-odd); empty inland.</summary>
    public IReadOnlyList<List<Vec2>> Sea { get; }
    /// <summary>Where each hole number is printed, in page units; set when the art is painted.</summary>
    public IReadOnlyList<(int Hole, SKRect Box)> NumberBoxes { get; private set; } = [];
    /// <summary>Placed trees and bushes on the map. A bush is never drawn as a tree.</summary>
    public int TreeCount { get; }
    public int BushCount { get; }

    readonly List<Vec2> _trees = [];
    readonly List<(Vec2 At, double Scale, int Tone)> _bushes = [];
    readonly List<(Vec2 At, double Radius, float Density)> _fescue = [];

    public HurdzanStyleRenderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options;
        _seed = StableSeed(course.Name ?? "");
        _holes = layers.Holes.Where(h => h.Route.Count >= 2).OrderBy(h => h.Hole.Number).ToList();

        _fairways = layers.Fairways.Where(OnTheCourse).ToList();
        _greens = layers.Greens.Where(OnTheCourse).ToList();
        _sand = layers.MergedBunkers(options.MergeBunkers ? Math.Min(BunkerMergeMetres, options.BunkerMergeMetres) : 1).Where(OnTheCourse).ToList();
        _golf = _holes.SelectMany(h => h.Route.Concat(h.Hole.Tees)).Concat(_fairways.SelectMany(f => f)).Concat(_greens.SelectMany(g => g)).ToList();
        if (_golf.Count == 0) _golf.AddRange(layers.Grass.SelectMany(g => g));
        if (_golf.Count == 0) _golf.AddRange([new Vec2(-500, -300), new Vec2(500, 300)]);

        _min = new Vec2(_golf.Min(p => p.X) - GroundPad, _golf.Min(p => p.Z) - GroundPad);
        _max = new Vec2(_golf.Max(p => p.X) + GroundPad, _golf.Max(p => p.Z) + GroundPad);
        _field = TerrainReplay.Build(course, _min, _max, new TerrainModelOptions { CellMetres = GroundCell, LargeBrushHardness = 0.3 });
        int w = _field.Width, h = _field.Height;
        _heights = new float[w * h];
        Parallel.For(0, h, iz =>
        {
            for (int ix = 0; ix < w; ix++)
            {
                var c = _field.CellCentre(ix, iz);
                _heights[iz * w + ix] = (float)_field.Sample(new Vec2(Math.Clamp(c.X, -PlotEdge, PlotEdge), Math.Clamp(c.Z, -PlotEdge, PlotEdge)));
            }
        });
        _seaLevel = TerrainReplay.DetectSeaLevel(course) + 0.05;
        Sea = SeaRings();

        var along = (_holes.Count > 0 ? _holes.SelectMany(x => x.Route) : _golf).Select(Height).OrderBy(z => z).ToList();
        _base = along[along.Count / 2];
        View = options.AutoRotate
            ? ObliqueView.Fit(_golf, Lifted, GolfBox, Foreshortening, Foreshortening)
            : ObliqueView.Place(_golf, Lifted, GolfBox, 0, Foreshortening);
        CollectPlanting();
        TreeCount = _trees.Count; BushCount = _bushes.Count;

        _script = Font("sketches", "Caveat[wght].ttf", 600, "Segoe Script");
        _bold = Font("lora", "Lora[wght].ttf", 700, "Georgia");
        _text = Font("lora", "Lora[wght].ttf", 500, "Georgia");
    }

    public void Dispose() { _art?.Dispose(); _script.Dispose(); _bold.Dispose(); _text.Dispose(); }

    static SKTypeface Font(string family, string file, float weight, string fallback)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", family, file);
        return ScorecardMapRenderer.Weight(File.Exists(path) ? SKTypeface.FromFile(path) : null, weight) ?? SKTypeface.FromFamilyName(fallback, SKFontStyle.Normal);
    }

    /// <summary>A seed from the course's name (string.GetHashCode changes per run).</summary>
    internal static int StableSeed(string s) { unchecked { int h = 17; foreach (char c in s) h = h * 31 + c; return h & 0xffffff; } }

    bool OnTheCourse(List<Vec2> ring)
    {
        if (ring.Count < 3) return false;
        if (_holes.Count == 0) return true;
        var first = _holes[0].BackTee; var last = _holes[^1].Route[^1];
        return ring.Any(p => _layers.DistanceToPlay(p) <= PlayReach || Vec2.Distance(p, first) <= PracticeReach || Vec2.Distance(p, last) <= PracticeReach);
    }

    // ---- the ground -----------------------------------------------------------------------------------------------

    double Height(Vec2 p) => Bilinear(_heights, p.X, p.Z);
    /// <summary>What the view lifts a point by: its height over the course's middle height, exaggerated. The sea lies flat.</summary>
    double Lifted(Vec2 p) => (Math.Max(Height(p), _seaLevel) - _base) * Relief;

    float Bilinear(float[] m, double x, double z)
    {
        int w = _field.Width, h = _field.Height; var o = _field.CellCentre(0, 0);
        double cell = _field.CellCentre(1, 0).X - o.X;
        double fx = Math.Clamp((x - o.X) / cell, 0, w - 1.001), fz = Math.Clamp((z - o.Z) / cell, 0, h - 1.001);
        int i = (int)fx, j = (int)fz, q = j * w + i; float a = (float)(fx - i), b = (float)(fz - j);
        return (m[q] * (1 - a) + m[q + 1] * a) * (1 - b) + (m[q + w] * (1 - a) + m[q + w + 1] * a) * b;
    }

    List<List<Vec2>> SeaRings()
    {
        if (!_heights.Any(z => z <= _seaLevel)) return [];
        // The rim is raised, so sea that runs off the ground still closes into a ring.
        int w = _field.Width, h = _field.Height;
        var z = Array.ConvertAll(_heights, v => (double)v);
        for (int x = 0; x < w; x++) z[x] = z[(h - 1) * w + x] = _seaLevel + 1;
        for (int y = 0; y < h; y++) z[y * w] = z[y * w + w - 1] = _seaLevel + 1;
        var all = new bool[z.Length]; Array.Fill(all, true);
        return MarchingSquares.Trace(_field, z, all, _seaLevel).Where(r => r.Count >= 4 && Geometry.Area(r) >= MinSeaSquareMetres).ToList();
    }

    // ---- planting -------------------------------------------------------------------------------------------------

    /// <summary>Bush colours: 0 plain, 1 gorse, 2 autumn or bare, 3 broad-leaved.</summary>
    static int Tone(string asset) =>
        asset.Contains("Gorse") ? 1 : asset.Contains("Autumn") || asset.Contains("Bare") ? 2 : asset.Contains("Elder") || asset.Contains("Tropical") ? 3 : 0;

    /// <summary>
    /// Everything planted in reach of the golf. Scatter groups and planted areas store no positions, so their plants are
    /// spread at random (seeded) inside the circle or outline; their grasses become one soft patch.
    /// </summary>
    void CollectPlanting()
    {
        var rnd = new Random(_seed + 9);
        bool InReach(Vec2 p) => p.X > _min.X + GroundPad - MaskPad && p.X < _max.X - GroundPad + MaskPad && p.Z > _min.Z + GroundPad - MaskPad && p.Z < _max.Z - GroundPad + MaskPad;
        void Add(PlantKind kind, string asset, Vec2 at, double scale)
        {
            if (!InReach(at)) return;
            if (kind == PlantKind.Tree) _trees.Add(at);
            else if (kind == PlantKind.Bush) _bushes.Add((at, scale, Tone(asset)));
        }
        foreach (var o in _course.PlacedObjects)
        {
            if (PlantSpecies.Of(o.AssetPath) is not { } species) continue;
            if (species.Kind == PlantKind.Grass) { if (InReach(o.Position)) _fescue.Add((o.Position, 1.6 * o.Scale, 0.6f)); }
            else Add(species.Kind, o.AssetPath, o.Position, o.Scale);
        }
        foreach (var g in _course.PlacedClusters)
        {
            if (PlantSpecies.Of(g.AssetPath) is not { } species) continue;
            if (species.Kind == PlantKind.Grass) { _fescue.Add((g.Centre, g.Radius, 0.85f)); continue; }
            for (int i = 0; i < Math.Min(g.Count, MaxScatter); i++)
            {
                double a = rnd.NextDouble() * Math.PI * 2, d = Math.Sqrt(rnd.NextDouble()) * g.Radius;
                Add(species.Kind, g.AssetPath, new Vec2(g.Centre.X + Math.Cos(a) * d, g.Centre.Z + Math.Sin(a) * d), 0.75 + rnd.NextDouble() * 0.5);
            }
        }
        foreach (var area in _course.PlacedAreas)
        {
            if (PlantSpecies.Of(area.AssetPath) is not { } species || area.Outline.Count < 3 || species.Kind == PlantKind.Grass) continue;
            using var b = new SKPathBuilder();
            b.AddPoly(area.Outline.Select(p => new SKPoint((float)p.X, (float)p.Z)).ToArray(), close: true);
            using var path = b.Detach(); var box = path.Bounds;
            int want = Math.Min(area.EstimatedCount, (int)(area.AreaSquareMetres / (TreeSpacingMetres * TreeSpacingMetres)) + 1);
            for (int i = 0, tries = 0; i < want && tries < want * 4; tries++)
            {
                float x = box.Left + (float)rnd.NextDouble() * box.Width, z = box.Top + (float)rnd.NextDouble() * box.Height;
                if (!path.Contains(x, z)) continue;
                Add(species.Kind, area.AssetPath, new Vec2(x, z), 1); i++;
            }
        }
    }

    /// <summary>Trees thinned to one per <see cref="TreeSpacingMetres"/>, so a dense wood stays a wood and not a solid blot.</summary>
    static List<Vec2> Thin(IEnumerable<Vec2> plants)
    {
        const double gap = TreeSpacingMetres;
        var kept = new List<Vec2>(); var grid = new Dictionary<(int, int), List<Vec2>>();
        foreach (var p in plants)
        {
            var (i, j) = ((int)Math.Floor(p.X / gap), (int)Math.Floor(p.Z / gap)); bool near = false;
            for (int a = -1; a <= 1 && !near; a++)
                for (int b = -1; b <= 1 && !near; b++)
                    near = grid.TryGetValue((i + a, j + b), out var there) && there.Any(q => Vec2.Distance(q, p) < gap);
            if (near) continue;
            if (!grid.TryGetValue((i, j), out var mine)) grid[(i, j)] = mine = [];
            mine.Add(p); kept.Add(p);
        }
        return kept;
    }

    // ---- fields: noise, blur, masks ------------------------------------------------------------------------------

    /// <summary>Smooth value noise in 0–1 with separate spacings across and down (px), so grass can streak upright.</summary>
    internal static float[] Noise(int w, int h, float sx, float sy, int octaves, int seed)
    {
        var r = new float[w * h]; float amp = 1, total = 0; var rng = new Random(seed);
        for (int o = 0; o < octaves; o++, sx /= 2, sy /= 2, amp *= 0.5f)
        {
            float ax = Math.Max(1.2f, sx), ay = Math.Max(1.2f, sy), a = amp;
            int gw = (int)(w / ax) + 3, gh = (int)(h / ay) + 3; total += amp;
            var g = new float[gw * gh]; for (int i = 0; i < g.Length; i++) g[i] = rng.NextSingle();
            Parallel.For(0, h, y =>
            {
                float fy = y / ay; int y0 = (int)fy; float ty = fy - y0; ty = ty * ty * (3 - 2 * ty);
                for (int x = 0; x < w; x++)
                {
                    float fx = x / ax; int x0 = (int)fx; float tx = fx - x0; tx = tx * tx * (3 - 2 * tx); int q = y0 * gw + x0;
                    float t = g[q] + (g[q + 1] - g[q]) * tx, b = g[q + gw] + (g[q + gw + 1] - g[q + gw]) * tx;
                    r[y * w + x] += (t + (b - t) * ty) * a;
                }
            });
        }
        for (int i = 0; i < r.Length; i++) r[i] /= total;
        return r;
    }

    /// <summary>Three box passes, close to a Gaussian of <paramref name="sigma"/> px. Always returns a new array.</summary>
    internal static float[] Blur(float[] source, int w, int h, float sigma)
    {
        var a = (float[])source.Clone();
        if (sigma < 0.4f) return a;
        int r = Math.Max(1, (int)Math.Round(Math.Sqrt(sigma * sigma * 4 + 1) / 2 - 0.5)); var b = new float[a.Length]; float n = 2 * r + 1;
        for (int pass = 0; pass < 3; pass++)
        {
            Parallel.For(0, h, y =>
            {
                double t = 0; int o = y * w;
                for (int x = -r; x <= r; x++) t += a[o + Math.Clamp(x, 0, w - 1)];
                for (int x = 0; x < w; x++) { b[o + x] = (float)(t / n); t += a[o + Math.Min(w - 1, x + r + 1)] - a[o + Math.Max(0, x - r)]; }
            });
            Parallel.For(0, w, x =>
            {
                double t = 0;
                for (int y = -r; y <= r; y++) t += b[Math.Clamp(y, 0, h - 1) * w + x];
                for (int y = 0; y < h; y++) { a[y * w + x] = (float)(t / n); t += b[Math.Min(h - 1, y + r + 1) * w + x] - b[Math.Max(0, y - r) * w + x]; }
            });
        }
        return a;
    }

    static float Step(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }

    static float[] Raster(int w, int h, float blur, Action<SKCanvas, SKPaint> draw)
    {
        using var bm = new SKBitmap(new SKImageInfo(w, h, SKColorType.Alpha8, SKAlphaType.Premul));
        using (var c = new SKCanvas(bm)) { c.Clear(); using var p = new SKPaint { IsAntialias = true, Color = SKColors.White }; draw(c, p); }
        var f = new float[w * h]; var px = bm.GetPixelSpan(); int row = bm.RowBytes;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) f[y * w + x] = px[y * row + x] / 255f;
        return Blur(f, w, h, blur);
    }

    /// <summary>A coverage mask over the golf in the world, flat, sampled through the view. Bytes: a big course has large masks.</summary>
    sealed class WorldMask
    {
        readonly byte[] _m; readonly int _w, _h; readonly Vec2 _o;
        public WorldMask(Vec2 min, Vec2 max, double blurMetres, Action<SKCanvas, SKPaint, Func<Vec2, SKPoint>> draw)
        {
            _o = min; _w = Math.Max(2, (int)((max.X - min.X) / MaskCell)); _h = Math.Max(2, (int)((max.Z - min.Z) / MaskCell));
            var f = Raster(_w, _h, (float)(blurMetres / MaskCell), (c, p) => draw(c, p, v => new((float)((v.X - min.X) / MaskCell), (float)((v.Z - min.Z) / MaskCell))));
            _m = Array.ConvertAll(f, v => (byte)Math.Clamp(v * 255 + 0.5f, 0, 255));
        }
        public float At(double x, double z)
        {
            float fx = (float)((x - _o.X) / MaskCell) - 0.5f, fz = (float)((z - _o.Z) / MaskCell) - 0.5f;
            if (fx < 0 || fz < 0) return 0;
            int i = (int)fx, j = (int)fz; if (i >= _w - 1 || j >= _h - 1) return 0;
            fx -= i; fz -= j; int q = j * _w + i;
            float a = _m[q] + (_m[q + 1] - _m[q]) * fx, b = _m[q + _w] + (_m[q + _w + 1] - _m[q + _w]) * fx;
            return (a + (b - a) * fz) / 255f;
        }
        public float At(Vec2 p) => At(p.X, p.Z);
    }

    WorldMask Mask(double blurMetres, Action<SKCanvas, SKPaint, Func<Vec2, SKPoint>> draw)
    {
        double d = GroundPad - MaskPad;
        return new WorldMask(new Vec2(_min.X + d, _min.Z + d), new Vec2(_max.X - d, _max.Z - d), blurMetres, draw);
    }

    /// <summary>Overlapping outlines are filled one by one: in one path, two drawn opposite ways would cancel out.</summary>
    static void Fill(SKCanvas c, SKPaint p, Func<Vec2, SKPoint> map, IEnumerable<IReadOnlyList<Vec2>> rings)
    {
        foreach (var r in rings.Where(r => r.Count >= 3))
        {
            using var b = new SKPathBuilder(); b.AddPoly(r.Select(map).ToArray(), close: true);
            using var path = b.Detach(); c.DrawPath(path, p);
        }
    }

    static void FillEvenOdd(SKCanvas c, SKPaint p, Func<Vec2, SKPoint> map, IEnumerable<IReadOnlyList<Vec2>> rings)
    {
        using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
        foreach (var r in rings.Where(r => r.Count >= 3)) b.AddPoly(r.Select(map).ToArray(), close: true);
        using var path = b.Detach(); c.DrawPath(path, p);
    }

    /// <summary>A pad at each tee set; spots within 9 m share one. The back tee's is marked.</summary>
    List<(Vec2 At, Vec2 Along, bool Back)> TeePads()
    {
        var pads = new List<(Vec2, Vec2, bool)>();
        foreach (var h in _holes)
        {
            var used = new List<Vec2>();
            foreach (var t in h.Hole.Tees.Prepend(h.BackTee))
            {
                if (used.Any(q => Vec2.Distance(q, t) < 9)) continue;
                pads.Add((t, (h.Route[1] - t).Normalized(), used.Count == 0)); used.Add(t);
            }
        }
        return pads;
    }

    static void Pad(SKCanvas c, SKPaint p, SKPoint at, Vec2 along, double grow)
    {
        float l = (float)((6.5 + grow) / MaskCell), w = (float)((4.2 + grow) / MaskCell);
        c.Save(); c.Translate(at); c.RotateRadians(MathF.Atan2((float)along.Z, (float)along.X));
        c.DrawRoundRect(-l, -w, 2 * l, 2 * w, w * 0.7f, w * 0.7f, p); c.Restore();
    }

    // ---- the painting --------------------------------------------------------------------------------------------

    /// <summary>A float RGB canvas: each layer is laid over what is there by a strength from 0 to 1.</summary>
    sealed class Paint(int n)
    {
        public readonly float[] R = new float[n], G = new float[n], B = new float[n];
        public void Mix(int i, Tint c, float a) { R[i] += (c.R - R[i]) * a; G[i] += (c.G - G[i]) * a; B[i] += (c.B - B[i]) * a; }
        public void Scale(int i, float k) { R[i] *= k; G[i] *= k; B[i] *= k; }
        public float Light(int i) => R[i] * 0.3f + G[i] * 0.59f + B[i] * 0.11f;
        public void To(SKBitmap bmp)
        {
            var px = new byte[R.Length * 4];
            static byte Byte(float v) => (byte)Math.Clamp(v * 255 + 0.5f, 0, 255);
            Parallel.For(0, R.Length, i => { px[i * 4] = Byte(R[i]); px[i * 4 + 1] = Byte(G[i]); px[i * 4 + 2] = Byte(B[i]); px[i * 4 + 3] = 255; });
            System.Runtime.InteropServices.Marshal.Copy(px, 0, bmp.GetPixels(), px.Length);
        }
        public void From(SKBitmap bmp)
        {
            var px = new byte[R.Length * 4];
            System.Runtime.InteropServices.Marshal.Copy(bmp.GetPixels(), px, 0, px.Length);
            Parallel.For(0, R.Length, i => { R[i] = px[i * 4] / 255f; G[i] = px[i * 4 + 1] / 255f; B[i] = px[i * 4 + 2] / 255f; });
        }
    }

    readonly record struct Tint(float R, float G, float B)
    {
        public static Tint Of(string hex) { var c = SKColor.Parse(hex); return new(c.Red / 255f, c.Green / 255f, c.Blue / 255f); }
        public Tint To(Tint o, float a) => new(R + (o.R - R) * a, G + (o.G - G) * a, B + (o.B - B) * a);
    }

    static readonly Tint Paper = Tint.Of("#DAD8C9"),
        Gold = Tint.Of("#B09A4C"), GoldLit = Tint.Of("#C9B25C"), Brown = Tint.Of("#7A6238"), Russet = Tint.Of("#8C5E36"), Olive = Tint.Of("#6E7340"), Hollow = Tint.Of("#3B4430"), Fescue = Tint.Of("#CCB573"),
        Turf = Tint.Of("#A9A951"), TurfLit = Tint.Of("#C0BE66"), TurfRoll = Tint.Of("#4F6136"), Green = Tint.Of("#837A3C"), GreenLit = Tint.Of("#9A8E4A"), Rim = Tint.Of("#DAD88E"), BackTeeRim = Tint.Of("#CC8557"),
        Halo = Tint.Of("#22402F"), HaloDeep = Tint.Of("#152A28"), Shade = Tint.Of("#18282A"),
        Cream = Tint.Of("#F6EDD6"), CreamShade = Tint.Of("#CDB98F"),
        Pond = Tint.Of("#5F7468"), PondLit = Tint.Of("#B4BFB2"), SeaPale = Tint.Of("#93A39A"), SeaDeep = Tint.Of("#74897F"), Foam = Tint.Of("#D9DCCB");

    /// <summary>The painted page without its words, built once per scale (never above <see cref="MaxArtScale"/>).</summary>
    public SKImage Art(float scale)
    {
        scale = Math.Min(scale, MaxArtScale);
        if (_art is not null && _artScale == scale) return _art;
        _art?.Dispose(); _artScale = scale;
        return _art = PaintArt(scale);
    }

    SKImage PaintArt(float K)
    {
        int W = (int)Math.Round(PageW * K), H = (int)Math.Round(PageH * K), N = W * H;
        double S = View.PointsPerMetre, F = Foreshortening, lift = Math.Sqrt(1 - F * F), turn = View.RotationDegrees * Math.PI / 180;
        var right = new Vec2(-Math.Cos(turn), -Math.Sin(turn)); var away = new Vec2(Math.Sin(turn), -Math.Cos(turn));
        var origin = View.Map(new Vec2(0, 0), 0);
        int Off(int x, int y, float dx, float dy) => Math.Clamp(y + (int)(dy * K), 0, H - 1) * W + Math.Clamp(x + (int)(dx * K), 0, W - 1);

        // The ground each pixel sees, walked from near to far up every column: a nearer ridge hides what lies behind it.
        var wx = new float[N]; var wz = new float[N];
        Parallel.For(0, W, x =>
        {
            double u = ((x + 0.5) / K - origin.X) / S, step = 0.5 / (S * K * F);
            int top = H; Vec2 last = default;
            for (double v = (origin.Y - PageH) / (S * F) - 120, far = origin.Y / (S * F) + 220; v < far && top > 0; v += step)
            {
                last = right * u + away * v;
                int y = (int)Math.Floor((origin.Y - S * (v * F + Lifted(last) * lift)) * K);
                if (y >= top) continue;
                for (int q = Math.Max(0, y); q < top; q++) { wx[q * W + x] = (float)last.X; wz[q * W + x] = (float)last.Z; }
                top = Math.Max(0, y);
            }
            for (int q = 0; q < top; q++) { wx[q * W + x] = (float)last.X; wz[q * W + x] = (float)last.Z; }
        });
        bool Visible(Vec2 p)
        {
            var s = View.Map(p); int x = (int)(s.X * K), y = (int)(s.Y * K);
            return x >= 0 && y >= 0 && x < W && y < H && Vec2.Distance(new Vec2(wx[y * W + x], wz[y * W + x]), p) < 12;
        }

        // Shapes in the world.
        var pads = TeePads();
        var fairwayW = Mask(0.8, (c, p, m) => Fill(c, p, m, _fairways));
        var greenW = Mask(0.6, (c, p, m) => Fill(c, p, m, _greens));
        var sandW = Mask(1.1, (c, p, m) => { foreach (var r in _sand) Fill(c, p, m, [r]); });
        var teeW = Mask(0.5, (c, p, m) => { foreach (var t in pads) Pad(c, p, m(t.At), t.Along, 0); });
        var backW = Mask(0.5, (c, p, m) => { foreach (var t in pads.Where(t => t.Back)) Pad(c, p, m(t.At), t.Along, 0.9); });
        var fescueW = Mask(1.8, (c, p, m) => { foreach (var f in _fescue) { p.Color = SKColors.White.WithAlpha((byte)(f.Density * 255)); c.DrawCircle(m(f.At), (float)(f.Radius / MaskCell), p); } });
        var waterW = Mask(0.6, (c, p, m) =>
        {
            foreach (var body in _layers.WaterBodies) FillEvenOdd(c, p, m, body);
            Fill(c, p, m, _layers.WaterAreas.Concat(_layers.WaterWalls));
            p.Style = SKPaintStyle.Stroke; p.StrokeCap = SKStrokeCap.Round; p.StrokeJoin = SKStrokeJoin.Round;
            foreach (var r in _layers.WaterRibbons.Where(r => r.Points.Count >= 2))
            {
                p.StrokeWidth = (float)(Math.Max(1.5, r.Width) / MaskCell);
                using var b = new SKPathBuilder(); b.AddPoly(r.Points.Select(m).ToArray(), close: false);
                using var path = b.Detach(); c.DrawPath(path, p);
            }
        });

        // The same shapes as the page sees them. The sand's edge breaks into fingers.
        float[] See(WorldMask m, float lo, float hi)
        {
            var r = new float[N];
            Parallel.For(0, N, i => r[i] = Step(lo, hi, m.At(wx[i], wz[i])));
            return r;
        }
        var wobble = Noise(W, H, 9 * K, 7 * K, 3, _seed + 1); var wobble2 = Noise(W, H, 9 * K, 7 * K, 3, _seed + 2);
        var fairway = See(fairwayW, 0.38f, 0.62f); var green = See(greenW, 0.38f, 0.62f); var tee = See(teeW, 0.35f, 0.65f); var back = See(backW, 0.35f, 0.65f); var water = See(waterW, 0.4f, 0.6f);
        var sand = new float[N]; var fescue = new float[N];
        {
            var finger = Noise(W, H, 5 * K, 3.2f * K, 2, _seed + 3);
            Parallel.For(0, N, i =>
            {
                float dx = wobble[i] - 0.5f, dz = wobble2[i] - 0.5f, s = sandW.At(wx[i] + dx * 7, wz[i] + dz * 7), t = 0.5f + (finger[i] - 0.5f) * 1.1f;
                sand[i] = Step(t - 0.1f, t + 0.1f, s) * Step(0.12f, 0.3f, s) * (1 - green[i]) * (1 - tee[i]);
                fescue[i] = fescueW.At(wx[i] + dx * 5, wz[i] + dz * 5);
                back[i] *= 1 - tee[i];
            });
        }
        var turf = new float[N]; Parallel.For(0, N, i => turf[i] = Math.Max(fairway[i], Math.Max(green[i], tee[i])));

        // Light from the upper left of the page. The small slopes shape the ground, the wide ones make the rolls.
        // A side too steep for either to matter is broken into gullies and spurs, with a ragged crest, not left as one flat dark face.
        var shade = new float[N]; var dip = new float[N];
        var gully = Noise(W, H, 13 * K, 26 * K, 3, _seed + 12); var ragged = Noise(W, H, 12 * K, 9 * K, 3, _seed + 13); var ragged2 = Noise(W, H, 12 * K, 9 * K, 3, _seed + 14);
        {
            int gw = _field.Width, gh = _field.Height; var land = Array.ConvertAll(_heights, z => (float)Math.Max(z, _seaLevel));
            var fine = Blur(land, gw, gh, (float)(4 / GroundCell)); var broad = Blur(land, gw, gh, (float)(9 / GroundCell)); var wide = Blur(land, gw, gh, (float)(26 / GroundCell));
            var sun = (right * -0.8 + away * 0.6).Normalized();
            Parallel.For(0, N, i =>
            {
                double x = wx[i], z = wz[i];
                double s1 = (Bilinear(fine, x + sun.X * 4, z + sun.Z * 4) - Bilinear(fine, x - sun.X * 4, z - sun.Z * 4)) / 8;
                double s2 = (Bilinear(broad, x + sun.X * 9, z + sun.Z * 9) - Bilinear(broad, x - sun.X * 9, z - sun.Z * 9)) / 18;
                double s = -(s1 * 2.4 + s2 * 5);
                if (Math.Abs(s2) * 5 > 1)
                {
                    double steep = Math.Min(1, (Math.Abs(s2) * 5 - 1) / 1.2), wx2 = x + (ragged[i] - 0.5) * 34 * steep, wz2 = z + (ragged2[i] - 0.5) * 34 * steep;
                    double turned = -5 * (Bilinear(broad, wx2 + sun.X * 9, wz2 + sun.Z * 9) - Bilinear(broad, wx2 - sun.X * 9, wz2 - sun.Z * 9)) / 18;
                    s = Math.Clamp(s, -1, 1) * (1 - steep) + steep * (Math.Clamp(turned, -1, 1) * 0.62 + (gully[i] - 0.5) * 2.1);
                }
                shade[i] = (float)Math.Clamp(s, -1, 1);
                dip[i] = (Bilinear(broad, x, z) - Bilinear(wide, x, z)) / 1.6f;
            });
        }

        // The sea, from the same outlines on every scale: flat ground a hair above the sea level stays land.
        var sea = new float[N];
        if (Sea.Count > 0)
            sea = Raster(W, H, 0, (c, p) =>
            {
                c.Scale(K); double flat = (_seaLevel - _base) * Relief;
                FillEvenOdd(c, p, v => View.Map(v, flat), Sea);
            });
        // A cliff in front of the sea hides it.
        Parallel.For(0, N, i => { if (sea[i] > 0 && Bilinear(_heights, wx[i], wz[i]) > _seaLevel + 0.6) sea[i] = 0; });

        // Planting that stands clear of the golf and the water.
        bool Clear(Vec2 p) => fairwayW.At(p) < 0.2f && greenW.At(p) < 0.1f && teeW.At(p) < 0.1f && sandW.At(p) < 0.35f && waterW.At(p) < 0.2f && Height(p) > _seaLevel + 0.05 && Visible(p);
        float crown = (float)Math.Max(4.8, 6.2 * S);
        bool HidesAGreen(SKPoint at)
        {
            for (float up = 0; up <= 1; up += 0.25f)
            {
                int x = (int)(at.X * K), y = (int)((at.Y - up * crown * 1.9f) * K);
                if (x < 0 || y < 0 || x >= W || y >= H) return true;
                if (green[y * W + x] > 0.2f || tee[y * W + x] > 0.2f) return true;
            }
            return false;
        }
        var trees = Thin(_trees.Where(Clear)).Select(p => View.Map(p)).Where(p => !HidesAGreen(p)).OrderBy(p => p.Y).ThenBy(p => p.X).ToList();
        var bushes = _bushes.Where(b => Clear(b.At)).Select(b => (At: View.Map(b.At), R: (float)Math.Max(0.9, BushRadiusMetres * b.Scale * S), b.Tone)).OrderBy(b => b.At.Y).ThenBy(b => b.At.X).ToList();
        var woodShade = Raster(W, H, 1.6f * K, (c, p) => { c.Scale(K); foreach (var t in trees) c.DrawOval(t.X + crown * 0.9f, t.Y - crown * 0.1f, crown * 1.75f, crown * 0.85f, p); });
        var bushShade = Raster(W, H, 0.5f * K, (c, p) => { c.Scale(K); foreach (var b in bushes) c.DrawOval(b.At.X + b.R * 0.8f, b.At.Y + b.R * 0.05f, b.R * 1.5f, b.R * 0.75f, p); });

        var art = new Paint(N);
        var grain = Noise(W, H, 1.2f * K, 1.2f * K, 1, _seed + 9);
        var russet = Noise(W, H, 60 * K, 24 * K, 4, _seed + 8);
        PaintGround();
        using var bmp = new SKBitmap(new SKImageInfo(W, H, SKColorType.Rgba8888, SKAlphaType.Opaque));
        art.To(bmp);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Scale(K);
            DrawBushes(canvas, bushes);
            DrawTrees(canvas, trees, crown, p => russet[Math.Clamp((int)(p.Y * K), 0, H - 1) * W + Math.Clamp((int)(p.X * K), 0, W - 1)] > 0.5f);
            DrawBuildings(canvas, Visible);
        }
        art.From(bmp);
        PaintMist();
        PlaceNumbers();
        art.To(bmp);
        return SKImage.FromBitmap(bmp);

        void PaintGround()
        {
            var streak = Noise(W, H, 1.1f * K, 5.5f * K, 2, _seed + 6); var patch = Noise(W, H, 95 * K, 38 * K, 4, _seed + 7); var mottle = Noise(W, H, 14 * K, 7 * K, 3, _seed + 10);
            var golf = new float[N]; Parallel.For(0, N, i => golf[i] = Math.Max(turf[i], Math.Max(sand[i], water[i])));
            var halo = Blur(golf, W, H, 6.5f * K); var haloClose = Blur(golf, W, H, 2.4f * K);
            var sandShade = Blur(sand, W, H, 1.3f * K); var turfEdge = Blur(turf, W, H, 0.9f * K); var greenEdge = Blur(green, W, H, 1.3f * K); var turfDeep = Blur(turf, W, H, 4 * K);
            var shore = new float[N]; Parallel.For(0, N, i => shore[i] = 1 - sea[i]); if (Sea.Count > 0) shore = Blur(shore, W, H, 1.6f * K);
            Parallel.For(0, H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x; float lit = Math.Max(0, shade[i]), dark = Math.Max(0, -shade[i]), low = Math.Clamp(-dip[i], 0, 1), st = streak[i] - 0.5f, t = turf[i], s = sand[i];

                    // Native grass: gold with brown, russet and olive patches, in upright strokes.
                    var c = Gold.To(Brown, Step(0.42f, 0.68f, patch[i]) * 0.75f).To(Russet, Step(0.55f, 0.75f, russet[i]) * 0.5f).To(Olive, Step(0.55f, 0.72f, 1 - russet[i]) * 0.55f)
                        .To(GoldLit, lit * 0.75f).To(Hollow, Math.Min(0.85f, dark * 0.85f + low * 0.35f));
                    art.Mix(i, c, 1); art.Scale(i, 1 + st * 0.55f + (mottle[i] - 0.5f) * 0.35f);

                    // The dark halo that lifts the golf off the gold.
                    art.Mix(i, Halo, Math.Min(0.93f, Math.Min(1, halo[Off(x, y, -2.5f, -1)] * 2) * (0.82f + (mottle[i] - 0.5f) * 0.5f)));
                    art.Mix(i, HaloDeep, Math.Min(0.8f, haloClose[Off(x, y, -2, -1.2f)] * 0.9f));

                    float dry = 1 - sea[i];
                    if (dry > 0)
                    {
                        float f = fescue[i] * (1 - t) * (1 - s) * dry;
                        if (f > 0) { art.Mix(i, Fescue, Math.Clamp(f * (0.42f + st * 0.75f) * (1 - dark * 0.55f), 0, 1)); art.Mix(i, Brown, f * Math.Max(0, -st) * 0.55f); }
                        art.Mix(i, Shade, bushShade[i] * 0.72f * (1 - t * 0.6f) * dry);
                    }
                    if (sea[i] > 0)
                    {
                        float ripple = 1 + st * 0.12f; var w = SeaPale.To(SeaDeep, Step(0.35f, 0.7f, patch[i]));
                        w = new Tint(w.R * ripple, w.G * ripple, w.B * ripple).To(Foam, Math.Clamp(Step(0.12f, 0.5f, shore[i]) * (0.6f + st), 0, 1));
                        art.Mix(i, w, sea[i]);
                    }
                    art.Mix(i, Shade, woodShade[i] * 0.93f * (1 - t * 0.75f) * (1 - s * 0.6f));

                    if (t > 0)
                    {
                        // Slanted mowing, dark bands where the ground dips, a pale rim.
                        float mow = MathF.Sin((x / K * 0.55f + y / K) * MathF.Tau / 4.6f) * 0.5f + 0.5f, inner = Step(0.55f, 1, turfDeep[i]), g = green[i];
                        var q = Turf.To(TurfLit, lit * 0.6f + mow * 0.2f * inner).To(TurfRoll, Math.Clamp(dark * 1.35f + low * 0.95f, 0, 1) * 0.85f).To(TurfRoll, (1 - mow) * 0.16f * inner);
                        if (g > 0) q = q.To(Green, g * 0.95f).To(GreenLit, g * lit * 0.6f).To(TurfRoll, g * dark * 0.45f);
                        q = q.To(Rim, t * Step(0.02f, 0.42f, 1 - turfEdge[i]) * 0.75f).To(Rim, g * Step(0.02f, 0.42f, 1 - greenEdge[i]));
                        float k = 1 + (mottle[i] - 0.5f) * 0.16f + st * 0.1f;
                        art.Mix(i, new Tint(q.R * k, q.G * k, q.B * k), t);
                    }
                    if (back[i] > 0) art.Mix(i, BackTeeRim, back[i] * 0.9f);
                    if (water[i] > 0) { float w = water[i] * (1 - t); art.Mix(i, Pond, w); art.Mix(i, PondLit, w * Step(0.6f, 0.75f, wobble[i]) * 0.7f); }

                    art.Mix(i, HaloDeep, Math.Min(0.9f, Math.Max(0, sandShade[Off(x, y, -2.2f, -1.6f)] - s) * 1.3f));
                    if (s > 0)
                    {
                        art.Mix(i, Cream, s);
                        art.Mix(i, CreamShade, s * Step(0.05f, 0.7f, 1 - sand[Off(x, y, -1.3f, -1.5f)]) * 0.85f);
                        art.Mix(i, CreamShade, s * Step(0.5f, 0.75f, mottle[i]) * 0.5f);
                    }
                }
            });
        }

        // Land, planting and sea dissolve alike with distance from the golf: the colour drains first, then the shapes go.
        void PaintMist()
        {
            const int Q = 4; int w = W / Q + 1, h = H / Q + 1; float across = Q / K, down = across * 1.5f, both = MathF.Sqrt(across * across + down * down);
            var d = new float[w * h]; Array.Fill(d, 1e6f);
            // The mist keeps off everything played: outlines, whole lines of play and the inside of wide fairways. Sand stays clear too, but doesn't push the mist back.
            void Golf(Vec2 p) { var s = View.Map(p); int x = (int)(s.X * K / Q), y = (int)(s.Y * K / Q); if (x >= 0 && y >= 0 && x < w && y < h) d[y * w + x] = 0; }
            foreach (var p in _golf) Golf(p);
            foreach (var r in _holes.Select(o => o.Route))
                for (int k = 1; k < r.Count; k++)
                    for (double l = Vec2.Distance(r[k - 1], r[k]), m = 0; m < l; m += 5) Golf(r[k - 1] + (r[k] - r[k - 1]) * (m / l));
            for (int y = 0; y < H; y += Q) for (int x = 0; x < W; x += Q) { int i = y * W + x, q = y / Q * w + x / Q; if (turf[i] > 0.5f) d[q] = 0; else if (sand[i] > 0.5f) d[q] = Math.Min(d[q], 45); }
            void Near(int x, int y, int dx, int dy, float c) { int a = x + dx, b = y + dy; if (a >= 0 && b >= 0 && a < w && b < h) d[y * w + x] = Math.Min(d[y * w + x], d[b * w + a] + c); }
            for (int pass = 0; pass < 2; pass++)
            {
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { Near(x, y, -1, 0, across); Near(x, y, 0, -1, down); Near(x, y, -1, -1, both); Near(x, y, 1, -1, both); }
                for (int y = h - 1; y >= 0; y--) for (int x = w - 1; x >= 0; x--) { Near(x, y, 1, 0, across); Near(x, y, 0, 1, down); Near(x, y, 1, 1, both); Near(x, y, -1, 1, both); }
            }
            d = Blur(d, w, h, 34 * K / Q);
            var cloud = Noise(W, H, 170 * K, 80 * K, 4, _seed + 5);
            Parallel.For(0, H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    float fx = Math.Clamp((x + 0.5f) / Q - 0.5f, 0, w - 1.01f), fy = Math.Clamp((y + 0.5f) / Q - 0.5f, 0, h - 1.01f); int a = (int)fx, b = (int)fy, q = b * w + a; fx -= a; fy -= b;
                    float far = (d[q] * (1 - fx) + d[q + 1] * fx) * (1 - fy) + (d[q + w] * (1 - fx) + d[q + w + 1] * fx) * fy + (cloud[i] - 0.5f) * 110;
                    float l = art.Light(i) * 0.45f;
                    art.Mix(i, new Tint(l + 0.45f, l + 0.435f, l + 0.375f), Step(50, 135, far) * 0.85f);
                    art.Mix(i, Paper, Step(66, 185, far));
                    art.Scale(i, (1 + (grain[i] - 0.5f) * 0.05f) * (1 + Step(0, 900, MathF.Abs(x / K - PageW / 2)) * 0.015f));
                }
            });
        }

        // Each number takes the quietest spot round its back tee: clear of greens, sand and the other numbers.
        void PlaceNumbers()
        {
            using var font = new SKFont(_bold, NumberSize); var boxes = new List<(int, SKRect)>();
            foreach (var hole in _holes)
            {
                font.MeasureText(hole.Hole.Number.ToString(CultureInfo.InvariantCulture), out var m);
                var at = View.Map(hole.BackTee); float best = float.MaxValue; SKRect box = default;
                for (float r = 16; r <= 64; r += 4)
                    for (int deg = 0; deg < 360; deg += 15)
                    {
                        float a = deg * MathF.PI / 180;
                        var b = SKRect.Create(at.X + r * MathF.Cos(a) - m.Width / 2, at.Y + r * MathF.Sin(a) - m.Height / 2, m.Width, m.Height);
                        float cost = r * 0.045f; int n = 0; float sum = 0;
                        for (float y = b.Top; y <= b.Bottom; y += 2)
                            for (float x = b.Left; x <= b.Right; x += 2, n++)
                            {
                                int px = (int)(x * K), py = (int)(y * K);
                                if (px < 0 || py < 0 || px >= W || py >= H) { sum += 50; continue; }
                                int i = py * W + px;
                                sum += green[i] * 160 + sand[i] * 160 + tee[i] * 40 + fairway[i] * 9 + Math.Max(0, art.Light(i) - 0.42f) * 12;
                            }
                        cost += sum / Math.Max(1, n);
                        if (boxes.Any(o => o.Item2.IntersectsWith(SKRect.Inflate(b, 4, 4)))) cost += 200;
                        if (cost < best) { best = cost; box = b; }
                    }
                boxes.Add((hole.Hole.Number, box));
            }
            NumberBoxes = boxes;
        }
    }

    static readonly SKColor[][] BushColours =
    [
        [SKColor.Parse("#3C4A30"), SKColor.Parse("#6E7443"), SKColor.Parse("#9A9A58")],
        [SKColor.Parse("#39492D"), SKColor.Parse("#7A7E3C"), SKColor.Parse("#BFA945")],
        [SKColor.Parse("#4A3E2A"), SKColor.Parse("#85663A"), SKColor.Parse("#B08A4C")],
        [SKColor.Parse("#2F4230"), SKColor.Parse("#5B6C40"), SKColor.Parse("#87925A")],
    ];

    /// <summary>Bushes at their own size: low mounds lit from the upper left, with no trunk.</summary>
    void DrawBushes(SKCanvas c, List<(SKPoint At, float R, int Tone)> bushes)
    {
        var rnd = new Random(_seed + 41); using var p = new SKPaint { IsAntialias = true };
        foreach (var (at, r, tone) in bushes)
        {
            var t = BushColours[tone]; float y = at.Y - r * 0.35f;
            p.Color = t[0]; c.DrawOval(at.X, y, r, r * 0.72f, p); c.DrawOval(at.X + r * 0.5f, y + r * 0.15f, r * 0.65f, r * 0.5f, p);
            p.Color = t[1]; c.DrawOval(at.X - r * 0.2f, y - r * 0.15f, r * 0.7f, r * 0.46f, p);
            p.Color = t[2].WithAlpha(210);
            for (int k = 0; k < 4; k++) c.DrawOval(at.X - r * 0.3f + (rnd.NextSingle() - 0.5f) * r * 0.9f, y - r * 0.28f + (rnd.NextSingle() - 0.5f) * r * 0.4f, r * 0.22f, r * 0.15f, p);
        }
    }

    static readonly SKColor[] CrownDark = [SKColor.Parse("#22342A"), SKColor.Parse("#2E4030"), SKColor.Parse("#1A2A28")];
    static readonly SKColor CrownGold = SKColor.Parse("#C6B862"), CrownLit = SKColor.Parse("#AEAA58"), CrownMid = SKColor.Parse("#8A8947"), CrownLow = SKColor.Parse("#5C6738"), CrownShade = SKColor.Parse("#34472F"), Trunk = SKColor.Parse("#C9BE94");

    /// <summary>Trees back to front: a dark crown stippled with light on its upper left, and a pale trunk on some along the front edge of a wood.</summary>
    void DrawTrees(SKCanvas c, List<SKPoint> trees, float crown, Func<SKPoint, bool> warm)
    {
        var rnd = new Random(_seed + 40); using var p = new SKPaint { IsAntialias = true };
        using var trunk = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, Color = Trunk.WithAlpha(210) };
        (int X, int Y) Cell(SKPoint at) => ((int)(at.X / (crown * 1.2f)), (int)(at.Y / (crown * 1.2f)));
        var taken = trees.Select(Cell).ToHashSet();
        foreach (var at in trees)
        {
            float s = crown * (0.7f + MathF.Pow(rnd.NextSingle(), 1.6f) * 0.85f), tall = s * 1.5f; var top = new SKPoint(at.X, at.Y - tall); var (cx, cy) = Cell(at);
            bool front = !taken.Contains((cx - 1, cy + 1)) && !taken.Contains((cx, cy + 1)) && !taken.Contains((cx + 1, cy + 1));
            p.Color = CrownDark[rnd.Next(3)].WithAlpha(235);
            for (int k = 0; k < 7; k++)
            {
                float a = rnd.NextSingle() * MathF.Tau, d = rnd.NextSingle() * 0.75f * s;
                c.DrawOval(top.X + MathF.Cos(a) * d + s * 0.25f, top.Y + MathF.Sin(a) * d * 0.7f + s * 0.3f, s * 0.55f, s * 0.42f, p);
            }
            if (front && rnd.NextSingle() < 0.38f)
            {
                trunk.StrokeWidth = s * 0.13f; c.DrawLine(at.X, at.Y + s * 0.3f, at.X, top.Y + s * 0.3f, trunk);
                trunk.StrokeWidth = s * 0.09f; c.DrawLine(at.X, at.Y - tall * 0.35f, at.X + s * 0.4f, top.Y + s * 0.2f, trunk); c.DrawLine(at.X, at.Y - tall * 0.3f, at.X - s * 0.38f, top.Y + s * 0.25f, trunk);
            }
            bool gold = warm(at);
            for (int k = 0; k < 34; k++)
            {
                float a = rnd.NextSingle() * MathF.Tau, d = MathF.Sqrt(rnd.NextSingle()) * 0.95f, x = MathF.Cos(a) * d, y = MathF.Sin(a) * d, lit = 0.55f - x * 0.38f - y * 0.5f + (rnd.NextSingle() - 0.5f) * 0.45f;
                p.Color = (lit > 0.72f ? gold ? CrownGold : CrownLit : lit > 0.5f ? CrownMid : lit > 0.3f ? CrownLow : CrownShade).WithAlpha((byte)(120 + rnd.Next(100)));
                float e = s * (0.07f + rnd.NextSingle() * 0.11f);
                c.DrawOval(top.X - s * 0.12f + x * s, top.Y + y * s * 0.62f, e * 1.4f, e, p);
            }
        }
    }

    /// <summary>Length, depth and wall height (m) by kind of building. The file holds no sizes, so these are stand-ins; null draws nothing.</summary>
        static (double Length, double Depth, double Wall)? SizeOf(string asset) =>
        !asset.Contains("/Buildings/") ? null
        : asset.Contains("/Clubhouses/") ? (40, 22, 7)
        : asset.Contains("/Washrooms/") ? (9, 6, 3.5)
        : asset.Contains("/Shelters/") ? (7, 7, 3.5)
        : asset.Contains("RangeShelter") ? (26, 7, 4)
        : asset.Contains("MaintenanceBuildings") && !asset.Contains("DirtPiles") ? (26, 14, 5)
        : null;

    /// <summary>Small pale buildings with walls, a ridged roof and a soft shadow.</summary>
    void DrawBuildings(SKCanvas canvas, Func<Vec2, bool> visible)
    {
        using var fill = new SKPaint { IsAntialias = true };
        using var soft = new SKPaint { IsAntialias = true, Color = new SKColor(16, 28, 28, 190), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 1.5f) };
        foreach (var o in _course.PlacedObjects.Where(o => SizeOf(o.AssetPath) is not null && _layers.DistanceToPlay(o.Position) < PracticeReach && visible(o.Position)).OrderBy(o => View.Map(o.Position).Y))
        {
            var (length, depth, wall) = SizeOf(o.AssetPath)!.Value; double yaw = o.Yaw * Math.PI / 180, ground = Lifted(o.Position);
            var along = new Vec2(Math.Cos(yaw), -Math.Sin(yaw)); var across = new Vec2(Math.Sin(yaw), Math.Cos(yaw));
            SKPoint At(double u, double v, double up) => View.Map(o.Position + along * (u * length * o.Scale / 2) + across * (v * depth * o.Scale / 2), ground + up * o.Scale * Relief);
            void Face(SKPaint paint, params SKPoint[] pts) { using var b = new SKPathBuilder(); b.AddPoly(pts, close: true); using var path = b.Detach(); canvas.DrawPath(path, paint); }
            (double U, double V)[] corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)];
            Face(soft, corners.Select(k => At(k.U, k.V, 0)).Select(q => new SKPoint(q.X + 5, q.Y + 1)).ToArray());
            var mid = At(0, 0, 0);
            for (int k = 0; k < 4; k++)
            {
                var (u1, v1) = corners[k]; var (u2, v2) = corners[(k + 1) % 4]; var a = At(u1, v1, 0); var b = At(u2, v2, 0);
                if ((a.Y + b.Y) / 2 <= mid.Y) continue;   // a wall facing away
                fill.Color = SKColor.Parse((a.X + b.X) / 2 < mid.X ? "#CDBFA0" : "#6E6250");
                Face(fill, a, b, At(u2, v2, wall), At(u1, v1, wall));
            }
            fill.Color = SKColor.Parse("#E6DFCB"); Face(fill, At(-1, -1, wall), At(1, -1, wall), At(0.8, 0, wall * 1.55), At(-0.8, 0, wall * 1.55));
            fill.Color = SKColor.Parse("#B9AE94"); Face(fill, At(-1, 1, wall), At(1, 1, wall), At(0.8, 0, wall * 1.55), At(-0.8, 0, wall * 1.55));
        }
    }

    // ---- the page ------------------------------------------------------------------------------------------------

    const float NumberSize = 23;

    /// <summary>Draws the page in page units: the art at <paramref name="pxPerUnit"/> (as a JPEG for a PDF), then lines, numbers and type as vectors.</summary>
    public void Draw(SKCanvas canvas, float pxPerUnit, bool jpegArt = false)
    {
        var art = Art(pxPerUnit); var page = new SKRect(0, 0, PageW, PageH); var smooth = new SKSamplingOptions(SKCubicResampler.Mitchell);
        using var plain = new SKPaint();
        if (jpegArt)
        {
            // A lossless raster would make the PDF tens of MB.
            using var data = art.Encode(SKEncodedImageFormat.Jpeg, 92); using var jpeg = SKImage.FromEncodedData(data);
            canvas.DrawImage(jpeg, page, smooth, plain);
        }
        else canvas.DrawImage(art, page, smooth, plain);
        DrawLines(canvas);
        DrawNumbers(canvas);
        DrawTitle(canvas);
        DrawCard(canvas);
        DrawCredits(canvas);
    }

    /// <summary>Thin red lines of play with a dot at the tee and the green and a pair of ticks at each turn.</summary>
    void DrawLines(SKCanvas canvas)
    {
        using var line = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.25f, StrokeJoin = SKStrokeJoin.Round, Color = LineRed.WithAlpha(205) };
        using var dot = new SKPaint { IsAntialias = true, Color = LineRed };
        foreach (var h in _holes)
        {
            using (var b = new SKPathBuilder()) { View.AddPolyline(b, h.Route, false); using var path = b.Detach(); canvas.DrawPath(path, line); }
            for (int k = 1; k < h.Route.Count - 1; k++)
            {
                var a = View.Map(h.Route[k - 1]); var at = View.Map(h.Route[k]); var c = View.Map(h.Route[k + 1]); float l = SKPoint.Distance(a, c);
                if (l < 1) continue;
                float tx = (c.X - a.X) / l, ty = (c.Y - a.Y) / l;
                foreach (float f in new[] { -1.8f, 1.8f }) canvas.DrawLine(at.X + tx * f - ty * 4.5f, at.Y + ty * f + tx * 4.5f, at.X + tx * f + ty * 4.5f, at.Y + ty * f - tx * 4.5f, line);
            }
            canvas.DrawCircle(View.Map(h.Route[^1]), 1.7f, dot); canvas.DrawCircle(View.Map(h.BackTee), 1.7f, dot);
        }
    }

    void DrawNumbers(SKCanvas canvas)
    {
        using var font = new SKFont(_bold, NumberSize); using var ink = new SKPaint { IsAntialias = true };
        using var soft = new SKPaint { IsAntialias = true, Color = new SKColor(12, 22, 20, 210), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 1.6f) };
        foreach (var (hole, box) in NumberBoxes)
        {
            string t = hole.ToString(CultureInfo.InvariantCulture); font.MeasureText(t, out var m); float x = box.Left - m.Left, y = box.Top - m.Top;
            canvas.DrawText(t, x + 1, y + 1, SKTextAlign.Left, font, soft); canvas.DrawText(t, x + 1, y + 1, SKTextAlign.Left, font, soft);
            ink.Color = new SKColor(20, 26, 24); canvas.DrawText(t, x + 1.3f, y + 1.3f, SKTextAlign.Left, font, ink);
            ink.Color = SKColors.White; canvas.DrawText(t, x, y, SKTextAlign.Left, font, ink);
        }
    }

    void DrawTitle(SKCanvas canvas)
    {
        string name = string.IsNullOrWhiteSpace(_o.Title) ? (_course.Name ?? "").Trim() : _o.Title.Trim(); if (name.Length == 0) return;
        using var font = new SKFont(_script, 122); using var ink = new SKPaint { IsAntialias = true, Color = TitleRed };
        while (font.MeasureText(name) > 400 && font.Size > 20) font.Size *= 0.96f;
        canvas.Save(); canvas.Translate(72, 1012); canvas.RotateDegrees(-3); canvas.DrawText(name, 0, 0, SKTextAlign.Left, font, ink); canvas.Restore();
    }

    /// <summary>The scorecard strip's columns: the holes from the back tees, with Out, In and Total summed from them. Empty without holes.</summary>
    public IReadOnlyList<(string Hole, int Yards, int Par, bool Total)> CardColumns()
    {
        var holes = _course.Holes.OrderBy(h => h.Number).ToList(); var cols = new List<(string, int, int, bool)>();
        static int Yards(Hole h) => (int)Math.Round(h.TeeSetLength(h.Tees.Count - 1) / 0.9144);
        void Add(IEnumerable<Hole> hs) => cols.AddRange(hs.Select(h => (h.Number.ToString(CultureInfo.InvariantCulture), Yards(h), h.Par, false)));
        void Sum(string label, IEnumerable<Hole> hs) { var l = hs.ToList(); cols.Add((label, l.Sum(Yards), l.Sum(h => h.Par), true)); }
        if (holes.Count == 0) return cols;
        if (holes.Count > 9) { Add(holes.Take(9)); Sum("Out", holes.Take(9)); Add(holes.Skip(9)); Sum("In", holes.Skip(9)); }
        else Add(holes);
        Sum("Total", holes);
        return cols;
    }

    void DrawCard(SKCanvas canvas)
    {
        var cols = CardColumns(); if (cols.Count == 0) return;
        const float left = 545, right = 1345, label = 50; float width = label + cols.Sum(c => c.Total ? 49 : 33.5f), k = Math.Min(1, (right - left) / width);
        using var bold = new SKFont(_bold, 13.5f); using var text = new SKFont(_text, 13.5f); using var ink = new SKPaint { IsAntialias = true, Color = CardInk, StrokeWidth = 0.7f };
        // A short course's strip sits in the middle of the space.
        canvas.Save(); canvas.Translate(left + (right - left - width * k) / 2, 984); canvas.Scale(k);
        float x = 0;
        void Column(string hole, string yards, string par, float w, SKFont font)
        {
            canvas.DrawText(hole, x + w / 2, 0, SKTextAlign.Center, bold, ink); canvas.DrawText(yards, x + w / 2, 26, SKTextAlign.Center, font, ink); canvas.DrawText(par, x + w / 2, 48, SKTextAlign.Center, font, ink);
            x += w;
        }
        Column("Hole", "Yards", "Par", label, bold);
        foreach (var c in cols) Column(c.Hole, c.Yards.ToString("N0", CultureInfo.InvariantCulture), c.Par.ToString(CultureInfo.InvariantCulture), c.Total ? 49 : 33.5f, c.Total ? bold : text);
        canvas.DrawLine(3, 7, width - 4, 7, ink); canvas.Restore();
    }

    void DrawCredits(SKCanvas canvas)
    {
        var lines = new List<string> { StyleCredit };
        if (!string.IsNullOrWhiteSpace(_o.Credit)) lines.Add("Designed by " + _o.Credit.Trim());
        lines.Add(Attribution.Text);
        using var ink = new SKPaint { IsAntialias = true, Color = CreditInk }; float y = 1018 - 15 * (lines.Count - 1);
        foreach (var t in lines)
        {
            using var font = new SKFont(_text, 9.6f);
            while (font.MeasureText(t) > 290 && font.Size > 4) font.Size *= 0.96f;
            canvas.DrawText(t, 1655, y, SKTextAlign.Right, font, ink); y += 15;
        }
    }
}
