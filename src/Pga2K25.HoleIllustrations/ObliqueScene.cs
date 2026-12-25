using Pga2K25.CourseFormat;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.HoleIllustrations;

/// <summary>What the ground is at a point of an <see cref="ObliqueScene"/>.</summary>
public enum Ground : byte { Paper, Native, Rough, Fairway, Collar, Green, Bunker, Waste, Tee, Water, Path, Rock }

/// <summary>
/// One hole's ground as the oblique look sees it, in the hole's own axes: u metres to the player's right of the back tee,
/// v metres toward the green. It holds what each spot is (from the drawn surfaces), its height (the terrain replay drawn
/// 1.5 times taller, bunkers sunk and water laid flat at its shore), how strongly it shows (the land fades into the paper
/// round the hole), the plants, and paints it all from a camera by following each pixel's ray to the ground.
/// </summary>
public sealed class ObliqueScene
{
    /// <summary>Heights are drawn this much taller than true.</summary>
    public const double HeightScale = 1.5;

    /// <summary>The land's edge: where its strength on the paper reaches nothing.</summary>
    const float EdgeStrength = .04f;

    const int SurfacePerMetre = 8, HeightPerMetre = 4, FadePerMetre = 2;
    const double WasteFromSqM = 1254;   // 1,500 sq yd, as the other looks

    readonly record struct Plant(double U, double V, float Radius, PlantShape Shape, int Seed);
    /// <summary>Where each tree's crown falls on the page.</summary>
    public List<SKRect> Crowns()
    {
        return _plants.Where(p => p.Shape != PlantShape.Bush).Select(p =>
        {
            double ground = HeightAt(p.U, p.V); var foot = Camera.Page(p.U, p.V, ground);
            float r = (float)Camera.UnitsPerMetre(p.U, p.V, ground) * p.Radius; bool conifer = p.Shape == PlantShape.Conifer;
            float wide = r * (conifer ? 0.95f : 1.05f), top = foot.Y - r * (conifer ? 3.5f : 2.75f);
            return new SKRect(foot.X - wide, top, foot.X + wide, foot.Y - r * 0.3f);
        }).ToList();
    }

    enum PlantShape { Bush, Broadleaf, Conifer }

    readonly HoleAnalysis _a;
    readonly Vec2 _forward, _side;
    readonly List<(double U, double V)> _route;
    readonly double _u0, _v0, _u1, _v1;
    readonly int _sw, _sh, _hw, _hh, _fw, _fh;
    readonly byte[] _surface;
    readonly float[] _height, _shade, _fade, _toLand;
    readonly float _low = float.MaxValue, _high = float.MinValue;
    readonly List<Plant> _plants;
    readonly double _mowCos, _mowSin;

    public IReadOnlyList<(double U, double V)> Route => _route;
    public (double U, double V) Green { get; }
    public (double U, double V) Pin { get; }

    /// <summary>The camera the plate is drawn from, and whether it stands left of the line of play.</summary>
    public ObliqueCamera Camera { get; }
    public bool FromLeft { get; }

    public (double U, double V) Local(Vec2 p)
    {
        var d = p - _a.BackTee;
        return (d.X * _side.X + d.Z * _side.Z, d.X * _forward.X + d.Z * _forward.Z);
    }

    public ObliqueScene(HoleAnalysis a, WasteShapes? waste, SKRect box, int seedOffset = 0)
    {
        _a = a;
        _forward = a.Forward;
        _side = new Vec2(_forward.Z, -_forward.X);   // the player's right
        _route = a.Route.Select(Local).ToList();
        Green = Local(a.Green);
        Pin = a.Hole.Pins.Count > 0 ? Local(a.Hole.Pins[0]) : Green;
        double mow = Math.Atan2(_route[^1].U - _route[0].U, _route[^1].V - _route[0].V) + .62;
        _mowCos = Math.Cos(mow); _mowSin = Math.Sin(mow);

        var extent = _route.Concat(a.TeeSets.Select(t => Local(t.Tee)))
            .Concat(a.Fairways.Where(Own).SelectMany(f => f.Select(Local)).Where(p => FromLine(p.U, p.V) < 75)).ToList();
        _u0 = extent.Min(p => p.U) - 60; _u1 = extent.Max(p => p.U) + 60;
        _v0 = extent.Min(p => p.V) - 62; _v1 = extent.Max(p => p.V) + 60;
        _sw = (int)((_u1 - _u0) * SurfacePerMetre); _sh = (int)((_v1 - _v0) * SurfacePerMetre);
        _hw = (int)((_u1 - _u0) * HeightPerMetre); _hh = (int)((_v1 - _v0) * HeightPerMetre);
        _fw = (int)((_u1 - _u0) * FadePerMetre); _fh = (int)((_v1 - _v0) * FadePerMetre);

        _surface = PaintSurfaces(waste);
        _fade = PaintFade();
        _toLand = DistanceToLand();
        _height = BuildHeights();
        for (int y = 0; y < _fh; y += 2)
            for (int x = 0; x < _fw; x += 2)
                if (_fade[y * _fw + x] > EdgeStrength)
                {
                    float h = HeightAt(_u0 + (double)x / FadePerMetre, _v0 + (double)y / FadePerMetre);
                    _low = Math.Min(_low, h); _high = Math.Max(_high, h);
                }
        _plants = FindPlants(new Random(a.Hole.Number * 31 + 7 + seedOffset * 1009));

        var edge = LandEdge();
        ObliqueCamera Aim(double turn) => new(turn, (_route.Average(p => p.U), Green.V / 2, (_low + _high) / 2),
            1.5 * Vec2.Distance(a.BackTee, a.Green) + 170, ObliqueCamera.Tilt, edge, box);
        // Stand on the side that shows more of the hole's turf and sand; a tie goes to the left.
        var left = Aim(ObliqueCamera.Turn); var right = Aim(-ObliqueCamera.Turn);
        FromLeft = Shows(left, box) >= Shows(right, box);
        Camera = FromLeft ? left : right;
        _shade = CastShadows();
    }

