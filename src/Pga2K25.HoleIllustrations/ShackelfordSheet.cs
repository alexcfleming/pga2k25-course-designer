using System.Globalization;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.HoleIllustrations;

/// <summary>A key point of a hole (A to D): where it is, and what it asks of the player.</summary>
/// <param name="At">Yards right of and along the line from the back tee to the green.</param>
/// <param name="FromTee">Yards from the back tee.</param>
/// <param name="Leaves">Yards on to the middle of the green.</param>
/// <param name="Width">Yards of fairway across the page there, to the game's edge; null off the fairway.</param>
/// <param name="Feet">Height over the middle of the green.</param>
/// <param name="LayUp">Where the next shot lays up, when the green is out of reach.</param>
public sealed record KeyPoint(string Letter, Vec2 At, double FromTee, double Leaves, double? Width, double Feet, Vec2? LayUp = null);

/// <summary>One Shackelford sheet while it is being drawn. Shapes are kept in yards (see <see cref="ShackelfordLayout"/>), the pen in page units.</summary>
sealed class ShackelfordSheet : IDisposable
{
    const double Yd = HoleAnalysis.Yard, Ft = HoleAnalysis.Foot;
    const float R = PlateLayout.RasterScale;

    /// <summary>Cells of the distance rasters per yard, and yards per cell of the height grid.</summary>
    const int Fine = 2; const double Coarse = 2;

    /// <summary>A bunker over this many square yards is open sand: lightly stippled.</summary>
    const double WasteSqYards = 1500;

    static readonly SKColor Paper = ShackelfordPlateRenderer.Paper, Ink = ShackelfordPlateRenderer.Ink, Grey = ShackelfordPlateRenderer.Grey;

    readonly HoleAnalysis _a;
    readonly IReadOnlyList<KeyMark> _marks;
    readonly ShackelfordFonts _fonts;
    readonly Random _rng;
    readonly SKBitmap _art;
    readonly SKCanvas _c;
    readonly SKColor _hi;
    readonly List<SKRect> _taken = [];

    readonly List<List<Vec2>> _fairways, _bunkers, _rocks, _woods, _waste;
    readonly List<Vec2> _green, _route;
    readonly List<Vec2> _pins;
    readonly Vec2 _middle, _approach;
    readonly float _s;                 // page units per yard

    // Rasters over the ground shown, Fine cells to the yard: yards to the nearest turf, to the nearest sand, rock or water, and yards in from the fairway's edge.
    readonly double _u0, _v0; readonly int _w, _h;
    readonly float[] _toTurf, _toHazard, _inFairway;

    // Feet over the back tee, on a Coarse-yard grid.
    readonly Heightfield _ground;
    readonly double[] _slope;

    public ShackelfordLayout Layout { get; }
    public IReadOnlyList<KeyPoint> Points { get; }

    public ShackelfordSheet(HoleAnalysis a, WasteShapes waste, IReadOnlyList<KeyMark> marks, ShackelfordFonts fonts, int seedOffset = 0)
    {
        _a = a; _marks = marks; _fonts = fonts; _rng = new Random(a.Hole.Number * 31 + 7 + seedOffset * 1009); _hi = ShackelfordPlateRenderer.Highlight(a.Hole.Par);
        double Off(Vec2 p) => ToLine(p, a.Route) / Yd;
        bool Near(List<Vec2> ring, double yards) => ring.Count >= 3 && ring.Any(p => Off(p) < yards);
        bool Own(List<Vec2> ring) => !a.Foreign.Contains(ring);
        var fairways = a.Fairways.Where(f => Own(f) && Near(f, 75)).ToList();
        var bunkers = a.Bunkers.Where(b => Own(b) && Near(b, 60)).ToList();
        var green = a.Green3D?.Outline.ToList() ?? a.GreenOutline ?? Enumerable.Range(0, 48).Select(i => a.Green + new Vec2(Math.Cos(i * Math.PI / 24), Math.Sin(i * Math.PI / 24)) * 13).ToList();
        Layout = new ShackelfordLayout(a, fairways.Concat(bunkers).SelectMany(r => r).Concat(green).Concat(a.Route).Concat(a.TeeSets.Select(t => t.Tee)).ToList(), green);
        _s = Layout.Square / 10;
        List<Vec2> Y(IReadOnlyList<Vec2> ring) => ring.Select(Layout.Yards).ToList();
        _fairways = fairways.Select(Y).ToList(); _bunkers = bunkers.Select(Y).ToList(); _green = Y(green); _route = Y(a.Route);
        _rocks = a.Outcrops.Where(r => Near(r, 62)).Select(Y).ToList(); _woods = a.Woods.Where(r => Near(r, 70)).Select(Y).ToList();
        _waste = waste.Areas.Where(r => Near(r, 60)).Select(Y).ToList();
        _pins = Y(a.Hole.Pins);
        _middle = Centre(_green);

        // The way in: from the back tee on a par 3, else from the last bend well short of the green.
        var from = _route[0];
        if (a.Hole.Par > 3) from = _route.Take(_route.Count - 1).LastOrDefault(p => Vec2.Distance(p, _route[^1]) >= 40, _route[0]);
        _approach = (_middle - from).Normalized();

        var topLeft = Layout.YardsAt(Layout.Grid.Left, Layout.PlanAbove ? Layout.Tee.Y - (float)(Layout.End + ShackelfordLayout.PastEnd - 4) * _s : Layout.Grid.Top);
        var bottomRight = Layout.YardsAt(Layout.PlanAbove ? Layout.Grid.Right : Layout.Plan.Left, Layout.Grid.Bottom);
        (_u0, _v0) = (topLeft.X, bottomRight.Z);
        _w = (int)((bottomRight.X - _u0) * Fine) + 1; _h = (int)((topLeft.Z - _v0) * Fine) + 1;
        var turf = Mask(_fairways.Append(_green).Concat(a.TeeSets.Select(t => Disc(Layout.Yards(t.Tee), 5))));
        var hazard = Mask(_bunkers.Concat(_rocks).Concat(a.WaterBodies.SelectMany(b => b.Take(1)).Concat(a.Water).Where(w => w.Count >= 3).Select(Y)));
        var fairway = Mask(_fairways); var sand = Mask(_bunkers);
        for (int i = 0; i < fairway.Length; i++) if (sand[i] > 0) fairway[i] = 0;
        float[] Far(float[] mask, Func<float, bool> to) => Array.ConvertAll(WatercolourCanvas.DistanceTransform(mask, _w, _h, to), d => Math.Min(d / Fine, 999));
        _toTurf = Far(turf, m => m > 0); _toHazard = Far(hazard, m => m > 0); _inFairway = Far(fairway, m => m <= 0);

        // The ground, smoothed over a couple of yards.
        int gw = (int)((bottomRight.X - _u0) / Coarse) + 9, gh = (int)((topLeft.Z - _v0) / Coarse) + 9;
        _ground = new Heightfield(new Vec2(_u0 - 4 * Coarse, _v0 - 4 * Coarse), Coarse, gw, gh);
        if (a.Field is { } field)
        {
            double tee = field.Sample(a.BackTee);
            for (int z = 0; z < gh; z++)
                for (int x = 0; x < gw; x++)
                    _ground[x, z] = (field.Sample(Layout.World(_ground.CellCentre(x, z))) - tee) / Ft;
        }
        Smooth(_ground.Values, gw, gh, 1.2);
        _slope = new double[gw * gh];
        for (int z = 0; z < gh; z++)
            for (int x = 0; x < gw; x++) _slope[z * gw + x] = _ground.Gradient(_ground.CellCentre(x, z)).Length / 3;   // feet per foot

        Points = marks.Count > 0 ? Placed() : WorkedOut();
        _art = new SKBitmap(new SKImageInfo((int)(ShackelfordPlateRenderer.PageW * R), (int)(ShackelfordPlateRenderer.PageH * R), SKColorType.Rgba8888, SKAlphaType.Opaque));
        _c = new SKCanvas(_art);
        _c.Clear(Paper);
        _c.Scale(R);
    }

    /// <summary>Ends the drawing. The bitmap belongs to whoever called <see cref="Draw"/>.</summary>
    public void Dispose() => _c.Dispose();

