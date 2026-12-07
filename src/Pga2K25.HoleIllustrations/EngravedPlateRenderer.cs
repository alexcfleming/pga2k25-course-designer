using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.HoleIllustrations;

/// <summary>
/// The Engraved look, inspired by engraved hole maps: an 11 × 14 in portrait plate, green at the top, the hole laid on
/// sandy dune ground speckled with dry marks and dark scrub. The turf is built from thousands of long pen strokes that
/// run along the line of play and turn to follow the ground's contours where it slopes, toned in light and dark streaks
/// with olive-brown earth, swirling round the green; sand is pale cream with a soft edge; paths are a fine double line.
/// A framed cartouche, bottom left, carries the course, hole, yards, par and the architect. Every chance it takes is
/// seeded from the hole, so a plate renders the same pixels each time.
/// </summary>
public sealed class EngravedPlateRenderer : IPlateRenderer
{
    public const string StyleCredit = "Inspired by engraved hole maps";

    /// <summary>11 × 14 in portrait, in units of 1/100 in.</summary>
    public const float PageWidth = 1100, PageHeight = 1400;
    public SKSize PageSize => new(PageWidth, PageHeight);

    const float R = PlateLayout.RasterScale;
    static readonly SKColor Paper = SKColor.Parse("#E9DEC3"), Ink = SKColor.Parse("#2B2A22"), Sand = SKColor.Parse("#F1E8D2");
    static readonly SKColor Speck = SKColor.Parse("#4E4A38"), Blue = SKColor.Parse("#2F3B57"), Panel = SKColor.Parse("#EFE6CF"), Frame = SKColor.Parse("#5B5240");
    static readonly SKColor Water = SKColor.Parse("#3D4C66");
    static readonly SKColor[] Tones = new[] { "#344820", "#3E5525", "#4A622C", "#577035", "#657C3F", "#74884A", "#86985A" }.Select(SKColor.Parse).ToArray();
    static readonly SKColor[] Earth = new[] { "#6B6538", "#786C44", "#5A5632", "#6E5F3C" }.Select(SKColor.Parse).ToArray();
    static readonly SKColor[] GreenSwirl = new[] { "#6F8E48", "#7C9C54", "#89A862", "#62803F", "#96B26E" }.Select(SKColor.Parse).ToArray();

    readonly IllustrationOptions _o;
    readonly SKTypeface _serif, _italic;

    public EngravedPlateRenderer(IllustrationOptions options, IProgress<string>? log = null)
    {
        _o = options;
        string dir = Path.Combine(AppContext.BaseDirectory, "fonts", "lora");
        string regular = Path.Combine(dir, "Lora[wght].ttf"), italic = Path.Combine(dir, "Lora-Italic[wght].ttf");
        _serif = File.Exists(regular) ? SKTypeface.FromFile(regular) : SKTypeface.FromFamilyName("Georgia");
        _italic = File.Exists(italic) ? SKTypeface.FromFile(italic) : SKTypeface.FromFamilyName("Georgia", SKFontStyle.Italic);
        if (!File.Exists(regular)) log?.Report("Hole illustrations: Lora isn't bundled; setting the Engraved cartouche in Georgia.");
    }

    public void Dispose() { _serif.Dispose(); _italic.Dispose(); }

    /// <summary>Called with each turf shape as it is settled, in raster pixels: "fairway", "rough", "green", "tee band", "tee pads" and "turf" (the whole body).</summary>
    public Action<string, SKPath>? OnShape { get; set; }

    /// <summary>World → page: play runs up the page, the hole fitted to about 86% of the page height, a little right of centre.</summary>
    public sealed class PortraitFit : IPlateProjection
    {
        readonly MapProjection _turn;
        readonly double _latMid;
        readonly float _cx, _yTee;
        public float UnitsPerMetre { get; }

        public PortraitFit(HoleAnalysis a, IEnumerable<Vec2> extent)
        {
            _turn = MapProjection.Place(a.RotationDegrees, a.BackTee, 1f, new SKPoint(0, 0));
            var pts = extent.Select(p => _turn.Map(p)).ToList();
            double latMin = pts.Min(p => p.X), latMax = pts.Max(p => p.X), up = pts.Max(p => -p.Y), down = Math.Max(0, pts.Max(p => p.Y));
            _latMid = (latMin + latMax) / 2;
            UnitsPerMetre = (float)Math.Min(PageHeight * 0.86 / (up + down + 40), PageWidth * 0.7 / (latMax - latMin + 60));
            _cx = PageWidth * 0.55f;
            _yTee = PageHeight * 0.5f + (float)(up + down) * UnitsPerMetre / 2 - (float)down * UnitsPerMetre;
        }