    /// <summary>A closer, steeper camera on the green for its inset, from the same side; null without a drawn green.</summary>
    public ObliqueCamera? GreenCamera(SKRect box)
    {
        if (_a.GreenOutline is not { Count: > 2 } outline) return null;
        var g = outline.Select(Local).ToList();
        double u = (g.Min(p => p.U) + g.Max(p => p.U)) / 2, v = (g.Min(p => p.V) + g.Max(p => p.V)) / 2;
        double r = g.Max(p => Distance(p.U, p.V, u, v)) + 5;
        double h = HeightAt(u, v);
        var ring = Enumerable.Range(0, 60).Select(i => (u + Math.Cos(i * Math.PI / 30) * r, v + Math.Sin(i * Math.PI / 30) * r, h)).ToList();
        return new ObliqueCamera(Camera.Heading, (u, v, h), 170, 50 * Math.PI / 180, ring, box);
    }

    bool Own(List<Vec2> s) => !_a.Foreign.Contains(s) && s.Count >= 3;

    public static double Distance(double u, double v, double x, double y) => Math.Sqrt((u - x) * (u - x) + (v - y) * (v - y));

    /// <summary>Metres from the line of play.</summary>
    public double FromLine(double u, double v)
    {
        double best = double.MaxValue;
        for (int i = 1; i < _route.Count; i++)
        {
            var (a, b) = (_route[i - 1], _route[i]);
            double du = b.U - a.U, dv = b.V - a.V, l = du * du + dv * dv;
            double t = l < 1e-9 ? 0 : Math.Clamp(((u - a.U) * du + (v - a.V) * dv) / l, 0, 1);
            best = Math.Min(best, Distance(u, v, a.U + t * du, a.V + t * dv));
        }
        return best;
    }

    // ───────────────────────── the ground ─────────────────────────

    SKPoint Raster(Vec2 p) { var (u, v) = Local(p); return new((float)((u - _u0) * SurfacePerMetre), (float)((v - _v0) * SurfacePerMetre)); }

    SKPath Outline(IEnumerable<IReadOnlyList<Vec2>> rings, bool close = true, bool evenOdd = false)
    {
        using var b = new SKPathBuilder { FillType = evenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding };
        foreach (var ring in rings) PlateProjection.AddPixels(b, ring.Select(Raster).ToList(), close);
        return b.Detach();
    }

    /// <summary>What every spot is, one byte each: later surfaces cover earlier ones, the greens and tees last.</summary>
    byte[] PaintSurfaces(WasteShapes? waste)
    {
        using var bmp = new SKBitmap(new SKImageInfo(_sw, _sh, SKColorType.Rgba8888));
        using (var c = new SKCanvas(bmp))
        {
            SKPaint Pen(Ground g, float width = 0, bool fill = true) => new()
            {
                Color = new SKColor((byte)g, 0, 0), IsAntialias = false, StrokeWidth = width * SurfacePerMetre,
                Style = width <= 0 ? SKPaintStyle.Fill : fill ? SKPaintStyle.StrokeAndFill : SKPaintStyle.Stroke,
                StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round,
            };
            void Fill(Ground g, IEnumerable<List<Vec2>> shapes, float grow = 0)
            {
                using var pen = Pen(g, grow * 2);
                foreach (var s in shapes.Where(s => s.Count > 2)) { using var p = Outline([s]); c.DrawPath(p, pen); }
            }
            void Line(Ground g, IReadOnlyList<Vec2> pts, double width)
            {
                if (pts.Count < 2) return;
                using var pen = Pen(g, (float)width, false);
                using var p = Outline([pts], close: false);
                c.DrawPath(p, pen);
            }
            c.Clear(new SKColor((byte)Ground.Native, 0, 0));
            if (_a.Rough.Count == 0) Line(Ground.Rough, _a.Route, 34);
            Fill(Ground.Rough, _a.Rough);
            Fill(Ground.Rough, _a.Fairways.Where(Own), 7);
            Fill(Ground.Rough, _a.Greens.Where(Own), 12);
            if (waste is not null)
            {
                Fill(Ground.Waste, waste.Areas);
                foreach (var r in waste.Ribbons) Line(Ground.Waste, r.Points, r.Width);
                using var pen = Pen(Ground.Waste);
                foreach (var d in waste.Brushes) c.DrawCircle(Raster(d.Centre), (float)d.Radius * SurfacePerMetre, pen);
            }
            foreach (var r in _a.Paths) Line(Ground.Path, r.Points, Math.Max(2, r.Width));
            Fill(Ground.Fairway, _a.Fairways, (float)FairwayArea.GameEdgeMetres);
            Fill(Ground.Waste, _a.Bunkers.Where(b => Geometry.Area(b) > WasteFromSqM));
            Fill(Ground.Bunker, _a.Bunkers.Where(b => Geometry.Area(b) <= WasteFromSqM));
            using (var pen = Pen(Ground.Water))
                foreach (var body in _a.WaterBodies) { using var p = Outline(body, evenOdd: true); c.DrawPath(p, pen); }
            Fill(Ground.Water, _a.WaterWalls);
            for (int i = 0; i < _a.WaterWallOver.Count; i++) Fill(Ground.Fairway, _a.WaterWallOver[i]);
            Fill(Ground.Rock, _a.Outcrops);
            Fill(Ground.Collar, _a.Greens, 2.2f);
            Fill(Ground.Green, _a.Greens);
            using (var pen = Pen(Ground.Tee))
                foreach (var t in _a.TeeSets)
                {
                    var (u, v) = Local(t.Tee);
                    var next = _route[1];
                    c.Save();
                    c.Translate((float)((u - _u0) * SurfacePerMetre), (float)((v - _v0) * SurfacePerMetre));
                    c.RotateRadians(-(float)Math.Atan2(next.U - u, next.V - v));
                    c.Scale(SurfacePerMetre);
                    c.DrawRoundRect(-3.6f, -5.5f, 7.2f, 11f, 1.6f, 1.6f, pen);
                    c.Restore();
                }
        }
        var px = bmp.GetPixelSpan();
        var ids = new byte[_sw * _sh];
        for (int i = 0; i < ids.Length; i++) ids[i] = px[i * 4];
        return ids;
    }