    public SKBitmap Draw()
    {
        Layout.Hollows = GroundForms.Find(_a).Where(h => !h.Mound && (h.FromTurf < 45 || ToLine(h.At, _route) < 25) && h.Ring.Count(OnGround) > h.Ring.Count * 0.95).ToList();
        Layout.Swale = _a.Green3D is { } g ? GroundForms.Swale(g.Field, g.Outline) : null;
        Ruling();
        _c.Save();
        _c.ClipRect(Layout.PlanAbove ? new SKRect(Layout.Grid.Left, Layout.Plan.Bottom + 44, Layout.Grid.Right, Layout.Grid.Bottom) : new SKRect(Layout.Grid.Left, Layout.Grid.Top, Layout.Plan.Left - 4, Layout.Grid.Bottom));
        Stipple(); FormLines(); Banks(); Water(); Turf(); Plants(); Rocks(); Hollows();
        foreach (var w in _waste) SandShape(w, Layout.At, _s, 0.35, broken: true);
        foreach (var b in _bunkers) SandShape(b, Layout.At, _s, Geometry.Area(b) > WasteSqYards ? 0.5 : 1);
        Green(); Tees(); Highlights();
        _c.Restore();
        Plan(); Yardages(); Notes();
        foreach (var p in Layout.Hollows.SelectMany(h => h.Ring).Select(Layout.At)) _taken.Add(SKRect.Create(p.X - 3, p.Y - 3, 6, 6));   // the callouts keep off the rims
        Callouts(); HollowDepths(); SpotHeights();
        using (var frame = InkLines.Stroke(Ink, 1.6f)) _c.DrawRect(Layout.Grid, frame);
        _c.Flush();
        _art.SetImmutable();   // so the plate's image shares these pixels rather than copying them
        return _art;
    }

    // ───────────────────────── helpers ─────────────────────────

    static double Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Z * b.Z;
    static List<Vec2> Disc(Vec2 at, double r) => Enumerable.Range(0, 24).Select(i => at + new Vec2(Math.Cos(i * Math.PI / 12), Math.Sin(i * Math.PI / 12)) * r).ToList();
    static string N(double v) => (Math.Round(v) + 0.0).ToString("0", CultureInfo.InvariantCulture);
    float Rand(double lo, double hi) => (float)(lo + _rng.NextDouble() * (hi - lo));

    static double ToLine(Vec2 p, IReadOnlyList<Vec2> line)
    {
        double best = double.MaxValue;
        for (int i = 1; i < line.Count; i++)
        {
            var ab = line[i] - line[i - 1]; double len = Dot(ab, ab), t = len < 1e-9 ? 0 : Math.Clamp(Dot(p - line[i - 1], ab) / len, 0, 1);
            best = Math.Min(best, Vec2.Distance(p, line[i - 1] + ab * t));
        }
        return best;
    }

    static Vec2 Centre(IReadOnlyList<Vec2> ring)
    {
        var c = InkLines.Centroid(ring.Select(p => new SKPoint((float)p.X, (float)p.Z)).ToList());
        return new Vec2(c.X, c.Y);
    }