        public SKPoint Page(Vec2 w)
        {
            var m = _turn.Map(w);
            return new SKPoint(_cx + (float)(m.X - _latMid) * UnitsPerMetre, _yTee + m.Y * UnitsPerMetre);
        }

        public SKPoint Pixel(Vec2 w) { var p = Page(w); return new SKPoint(p.X * R, p.Y * R); }

        /// <summary>The cartouche sits bottom right when the turf leaves that corner clearer (set by the render).</summary>
        public bool CartoucheRight { get; internal set; }

        /// <summary>How far (page units) the cartouche is raised from the bottom margin to stay clear of the turf.</summary>
        public float CartoucheLift { get; internal set; }
    }

    const float CartoucheW = 360;

    /// <summary>The cartouche's lines: the course, the hole's name when there is one, hole, yards, par, the architect.</summary>
    List<(string Text, float Size, SKTypeface Face)> CartoucheLines(string courseName, HoleAnalysis a, string? holeName)
    {
        var lines = new List<(string, float, SKTypeface)> { (courseName, 30, _serif) };
        if (!string.IsNullOrWhiteSpace(holeName)) lines.Add((holeName.Trim(), 18, _italic));
        lines.Add(($"Hole {a.Hole.Number}", 22, _serif));
        lines.Add(($"{a.LengthYards} Yards", 22, _serif));
        lines.Add(($"Par {a.Hole.Par}", 22, _serif));
        if (!string.IsNullOrWhiteSpace(_o.Credit)) lines.Add(($"Architect: {_o.Credit.Trim()}", 19, _serif));
        return lines;
    }

    float CartoucheHeight(string? holeName) =>
        40 + 30 * 1.5f + (string.IsNullOrWhiteSpace(holeName) ? 0 : 18 * 1.5f) + 3 * 22 * 1.5f + (string.IsNullOrWhiteSpace(_o.Credit) ? 0 : 19 * 1.5f);

    /// <summary>A bottom-corner box for the cartouche, in page units, raised by <paramref name="lift"/>.</summary>
    static SKRect CartoucheBox(bool right, float height, float lift = 0) =>
        right ? new SKRect(PageWidth - 50 - CartoucheW, PageHeight - 50 - height - lift, PageWidth - 50, PageHeight - 50 - lift)
              : new SKRect(50, PageHeight - 50 - height - lift, 50 + CartoucheW, PageHeight - 50 - lift);

    /// <summary>How much of a page box the turf (raster pixels) covers, sampled on a coarse grid.</summary>
    static int Overlap(SKPath turfPx, SKRect pageBox)
    {
        int hits = 0;
        for (float x = pageBox.Left; x <= pageBox.Right; x += 10)
            for (float y = pageBox.Top; y <= pageBox.Bottom; y += 10)
                if (turfPx.Contains(x * R, y * R)) hits++;
        return hits;
    }

    int Seed(HoleAnalysis a)
    {
        unchecked
        {
            uint h = 2166136261;
            foreach (int v in new[] { a.Hole.Number, (int)Math.Round(a.BackTee.X * 10), (int)Math.Round(a.BackTee.Z * 10), _o.SeedOffset, 0x6e67 })
                for (int b = 0; b < 4; b++) { h ^= (byte)(v >> (8 * b)); h *= 16777619; }
            return (int)(h & 0x7fffffff);
        }
    }