    /// <summary>How strongly the land shows: full round the hole's own surfaces, melting away over about 15 m.</summary>
    float[] PaintFade()
    {
        using var bmp = new SKBitmap(new SKImageInfo(_fw, _fh, SKColorType.Rgba8888));
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(SKColors.Black);
            c.Scale((float)FadePerMetre / SurfacePerMetre);
            void Reach(IEnumerable<List<Vec2>> shapes, float metres)
            {
                using var pen = new SKPaint { Color = SKColors.White, Style = SKPaintStyle.StrokeAndFill, StrokeWidth = 2 * metres * SurfacePerMetre, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
                foreach (var s in shapes) { using var p = Outline([s]); c.DrawPath(p, pen); }
            }
            Reach(_a.Fairways.Where(Own), 20);
            Reach(_a.Greens.Where(Own), 24);
            Reach(_a.WaterBodies.Where(b => b.Count > 0 && Own(b[0])).Select(b => b[0]).Concat(_a.WaterWalls.Where(Own)), 12);
            Reach(_a.Bunkers.Where(b => Own(b) && Geometry.Area(b) <= WasteFromSqM && b.Select(Local).Any(q => FromLine(q.U, q.V) < 50)), 9);
            using var line = new SKPaint { Color = SKColors.White, Style = SKPaintStyle.Stroke, StrokeWidth = 52 * SurfacePerMetre, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
            using (var p = Outline([_a.Route], close: false)) c.DrawPath(p, line);
            using var spot = new SKPaint { Color = SKColors.White };
            foreach (var t in _a.TeeSets) c.DrawCircle(Raster(t.Tee), 30 * SurfacePerMetre, spot);
        }
        var px = bmp.GetPixelSpan();
        var f = new float[_fw * _fh];
        for (int i = 0; i < f.Length; i++)
            f[i] = FromLine(_u0 + i % _fw / (double)FadePerMetre, _v0 + i / _fw / (double)FadePerMetre) < 82 ? px[i * 4] / 255f : 0;
        f = Blur(f, _fw, _fh, 8 * FadePerMetre);
        // Nothing may reach the raster's edge, or the land would stop dead there.
        const int rim = 10 * FadePerMetre;
        for (int y = 0; y < _fh; y++)
            for (int x = 0; x < _fw; x++)
            {
                int d = Math.Min(Math.Min(x, y), Math.Min(_fw - 1 - x, _fh - 1 - y));
                if (d < rim) f[y * _fw + x] *= Smooth(2, rim, d);
            }
        return f;
    }

    /// <summary>Raster steps from each spot to the nearest land (two-pass chamfer), so rays can cross bare paper quickly.</summary>
    float[] DistanceToLand()
    {
        const float diagonal = 1.4142f;
        int w = _fw, h = _fh;
        var d = new float[w * h];
        for (int i = 0; i < d.Length; i++) d[i] = _fade[i] > EdgeStrength ? 0 : 1e6f;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x; float v = d[i];
                if (x > 0) v = Math.Min(v, d[i - 1] + 1);
                if (y > 0)
                {
                    v = Math.Min(v, d[i - w] + 1);
                    if (x > 0) v = Math.Min(v, d[i - w - 1] + diagonal);
                    if (x < w - 1) v = Math.Min(v, d[i - w + 1] + diagonal);
                }
                d[i] = v;
            }
        for (int y = h - 1; y >= 0; y--)
            for (int x = w - 1; x >= 0; x--)
            {
                int i = y * w + x; float v = d[i];
                if (x < w - 1) v = Math.Min(v, d[i + 1] + 1);
                if (y < h - 1)
                {
                    v = Math.Min(v, d[i + w] + 1);
                    if (x > 0) v = Math.Min(v, d[i + w - 1] + diagonal);
                    if (x < w - 1) v = Math.Min(v, d[i + w + 1] + diagonal);
                }
                d[i] = v;
            }
        return d;
    }