    static void Smooth(double[] f, int w, int h, double sigma)
    {
        int r = (int)Math.Ceiling(sigma * 3);
        var k = Enumerable.Range(-r, 2 * r + 1).Select(i => Math.Exp(-i * i / (2 * sigma * sigma))).ToArray();
        double sum = k.Sum(); var g = new double[f.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double s = 0;
                for (int i = -r; i <= r; i++) s += k[i + r] * f[y * w + Math.Clamp(x + i, 0, w - 1)];
                g[y * w + x] = s / sum;
            }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double s = 0;
                for (int i = -r; i <= r; i++) s += k[i + r] * g[Math.Clamp(y + i, 0, h - 1) * w + x];
                f[y * w + x] = s / sum;
            }
    }

    float[] Mask(IEnumerable<List<Vec2>> rings)
    {
        using var bmp = new SKBitmap(new SKImageInfo(_w, _h, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using var c = new SKCanvas(bmp);
        c.Clear(SKColors.Black);
        using var white = new SKPaint { Color = SKColors.White };
        foreach (var ring in rings)
        {
            using var p = PlateProjection.PixelPath(ring.Select(q => new SKPoint((float)((q.X - _u0) * Fine), (float)((q.Z - _v0) * Fine))).ToList());
            c.DrawPath(p, white);
        }
        c.Flush();
        var px = bmp.GetPixelSpan(); var m = new float[_w * _h];
        for (int i = 0; i < m.Length; i++) m[i] = px[i * 4] > 127 ? 1 : 0;
        return m;
    }

    /// <summary>A raster's value at a point in yards; <paramref name="outside"/> off the raster.</summary>
    float At(float[] raster, Vec2 p, float outside)
    {
        int x = (int)((p.X - _u0) * Fine), y = (int)((p.Z - _v0) * Fine);
        return x < 0 || y < 0 || x >= _w || y >= _h ? outside : raster[y * _w + x];
    }

    double Slope(Vec2 p)
    {
        int x = Math.Clamp((int)((p.X - _ground.Origin.X) / Coarse), 0, _ground.Width - 1), z = Math.Clamp((int)((p.Z - _ground.Origin.Z) / Coarse), 0, _ground.Height - 1);
        return _slope[z * _ground.Width + x];
    }

    static SKPath Path(IReadOnlyList<Vec2> ring, Func<Vec2, SKPoint> at, bool close = true) => PlateProjection.PixelPath(ring.Select(at).ToList(), close);

    /// <summary>The outline with the slight shake of a pen.</summary>
    SKPath Inked(IReadOnlyList<Vec2> ring, Func<Vec2, SKPoint> at, float shake = 0.5f) { using var p = Path(ring, at); return InkLines.Wobble(p, shake, _rng); }

    /// <summary>The stretches of a line, walked every yard or so, whose points pass <paramref name="keep"/>.</summary>
    static IEnumerable<List<Vec2>> Runs(IReadOnlyList<Vec2> line, double step, Func<Vec2, bool> keep, int least = 4)
    {
        var run = new List<Vec2>();
        for (int i = 0; i < line.Count; i++)
        {
            int n = i == 0 ? 1 : Math.Max(1, (int)Math.Ceiling(Vec2.Distance(line[i - 1], line[i]) / step));
            for (int k = 1; k <= n; k++)
            {
                var p = i == 0 ? line[0] : line[i - 1] + (line[i] - line[i - 1]) * (k / (double)n);
                if (keep(p)) { run.Add(p); continue; }
                if (run.Count >= least) yield return run;
                run = [];
            }
        }
        if (run.Count >= least) yield return run;
    }

    IEnumerable<List<Vec2>> Contours(Heightfield f, double every)
    {
        var all = Enumerable.Repeat(true, f.Values.Length).ToArray();
        double lo = f.Values.Min(), hi = f.Values.Max();
        for (double level = Math.Ceiling(lo / every) * every; level < hi; level += every)
            foreach (var line in MarchingSquares.Trace(f, f.Values, all, level)) yield return line;
    }

    void Lines(IEnumerable<List<Vec2>> lines, Func<Vec2, SKPoint> at, SKPaint pen)
    {
        using var b = new SKPathBuilder();
        foreach (var l in lines) PlateProjection.AddPixels(b, l.Select(at).ToList(), false);
        using var p = b.Detach();
        _c.DrawPath(p, pen);
    }

    void Dots(List<SKPoint> pts, float size)
    {
        if (pts.Count == 0) return;
        using var pen = InkLines.Stroke(Ink, size);
        _c.DrawPoints(SKPointMode.Points, pts.ToArray(), pen);
    }

    static SKPaint Dashed(SKColor colour, float width, float opacity, params float[] dashes)
    {
        var p = InkLines.Stroke(colour.WithAlpha((byte)(opacity * 255)), width);
        p.StrokeCap = SKStrokeCap.Butt; p.PathEffect = SKPathEffect.CreateDash(dashes, 0);
        return p;
    }

    void Arrow(float x0, float y0, float x1, float y1, float width, float head)
    {
        float len = MathF.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
        if (len < 0.1f) return;
        float dx = (x1 - x0) / len, dy = (y1 - y0) / len;
        using var pen = InkLines.Stroke(Ink, width);
        _c.DrawLine(x0, y0, x1, y1, pen);
        _c.DrawLine(x1 - dx * head - dy * head * 0.5f, y1 - dy * head + dx * head * 0.5f, x1, y1, pen);
        _c.DrawLine(x1 - dx * head + dy * head * 0.5f, y1 - dy * head - dx * head * 0.5f, x1, y1, pen);
    }

    void Write(float x, float y, string text, float size, Lettering face = Lettering.Regular, SKTextAlign align = SKTextAlign.Left, bool grey = false, bool halo = true) =>
        Layout.Words.Add(new Word(x, y, text, size, face, align, grey, halo));

    /// <summary>Takes a place for lettering if it is on the grid and nothing is there yet.</summary>
    bool Free(SKRect r, bool take = true)
    {
        var g = Layout.Grid;
        if (r.Left < g.Left + 3 || r.Right > g.Right - 3 || r.Top < g.Top + 3 || r.Bottom > g.Bottom - 3 || _taken.Any(t => t.IntersectsWith(r))) return false;
        if (take) _taken.Add(r);
        return true;
    }

    // ───────────────────────── the grid and the ground ─────────────────────────

    void Ruling()
    {
        var g = Layout.Grid; float q = Layout.Square;
        using var fine = InkLines.Stroke(ShackelfordPlateRenderer.Rule, 0.9f); using var heavy = InkLines.Stroke(ShackelfordPlateRenderer.HeavyRule, 1.1f);
        for (int i = 0; i <= Layout.Columns; i++) _c.DrawLine(g.Left + i * q, g.Top, g.Left + i * q, g.Bottom, fine);
        for (float y = Layout.Tee.Y; y <= g.Bottom + 0.1f; y += q) _c.DrawLine(g.Left, y, g.Right, y, fine);
        for (int i = 0; Layout.Tee.Y - i * q >= g.Top - 0.1f; i++)
        {
            float y = Layout.Tee.Y - i * q; bool scale = i % 5 == 0 && i * 10 <= Layout.End + ShackelfordLayout.PastEnd;
            _c.DrawLine(g.Left, y, g.Right, y, scale ? heavy : fine);
            if (scale) Write(g.Left - 9, y + 5, N(i * 10), 15, Lettering.Medium, SKTextAlign.Right, halo: false);
        }
        Write(g.Left - 9, Layout.Tee.Y + 21, "yds", 12.5f, Lettering.Italic, SKTextAlign.Right, grey: true, halo: false);
    }

    /// <summary>The slope over which ground is a bank: the steepest fifth of the ground near the turf, and never under 16%.</summary>
    double BankSlope()
    {
        var near = new List<double>();
        for (int z = 0; z < _ground.Height; z++)
            for (int x = 0; x < _ground.Width; x++)
                if (At(_toTurf, _ground.CellCentre(x, z), 999) < 24) near.Add(_slope[z * _ground.Width + x]);
        near.Sort();
        return Math.Max(0.16, near.Count == 0 ? 0 : near[(int)(near.Count * 0.8)]);
    }

    /// <summary>Stipple round the turf, thickest against it and on steeper ground, gone about 30 yards out.</summary>
    void Stipple()
    {
        double bank = BankSlope(); var fine = new List<SKPoint>(); var bold = new List<SKPoint>();
        double wide = _w / (double)Fine, tall = _h / (double)Fine;
        int tries = (int)(wide * tall * 0.42 * Math.Pow(_s, 1.1));
        for (int i = 0; i < tries; i++)
        {
            var p = new Vec2(_u0 + _rng.NextDouble() * wide, _v0 + _rng.NextDouble() * tall);
            float far = At(_toTurf, p, 999);
            if (far <= 0.4 || far > 50 || At(_toHazard, p, 0) < 0.5 || i % 3 > 0 && InHollow(p)) continue;
            double reach = 32 + 9 * Math.Sin(p.X * 0.11 + 1.7 * Math.Sin(p.Z * 0.05)) * Math.Cos(p.Z * 0.08), slope = Slope(p);
            if (far >= reach) continue;
            double density = Math.Pow(1 - far / reach, 1.25) * (0.2 + Math.Clamp((slope - 0.05) / 0.28, 0, 1) * 0.45) * (slope > bank ? 0.25 : 1);
            if (_rng.NextDouble() < density) (_rng.Next(4) == 0 ? bold : fine).Add(Layout.At(p));
        }
        Dots(fine, 1.2f); Dots(bold, 1.7f);
    }

    /// <summary>Form lines every 3 feet near the hole; those on the fairway wait for <see cref="Turf"/>.</summary>
    void FormLines()
    {
        using var pen = Dashed(Ink, 0.8f, 0.55f, 7, 3.2f, 3, 3);
        Lines(Contours(_ground, 3).SelectMany(l => Runs(l, 1, p => (At(_toTurf, p, 999) is > 0.3f and < 30 || At(_toTurf, p, 999) > 0 && ToLine(p, _route) < 22) && At(_toHazard, p, 0) > 0)), Layout.At, pen);
    }

    /// <summary>Banks: rows of short strokes along the contours, a foot of fall to a row.</summary>
    void Banks()
    {
        double cut = BankSlope(); var tees = _a.TeeSets.Select(t => Layout.Yards(t.Tee)).ToList();
        float row = (float)Math.Clamp(_s / 3 / cut * 0.62, 3.2, 6.5);
        using var pen = Dashed(Ink, row, 0.9f, 1.05f, 2.3f);
        bool Keep(Vec2 p) => !InHollow(p) && Slope(p) > cut && At(_toTurf, p, 999) < 26 && At(_toHazard, p, 0) > 0 && tees.All(t => Vec2.Distance(t, p) > 6)
            && !(Geometry.Contains(_green, p) || Geometry.DistanceToEdge(_green, p) < 2.6);
        Lines(Contours(_ground, 1).SelectMany(l => Runs(l, 1, Keep, 5)), Layout.At, pen);
    }

    bool OnGround(Vec2 p) => Layout.At(p) is var at && Layout.Grid.Contains(at) && !Layout.Plan.Contains(at);
    bool InHollow(Vec2 p) => Layout.Hollows.Any(h => Geometry.Contains(h.Ring, p));

    /// <summary>
    /// William Watson's grassy hollows: ticks pointing down from the rim into the bottom, in place of the banks' strokes.
    /// The stipple is thinned inside them too (<see cref="Stipple"/>), so the ticks stand out.
    /// </summary>
    void Hollows()
    {
        using var pen = InkLines.Stroke(Ink, 1.5f); var rng = new Random(_a.Hole.Number + 10);
        bool Clear(Vec2 p) => At(_toHazard, p, 0) >= 0.8 && !Geometry.Contains(_green, p);
        foreach (var h in Layout.Hollows)
            foreach (var rim in Geometry.ResampleClosed(h.Ring, Math.Max(10, (int)(Geometry.Perimeter(h.Ring) / 2.3))))
            {
                var up = _ground.Gradient(rim); var inward = (h.At - rim).Normalized();
                var down = up.Length > 1e-6 ? (inward - up.Normalized()).Normalized() : inward;
                var end = rim + down * (Math.Min(Math.Clamp(h.Across * 0.124, 3, 5), h.Across * 0.22) * (0.85 + 0.3 * rng.NextDouble()));
                if (Clear(rim) && Clear(end)) _c.DrawLine(Layout.At(rim), Layout.At(end), pen);
            }
    }

    /// <summary>"Hollow" and its depth, lettered in the bottom of each that has the room.</summary>
    void HollowDepths()
    {
        foreach (var h in Layout.Hollows)
        {
            string depth = $"{N(h.Feet)} FT DEEP"; var middle = Layout.At(h.At);
            float w = Math.Max(_fonts.Width("HOLLOW", 13, Lettering.Hand), _fonts.Width(depth, 13, Lettering.Hand));
            if (h.Across * 0.886 * _s < w + 16) continue;
            bool Clear(SKRect r) => new[] { (r.Left, r.Top), (r.Right, r.Top), (r.Left, r.Bottom), (r.Right, r.Bottom), (r.MidX, r.MidY) }
                .Select(q => Layout.YardsAt(q.Item1, q.Item2)).All(y => At(_toHazard, y, 0) > 1 && !Geometry.Contains(_green, y));
            // The middle, or the nearest clear place up to 40 units from it.
            for (int k = 0; k < 97; k++)
            {
                float r = (k + 11) / 12 * 5, t = k * MathF.PI / 6, x = middle.X + r * MathF.Cos(t), y = middle.Y + r * MathF.Sin(t);
                var box = SKRect.Create(x - w / 2, y - 14, w, 29);
                if (!Clear(box) || !Free(box)) continue;
                using var paper = InkLines.Fill(Paper);
                _c.DrawRect(SKRect.Create(x - w / 2 - 3, y - 14, w + 6, 30), paper);
                Write(x, y - 2, "HOLLOW", 13, Lettering.Hand, SKTextAlign.Center); Write(x, y + 12, depth, 13, Lettering.Hand, SKTextAlign.Center);
                break;
            }
        }
    }

    void Water()
    {
        using var paper = InkLines.Fill(Paper); using var shore = InkLines.Stroke(Ink, 2); using var ripple = InkLines.Stroke(Ink.WithAlpha(150), 0.8f);
        foreach (var body in _a.WaterBodies.Concat(_a.Water.Select(w => (IReadOnlyList<List<Vec2>>)[w])))
        {
            using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
            foreach (var ring in body.Where(r => r.Count >= 3)) PlateProjection.AddPixels(b, ring.Select(Layout.Page).ToList());
            using var path = b.Detach();
            if (path.IsEmpty) continue;
            _c.DrawPath(path, paper);
            _c.Save(); _c.ClipPath(path, antialias: true);
            var box = path.Bounds; box.Intersect(Layout.Grid);
            for (float y = box.Top + 4; y < box.Bottom; y += 5.5f)
                for (float x = box.Left - Rand(0, 20); x < box.Right; x += Rand(16, 40)) { float len = Rand(8, 24); _c.DrawLine(x, y, x + len, y, ripple); x += len; }
            _c.Restore();
            _c.DrawPath(path, shore);
        }
    }

    // ───────────────────────── the hole ─────────────────────────

    void Turf()
    {
        var pieces = _fairways.Select(f => Path(f, Layout.At)).ToList();
        using var union = InkLines.Union(pieces);
        foreach (var p in pieces) p.Dispose();
        // A collar left open round a bunker is only a few yards wide, so it is closed rather than inked as a ring.
        using var whole = WithoutSmallHoles(union, 300 * _s * _s);
        using (var veil = InkLines.Fill(Paper.WithAlpha(184))) _c.DrawPath(whole, veil);
        using (var pen = Dashed(Ink, 0.8f, 0.42f, 7, 4, 3, 4))
            Lines(Contours(_ground, 3).SelectMany(l => Runs(l, 1, p => At(_inFairway, p, 0) > 0)), Layout.At, pen);
        using var line = InkLines.Wobble(whole, 0.5f, _rng); using var ink = InkLines.Stroke(Ink, 2.1f);
        _c.DrawPath(line, ink);
    }

    /// <summary>The path without the rings, inside another ring, that are smaller than <paramref name="area"/>.</summary>
    static SKPath WithoutSmallHoles(SKPath path, double area)
    {
        var rings = new List<List<SKPoint>>();
        using (var measure = new SKPathMeasure(path, true))
            do
            {
                int n = (int)(measure.Length / 1.5f);
                if (n >= 6) rings.Add(Enumerable.Range(0, n).Select(i => measure.GetPosition(i * measure.Length / n)).ToList());
            }
            while (measure.NextContour());
        using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
        foreach (var r in rings)
            if (InkLines.Area(r) >= area || !rings.Any(o => o != r && InkLines.Contains(o, r[0]))) PlateProjection.AddPixels(b, r);
        return b.Detach();
    }

    void Plants()
    {
        using var pen = InkLines.Stroke(Ink.WithAlpha(204), 1); using var line = InkLines.Stroke(Ink, 1.1f); using var paper = InkLines.Fill(Paper);
        bool Off(Vec2 p, double from) => At(_toTurf, p, 999) is var far && far > from && far < 34 && At(_toHazard, p, 0) > 0;
        var kept = new List<Vec2>(); float r = Math.Max(2.2f, _s * 1.1f);
        foreach (var p in _a.Scrub.Select(b => Layout.Yards(b.Position)))
        {
            if (!Off(p, 1.5) || kept.Any(k => Vec2.Distance(k, p) < 3)) continue;
            kept.Add(p);
            var at = Layout.At(p);
            using var b = new SKPathBuilder();
            b.MoveTo(at.X - r, at.Y); b.QuadTo(at.X - r * 0.65f, at.Y - r * 1.1f, at.X - r * 0.2f, at.Y - r * 0.9f); b.QuadTo(at.X + r * 0.7f, at.Y - r * 1.4f, at.X + r, at.Y);
            using var tuft = b.Detach();
            _c.DrawPath(tuft, pen);
        }
        // Groves the game plants itself are one scalloped edge; placed trees are crowns.
        var trees = _a.Trees.Select(t => Layout.Yards(t.Position)).ToList();
        foreach (var wood in _woods.Where(w => !trees.Any(t => Geometry.Contains(w, t))))
        {
            using var edge = Scallops(wood.Select(Layout.At).ToList(), _s * 5);
            _c.DrawPath(edge, paper); _c.DrawPath(edge, line);
        }
        foreach (var p in trees.Where(p => Off(p, 0)).OrderByDescending(p => p.Z))
        {
            var at = Layout.At(p); float crown = _s * 3;
            using var edge = Scallops(Enumerable.Range(0, 9).Select(i => { float a = i * MathF.Tau / 9, d = crown * Rand(0.88, 1.12); return new SKPoint(at.X + d * MathF.Cos(a), at.Y + d * MathF.Sin(a)); }).ToList(), 0);
            _c.DrawPath(edge, paper); _c.DrawPath(edge, line);
            _c.DrawLine(at.X - crown * 0.1f, at.Y + crown * 0.6f, at.X + crown * 0.5f, at.Y + crown * 0.05f, pen);
            _c.DrawLine(at.X + crown * 0.15f, at.Y + crown * 0.65f, at.X + crown * 0.62f, at.Y + crown * 0.25f, pen);
        }
    }

    /// <summary>A ring of small bulges through the points, or through points <paramref name="step"/> apart along them.</summary>
    static SKPath Scallops(List<SKPoint> ring, float step)
    {
        if (step > 0)
        {
            using var raw = PlateProjection.PixelPath(ring); using var m = new SKPathMeasure(raw, true);
            int n = Math.Max(6, (int)(m.Length / step));
            ring = Enumerable.Range(0, n).Select(i => m.GetPosition(i * m.Length / n)).ToList();
        }
        double turn = 0;
        for (int i = 0; i < ring.Count; i++) { var (p, q) = (ring[i], ring[(i + 1) % ring.Count]); turn += (double)p.X * q.Y - (double)q.X * p.Y; }
        using var b = new SKPathBuilder();
        b.MoveTo(ring[0]);
        for (int i = 1; i <= ring.Count; i++)
        {
            var (p, q) = (ring[i - 1], ring[i % ring.Count]); float k = turn > 0 ? 0.45f : -0.45f;
            b.QuadTo((p.X + q.X) / 2 + (q.Y - p.Y) * k * 1.4f, (p.Y + q.Y) / 2 - (q.X - p.X) * k * 1.4f, q.X, q.Y);
        }
        b.Close();
        return b.Detach();
    }

    void Rocks()
    {
        using var paper = InkLines.Fill(Paper); using var line = InkLines.Stroke(Ink, 1.3f); using var hatch = InkLines.Stroke(Ink.WithAlpha(150), 0.7f);
        foreach (var rock in _rocks)
        {
            using var edge = Inked(rock, Layout.At, 0.4f);
            _c.DrawPath(edge, paper);
            _c.Save(); _c.ClipPath(edge, antialias: true);
            var box = edge.Bounds;
            for (float x = box.Left - box.Height; x < box.Right; x += 6) _c.DrawLine(x, box.Bottom, x + box.Height, box.Top, hatch);
            _c.Restore();
            _c.DrawPath(edge, line);
        }
    }

    /// <summary>A bunker: an inked edge and stipple gathering toward it.</summary>
    void SandShape(List<Vec2> ring, Func<Vec2, SKPoint> at, float scale, double density, bool broken = false)
    {
        using var edge = Inked(ring, at); using var paper = InkLines.Fill(Paper);
        _c.DrawPath(edge, paper);
        double x0 = ring.Min(p => p.X), x1 = ring.Max(p => p.X), z0 = ring.Min(p => p.Z), z1 = ring.Max(p => p.Z);
        var dots = new List<SKPoint>();
        for (int i = (int)((x1 - x0) * (z1 - z0) * scale * scale * 0.05 * density); i > 0; i--)
        {
            var p = new Vec2(x0 + _rng.NextDouble() * (x1 - x0), z0 + _rng.NextDouble() * (z1 - z0));
            if (!Geometry.Contains(ring, p)) continue;
            double d = Geometry.DistanceToEdge(ring, p) * scale;
            if (d > 2 && _rng.NextDouble() < 0.3 + 0.9 * Math.Exp(-d / 6)) dots.Add(at(p));
        }
        Dots(dots, 1.6f);
        using var ink = broken ? Dashed(Ink, 1.2f, 0.8f, 6, 4) : InkLines.Stroke(Ink, 2);
        _c.DrawPath(edge, ink);
    }

    void Green()
    {
        using var edge = Path(_green, Layout.At); using var paper = InkLines.Fill(Paper);
        _c.DrawPath(edge, paper);
        // A second line just inside the edge.
        _c.Save(); _c.ClipPath(edge, antialias: true);
        using (var p = InkLines.Stroke(Ink, 2.6f * _s + 0.9f)) _c.DrawPath(edge, p);
        using (var p = InkLines.Stroke(Paper, 2.6f * _s - 0.9f)) _c.DrawPath(edge, p);
        _c.Restore();
        using var ink = InkLines.Stroke(Ink, 2.4f);
        _c.DrawPath(edge, ink);
    }

    void Tees()
    {
        using var paper = InkLines.Fill(Paper); using var ink = InkLines.Stroke(Ink, 1.8f);
        float w = Math.Max(9, _s * 5.5f), h = Math.Max(12, _s * 8);
        foreach (var t in _a.TeeSets.Select(t => Layout.Page(t.Tee)))
        {
            var pad = SKRect.Create(t.X - w / 2, t.Y - h / 2, w, h);
            _c.DrawRect(pad, paper); _c.DrawRect(pad, ink);
        }
    }

    // ───────────────────────── key points ─────────────────────────

    KeyPoint Point(string letter, Vec2 at, Vec2? layUp = null)
    {
        double? width = null;
        if (_fairways.Any(f => Geometry.Contains(f, at)))
        {
            double Reach(int side) { double d = 0; while (d < 120 && _fairways.Any(f => Geometry.Contains(f, at + new Vec2(side * (d + 0.5), 0)))) d += 0.5; return d; }
            width = Reach(-1) + Reach(1) + 2 * FairwayArea.GameEdgeMetres / Yd;
        }
        return new KeyPoint(letter, at, at.Length, Vec2.Distance(at, _middle), width, _ground.Sample(at) - _ground.Sample(_middle), layUp);
    }

    /// <summary>The designer's own marks.</summary>
    List<KeyPoint> Placed() => _marks.OrderBy(m => m.Letter, StringComparer.Ordinal).Select(m => Point(m.Letter, Layout.Yards(m.At))).ToList();

    /// <summary>
    /// Landing places worked out from the fairway's shape (<see cref="TrentJonesPlateRenderer.LinesOfPlay"/>), lettered
    /// from the one that leaves least. A par 3 has none.
    /// </summary>
    List<KeyPoint> WorkedOut()
    {
        if (_a.Hole.Par <= 3 || _fairways.Count == 0) return [];
        double left = Math.Max(-90, _fairways.Min(f => f.Min(p => p.X))), right = Math.Min(90, _fairways.Max(f => f.Max(p => p.X)));
        var lines = TrentJonesPlateRenderer.LinesOfPlay(_a.Hole.Par, (_middle.X, _middle.Z), left, right, (u, v) => At(_inFairway, new Vec2(u, v), 0));
        return lines.Where(l => l.Letter.Length > 0).Select(l => l.Stops.Select(s => new Vec2(s.U, s.V)).ToList()).OrderBy(s => Vec2.Distance(s[1], _middle))
            .Select((s, i) => Point(((char)('A' + i)).ToString(), s[1], i == 0 && s.Count > 3 ? s[2] : null)).ToList();
    }

    void Highlights()
    {
        using var line = InkLines.Stroke(_hi.WithAlpha(97), 6); using var spot = InkLines.Fill(_hi.WithAlpha(158)); using var ink = InkLines.Stroke(Ink, 1); using var solid = InkLines.Fill(_hi);
        using (var way = Dashed(Ink, 1, 1, 0.1f, 6)) { way.StrokeCap = SKStrokeCap.Round; way.StrokeWidth = 1.5f; using var p = Path(_a.Hole.Par <= 3 ? [_route[0], _middle] : _route, Layout.At, false); _c.DrawPath(p, way); }
        var tee = Layout.Tee;
        // The points go under the pins, which on a par 3 are often beside them, and are smaller there for the same reason.
        foreach (var k in Points)
        {
            bool small = _a.Hole.Par <= 3; var at = Layout.At(k.At); float r = small ? _s * 4.2f : Math.Max(17, _s * 9.5f);
            // A line from the tee only to a point the tee shot can reach.
            if (k.FromTee <= 330) _c.DrawLine(tee, at, line);
            if (k.LayUp is { } next) { var n = Layout.At(next); _c.DrawLine(at, n, line); _c.DrawCircle(n, _s * 5, spot); }
            _c.DrawOval(at.X, at.Y, r, r * 1.25f, spot);
            _taken.Add(SKRect.Create(at.X - r, at.Y - r, 2 * r, 2 * r));
            Write(at.X, at.Y + (small ? 5 : 8), k.Letter, small ? 15 : 24, Lettering.Bold, SKTextAlign.Center, halo: false);
        }
        if (_a.Hole.Par <= 3)
        {
            var m = Layout.At(_middle);
            if (Points.Count == 0)
                using (var play = InkLines.Stroke(_hi.WithAlpha(128), 7)) _c.DrawLine(tee, m, play);
            foreach (var (p, i) in _pins.Select((p, i) => (Layout.At(p), i)))
            {
                _c.DrawCircle(p, 8, solid); _c.DrawCircle(p, 8, ink);
                Write(p.X, p.Y + 4, N(i + 1), 11, Lettering.Bold, SKTextAlign.Center, halo: false);
            }
        }
        else if (_pins.Count > 0)
        {
            var p = Layout.At(_pins[0]); using var pole = InkLines.Stroke(Ink, 1.3f); using var b = new SKPathBuilder(); using var flag = InkLines.Fill(Ink);
            _c.DrawLine(p.X, p.Y, p.X, p.Y - 17, pole);
            b.MoveTo(p.X, p.Y - 17); b.LineTo(p.X + 10, p.Y - 12.5f); b.LineTo(p.X, p.Y - 8.5f); b.Close();
            using var cloth = b.Detach(); _c.DrawPath(cloth, flag);
        }
    }

    // ───────────────────────── the plan of the green ─────────────────────────

    /// <summary>The green's own heights in inches over its middle, on a half-foot grid in feet from the middle.</summary>
    Heightfield GreenSurface(double reach)
    {
        const double cell = 0.5; int n = (int)(2 * reach / cell);
        var f = new Heightfield(new Vec2(-reach, -reach), cell, n, n);
        if (_a.Field is not { } wide) return f;
        var close = _a.Green3D?.Field;
        bool In(Vec2 w) => close is { } c && w.X > c.Origin.X + c.Cell && w.Z > c.Origin.Z + c.Cell && w.X < c.Origin.X + (c.Width - 1) * c.Cell && w.Z < c.Origin.Z + (c.Height - 1) * c.Cell;
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                var w = Layout.World(_middle + f.CellCentre(x, z) * (1 / 3.0));
                f[x, z] = (In(w) ? close!.Sample(w) : wide.Sample(w)) / 0.0254;
            }
        Smooth(f.Values, n, n, 1 / cell);
        double middle = f.Sample(new Vec2(0, 0));
        for (int i = 0; i < f.Values.Length; i++) f.Values[i] -= middle;
        return f;
    }

    /// <summary>William Watson's swale on the plan: its two banks, its bottom with an arrow to the low end, and its depth.</summary>
    void Swale(List<SKPoint> line, SKPath green, List<(SKPoint At, float Room)> points, IEnumerable<SKPoint> numbers)
    {
        const float HalfWidth = 10.5f;
        // A bank beside the line, closing in a little at the high end.
        List<SKPoint> Beside(float off) => line.Select((p, i) =>
        {
            var (a, b) = (line[Math.Max(0, i - 1)], line[Math.Min(line.Count - 1, i + 1)]); float d = off * (i == 0 ? 0.55f : 1) / SKPoint.Distance(a, b);
            return new SKPoint(p.X - (b.Y - a.Y) * d, p.Y + (b.X - a.X) * d);
        }).ToList();
        SKPath Curve(List<SKPoint> q)
        {
            using var b = new SKPathBuilder(); b.MoveTo(q[0]);
            for (int i = 1; i < q.Count - 1; i++) b.QuadTo(q[i].X, q[i].Y, (q[i].X + q[i + 1].X) / 2, (q[i].Y + q[i + 1].Y) / 2);
            b.LineTo(q[^1]); return b.Detach();
        }
        using var bottom = Curve(line); using var left = Curve(Beside(-HalfWidth)); using var right = Curve(Beside(HalfWidth));
        using var wash = InkLines.Stroke(_hi.WithAlpha(60), HalfWidth * 2); wash.StrokeCap = SKStrokeCap.Butt;
        using var pen = InkLines.Stroke(Ink, 2.2f);
        _c.Save(); _c.ClipPath(green, antialias: true);
        _c.DrawPath(bottom, wash); _c.DrawPath(left, pen); _c.DrawPath(right, pen); _c.DrawPath(bottom, pen);
        _c.Restore();
        Arrow(line[^2].X, line[^2].Y, line[^1].X, line[^1].Y, 2.2f, 12);

        // Lettered beside its middle, or the nearest place clear of the swale, the hole locations, the contours' numbers and the green's edge.
        string depth = $"SWALE {N(Layout.Swale!.Inches)} IN"; float w = _fonts.Width(depth, 15, Lettering.Hand) + 5;
        var keepOff = points.Select(p => (p.At, Room: 16f)).Concat(numbers.Select(p => (At: p, Room: 14f)))
            .Concat(line.Zip(line.Skip(1), (a, b) => Enumerable.Range(0, 9).Select(k => new SKPoint(a.X + (b.X - a.X) * k / 8, a.Y + (b.Y - a.Y) * k / 8))).SelectMany(p => p).Select(p => (At: p, Room: HalfWidth + 4))).ToList();
        var middle = line[line.Count / 2];
        bool Clear(SKRect r) => new[] { (r.Left, r.Top), (r.Right, r.Top), (r.Left, r.Bottom), (r.Right, r.Bottom) }.All(q => green.Contains(q.Item1, q.Item2))
            && keepOff.All(p => SKPoint.Distance(p.At, new(Math.Clamp(p.At.X, r.Left, r.Right), Math.Clamp(p.At.Y, r.Top, r.Bottom))) > p.Room);
        var spots = (from ring in Enumerable.Range(2, 14) from k in Enumerable.Range(0, 24)
                     let t = k * MathF.PI / 12
                     select SKRect.Create(middle.X + ring * 8 * MathF.Cos(t) + (MathF.Cos(t) - 1) * w / 2, middle.Y + ring * 8 * MathF.Sin(t) - 9, w, 18)).ToList();
        var box = spots.Where(Clear).Append(SKRect.Create(middle.X + 14, middle.Y - 28, w, 18)).First();
        using var white = InkLines.Fill(SKColors.White);
        _c.DrawRect(box, white);
        Write(box.Left + 2, box.Top + 14, depth, 15, Lettering.Hand);
    }

    void Plan()
    {
        var box = Layout.Plan; float ft = (float)(Layout.GreenScale * Layout.Square / 10);
        var rim = _green.Select(p => (p - _middle) * 3).ToList();   // feet from the middle
        double midX = (rim.Min(p => p.X) + rim.Max(p => p.X)) / 2, midZ = (rim.Min(p => p.Z) + rim.Max(p => p.Z)) / 2;
        SKPoint At(Vec2 p) => new(box.MidX + (float)(p.X - midX) * ft, box.MidY - (float)(p.Z - midZ) * ft);
        double Edge(Vec2 p) => Geometry.DistanceToEdge(rim, p) * (Geometry.Contains(rim, p) ? 1 : -1);   // feet in from the edge
        double reach = Math.Max(box.Width, box.Height) / ft / 2 + Math.Max(Math.Abs(midX), Math.Abs(midZ)) + 4;
        var f = GreenSurface(reach);
        var sand = _bunkers.Select(b => b.Select(p => (p - _middle) * 3).ToList()).Where(b => b.Any(p => Math.Abs(p.X) < reach && Math.Abs(p.Z) < reach)).ToList();
        var water = _a.WaterBodies.SelectMany(b => b.Take(1)).Concat(_a.Water).Select(w => w.Select(q => (Layout.Yards(q) - _middle) * 3).ToList()).Where(w => w.Count >= 3).ToList();

        using var paper = InkLines.Fill(Paper);
        _c.DrawRect(box, paper);
        _c.Save(); _c.ClipRect(box);
        using (var pen = Dashed(Ink, 0.8f, 0.45f, 7, 3, 2, 3))
            Lines(Contours(f, 12).SelectMany(l => Runs(l, 1, p => Edge(p) < -3 && !sand.Concat(water).Any(s => Geometry.Contains(s, p)), 7)), At, pen);
        using (var shore = InkLines.Stroke(Ink, 2)) using (var ripple = InkLines.Stroke(Ink.WithAlpha(150), 0.8f))
            foreach (var w in water)
            {
                using var p = Path(w, At);
                _c.Save(); _c.ClipPath(p, antialias: true);
                for (float y = box.Top + 5; y < box.Bottom; y += 7) _c.DrawLine(box.Left, y, box.Right, y, ripple);
                _c.Restore(); _c.DrawPath(p, shore);
            }
        foreach (var b in sand) SandShape(b, At, ft, 0.8);

        using var edge = Path(rim, At);
        // The collar's line outside, then the putting surface clear of everything under it.
        using (var p = InkLines.Stroke(Ink, 4.4f * ft + 1.1f)) _c.DrawPath(edge, p);
        using (var p = InkLines.Stroke(Paper, 4.4f * ft - 1.1f)) _c.DrawPath(edge, p);
        using (var white = InkLines.Fill(SKColors.White)) _c.DrawPath(edge, white);
        using (var rule = InkLines.Stroke(ShackelfordPlateRenderer.HeavyRule, 0.9f))
        {
            for (float x = box.Left; x <= box.Right; x += 10 * ft) _c.DrawLine(x, box.Top, x, box.Bottom, rule);
            for (float y = box.Top; y <= box.Bottom; y += 10 * ft) _c.DrawLine(box.Left, y, box.Right, y, rule);
        }

        // Contours every 2 in, each sixth inch heavier and lettered.
        var pins = _pins.Select(p => At((p - _middle) * 3)).ToList();
        var busy = pins.Select(p => (At: p, Room: 30f)).Concat(Points.Where(k => Geometry.Contains(_green, k.At)).Select(k => (At: At((k.At - _middle) * 3), Room: 40f))).ToList();
        var points = busy.ToList(); var numbers = new List<SKPoint>();
        var swale = Layout.Swale?.Line.Select(p => At((Layout.Yards(p) - _middle) * 3)).ToList() ?? [];
        for (int i = 1; i < swale.Count; i++) for (float t = 0; t <= 1; t += 0.25f) busy.Add((swale[i - 1] + new SKPoint((swale[i].X - swale[i - 1].X) * t, (swale[i].Y - swale[i - 1].Y) * t), 16));
        using (var fine = InkLines.Stroke(Grey, 0.8f)) using (var heavy = InkLines.Stroke(Ink, 1.5f))
        {
            var surface = f.Values; var on = new bool[surface.Length]; double lo = 0, hi = 0;
            for (int z = 0; z < f.Height; z++)
                for (int x = 0; x < f.Width; x++)
                    if (Edge(f.CellCentre(x, z)) > 0.4) { int i = z * f.Width + x; on[i] = true; lo = Math.Min(lo, surface[i]); hi = Math.Max(hi, surface[i]); }
            var labelled = new List<(int Level, List<Vec2> Line)>();
            for (int level = (int)Math.Ceiling(lo / 2) * 2; level <= hi; level += 2)
            {
                var runs = MarchingSquares.Trace(f, surface, on, level).SelectMany(l => Runs(l, 0.5, p => Edge(p) > 1.2, 10)).ToList();
                Lines(runs, At, level % 6 == 0 ? heavy : fine);
                if (level % 6 == 0) labelled.AddRange(runs.Where(r => r.Count > 32).Select(r => (level, r)));
            }
            foreach (var (level, run) in labelled.OrderByDescending(l => l.Line.Count))
                foreach (double along in new[] { 0.5, 0.35, 0.65, 0.2, 0.8 })
                {
                    var p = run[(int)(along * (run.Count - 1))]; var at = At(p);
                    if (Edge(p) < 4 || busy.Any(b => SKPoint.Distance(b.At, at) < b.Room + 14)) continue;
                    // The line is broken for its number; the number itself is printed with the words.
                    using (var gap = InkLines.Fill(SKColors.White)) _c.DrawRoundRect(SKRect.Create(at.X - 13, at.Y - 7, 26, 14), 6, 6, gap);
                    Write(at.X, at.Y + 4.5f, level > 0 ? $"+{level}" : N(level), 12.5f, Lettering.Semibold, SKTextAlign.Center, halo: false);
                    busy.Add((at, 20)); numbers.Add(at); break;
                }
        }

        // Arrows downhill, longer where it is steeper, and heavy ones where the ground beside the green falls on or off it.
        double step = Math.Max(9, 34 / ft);
        for (double x = -Math.Floor(reach / step) * step; x < reach; x += step)
            for (double z = -Math.Floor(reach / step) * step; z < reach; z += step)
            {
                var p = new Vec2(x, z);
                if (Edge(p) < 4) continue;
                var down = f.Gradient(p) * (-1 / 12.0); double fall = down.Length; var at = At(p);
                if (fall < 0.008 || busy.Any(b => SKPoint.Distance(b.At, at) < b.Room)) continue;
                float len = (float)Math.Min(34, 9 + fall * 330) / 2, dx = (float)(down.X / fall), dy = -(float)(down.Z / fall);
                Arrow(at.X - dx * len, at.Y - dy * len, at.X + dx * len, at.Y + dy * len, 1.3f, 7);
            }
        if (swale.Count > 1) Swale(swale, edge, points, numbers);
        int around = Math.Max(12, (int)(Geometry.Perimeter(rim) / 13));
        var ring = Geometry.ResampleClosed(rim, around * 8);
        for (int i = 0; i < around; i++)
        {
            var p = ring[i * 8]; var t = (ring[i * 8 + 1] - p).Normalized(); var outward = new Vec2(t.Z, -t.X);
            if (Geometry.Contains(rim, p + outward * 2)) outward *= -1;
            double fall = (f.Sample(p + outward) - f.Sample(p + outward * 9)) / 96;
            if (Math.Abs(fall) < 0.09) continue;
            var at = At(p + outward * 3.2); float dx = (float)outward.X * Math.Sign(fall) * 13, dy = -(float)outward.Z * Math.Sign(fall) * 13;
            Arrow(at.X - dx, at.Y - dy, at.X + dx, at.Y + dy, 2, 8);
        }
        using (var ink = InkLines.Stroke(Ink, 2.6f)) _c.DrawPath(edge, ink);
        using (var spot = InkLines.Fill(_hi.WithAlpha(120)))
            foreach (var k in Points.Where(k => Geometry.Contains(_green, k.At)))
            {
                var at = At((k.At - _middle) * 3);
                _c.DrawOval(at.X, at.Y, 24, 29, spot);
                Write(at.X, at.Y + 9, k.Letter, 25, Lettering.Bold, SKTextAlign.Center, halo: false);
            }
        using (var spot = InkLines.Fill(_hi)) using (var ink = InkLines.Stroke(Ink, 1.3f))
            foreach (var (p, i) in pins.Select((p, i) => (p, i)))
            {
                _c.DrawCircle(p, 12.5f, spot); _c.DrawCircle(p, 12.5f, ink);
                Write(p.X, p.Y + 5.5f, N(i + 1), 16, Lettering.Bold, SKTextAlign.Center, halo: false);
            }
        _c.Restore();
        using (var frame = InkLines.Stroke(Ink, 1.6f)) _c.DrawRect(box, frame);

        _taken.Add(new SKRect(box.Left - 6, box.Top - 6, box.Right + 6, box.Bottom + 42));
        Write(box.Left, box.Bottom + 20, "Plan of green", 16, Lettering.Semibold);
        Write(box.Right, box.Bottom + 20, "10 ft squares", 13.5f, Lettering.Italic, SKTextAlign.Right, grey: true);
        float lx = Math.Clamp(At(new Vec2(0, 0)).X, box.Left + box.Width * 0.42f, box.Left + box.Width * 0.55f), ly = box.Bottom + 38;
        Arrow(lx, ly, lx + (float)_approach.X * 30, ly - (float)_approach.Z * 30, 1.8f, 9);
        Write(lx + 12 + Math.Max(0, (float)_approach.X * 30), box.Bottom + 36, "line of play", 13, Lettering.Italic, grey: true);
    }

    // ───────────────────────── numbers ─────────────────────────

    void Yardages()
    {
        using var pen = InkLines.Stroke(Ink, 1.3f); using var dot = InkLines.Fill(Ink);
        if (_a.Hole.Par > 3)
            foreach (int yards in new[] { 100, 150, 200 })
            {
                if (yards > Layout.Length - 120) continue;
                // Where the line of play comes within this far of the green's middle for good.
                var walked = Runs(_route, 1, _ => true).SelectMany(r => r).ToList();
                int i = walked.FindLastIndex(p => Vec2.Distance(p, _middle) >= yards);
                if (i < 0) continue;
                var c = walked[i]; double mid = Math.Atan2(c.Z - _middle.Z, c.X - _middle.X);
                var arc = Enumerable.Range(-80, 161).Select(k => _middle + new Vec2(Math.Cos(mid + k * 0.5 / yards), Math.Sin(mid + k * 0.5 / yards)) * yards).ToList();
                List<Vec2>? Nearest(Func<Vec2, bool> keep, double within) => Runs(arc, 0.5, keep).Select(r => (Run: r, Off: r.Min(p => Vec2.Distance(p, c)))).Where(r => r.Off < within).OrderBy(r => r.Off).Select(r => r.Run).FirstOrDefault();
                // Across the fairway beside the line of play, or over open ground where there is none.
                var run = Nearest(p => At(_inFairway, p, 0) > 0, 25) ?? Nearest(p => ToLine(p, _route) < 16 && At(_toHazard, p, 0) > 0, 99);
                if (run is null) continue;
                Lines([run], Layout.At, pen);
                var ends = new[] { run[0], run[^1] }.OrderByDescending(p => p.X).ToList();
                var (r0, l0) = (Layout.At(ends[0]), Layout.At(ends[1]));
                if (At(_toHazard, ends[0] + new Vec2(8, 0), 0) > 3 && Free(SKRect.Create(r0.X + 3, r0.Y - 9, 32, 16))) Write(r0.X + 6, r0.Y + 5, N(yards), 14, Lettering.Semibold);
                else if (Free(SKRect.Create(l0.X - 35, l0.Y - 9, 32, 16))) Write(l0.X - 6, l0.Y + 5, N(yards), 14, Lettering.Semibold, SKTextAlign.Right);
            }
        foreach (var t in _a.TeeSets)
        {
            var at = Layout.Page(t.Tee); string text = $"{t.Name} {t.Yards}"; float w = _fonts.Width(text, 14.5f, Lettering.Medium), gap = _s * 3.5f + 8;
            bool left = at.X - gap - w > Layout.Grid.Left + 6;
            var r = SKRect.Create(left ? at.X - gap - w : at.X + gap, at.Y - 9, w, 17);
            if (_taken.Any(x => x.IntersectsWith(r))) { left = !left; r = SKRect.Create(left ? at.X - gap - w : at.X + gap, at.Y - 9, w, 17); }
            _taken.Add(r); _taken.Add(SKRect.Create(at.X - gap, at.Y - gap, 2 * gap, 2 * gap));
            Write(left ? at.X - gap : at.X + gap, at.Y + 5, text, 14.5f, Lettering.Medium, left ? SKTextAlign.Right : SKTextAlign.Left);
        }
        foreach (var l in _a.BunkerLabels.Where(l => !l.IsFront))
        {
            var at = Layout.Page(l.Point);
            _c.DrawCircle(at, 2.6f, dot);
            foreach (var (dx, dy) in new[] { (8, -3), (-36, -3), (8, -14), (-36, -14), (8, 12), (-36, 12) })
                if (Free(SKRect.Create(at.X + dx, at.Y + dy - 10, 30, 14))) { Write(at.X + dx, at.Y + dy + 2, N(l.FromTeeYards), 14, Lettering.SemiboldItalic); break; }
        }
    }

    /// <summary>The ground's height along the line of play, every 100 yards (50 on a short hole).</summary>
    void SpotHeights()
    {
        using var pen = InkLines.Stroke(Grey, 1.2f);
        var walked = Runs(_route, 1, _ => true).SelectMany(r => r).ToList(); int step = Layout.Length > 300 ? 100 : 50;
        for (int v = step == 100 ? 100 : 50; v < Layout.Length - 45; v += step)
        {
            var p = walked.FirstOrDefault(q => q.Z >= v, walked[^1]); var at = Layout.At(p); double feet = Math.Round(_ground.Sample(p));
            foreach (float dx in new[] { 7f, -46f })
                if (Free(SKRect.Create(at.X + dx, at.Y - 9, 40, 14)))
                {
                    _c.DrawLine(at.X - 3, at.Y - 3, at.X + 3, at.Y + 3, pen); _c.DrawLine(at.X - 3, at.Y + 3, at.X + 3, at.Y - 3, pen);
                    Write(at.X + dx, at.Y + 2, $"{(feet > 0 ? "+" : "")}{N(feet)} ft", 12.5f, Lettering.Italic, grey: true); break;
                }
        }
    }

    // ───────────────────────── notes in the empty squares ─────────────────────────

    /// <summary>How a hole location sits on the green, along and across the line of play: "14 on, 12 from right".</summary>
    internal static string PinPlace(IReadOnlyList<Vec2> green, Vec2 pin, Vec2 approach)
    {
        double Reach(Vec2 dir) { double d = 0; while (d < 120 && Geometry.Contains(green, pin + dir * (d + 0.25))) d += 0.25; return d; }
        var right = new Vec2(approach.Z, -approach.X); double l = Reach(right * -1), r = Reach(right);
        return $"{N(Reach(approach * -1))} on, {(l <= r ? $"{N(l)} from left" : $"{N(r)} from right")}";
    }

    void Notes()
    {
        float x = Layout.PlanAbove ? Layout.Plan.Right + Layout.Square : Layout.Plan.Left, y = Layout.PlanAbove ? Layout.Plan.Top + 18 : Layout.Plan.Bottom + 40 + Layout.Square * 1.1f, top = y - 18;
        const float Line = 20;
        using var spot = InkLines.Fill(_hi.WithAlpha(158)); using var pin = InkLines.Fill(_hi); using var ink = InkLines.Stroke(Ink, 1.1f);

        // The green's size and fall, as the greens book gives them.
        double sqFt = _a.Green3D?.AreaSquareMetres * 10.7639 ?? Geometry.Area(_green) * 9;
        string size = $"{Math.Round(sqFt).ToString("#,0", CultureInfo.InvariantCulture)} sq ft, {_a.GreenDepthYards} yds deep" + (_a.Green3D is { } g ? $", falls {N(g.FallInches)} in" : "");
        Write(x, y, size, 15); y += Line;
        Write(x, y, "Contours every 2 in, from the middle", 15, Lettering.Italic, grey: true); y += Line;
        if (_a.Green3D is { OutlineEstimated: true } or null && _a.GreenOutline is null) { Write(x, y, "Outline estimated: no green is drawn", 15, Lettering.Italic, grey: true); y += Line; }
        y += 8;

        foreach (var k in Points)
        {
            y += 6;
            _c.DrawOval(x + 15, y + 8, 17, 19, spot);
            Write(x + 15, y + 16, k.Letter, 23, Lettering.Bold, SKTextAlign.Center, halo: false);
            bool onGreen = Geometry.Contains(_green, k.At);
            Write(x + 42, y + 4, onGreen ? $"{N(k.FromTee)} yds from the tee, on the green" : $"{N(k.FromTee)} yds from the tee, leaves {N(k.Leaves)}", 16, Lettering.Semibold);
            string height = Math.Abs(k.Feet) < 1 ? "level with the green" : $"{N(Math.Abs(k.Feet))} ft {(k.Feet > 0 ? "above" : "below")} the green";
            y += Line;
            if (!onGreen)
            {
                string upper = char.ToUpperInvariant(height[0]) + height[1..];
                string[] about = k.Width is { } w ? [$"Fairway {N(w)} yds across, {height}"] : [upper];
                // Two lines where the empty squares are narrow.
                if (k.Width is { } across && x + 42 + _fonts.Width(about[0], 15, Lettering.Regular) > Layout.Grid.Right - 6) about = [$"Fairway {N(across)} yds across", upper];
                foreach (string line in about) { Write(x + 42, y + 4, line, 15); y += Line; }
            }
            if (k.LayUp is { } next) { Write(x + 42, y + 4, $"Lay up {N(Vec2.Distance(k.At, next))} more, leaves {N(Vec2.Distance(next, _middle))}", 15); y += Line; }
            y += 14;
        }
        if (Points.Count > 0 && _marks.Count == 0)
        {
            Write(x, y + 2, $"Points worked out from the fairway's shape,", 13, Lettering.Italic, grey: true);
            Write(x, y + 19, $"for drives of up to {N(TrentJonesPlateRenderer.DriveYards)} yds", 13, Lettering.Italic, grey: true);
            y += 30;
        }

        if (_pins.Count > 0)
        {
            y += 14;
            Write(x, y, "Hole locations", 18, Lettering.Bold); y += Line + 4;
            foreach (var (p, i) in _pins.Select((p, i) => (p, i)))
            {
                _c.DrawCircle(x + 11, y - 5, 11.5f, pin); _c.DrawCircle(x + 11, y - 5, 11.5f, ink);
                Write(x + 11, y, N(i + 1), 14, Lettering.Bold, SKTextAlign.Center, halo: false);
                string place = PinPlace(_green, p, _approach);
                if (_a.Hole.Par <= 3)
                {
                    var tees = _a.TeeSets.Reverse().Take(3).ToList();
                    string text = string.Join(", ", tees.Select((t, n) => $"{N(Vec2.Distance(Layout.Yards(t.Tee), p))} {(n == 0 ? "yds " : "")}from {t.Name}"));
                    float room = Layout.Grid.Right - x - 40, w = _fonts.Width(text, 15, Lettering.Semibold);
                    Write(x + 32, y, text, w > room ? 15 * room / w : 15, Lettering.Semibold); y += Line;
                    Write(x + 32, y, place, 15); y += 30;
                }
                else { Write(x + 32, y, place, 15); y += 26; }
            }
        }
        _taken.Add(new SKRect(x - 4, top, x + 345, y));
    }

    // ───────────────────────── what the ground does ─────────────────────────

    /// <summary>Hand-lettered notes: the two sharpest falls or rises off the green's edges, and a fairway that tilts at A.</summary>
    void Callouts()
    {
        var found = new List<(double Feet, string Where, Vec2 At)>();
        foreach (var (where, dir) in new[] { ("BEHIND GREEN", new Vec2(0, 1)), ("LEFT OF GREEN", new Vec2(-1, 0)), ("RIGHT OF GREEN", new Vec2(1, 0)), ("SHORT OF GREEN", new Vec2(0, -1)) })
        {
            var edge = _middle; while (Vec2.Distance(edge, _middle) < 120 && (Geometry.Contains(_green, edge + dir * 0.5))) edge += dir * 0.5;
            var (fall, far) = Enumerable.Range(3, 8).Select(i => i * 2.0).Select(d => (_ground.Sample(edge) - _ground.Sample(edge + dir * d), d)).MaxBy(t => Math.Abs(t.Item1));
            if (Math.Abs(fall) >= 4) found.Add((fall, where, edge + dir * (far * 0.6)));
        }
        foreach (var (feet, where, at) in found.OrderByDescending(t => Math.Abs(t.Feet)).Take(2)) Callout(at, $"{(feet > 0 ? "DROPS" : "RISES")} {N(Math.Abs(feet))} FT", where);
        if (Points.FirstOrDefault() is { Width: not null } a)
        {
            double tilt = (_ground.Sample(a.At + new Vec2(12, 0)) - _ground.Sample(a.At - new Vec2(12, 0))) / 72;
            if (Math.Abs(tilt) > 0.035)
                Callout(a.At + new Vec2(tilt > 0 ? 9 : -9, 16), "FAIRWAY FALLS", tilt > 0 ? "RIGHT TO LEFT" : "LEFT TO RIGHT", $"{N(Math.Abs(tilt) * 100)}% AT {a.Letter}");
        }
    }

    /// <summary>Letters a note in the nearest clear ground, with an arrow to what it is about; leaves it out when there is no room.</summary>
    void Callout(Vec2 about, params string[] lines)
    {
        const float Size = 14.5f, Line = 16;
        var to = Layout.At(about); float w = lines.Max(l => _fonts.Width(l, Size, Lettering.Hand)) + 2, h = lines.Length * Line + 4;
        if (!Layout.Grid.Contains(to)) return;
        SKRect? place = null;
        for (float r = 26; r < 170 && place is null; r += 8)
            for (int deg = 0; deg < 360 && place is null; deg += 15)
            {
                float a = deg * MathF.PI / 180; var box = SKRect.Create(to.X + r * MathF.Cos(a) * 1.5f - w / 2, to.Y + r * MathF.Sin(a) - h / 2, w, h);
                if (Free(SKRect.Inflate(box, 4, 4), false) && Clear(box) && !Way(box).Any(q => _taken.Any(t => t.Contains(q)))) place = box;
            }
        if (place is not { } spot) return;
        _taken.Add(spot); _taken.AddRange(Way(spot).Select(q => SKRect.Create(q.X - 4, q.Y - 4, 8, 8)));
        using (var veil = InkLines.Fill(Paper.WithAlpha(215))) _c.DrawRect(new SKRect(spot.Left - 3, spot.Top - 1, spot.Right + 1, spot.Bottom + 1), veil);
        for (int i = 0; i < lines.Length; i++) Write(spot.Left, spot.Top + 14 + i * Line, lines[i], Size, Lettering.Hand, halo: false);
        float cx = Math.Clamp(to.X, spot.Left, spot.Right), cy = Math.Clamp(to.Y, spot.Top, spot.Bottom), len = SKPoint.Distance(new SKPoint(cx, cy), to);
        if (len > 13) Arrow(cx + (to.X - cx) / len * 5, cy + (to.Y - cy) / len * 5, to.X, to.Y, 1.4f, 8);

        // The arrow's way from the lettering to what it is about.
        List<SKPoint> Way(SKRect box)
        {
            var q = new SKPoint(Math.Clamp(to.X, box.Left, box.Right), Math.Clamp(to.Y, box.Top, box.Bottom));
            return Enumerable.Range(1, 11).Select(i => new SKPoint(q.X + (to.X - q.X) * i / 12, q.Y + (to.Y - q.Y) * i / 12)).ToList();
        }

        bool Clear(SKRect box)
        {
            for (float y = box.Top; y <= box.Bottom; y += 4)
                for (float x = box.Left; x <= box.Right; x += 4)
                {
                    var p = Layout.YardsAt(x, y);
                    if (_a.Hole.Par <= 3 && ToLine(p, [_route[0], _middle]) * _s < 10 || At(_toTurf, p, 999) < 2 || At(_toHazard, p, 999) < 1) return false;
                }
            return true;
        }
    }
}