    public Plate Render(HoleAnalysis a, string? holeName = null, WasteShapes? waste = null)
    {
        var rnd = new Random(Seed(a));
        bool Own(List<Vec2> s) => !a.Foreign.Contains(s) && s.Count >= 3;
        var extent = a.Route.Concat(a.TeeSets.Select(t => t.Tee)).Concat(a.Greens.Where(Own).SelectMany(g => g));
        var proj = new PortraitFit(a, extent);
        int w = (int)(PageWidth * R), h = (int)(PageHeight * R);
        float ppm = proj.UnitsPerMetre * R, ppy = (float)(ppm * HoleAnalysis.Yard);
        SKPath P(IReadOnlyList<Vec2> pts) { using var b = new SKPathBuilder(); b.MoveTo(proj.Pixel(pts[0])); foreach (var q in pts.Skip(1)) b.LineTo(proj.Pixel(q)); b.Close(); return b.Detach(); }

        // Page ↔ world as an affine map, for the ground's slope under a pixel.
        var o = proj.Pixel(a.BackTee); var ex = proj.Pixel(a.BackTee + new Vec2(1, 0)); var ez = proj.Pixel(a.BackTee + new Vec2(0, 1));
        float ax = ex.X - o.X, ay = ex.Y - o.Y, bx = ez.X - o.X, by = ez.Y - o.Y, det = ax * by - ay * bx;
        Vec2 Unpx(SKPoint p) { float qx = p.X - o.X, qy = p.Y - o.Y; return a.BackTee + new Vec2((qx * by - qy * bx) / det, (ax * qy - ay * qx) / det); }

        var route = a.Route.Select(proj.Pixel).ToList();
        SKPath Band(IReadOnlyList<SKPoint> along, float yards)
        {
            var band = new SKPath();
            if (along.Count < 2) return band;
            using var st = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = yards * ppy, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
            using var line = new SKPath();
            line.MoveTo(along[0]);
            foreach (var q in along.Skip(1)) line.LineTo(q);
            st.GetFillPath(line, band);
            return band;
        }
        // Turf, as in the 4.9 Charcoal plate: fairways and the green whole, as their splines outline them (a fairway
        // mostly by another hole's line is left out, not cut); rough within 35 yds of the line, with the slivers (under 5 yds
        // wide) and specks that cut leaves dropped; a narrow neck of rough the course draws is kept. Rough drawn round the tees stays, even off the line: the tee pads sit on it.
        var teePixels = a.TeeSets.Select(t => proj.Pixel(t.Tee)).ToList();
        // The rough's reach: 35 yds either side of the line, and 18 yds round every tee (a tee can stand well off the line).
        using var lineBand = Band(route, 70);
        using var corridor = InkLines.Union([new SKPath(lineBand), .. teePixels.Select(t => { var d = new SKPath(); d.AddCircle(t.X, t.Y, 18 * ppy); return d; })]);
        using var wide = Band(route, 130);
        using var green = InkLines.Union(a.Greens.Where(Own).Select(P));
        using var rough = InkLines.Union(a.Rough.Where(Own).Select(P));
        using var roughReach = rough.IsEmpty || corridor.IsEmpty ? new SKPath() : rough.Op(corridor, SKPathOp.Intersect) ?? new SKPath();
        using var roughOpen = CharcoalPlateRenderer.Open(roughReach, 2.5f * ppy);
        using var roughNear = CharcoalPlateRenderer.DropSpecks(roughOpen, 20 * ppy);
        using var fairNear = InkLines.Union(a.Fairways.Where(Own).Where(f => CharcoalPlateRenderer.ShowsFairway(f, a.Route)).Select(P));
        // A pale band from the tees to where play reaches the fairway (or rough), under the turf; none across water or onto a green.
        using var water = InkLines.Union(a.Water.Where(Own).Concat(a.WaterBodies.SelectMany(b => b).Where(s => s.Count >= 3)).Select(P));
        using var teeBand = CharcoalPlateRenderer.TeeBand(route, teePixels, [fairNear, roughNear], [green, water], 6 * ppy, 20 * ppy, ppy, new Random(Seed(a) + 7));
        using var turfAll = InkLines.Union([new SKPath(roughNear), new SKPath(fairNear), new SKPath(green)]);
        using var pageBox = new SKPath();
        pageBox.AddRect(new SKRect(30 * R, 30 * R, w - 30 * R, h - 30 * R));
        using var turf = turfAll.Op(pageBox, SKPathOp.Intersect) ?? new SKPath(turfAll);
        // Everything drawn as the hole (turf, tee band, tee pads): scrub keeps off it and the cartouche keeps clear of it.
        var pads = TeePads(a, proj, ppm);
        OnShape?.Invoke("fairway", fairNear);
        OnShape?.Invoke("rough", roughNear);
        OnShape?.Invoke("green", green);
        OnShape?.Invoke("tee band", teeBand);
        using (var padsPath = new SKPath()) { foreach (var pad in pads) padsPath.AddPath(pad); OnShape?.Invoke("tee pads", padsPath); }
        OnShape?.Invoke("turf", turf);
        using var kept = InkLines.Union([new SKPath(turf), new SKPath(teeBand), .. pads.Select(p => new SKPath(p))]);
        // The cartouche goes in whichever bottom corner the turf leaves clearer.
        // In each bottom corner, slide the cartouche up until it's clear of the turf; take the corner where it sits lowest.
        // Nowhere clear below mid-page: the bottom corner the turf covers least.
        float boxH = CartoucheHeight(holeName);
        (bool Right, float Lift)? best = null;
        foreach (bool side in new[] { false, true })
            for (float lift = 0; lift <= PageHeight * 0.45f; lift += 20)
                if (Overlap(kept, CartoucheBox(side, boxH, lift)) == 0)
                {
                    if (best is null || lift < best.Value.Lift) best = (side, lift);
                    break;
                }
        best ??= (Overlap(kept, CartoucheBox(false, boxH)) > Overlap(kept, CartoucheBox(true, boxH)), 0);
        (proj.CartoucheRight, proj.CartoucheLift) = best.Value;
        double wasteM2 = _o.WasteThresholdSqYd * HoleAnalysis.Yard * HoleAnalysis.Yard;
        var sand = a.Bunkers.Where(Own).Select(b => (Path: P(b), Waste: Geometry.Area(b) > wasteM2)).ToList();
        foreach (var s in (waste ?? WasteShapes.None).Areas.Where(s => s.Count >= 3)) sand.Add((P(s), true));

        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var c = surface.Canvas;
        c.Clear(Paper);
        int seed = Seed(a);

        Ground(c, w, h, rnd, seed);
        Scrub(c, a, proj, kept, w, h, rnd);
        WaterHatch(c, a, P, Own);
        Paths(c, a, proj);
        SandAreas(c, sand, wide);
        TeeBandStrokes(c, teeBand, route, new Random(seed + 11));
        Turf(c, a, proj, turf, green, fairNear, sand, Unpx, rnd);
        if (turf.IsEmpty) LineOfPlay(c, route);
        using (var line = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 3.4f, Color = Ink.WithAlpha(215), PathEffect = SKPathEffect.CreateDiscrete(10, 1.6f, (uint)(seed % 1000)) })
        {
            c.DrawPath(turf, line);
            c.Save(); c.ClipPath(wide, antialias: true);
            foreach (var (sp, _) in sand) c.DrawPath(sp, line);
            c.Restore();
            line.Color = Ink.WithAlpha(200);
            line.StrokeWidth = 3.0f;
            c.DrawPath(green, line);
        }
        TeePadStrokes(c, pads, new Random(seed + 13), seed);
        foreach (var pad in pads) pad.Dispose();
        foreach (var (sp, _) in sand) sp.Dispose();