    float[] BuildHeights()
    {
        var h = new float[_hw * _hh]; var sand = new float[h.Length]; var rock = new float[h.Length]; var pad = new float[h.Length];
        Parallel.For(0, _hh, y =>
        {
            for (int x = 0; x < _hw; x++)
            {
                double u = _u0 + (x + .5) / HeightPerMetre, v = _v0 + (y + .5) / HeightPerMetre;
                int i = y * _hw + x;
                h[i] = _a.Field is { } f ? (float)((f.Sample(_a.BackTee + _side * u + _forward * v) - _a.GreenHeightMetres) * HeightScale) : 0;
                switch (SurfaceAt(u, v)) { case Ground.Bunker: sand[i] = 1; break; case Ground.Rock: rock[i] = 1; break; case Ground.Green or Ground.Tee: pad[i] = 1; break; }
            }
        });
        // Bunkers sink below a small raised lip, outcrops stand proud, greens and tees sit up a little: drawn, not measured.
        var lip = Blur(sand, _hw, _hh, 3); var floor = Blur(sand, _hw, _hh, 9); rock = Blur(rock, _hw, _hh, 4); pad = Blur(pad, _hw, _hh, 3);
        for (int i = 0; i < h.Length; i++)
            h[i] += -1.5f * Smooth(.35f, .95f, lip[i]) - .8f * Smooth(.5f, 1, floor[i])
                + .55f * Smooth(.05f, .35f, lip[i]) * (1 - Smooth(.35f, .6f, lip[i]))
                + rock[i] * (2.2f + 1.6f * Noise(i % _hw * .07f, i / _hw * .07f)) + .35f * Smooth(.2f, .8f, pad[i]);
        // Water lies flat at the middle height of its shore.
        foreach (var body in _a.WaterBodies.Concat(_a.WaterWalls.Select(w => (IReadOnlyList<List<Vec2>>)[w])))
        {
            if (body.Count == 0 || body[0].Count < 3 || _a.Field is not { } f) continue;
            var shore = body[0].Select(p => (f.Sample(p) - _a.GreenHeightMetres) * HeightScale).OrderBy(z => z).ToList();
            float level = (float)shore[shore.Count / 2];
            var pts = body[0].Select(Local).ToList();
            int x0 = Math.Max(0, (int)((pts.Min(p => p.U) - _u0) * HeightPerMetre)), x1 = Math.Min(_hw - 1, (int)((pts.Max(p => p.U) - _u0) * HeightPerMetre));
            int y0 = Math.Max(0, (int)((pts.Min(p => p.V) - _v0) * HeightPerMetre)), y1 = Math.Min(_hh - 1, (int)((pts.Max(p => p.V) - _v0) * HeightPerMetre));
            if (x1 < x0 || y1 < y0) continue;
            // Eased over the bank, or the shore would step along the height grid.
            const int bank = 6;
            (x0, x1, y0, y1) = (Math.Max(0, x0 - bank), Math.Min(_hw - 1, x1 + bank), Math.Max(0, y0 - bank), Math.Min(_hh - 1, y1 + bank));
            int w = x1 - x0 + 1, n = y1 - y0 + 1;
            var ring = body[0]; var wet = new float[w * n];
            Parallel.For(y0, y1 + 1, y =>
            {
                for (int x = x0; x <= x1; x++)
                {
                    double u = _u0 + (x + .5) / HeightPerMetre, v = _v0 + (y + .5) / HeightPerMetre;
                    if (SurfaceAt(u, v) == Ground.Water && Geometry.Contains(ring, _a.BackTee + _side * u + _forward * v)) wet[(y - y0) * w + x - x0] = 1;
                }
            });
            wet = Blur(wet, w, n, 3);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y + y0) * _hw + x + x0;
                    h[i] += (level - h[i]) * Smooth(0, .4f, wet[y * w + x]);
                }
        }
        return h;
    }

    static float Bilinear(float[] a, int w, int h, double x, double y)
    {
        x = Math.Clamp(x, 0, w - 1.01); y = Math.Clamp(y, 0, h - 1.01);
        int i = (int)x, j = (int)y, o = j * w + i; float fx = (float)(x - i), fy = (float)(y - j);
        return (a[o] * (1 - fx) + a[o + 1] * fx) * (1 - fy) + (a[o + w] * (1 - fx) + a[o + w + 1] * fx) * fy;
    }

    /// <summary>The drawn height (m from the green's, <see cref="HeightScale"/> times true).</summary>
    public float HeightAt(double u, double v) => Bilinear(_height, _hw, _hh, (u - _u0) * HeightPerMetre - .5, (v - _v0) * HeightPerMetre - .5);

    float ShadeAt(double u, double v) => Bilinear(_shade, _hw, _hh, (u - _u0) * HeightPerMetre - .5, (v - _v0) * HeightPerMetre - .5);

    /// <summary>How strongly the land shows at a point, 0 (paper) to 1.</summary>
    public float FadeAt(double u, double v)
    {
        double x = (u - _u0) * FadePerMetre, y = (v - _v0) * FadePerMetre;
        return x < 0 || y < 0 || x >= _fw - 1 || y >= _fh - 1 ? 0 : Bilinear(_fade, _fw, _fh, x, y);
    }

    public Ground SurfaceAt(double u, double v)
    {
        double x = (u - _u0) * SurfacePerMetre, y = (v - _v0) * SurfacePerMetre;
        return x < 0 || y < 0 || x >= _sw || y >= _sh ? Ground.Paper : (Ground)_surface[(int)y * _sw + (int)x];
    }

    double MetresToLand(double u, double v)
    {
        double x = (u - _u0) * FadePerMetre, y = (v - _v0) * FadePerMetre;
        double off = Math.Max(Math.Max(0, Math.Max(-x, x - _fw + 1)), Math.Max(0, Math.Max(-y, y - _fh + 1)));
        int i = Math.Clamp((int)x, 0, _fw - 1), j = Math.Clamp((int)y, 0, _fh - 1);
        return Math.Max(_toLand[j * _fw + i] * .9, off) / FadePerMetre;
    }

    List<(double U, double V, double H)> LandEdge()
    {
        bool On(int x, int y) => _fade[y * _fw + x] > EdgeStrength;
        var edge = new List<(double, double, double)>();
        for (int y = 1; y < _fh - 1; y += 3)
            for (int x = 1; x < _fw - 1; x += 3)
                if (On(x, y) && !(On(x - 1, y) && On(x + 1, y) && On(x, y - 1) && On(x, y + 1)))
                {
                    double u = _u0 + (double)x / FadePerMetre, v = _v0 + (double)y / FadePerMetre;
                    edge.Add((u, v, HeightAt(u, v)));
                }
        return edge;
    }

    // ───────────────────────── plants and light ─────────────────────────

    /// <summary>
    /// The placed trees and bushes where the file puts them, and scatter groups and planted areas at made-up spots (the
    /// file doesn't hold the game's), kept off turf, sand and water and thinned where they'd pile up.
    /// </summary>
    List<Plant> FindPlants(Random rnd)
    {
        var all = new List<Plant>();
        void Add(Vec2 at, string path, double scale)
        {
            if (PlantSpecies.Of(path) is not { Kind: PlantKind.Tree or PlantKind.Bush } s) return;
            var (u, v) = Local(at);
            if (FadeAt(u, v) <= .3f || SurfaceAt(u, v) is not (Ground.Native or Ground.Rough or Ground.Waste)) return;
            float r = (float)((s.Kind == PlantKind.Tree ? 4.2 : 1.7) * Math.Clamp(scale, .6, 1.6));
            all.Add(new Plant(u, v, r, s.Kind == PlantKind.Bush ? PlantShape.Bush : s.Form == TreeForm.Conifer ? PlantShape.Conifer : PlantShape.Broadleaf, rnd.Next()));
        }
        foreach (var p in _a.Trees.Concat(_a.Scrub)) Add(p.Position, p.AssetPath, p.Scale);
        foreach (var g in _a.PlantGroups)
            for (int i = 0; i < g.Count; i++)
            {
                double turn = rnd.NextDouble() * Math.Tau, out_ = g.Radius * Math.Sqrt(rnd.NextDouble());
                Add(g.Centre + new Vec2(Math.Cos(turn) * out_, Math.Sin(turn) * out_), g.AssetPath, .8 + rnd.NextDouble() * .5);
            }
        foreach (var area in _a.PlantedAreas)
        {
            double x0 = area.Outline.Min(p => p.X), x1 = area.Outline.Max(p => p.X), z0 = area.Outline.Min(p => p.Z), z1 = area.Outline.Max(p => p.Z);
            // At most one plant per 9 m²: more would only be thinned away again.
            int n = (int)Math.Min(20000, (x1 - x0) * (z1 - z0) * Math.Min(area.FillPerSquareMetre, 1 / 9.0));
            for (int i = 0; i < n; i++)
            {
                var p = new Vec2(x0 + rnd.NextDouble() * (x1 - x0), z0 + rnd.NextDouble() * (z1 - z0));
                if (Geometry.Contains(area.Outline, p)) Add(p, area.AssetPath, .8 + rnd.NextDouble() * .5);
            }
        }
        // Biggest first; a plant mostly inside another's crown is dropped (looked up by 10 m squares).
        var kept = new List<Plant>(); var squares = new Dictionary<(int, int), List<Plant>>();
        foreach (var p in all.OrderByDescending(p => p.Radius))
        {
            int i = (int)Math.Floor(p.U / 10), j = (int)Math.Floor(p.V / 10); bool clear = true;
            for (int di = -1; di <= 1 && clear; di++)
                for (int dj = -1; dj <= 1 && clear; dj++)
                    if (squares.TryGetValue((i + di, j + dj), out var near)) clear = near.All(q => Distance(p.U, p.V, q.U, q.V) > (p.Radius + q.Radius) * .62);
            if (!clear) continue;
            kept.Add(p);
            if (!squares.TryGetValue((i, j), out var here)) squares[(i, j)] = here = [];
            here.Add(p);
        }
        return kept;
    }

    /// <summary>The sun stands at the page's upper left whichever side the camera is on, so the relief always reads the same way.</summary>
    (double U, double V, double Rise) Sun => (Math.Sin(Camera.Heading - 1.05), Math.Cos(Camera.Heading - 1.05), .62);

    float[] CastShadows()
    {
        var (su, sv, rise) = Sun;
        var s = new float[_hw * _hh];
        Parallel.For(0, _hh, y =>
        {
            for (int x = 0; x < _hw; x++)
            {
                double u = _u0 + (x + .5) / HeightPerMetre, v = _v0 + (y + .5) / HeightPerMetre; float z = _height[y * _hw + x] + .05f;
                for (double d = .4; d < 26; d *= 1.22)
                    if (HeightAt(u + su * d, v + sv * d) > z + d * rise) { s[y * _hw + x] = 1; break; }
            }
        });
        foreach (var p in _plants)
        {
            double r = p.Radius, length = p.Shape == PlantShape.Bush ? r : 2 * r, reach = r * 3.6;
            for (double y = -reach; y < reach; y += .25)
                for (double x = -reach; x < reach; x += .25)
                {
                    double along = -(x * su + y * sv), across = x * sv - y * su;
                    if (Math.Pow((along - length * .55) / (r * .9 + length * .55), 2) + Math.Pow(across / r, 2) >= 1) continue;
                    int i = (int)((p.U + x - _u0) * HeightPerMetre), j = (int)((p.V + y - _v0) * HeightPerMetre);
                    if (i >= 0 && j >= 0 && i < _hw && j < _hh) s[j * _hw + i] = 1;
                }
        }
        return Blur(s, _hw, _hh, 1);
    }

    // ───────────────────────── the picture ─────────────────────────

    /// <summary>Follows a page point's ray to the ground: what it lands on, where, and how far from the camera.</summary>
    (Ground Ground, double U, double V, double Away) Cast(ObliqueCamera cam, float x, float y)
    {
        var (du, dv, dh) = cam.Ray(x, y);
        var (cu, cv, ch) = cam.Eye;
        double t = (_high + 6 - ch) / dh, before = t, end = (_low - 2 - ch) / dh, across = Math.Sqrt(du * du + dv * dv);
        while (t < end)
        {
            double u = cu + du * t, v = cv + dv * t, h = ch + dh * t;
            if (FadeAt(u, v) > EdgeStrength)
            {
                float ground = HeightAt(u, v);
                if (h <= ground)
                {
                    double lo = before, hi = t;
                    for (int k = 0; k < 9; k++)
                    {
                        double m = (lo + hi) / 2, mu = cu + du * m, mv = cv + dv * m;
                        if (FadeAt(mu, mv) > EdgeStrength && ch + dh * m <= HeightAt(mu, mv)) hi = m; else lo = m;
                    }
                    u = cu + du * hi; v = cv + dv * hi;
                    // In through the land's cut edge rather than its top: that is paper.
                    bool side = FadeAt(cu + du * lo, cv + dv * lo) <= EdgeStrength && HeightAt(u, v) - (ch + dh * hi) > .05;
                    return (side ? Ground.Paper : SurfaceAt(u, v), u, v, hi);
                }
                before = t; t += Math.Max(.12, (h - ground) / (-dh + 1.3 * across));
            }
            else { before = t; t += Math.Max(.2, MetresToLand(u, v) / across * .8); }
        }
        return (Ground.Paper, 0, 0, double.MaxValue);
    }

    /// <summary>How much turf and sand a camera sees on a coarse grid (the green counts four times), less what trees hide.</summary>
    double Shows(ObliqueCamera cam, SKRect box)
    {
        const float step = 4;
        int rows = (int)(box.Height / step), cols = (int)(box.Width / step);
        var seen = new int[rows];
        Parallel.For(0, rows, y =>
        {
            for (int x = 0; x < cols; x++)
                seen[y] += Cast(cam, box.Left + (x + .5f) * step, box.Top + (y + .5f) * step).Ground switch
                { Ground.Green => 5, Ground.Fairway or Ground.Bunker or Ground.Waste or Ground.Tee => 1, _ => 0 };
        });
        double hidden = 0;
        foreach (var p in _plants.Where(p => p.Shape != PlantShape.Bush))
            if (SurfaceAt(p.U + Math.Sin(cam.Heading) * p.Radius * 2.2, p.V + Math.Cos(cam.Heading) * p.Radius * 2.2) is Ground.Fairway or Ground.Green or Ground.Bunker)
                hidden += Math.Pow(2 * p.Radius * cam.UnitsPerMetre(p.U, p.V, HeightAt(p.U, p.V)) / step, 2);
        return seen.Sum() - hidden;
    }

    static readonly (Ground Ground, string Lit, string Dark)[] Paints =
    [
        (Ground.Paper, "#f2efe8", "#f2efe8"), (Ground.Native, "#c9b878", "#6f7038"), (Ground.Rough, "#4f9a45", "#12472c"),
        (Ground.Fairway, "#b9d86a", "#4f8a35"), (Ground.Collar, "#8fc257", "#3f7d35"), (Ground.Green, "#dceca0", "#8fb553"),
        (Ground.Bunker, "#fbf8ef", "#a99c86"), (Ground.Waste, "#ecdfbd", "#a78f60"), (Ground.Tee, "#cfe58a", "#7ea345"),
        (Ground.Water, "#4a7fb5", "#1c3f6e"), (Ground.Path, "#d8d2c6", "#8f887c"), (Ground.Rock, "#b9b4aa", "#5f5a58"),
    ];
    static readonly SKColor[] Lit = Paints.Select(p => SKColor.Parse(p.Lit)).ToArray(), Dark = Paints.Select(p => SKColor.Parse(p.Dark)).ToArray();

    /// <summary>The stone paper at a page point, softly clouded.</summary>
    static (float R, float G, float B) PaperAt(float x, float y)
    {
        float k = (Noise(x * .006f + 9, y * .011f) * .5f + Noise(x * .03f, y * .05f) * .3f + Noise(x * .9f, y * .9f) * .2f - .5f) * 17;
        return (242 + k, 239 + k, 232 + k);
    }

    (float R, float G, float B) Paint(Ground g, double u, double v, float px, float py)
    {
        var paper = PaperAt(px, py);
        if (g == Ground.Paper) return paper;
        const double e = .35;
        float gu = (HeightAt(u + e, v) - HeightAt(u - e, v)) / (float)(2 * e), gv = (HeightAt(u, v + e) - HeightAt(u, v - e)) / (float)(2 * e);
        var (su, sv, rise) = Sun;
        float norm = (float)Math.Sqrt(1 + rise * rise), light = (float)(-gu * su - gv * sv + rise) / MathF.Sqrt(1 + gu * gu + gv * gv) / norm;
        float tone = Math.Clamp(.62f + (light - (float)rise / norm) * 2.2f, .08f, 1) * (1 - .62f * ShadeAt(u, v));
        float U = (float)u, V = (float)v;
        float coarse = Noise(U * 2.6f, V * 2.6f) - .5f, fine = Noise(U * 6.1f + 31, V * 6.1f) - .5f, broad = Noise(U * .035f + 7, V * .035f) - .5f;
        float Mown(double width, double edge) => (float)Math.Clamp(Math.Sin((u * _mowCos - v * _mowSin) / width * Math.PI) * edge, -1, 1);
        tone = g switch
        {
            Ground.Fairway => tone + Mown(7.5, 2.2) * .11f + broad * .16f + fine * .05f,
            Ground.Tee => tone + .08f,
            Ground.Green => tone + Mown(2.2, 2) * .035f + broad * .10f,
            Ground.Rough or Ground.Collar => tone + coarse * .22f + fine * .26f + broad * .22f,
            Ground.Native => tone + coarse * .34f + fine * .36f + broad * .4f,
            Ground.Water => .42f + (Noise(U * .35f, V * 1.6f) - .5f) * .75f + broad * .3f,
            _ => tone + fine * .10f + coarse * .07f,
        };
        tone = Math.Clamp(tone, 0, 1.08f);
        SKColor lo = Dark[(int)g], hi = Lit[(int)g];
        float strength = Strength(u, v);
        float Mix(float p, byte d, byte l) => p + (d + (l - d) * tone - p) * strength;
        return (Mix(paper.R, lo.Red, hi.Red), Mix(paper.G, lo.Green, hi.Green), Mix(paper.B, lo.Blue, hi.Blue));
    }

    float Strength(double u, double v) => Smooth(.05f, .62f, FadeAt(u, v));

    /// <summary>How dark the soft line round a surface is (of 255), and how wide; the bigger of two neighbours' lines wins.</summary>
    static (int Rank, float Dark, float Width) Edge(Ground g) => g switch
    {
        Ground.Bunker => (7, 78, 1.35f), Ground.Water => (6, 70, 1.3f), Ground.Green => (5, 62, 1.3f), Ground.Tee or Ground.Rock => (4, 52, 1.1f),
        Ground.Fairway or Ground.Path => (2, 34, .8f), Ground.Waste => (1, 0, 0), _ => (0, 0, 0),
    };

    /// <summary>A painted view: the picture, and what each of its pixels shows and how far off it is.</summary>
    public sealed record View(SKBitmap Picture, byte[] Ground, float[] Away, ObliqueCamera Camera, SKRect Page, float Scale)
    {
        (int X, int Y) Pixel(SKPoint p) => ((int)((p.X - Page.Left) * Scale), (int)((p.Y - Page.Top) * Scale));

        /// <summary>Whether land shows at a page point (false on bare paper; true off the picture, so type keeps off both).</summary>
        public bool Land(SKPoint p)
        {
            var (x, y) = Pixel(p);
            return x < 0 || y < 0 || x >= Picture.Width || y >= Picture.Height || Ground[y * Picture.Width + x] != 0;
        }

        /// <summary>Whether a point of the scene is in sight, not behind a rise.</summary>
        public bool Sees(double u, double v, double h)
        {
            var (x, y) = Pixel(Camera.Page(u, v, h));
            if (x < 0 || y < 0 || x >= Picture.Width || y >= Picture.Height) return false;
            int i = y * Picture.Width + x;
            return Ground[i] == 0 || Away[i] > Camera.Away(u, v, h) - 4;
        }
    }

    /// <summary>
    /// Paints a rectangle of the page at <paramref name="scale"/> pixels a unit, four rays a pixel. It works in bands of
    /// rows side by side, so a page never holds more than a few bands of rays.
    /// </summary>
    public View PaintView(ObliqueCamera cam, SKRect page, float scale)
    {
        const int rays = 2, bandRows = 32;
        int w = (int)Math.Round(page.Width * scale), h = (int)Math.Round(page.Height * scale), rw = w * rays;
        float unit = 1 / (scale * rays), pen = scale * rays;
        int reach = (int)Math.Ceiling(1.7f * pen);
        var near = new List<(int X, int Y, float D)>();
        for (int y = -reach; y <= reach; y++)
            for (int x = -reach; x <= reach; x++)
                if (MathF.Sqrt(x * x + y * y) is var d && d > 0 && d <= 1.35f * pen + .3f) near.Add((x, y, d));
        var picture = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque));
        var pixels = new byte[w * h * 4]; var kinds = new byte[w * h]; var away = new float[w * h];
        Parallel.For(0, (h + bandRows - 1) / bandRows, band =>
        {
            int top = band * bandRows, rows = Math.Min(bandRows, h - top), rh = rows * rays + 2 * reach;
            var ground = new byte[rw * rh]; var far = new float[rw * rh]; var colour = new (float R, float G, float B)[rw * rh]; var strength = new float[rw * rh];
            for (int y = 0; y < rh; y++)
                for (int x = 0; x < rw; x++)
                {
                    float px = page.Left + (x + .5f) * unit, py = page.Top + (top * rays - reach + y + .5f) * unit;
                    var hit = Cast(cam, px, py);
                    int i = y * rw + x;
                    ground[i] = (byte)hit.Ground; far[i] = (float)hit.Away;
                    if (y < reach || y >= rh - reach) continue;
                    colour[i] = Paint(hit.Ground, hit.U, hit.V, px, py);
                    strength[i] = hit.Ground == Ground.Paper ? 0 : Strength(hit.U, hit.V);
                }
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < w; x++)
                {
                    float r = 0, g = 0, b = 0;
                    for (int j = 0; j < rays; j++)
                        for (int k = 0; k < rays; k++)
                        {
                            int rx = x * rays + k, ry = reach + y * rays + j, i = ry * rw + rx;
                            var me = Edge((Ground)ground[i]); int rank = -1; float dark = 0;
                            if (strength[i] > 0)
                                foreach (var (ox, oy, d) in near)
                                {
                                    int nx = rx + ox; if (nx < 0 || nx >= rw) continue;
                                    int n = (ry + oy) * rw + nx; if (ground[n] == 0) continue;
                                    var other = Edge((Ground)ground[n]);
                                    if (other.Rank == me.Rank) { if (rank < 2 && d <= pen * .8f && Math.Abs(far[n] - far[i]) > 5) (rank, dark) = (2, 34); continue; }
                                    var line = other.Rank > me.Rank ? other : me;
                                    if (line.Rank > rank && d <= line.Width * pen + .3f) (rank, dark) = (line.Rank, line.Dark);
                                }
                            float keep = 1 - dark / 255 * strength[i] * strength[i];
                            r += colour[i].R * keep; g += colour[i].G * (1 - (1 - keep) * .92f); b += colour[i].B * keep;
                        }
                    int o = (top + y) * w + x, at = (reach + y * rays) * rw + x * rays; const float share = 1f / (rays * rays);
                    pixels[o * 4] = (byte)Math.Clamp(b * share, 0, 255); pixels[o * 4 + 1] = (byte)Math.Clamp(g * share, 0, 255);
                    pixels[o * 4 + 2] = (byte)Math.Clamp(r * share, 0, 255); pixels[o * 4 + 3] = 255;
                    kinds[o] = ground[at]; away[o] = far[at];
                }
        });
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, picture.GetPixels(), pixels.Length);
        var view = new View(picture, kinds, away, cam, page, scale);
        using (var c = new SKCanvas(picture))
        {
            c.Scale(scale); c.Translate(-page.Left, -page.Top);
            foreach (var p in _plants.OrderByDescending(p => cam.Away(p.U, p.V, 0)))
            {
                double ground = HeightAt(p.U, p.V);
                if (view.Sees(p.U, p.V, ground + p.Radius)) DrawPlant(c, cam.Page(p.U, p.V, ground), (float)cam.UnitsPerMetre(p.U, p.V, ground) * p.Radius, p);
            }
        }
        return view;
    }

    static readonly SKColor[][] Leaves = new string[][]
    {
        ["#0f2f26", "#1d4a36", "#2f6a47", "#5c9060"],   // conifers
        ["#23301a", "#46552a", "#738040", "#a9ad68"], ["#1a3320", "#345a2f", "#5c8544", "#93b066"], ["#1f2f1c", "#3d5a30", "#66804a", "#9fae74"],
    }.Select(p => p.Select(SKColor.Parse).ToArray()).ToArray();

    /// <summary>Painted foliage: a dark mass of leaf dabs, then lighter dabs gathering toward the light at the upper left.</summary>
    static void DrawPlant(SKCanvas c, SKPoint foot, float r, Plant plant)
    {
        var rnd = new Random(plant.Seed);
        bool conifer = plant.Shape == PlantShape.Conifer, bush = plant.Shape == PlantShape.Bush;
        var palette = conifer ? Leaves[0] : Leaves[1 + rnd.Next(3)];
        float tall = bush ? 1 : conifer ? 3.4f : 2.7f, middle = foot.Y - r * tall * (bush ? .45f : .58f), half = r * tall * (bush ? .5f : .44f), wide = r * (conifer ? 1.6f : 1.05f);
        using var paint = new SKPaint { IsAntialias = true };
        if (!bush) { paint.Color = SKColor.Parse("#4a3a2a"); c.DrawRect(foot.X - r * .1f, middle, r * .2f, foot.Y - middle, paint); }
        int dabs = (int)Math.Clamp(r * r * 1.1f, 26, 170);
        for (int layer = 0; layer < 4; layer++)
        {
            paint.Color = palette[layer].WithAlpha((byte)(layer == 0 ? 235 : 215));
            for (int i = 0; i < dabs * (1 - .18f * layer); i++)
            {
                float up = (float)rnd.NextDouble(), across = (float)rnd.NextDouble() * 2 - 1;
                float reach = conifer ? (1 - up) * .5f + .06f : MathF.Sqrt(Math.Max(0, 1 - (2 * up - 1) * (2 * up - 1)));
                float lit = -across * .55f + (2 * up - 1) * .85f;
                if (layer > 0 && lit < -.35f + layer * .33f + ((float)rnd.NextDouble() - .5f) * .7f) continue;
                float dab = Math.Max(.7f, r * (layer == 0 ? .24f : .17f - .018f * layer) * (.7f + (float)rnd.NextDouble() * .7f));
                c.Save();
                c.Translate(foot.X + across * reach * wide, middle + half - 2 * half * up);
                c.RotateDegrees(rnd.Next(180));
                c.DrawOval(0, 0, dab * 1.25f, dab * .8f, paint);
                c.Restore();
            }
        }
    }

    // ───────────────────────── helpers ─────────────────────────

    static float Smooth(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }

    static float Hash(int x, int y)
    {
        unchecked { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffff) / 65535f; }
    }

    static float Noise(float x, float y)
    {
        int i = (int)MathF.Floor(x), j = (int)MathF.Floor(y); float fx = x - i, fy = y - j;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        return (Hash(i, j) * (1 - fx) + Hash(i + 1, j) * fx) * (1 - fy) + (Hash(i, j + 1) * (1 - fx) + Hash(i + 1, j + 1) * fx) * fy;
    }

    /// <summary>Two box blurs of radius <paramref name="r"/>, reading nothing past the edges.</summary>
    static float[] Blur(float[] a, int w, int h, int r)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            var src = a; var across = new float[a.Length]; var down = new float[a.Length];
            Parallel.For(0, h, y =>
            {
                float s = 0;
                for (int x = -r; x < w; x++)
                {
                    if (x + r < w) s += src[y * w + x + r];
                    if (x - r - 1 >= 0) s -= src[y * w + x - r - 1];
                    if (x >= 0) across[y * w + x] = s / (2 * r + 1);
                }
            });
            Parallel.For(0, w, x =>
            {
                float s = 0;
                for (int y = -r; y < h; y++)
                {
                    if (y + r < h) s += across[(y + r) * w + x];
                    if (y - r - 1 >= 0) s -= across[(y - r - 1) * w + x];
                    if (y >= 0) down[y * w + x] = s / (2 * r + 1);
                }
            });
            a = down;
        }
        return a;
    }
}