        using var snap = surface.Snapshot();
        var pixels = new SKBitmap(info);
        snap.ReadPixels(pixels.Info, pixels.GetPixels(), pixels.RowBytes, 0, 0);
        return new Plate
        {
            Analysis = a, Projection = proj, RulerTop = a.LengthYards, UnitsPerYard = (float)(proj.UnitsPerMetre * HoleAnalysis.Yard), HoleName = holeName,
            Art = SKImage.FromBitmap(pixels),
            Darkness = (x, y) =>
            {
                var col = pixels.GetPixel(x, y);
                return Math.Clamp(1 - (col.Red + col.Green + col.Blue) / (float)(Paper.Red + Paper.Green + Paper.Blue), 0, 1);
            },
        };
    }

    /// <summary>Sandy paper, mottled, with fine specks and short dry strokes everywhere.</summary>
    static void Ground(SKCanvas c, int w, int h, Random rnd, int seed)
    {
        using (var noise = SKShader.CreatePerlinNoiseFractalNoise(0.003f, 0.003f, 3, seed % 997))
        using (var cf = SKColorFilter.CreateColorMatrix([0, 0, 0, 0, 0.55f, 0, 0, 0, 0, 0.5f, 0, 0, 0, 0, 0.38f, 0.5f, 0, 0, 0, -0.18f]))
        using (var mott = new SKPaint { Shader = noise, ColorFilter = cf, BlendMode = SKBlendMode.Multiply })
            c.DrawRect(0, 0, w, h, mott);
        using var dot = new SKPaint { IsAntialias = true };
        using var dash = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeWidth = 1.2f };
        int count = (int)(w * (long)h / 154);
        for (int i = 0; i < count; i++)
        {
            float x = (float)rnd.NextDouble() * w, y = (float)rnd.NextDouble() * h;
            if (rnd.NextDouble() < 0.6)
            {
                dot.Color = Speck.WithAlpha((byte)(40 + rnd.Next(120)));
                c.DrawCircle(x, y, 0.8f + (float)Math.Pow(rnd.NextDouble(), 3) * 3.5f, dot);
            }
            else
            {
                dash.Color = Speck.WithAlpha((byte)(25 + rnd.Next(60)));
                double ang = rnd.NextDouble() * Math.PI; float l = 4 + (float)rnd.NextDouble() * 10;
                c.DrawLine(x, y, x + (float)Math.Cos(ang) * l, y + (float)Math.Sin(ang) * l, dash);
            }
        }
    }

    /// <summary>Dark scrub clumps from many small dabs: round the course's trees and bushes, and scattered over the dunes; a few blue-black.</summary>
    static void Scrub(SKCanvas c, HoleAnalysis a, PortraitFit proj, SKPath turf, int w, int h, Random rnd)
    {
        var at = a.Trees.Concat(a.Scrub).Select(t => proj.Pixel(t.Position)).ToList();
        for (int i = 0; i < 220; i++) at.Add(new SKPoint((float)rnd.NextDouble() * w, (float)rnd.NextDouble() * h));
        using var dab = new SKPaint { IsAntialias = true };
        var darks = new[] { SKColor.Parse("#2E2D24"), SKColor.Parse("#46452F") };
        foreach (var p in at)
        {
            bool blue = rnd.NextDouble() < 0.08;
            float r = 6 + (float)Math.Pow(rnd.NextDouble(), 2) * 34;
            if (turf.Contains(p.X, p.Y)) continue;
            int n = (int)(r * 2.2f);
            for (int j = 0; j < n; j++)
            {
                double ang = rnd.NextDouble() * Math.PI * 2, dist = Math.Sqrt(rnd.NextDouble()) * r;
                dab.Color = (blue ? Blue : darks[rnd.Next(2)]).WithAlpha((byte)(120 + rnd.Next(110)));
                c.DrawCircle(p.X + (float)(Math.Cos(ang) * dist), p.Y + (float)(Math.Sin(ang) * dist), 1.2f + (float)rnd.NextDouble() * 3.2f, dab);
            }
        }
    }

    /// <summary>Water: dense blue-black hatching inside the outline.</summary>
    static void WaterHatch(SKCanvas c, HoleAnalysis a, Func<IReadOnlyList<Vec2>, SKPath> P, Func<List<Vec2>, bool> own)
    {
        foreach (var s in a.Water.Where(own).Concat(a.WaterBodies.SelectMany(b => b).Where(s => s.Count >= 3)))
        {
            using var wp = P(s);
            var b = wp.Bounds;
            c.Save(); c.ClipPath(wp, antialias: true);
            using (var f = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#8C98A8") }) c.DrawPath(wp, f);
            using (var hatch = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.2f, Color = Water.WithAlpha(170) })
                for (float y = b.Top; y < b.Bottom; y += 7) c.DrawLine(b.Left, y, b.Right, y + 3, hatch);
            c.Restore();
        }
    }

    /// <summary>Paths: a fine double line.</summary>
    static void Paths(SKCanvas c, HoleAnalysis a, PortraitFit proj)
    {
        using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.4f, Color = SKColor.Parse("#7A6E55") };
        foreach (var rib in a.Paths)
        {
            if (rib.Points.Count < 2) continue;
            foreach (float side in new[] { -1f, 1f })
            {
                using var pp = new SKPath();
                for (int i = 0; i < rib.Points.Count; i++)
                {
                    var d = (rib.Points[Math.Min(i + 1, rib.Points.Count - 1)] - rib.Points[Math.Max(i - 1, 0)]).Normalized();
                    var q = proj.Pixel(rib.Points[i] + new Vec2(-d.Z, d.X) * (side * rib.Width / 2));
                    if (i == 0) pp.MoveTo(q); else pp.LineTo(q);
                }
                c.DrawPath(pp, pen);
            }
        }
    }

    /// <summary>Sand: pale cream with faint parallel strokes and a soft darker edge. Waste fields only near play (canvas clip:
    /// merged sand outlines can cross themselves, which path intersection gives up on).</summary>
    static void SandAreas(SKCanvas c, List<(SKPath Path, bool Waste)> sand, SKPath reach)
    {
        foreach (var (sp, isWaste) in sand)
        {
            c.Save();
            if (isWaste) c.ClipPath(reach, antialias: true);
            c.ClipPath(sp, antialias: true);
            var b = sp.Bounds;
            using (var f = new SKPaint { IsAntialias = true, Color = Sand }) c.DrawRect(b, f);
            using (var hatch = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1, Color = Speck.WithAlpha(40) })
                for (float d = b.Left - b.Height; d < b.Right; d += 7) c.DrawLine(d, b.Bottom, d + b.Height * 0.6f, b.Top, hatch);
            using (var edge = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 10, Color = SKColor.Parse("#B8A884").WithAlpha(120), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 4) })
                c.DrawPath(sp, edge);
            c.Restore();
        }
    }

    /// <summary>
    /// The turf: an under-colour, then long pen strokes following a direction field (the line of play, turned along the
    /// contours where the ground slopes; round the green's centre on the green), toned by a patch map into light and
    /// dark streaks and olive-brown earth; darker where it meets sand and dunes.
    /// </summary>
    static void Turf(SKCanvas c, HoleAnalysis a, PortraitFit proj, SKPath turf, SKPath green, SKPath fairway, List<(SKPath Path, bool Waste)> sand, Func<SKPoint, Vec2> unpx, Random rnd)
    {
        var route = a.Route.Select(proj.Pixel).ToList();
        var gp = proj.Pixel(a.Green);
        var field = a.Field;
        SKPoint Dir(SKPoint p, bool onGreen)
        {
            if (onGreen)
            {
                float rx = p.X - gp.X, ry = p.Y - gp.Y, rl = MathF.Max(1, MathF.Sqrt(rx * rx + ry * ry));
                return new SKPoint(-ry / rl, rx / rl);
            }
            float best = float.MaxValue; var dir = new SKPoint(0, -1);
            for (int i = 1; i < route.Count; i++)
            {
                var (s, e) = (route[i - 1], route[i]);
                float dx = e.X - s.X, dy = e.Y - s.Y, l2 = dx * dx + dy * dy;
                float t = l2 == 0 ? 0 : Math.Clamp(((p.X - s.X) * dx + (p.Y - s.Y) * dy) / l2, 0, 1);
                float d = SKPoint.Distance(p, new SKPoint(s.X + t * dx, s.Y + t * dy));
                if (d < best) { best = d; float l = MathF.Max(1, MathF.Sqrt(l2)); dir = new SKPoint(dx / l, dy / l); }
            }
            if (field is null) return dir;
            var wpt = unpx(p);
            var g = field.Gradient(wpt);
            double slope = g.Length;
            if (slope <= 0.02) return dir;
            var a0 = proj.Pixel(wpt); var a1 = proj.Pixel(wpt + new Vec2(-g.Z, g.X) * (1 / slope));
            float cxx = a1.X - a0.X, cyy = a1.Y - a0.Y, cl = MathF.Max(0.001f, MathF.Sqrt(cxx * cxx + cyy * cyy));
            var contour = new SKPoint(cxx / cl, cyy / cl);
            if (contour.X * dir.X + contour.Y * dir.Y < 0) contour = new SKPoint(-contour.X, -contour.Y);
            float mix = (float)Math.Clamp(slope * 6, 0, 0.75);
            var m = new SKPoint(dir.X * (1 - mix) + contour.X * mix, dir.Y * (1 - mix) + contour.Y * mix);
            float ml = MathF.Max(0.001f, MathF.Sqrt(m.X * m.X + m.Y * m.Y));
            return new SKPoint(m.X / ml, m.Y / ml);
        }

        var lattice = new double[64, 64];
        for (int x = 0; x < 64; x++) for (int y = 0; y < 64; y++) lattice[x, y] = rnd.NextDouble();
        double Patch(SKPoint q, float cell)
        {
            double fx = q.X / cell, fy = q.Y / cell; int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy);
            double tx = fx - x0, ty = fy - y0; tx = tx * tx * (3 - 2 * tx); ty = ty * ty * (3 - 2 * ty);
            double L(int x, int y) => lattice[((x % 64) + 64) % 64, ((y % 64) + 64) % 64];
            double top = L(x0, y0) + (L(x0 + 1, y0) - L(x0, y0)) * tx, bot = L(x0, y0 + 1) + (L(x0 + 1, y0 + 1) - L(x0, y0 + 1)) * tx;
            return top + (bot - top) * ty;
        }

        using var sandAll = InkLines.Union(sand.Where(s => !s.Waste).Select(s => new SKPath(s.Path)));
        using var clip = turf.Op(sandAll, SKPathOp.Difference) ?? new SKPath(turf);
        c.Save();
        c.ClipPath(clip, antialias: true);
        using (var f = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#56703A") }) c.DrawPath(turf, f);
        // The green reads as its own surface: a lighter under-colour, its swirl, and a dark collar just inside its edge.
        using (var f = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#7A9A52") }) c.DrawPath(green, f);
        var box = turf.Bounds;
        int strokes = (int)(box.Width * box.Height / 260);
        using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
        for (int i = 0; i < strokes; i++)
        {
            var p = new SKPoint(box.Left + (float)rnd.NextDouble() * box.Width, box.Top + (float)rnd.NextDouble() * box.Height);
            if (!clip.Contains(p.X, p.Y)) continue;
            bool onGreen = green.Contains(p.X, p.Y);
            double tone = 0.65 * Patch(p, 260) + 0.35 * Patch(p, 70) + (rnd.NextDouble() - 0.5) * 0.35;
            // Fairway a shade lighter than the rough round it, so its outline reads in the strokes.
            if (!onGreen) tone += fairway.Contains(p.X, p.Y) ? 0.14 : -0.12;
            if (onGreen) pen.Color = GreenSwirl[Math.Clamp((int)(tone * GreenSwirl.Length), 0, GreenSwirl.Length - 1)].WithAlpha((byte)(150 + rnd.Next(90)));
            else if (Patch(p, 180) < 0.32 && rnd.NextDouble() < 0.65) pen.Color = Earth[rnd.Next(Earth.Length)].WithAlpha((byte)(140 + rnd.Next(80)));
            else pen.Color = Tones[Math.Clamp((int)(tone * Tones.Length), 0, Tones.Length - 1)].WithAlpha((byte)(150 + rnd.Next(90)));
            pen.StrokeWidth = 2.2f + (float)rnd.NextDouble() * 2.6f;
            using var path = new SKPath();
            path.MoveTo(p);
            int steps = 10 + rnd.Next(22);
            float wob = (float)(rnd.NextDouble() - 0.5) * 0.25f;
            for (int s = 0; s < steps; s++)
            {
                var d = Dir(p, onGreen);
                d = new SKPoint(d.X - d.Y * wob, d.Y + d.X * wob);
                p = new SKPoint(p.X + d.X * 6, p.Y + d.Y * 6);
                path.LineTo(p);
            }
            c.DrawPath(path, pen);
        }
        using (var edge = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 44, Color = SKColor.Parse("#2E3F1B").WithAlpha(150), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 12) })
            c.DrawPath(clip, edge);
        c.Save();
        c.ClipPath(green, antialias: true);
        using (var collar = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 18, Color = SKColor.Parse("#2E3F1B").WithAlpha(110), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 5) })
            c.DrawPath(green, collar);
        c.Restore();
        c.Restore();
    }

    /// <summary>The tee band: a pale under-colour and light, sparse strokes along the line of play; never inked round.</summary>
    static void TeeBandStrokes(SKCanvas c, SKPath band, List<SKPoint> route, Random rnd)
    {
        if (band.IsEmpty) return;
        using (var f = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#A7AE78").WithAlpha(210), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 4) })
            c.DrawPath(band, f);
        c.Save();
        c.ClipPath(band, antialias: true);
        var box = band.Bounds;
        var dir = route.Count > 1 ? route[1] - route[0] : new SKPoint(0, -1);
        float l = MathF.Max(0.001f, dir.Length); dir = new SKPoint(dir.X / l, dir.Y / l);
        using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round };
        int n = (int)(box.Width * box.Height / 700);
        for (int i = 0; i < n; i++)
        {
            var p = new SKPoint(box.Left + (float)rnd.NextDouble() * box.Width, box.Top + (float)rnd.NextDouble() * box.Height);
            float len = 30 + (float)rnd.NextDouble() * 60;
            pen.Color = Tones[4 + rnd.Next(3)].WithAlpha((byte)(70 + rnd.Next(70)));
            pen.StrokeWidth = 1.6f + (float)rnd.NextDouble() * 1.6f;
            c.DrawLine(p, new SKPoint(p.X + dir.X * len, p.Y + dir.Y * len), pen);
        }
        c.Restore();
    }

    /// <summary>Tee pads: one per tee spot (tees within 4 m share one), 5 × 9 m along the line of play, filled with turf strokes and inked round.</summary>
    static List<SKPath> TeePads(HoleAnalysis a, PortraitFit proj, float ppm)
    {
        var spots = new List<Vec2>();
        foreach (var t in a.TeeSets.Select(t => t.Tee))
            if (spots.All(s => Vec2.Distance(s, t) > 4)) spots.Add(t);
        return spots.Select(s =>
        {
            var p = proj.Pixel(s);
            float halfW = Math.Max(8 * R, 2.5f * ppm), halfH = Math.Max(14 * R, 4.5f * ppm);
            var path = new SKPath();
            path.AddRoundRect(new SKRect(p.X - halfW, p.Y - halfH, p.X + halfW, p.Y + halfH), 4 * R, 4 * R);
            return path;
        }).ToList();
    }

    static void TeePadStrokes(SKCanvas c, List<SKPath> pads, Random rnd, int seed)
    {
        using var fill = new SKPaint { IsAntialias = true, Color = Tones[3] };
        using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeWidth = 2.2f };
        using var ink = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 3.0f, Color = Ink.WithAlpha(215), PathEffect = SKPathEffect.CreateDiscrete(8, 1.2f, (uint)(seed % 1000)) };
        foreach (var pad in pads)
        {
            c.DrawPath(pad, fill);
            c.Save(); c.ClipPath(pad, antialias: true);
            var b = pad.Bounds;
            for (float x = b.Left + 3; x < b.Right; x += 5)
            {
                pen.Color = Tones[2 + rnd.Next(4)].WithAlpha((byte)(150 + rnd.Next(90)));
                c.DrawLine(x, b.Bottom, x + (float)(rnd.NextDouble() - 0.5) * 3, b.Top, pen);
            }
            c.Restore();
            c.DrawPath(pad, ink);
        }
    }

    /// <summary>A hole with no turf outlines in the file: its line of play as a fine dashed ink line, so the plate isn't empty.</summary>
    static void LineOfPlay(SKCanvas c, List<SKPoint> route)
    {
        if (route.Count < 2) return;
        using var path = new SKPath();
        path.MoveTo(route[0]);
        foreach (var q in route.Skip(1)) path.LineTo(q);
        using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 3.2f, Color = Ink.WithAlpha(190), PathEffect = SKPathEffect.CreateDash([22, 14], 0) };
        c.DrawPath(path, pen);
        // The pin: a small inked ring where the line ends.
        pen.PathEffect = null;
        c.DrawCircle(route[^1], 9 * R, pen);
    }

    // ───────────────────────── page ─────────────────────────

    public void DrawPage(SKCanvas canvas, string courseName, Plate plate)
    {
        var a = plate.Analysis;
        canvas.Clear(Paper);
        using (var paint = new SKPaint { IsAntialias = true }) canvas.DrawImage(plate.Art, new SKRect(0, 0, PageWidth, PageHeight), new SKSamplingOptions(SKFilterMode.Linear), paint);

        // The cartouche, bottom left: a framed panel with notched corners and the hole in a classic serif.
        var lines = CartoucheLines(courseName, a, plate.HoleName);
        float boxW = CartoucheW, boxH = CartoucheHeight(plate.HoleName);
        var fit = plate.Projection as PortraitFit;
        bool right = fit?.CartoucheRight ?? false;
        var rect = CartoucheBox(right, boxH, fit?.CartoucheLift ?? 0);
        using (var shadow = new SKPaint { IsAntialias = true, Color = SKColors.Black.WithAlpha(60), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 4) })
            canvas.DrawRect(SKRect.Inflate(rect, 1.5f, 1.5f), shadow);
        using (var fill = new SKPaint { IsAntialias = true, Color = Panel }) canvas.DrawRect(rect, fill);
        DrawFrame(canvas, SKRect.Inflate(rect, -3.5f, -3.5f), 10, 1.0f);
        DrawFrame(canvas, SKRect.Inflate(rect, -7.5f, -7.5f), 7.5f, 0.5f);
        using (var text = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#2E2A22") })
        {
            float y = rect.Top + 12;
            foreach (var (t, size, face) in lines)
            {
                using var font = new SKFont(face, size) { Subpixel = true };
                if (font.MeasureText(t) > boxW - 40) font.Size = size * (boxW - 40) / font.MeasureText(t);
                y += size * 1.2f;
                canvas.DrawText(t, rect.MidX, y, SKTextAlign.Center, font, text);
                y += size * 0.3f;
            }
        }

        // Credits in the other bottom corner, on a soft paper patch so the specks don't swallow them.
        var patchBox = right ? new SKRect(38, PageHeight - 62, 380, PageHeight - 14) : new SKRect(PageWidth - 380, PageHeight - 62, PageWidth - 38, PageHeight - 14);
        float tx = right ? 50 : PageWidth - 50;
        var align = right ? SKTextAlign.Left : SKTextAlign.Right;
        using (var patch = new SKPaint { IsAntialias = true, Color = Paper.WithAlpha(235), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 6) })
            canvas.DrawRoundRect(patchBox, 10, 10, patch);
        using (var font = new SKFont(_serif, 11) { Subpixel = true })
        using (var muted = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#4A4436") })
        {
            canvas.DrawText(StyleCredit, tx, PageHeight - 40, align, font, muted);
            font.Size = 9;
            canvas.DrawText(Attribution.Text, tx, PageHeight - 24, align, font, muted);
        }
    }

    /// <summary>A rectangle frame with stepped (notched) corners.</summary>
    static void DrawFrame(SKCanvas c, SKRect r, float notch, float width)
    {
        using var p = new SKPath();
        float n = notch, s = notch * 0.2f;
        p.MoveTo(r.Left + n, r.Top); p.LineTo(r.Right - n, r.Top); p.LineTo(r.Right - n, r.Top + s); p.LineTo(r.Right - s, r.Top + n); p.LineTo(r.Right, r.Top + n);
        p.LineTo(r.Right, r.Bottom - n); p.LineTo(r.Right - s, r.Bottom - n); p.LineTo(r.Right - n, r.Bottom - s); p.LineTo(r.Right - n, r.Bottom);
        p.LineTo(r.Left + n, r.Bottom); p.LineTo(r.Left + n, r.Bottom - s); p.LineTo(r.Left + s, r.Bottom - n); p.LineTo(r.Left, r.Bottom - n);
        p.LineTo(r.Left, r.Top + n); p.LineTo(r.Left + s, r.Top + n); p.LineTo(r.Left + n, r.Top + s); p.Close();
        using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width, Color = Frame };
        c.DrawPath(p, pen);
    }
}