/// <summary>
/// A camera above and behind the tee, off to one side of the line of play and looking down the hole. It is framed so that
/// a set of points fills a box on the page.
/// </summary>
public sealed class ObliqueCamera
{
    /// <summary>How far off the line of play the camera looks, and how far down (radians): 33° and 36°.</summary>
    public const double Turn = 33 * Math.PI / 180, Tilt = 36 * Math.PI / 180;

    readonly (double U, double V, double H) _ahead, _right, _up;
    readonly double _focal, _x, _y;

    public (double U, double V, double H) Eye { get; }

    /// <summary>The way it looks, clockwise from the line to the green: positive from the player's left.</summary>
    public double Heading { get; }

    public ObliqueCamera(double heading, (double U, double V, double H) at, double metresOff, double tilt, IReadOnlyList<(double U, double V, double H)> frame, SKRect box)
    {
        Heading = heading;
        double c = Math.Cos(tilt), s = Math.Sin(tilt);
        _ahead = (c * Math.Sin(heading), c * Math.Cos(heading), -s);
        _right = (Math.Cos(heading), -Math.Sin(heading), 0);
        _up = (s * Math.Sin(heading), s * Math.Cos(heading), c);
        Eye = (at.U - _ahead.U * metresOff, at.V - _ahead.V * metresOff, at.H - _ahead.H * metresOff);
        double x0 = double.MaxValue, x1 = double.MinValue, y0 = double.MaxValue, y1 = double.MinValue;
        foreach (var p in frame)
        {
            var (x, y, z) = From(p.U, p.V, p.H);
            x0 = Math.Min(x0, x / z); x1 = Math.Max(x1, x / z); y0 = Math.Min(y0, y / z); y1 = Math.Max(y1, y / z);
        }
        _focal = Math.Min(box.Width / (x1 - x0), box.Height / (y1 - y0));
        _x = box.MidX - _focal * (x0 + x1) / 2; _y = box.MidY + _focal * (y0 + y1) / 2;
    }

    (double X, double Y, double Z) From(double u, double v, double h)
    {
        double a = u - Eye.U, b = v - Eye.V, c = h - Eye.H;
        return (a * _right.U + b * _right.V, a * _up.U + b * _up.V + c * _up.H, a * _ahead.U + b * _ahead.V + c * _ahead.H);
    }

    public SKPoint Page(double u, double v, double h) { var (x, y, z) = From(u, v, h); return new((float)(_x + _focal * x / z), (float)(_y - _focal * y / z)); }

    /// <summary>Metres from the camera.</summary>
    public double Away(double u, double v, double h) { var (x, y, z) = From(u, v, h); return Math.Sqrt(x * x + y * y + z * z); }

    public double UnitsPerMetre(double u, double v, double h) => _focal / From(u, v, h).Z;

    /// <summary>The direction (unit) a page point looks along.</summary>
    public (double U, double V, double H) Ray(float px, float py)
    {
        double x = (px - _x) / _focal, y = (_y - py) / _focal;
        double u = _ahead.U + _right.U * x + _up.U * y, v = _ahead.V + _right.V * x + _up.V * y, h = _ahead.H + _up.H * y;
        double l = Math.Sqrt(u * u + v * v + h * h);
        return (u / l, v / l, h / l);
    }
}
