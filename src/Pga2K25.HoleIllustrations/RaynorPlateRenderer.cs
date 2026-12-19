using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.HoleIllustrations;

/// <summary>
/// The Raynor look, inspired by Seth Raynor's hole drawings: coloured pencil on faint 30-yard grid paper, one hole per
/// plate, the back-tee-to-pin line straight up the page. Three pencil colours (mint fairway, deep green, gold sand)
/// plus graphite for the line, the rough's ticks and the lettering; nothing else on the page but the hole number, the
/// yardage, the template name and the signature. Every plate on a course shares one scale, set by the longest hole, so
/// a short hole sits small on its page and the squares can be counted. The art (paper, grid and pencil) is a raster at
/// 300 dpi; the lettering is vector.
/// </summary>
public sealed class RaynorPlateRenderer : IPlateRenderer
{
    public const string StyleCredit = "Inspired by Seth Raynor drawings";

    /// <summary>The grid's square, in yards (locked 11 Dec 2026).</summary>
    public const double SquareYards = 30;

    // Palette from the spec, estimated by eye from the Ocean Links scan (to be confirmed with an eyedropper).
    public static readonly SKColor Paper = SKColor.Parse("#EDE9DC"), Grid = SKColor.Parse("#B9C4CC"), Fairway = SKColor.Parse("#C6E1CD"),
        GreenFill = SKColor.Parse("#3F8A5A"), GreenEdge = SKColor.Parse("#2E6B45"), Sand = SKColor.Parse("#EFC23C"), Graphite = SKColor.Parse("#4A4743");

    const float W = PlateLayout.PageWidth, H = PlateLayout.PageHeight, R = PlateLayout.RasterScale;

    /// <summary>Squares of paper kept above the longest hole's green and below its tee.</summary>
    const double MarginSquares = 2;

    /// <summary>Yards drawn past the green, for the hole number and the open paper above it.</summary>
    const double BeyondGreenYards = 40;

    readonly IllustrationOptions _o;
    readonly SKTypeface _hand;

    public RaynorPlateRenderer(IllustrationOptions options, IProgress<string>? log = null)
    {
        _o = options;
        string file = Path.Combine(AppContext.BaseDirectory, "fonts", "sketches", options.RaynorFont == RaynorFont.Caveat ? "Caveat[wght].ttf" : "ArchitectsDaughter-Regular.ttf");
        _hand = File.Exists(file) ? SKTypeface.FromFile(file) : SKTypeface.FromFamilyName("Segoe Print", SKFontStyle.Normal);
        if (!File.Exists(file)) log?.Report("Hole illustrations: the Raynor lettering font isn't bundled; lettering in an installed hand.");
    }

    public void Dispose() => _hand.Dispose();

    /// <summary>The hole's template name: from the options when given there, else from the Holes card; null when blank.</summary>
    public string? TemplateOf(int hole) =>
        _o.TemplateNames.TryGetValue(hole, out var t) && !string.IsNullOrWhiteSpace(t) ? t.Trim() : _o.Holes?.TemplateOf(hole);

    /// <summary>Page units per yard: the course's longest hole, plus room past its green, fits between the margins.</summary>
    public static float UnitsPerYard(int longestYards) =>
        (float)(H / (longestYards + BeyondGreenYards + 2 * MarginSquares * SquareYards + SquareYards));

    /// <summary>
    /// World → page: the back tee to the pin points straight up, the tee on a grid line two squares (plus one for its
    /// lettering) above the bottom edge, the line centred across the page.
    /// </summary>
    public sealed class LineProjection : IPlateProjection
    {
        readonly double _cos, _sin, _uTee, _vTee;
        public float UnitsPerMetre { get; }
        public float PixelsPerMetre => UnitsPerMetre * R;
        public float PixelsPerYard => (float)(PixelsPerMetre * HoleAnalysis.Yard);
        public float TeeY { get; }

        public LineProjection(Vec2 tee, Vec2 pin, float unitsPerYard)
        {
            UnitsPerMetre = (float)(unitsPerYard / HoleAnalysis.Yard);
            var up = (pin - tee).Normalized();
            // v runs along the line (up the page), u across it (the player's right is +u, to the right of the page).
            _cos = up.Z; _sin = up.X;
            _uTee = U(tee); _vTee = V(tee);
            float square = (float)(SquareYards * unitsPerYard);
            TeeY = H - (float)(MarginSquares + 1) * square;
        }

        // With up = (sx, sz): along = p·up; across = p·right, right = (sz, -sx) seen from above with north -Z.
        double V(Vec2 p) => p.X * _sin + p.Z * _cos;
        double U(Vec2 p) => p.X * _cos - p.Z * _sin;

        public SKPoint Page(Vec2 w) =>
            new(W / 2 + (float)((U(w) - _uTee) * UnitsPerMetre), TeeY - (float)((V(w) - _vTee) * UnitsPerMetre));

        public SKPoint Pixel(Vec2 w) { var p = Page(w); return new SKPoint(p.X * R, p.Y * R); }
        public List<SKPoint> Pixels(IReadOnlyList<Vec2> pts) => pts.Select(Pixel).ToList();
        public SKPath Path(IReadOnlyList<Vec2> pts, bool close = true) => PlateProjection.PixelPath(Pixels(pts), close);
    }

    // ───────────────────────── pencil ─────────────────────────

    /// <summary>A coloured pencil line with a slight hand wobble (seeded, so a plate redraws the same).</summary>
    static SKPaint Pencil(SKColor colour, float width, byte alpha, uint seed, float wobble = 0.9f)
    {
        var p = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round,
            Color = colour.WithAlpha(alpha),
        };
        if (wobble > 0) p.PathEffect = SKPathEffect.CreateCompose(SKPathEffect.CreateCorner(4), SKPathEffect.CreateDiscrete(10, wobble, seed));
        return p;
    }

    /// <summary>Fills an area with pencil strokes laid at <paramref name="angleDegrees"/> (0 = up the page), as coloured pencil goes down.</summary>
    static void Lay(SKCanvas c, SKPath area, SKColor colour, float spacing, float width, byte lo, byte hi, float angleDegrees, Random rnd)
    {
        if (area.IsEmpty) return;
        c.Save();
        c.ClipPath(area, antialias: true);
        var b = area.Bounds;
        float diag = MathF.Sqrt(b.Width * b.Width + b.Height * b.Height);
        float a = angleDegrees * MathF.PI / 180;
        var dir = new SKPoint(MathF.Sin(a), -MathF.Cos(a));
        var across = new SKPoint(-dir.Y, dir.X);
        using var p = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round };
        for (float t = -diag / 2; t < diag / 2; t += spacing * (0.7f + (float)rnd.NextDouble() * 0.6f))
        {
            // Each pass is a few broken strokes, so the paper shows through as it does under a pencil.
            float s = -diag / 2;
            while (s < diag / 2)
            {
                float len = diag * (0.15f + (float)rnd.NextDouble() * 0.35f);
                float cx = b.MidX + across.X * t, cy = b.MidY + across.Y * t;
                float jit = ((float)rnd.NextDouble() - 0.5f) * spacing * 0.6f;
                p.StrokeWidth = width * (0.7f + (float)rnd.NextDouble() * 0.6f);
                p.Color = colour.WithAlpha((byte)rnd.Next(lo, hi));
                c.DrawLine(cx + dir.X * s + across.X * jit, cy + dir.Y * s + across.Y * jit,
                           cx + dir.X * (s + len) + across.X * jit, cy + dir.Y * (s + len) + across.Y * jit, p);
                s += len + spacing * (float)rnd.NextDouble() * 3;
            }
        }
        c.Restore();
    }

    static SKPath Union(IEnumerable<SKPath> paths)
    {
        var u = new SKPath();
        foreach (var p in paths)
            if (u.Op(p, SKPathOp.Union) is { } next) { u.Dispose(); u = next; }
        return u;
    }

    /// <summary>
    /// A coarse mask (one cell every <see cref="MaskCell"/> raster pixels) of the hole's own ground (its shapes and the
    /// line, kept clear of ticks) and of the band reaching <paramref name="reach"/> pixels past the shapes only: the line
    /// runs through bare paper, as on Raynor's sheet.
    /// </summary>
    sealed class Mask(SKBitmap core, SKBitmap band)
    {
        public bool Core(float x, float y) => Hit(core, x, y);
        public bool Band(float x, float y) => Hit(band, x, y);
        static bool Hit(SKBitmap b, float x, float y)
        {
            int ix = (int)(x / MaskCell), iy = (int)(y / MaskCell);
            return ix >= 0 && iy >= 0 && ix < b.Width && iy < b.Height && b.GetPixel(ix, iy).Alpha > 127;
        }

        public static Mask Build(int w, int h, IEnumerable<SKPath> shapes, SKPoint tee, SKPoint pin, float lineHalf, float reach)
        {
            SKBitmap Draw(float grow)
            {
                var bmp = new SKBitmap(w / MaskCell + 1, h / MaskCell + 1, SKColorType.Alpha8, SKAlphaType.Premul);
                using var c = new SKCanvas(bmp);
                c.Clear(SKColors.Transparent);
                c.Scale(1f / MaskCell);
                using var fill = new SKPaint { IsAntialias = false, Color = SKColors.Black };
                using var edge = new SKPaint { IsAntialias = false, Color = SKColors.Black, Style = SKPaintStyle.Stroke, StrokeWidth = grow * 2, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
                foreach (var s in shapes) { c.DrawPath(s, fill); if (grow > 0) c.DrawPath(s, edge); }
                // The line itself stays clear of ticks, but the band doesn't follow it: it runs through bare paper.
                if (grow == 0)
                {
                    using var line = new SKPaint { IsAntialias = false, Color = SKColors.Black, Style = SKPaintStyle.Stroke, StrokeWidth = lineHalf * 2, StrokeCap = SKStrokeCap.Round };
                    c.DrawLine(tee, pin, line);
                }
                return bmp;
            }
            return new Mask(Draw(0), Draw(reach));
        }
    }

    const int MaskCell = 6;

    /// <summary>Points along a closed outline every <paramref name="step"/> pixels, with each one's outward normal.</summary>
    static IEnumerable<(SKPoint At, SKPoint Out)> Along(SKPath path, float step)
    {
        using var measure = new SKPathMeasure(path, true);
        do
        {
            float len = measure.Length;
            if (len < step) continue;
            // Which way is outside: a point a little to the left of the travel direction falls inside or not.
            for (float d = 0; d < len; d += step)
            {
                if (!measure.GetPositionAndTangent(d, out var at, out var tan)) continue;
                var left = new SKPoint(tan.Y, -tan.X);
                var probe = new SKPoint(at.X + left.X * 2, at.Y + left.Y * 2);
                yield return (at, path.Contains(probe.X, probe.Y) ? new SKPoint(-left.X, -left.Y) : left);
            }
        }
        while (measure.NextContour());
    }

    /// <summary>Where the lettering goes (page units): the hole number's baseline centre, and the yardage block's middle.</summary>
    static (SKPoint Number, float TextMid) Labels(HoleAnalysis a, LineProjection proj, float upy)
    {
        var tee = proj.Page(a.BackTee);
        var pin = proj.Page(a.Hole.Pins.Count > 0 ? a.Hole.Pins[0] : a.Green);
        float greenTop = a.Greens.Where(g => !a.Foreign.Contains(g) && g.Count >= 3).SelectMany(g => g).Select(p => proj.Page(p).Y).DefaultIfEmpty(pin.Y).Min();
        var number = new SKPoint(pin.X, Math.Min(greenTop, pin.Y - 12 * upy) - 8);
        float fairwayStart = a.Fairways.Where(f => !a.Foreign.Contains(f) && f.Count >= 3).SelectMany(f => f).Select(p => proj.Page(p).Y).DefaultIfEmpty(pin.Y).Max();
        float textBottom = tee.Y - 10 * upy, textTop = Math.Max(fairwayStart + 6, pin.Y + 20 * upy);
        return (number, (textBottom + Math.Min(textBottom - 40, textTop)) / 2);
    }

    /// <summary>The hole name's lettering size, and how far "No. N" moves up to make room for it.</summary>
    const float NameSize = 15, NameLift = 19;

    static string? NameOf(string? holeName) => holeName?.Trim() is { Length: > 0 } n ? n : null;

    float NameWidth(string name) { using var f = new SKFont(_hand, NameSize); return f.MeasureText(name); }

    // ───────────────────────── art ─────────────────────────

    public Plate Render(HoleAnalysis a, string? holeName = null, WasteShapes? waste = null)
    {
        int longest = Math.Max(a.LengthYards, _o.LongestHoleYards);
        float upy = UnitsPerYard(longest);
        var pinWorld = a.Hole.Pins.Count > 0 ? a.Hole.Pins[0] : a.Green;
        var proj = new LineProjection(a.BackTee, pinWorld, upy);
        int w = (int)(W * R), h = (int)(H * R);
        float ppy = proj.PixelsPerYard;
        var rnd = new Random(a.Hole.Number * 7919 + 13 + _o.SeedOffset);

        bool Own(List<Vec2> s) => !a.Foreign.Contains(s);
        var fairwayPaths = a.Fairways.Where(Own).Where(f => f.Count >= 3).Select(f => proj.Path(f)).ToList();
        var greenPaths = a.Greens.Where(Own).Where(g => g.Count >= 3).Select(g => proj.Path(g)).ToList();
        var bunkerPaths = a.Bunkers.Where(Own).Where(b => b.Count >= 3).Select(b => proj.Path(b)).ToList();
        using var fairway = Union(fairwayPaths);
        using var green = Union(greenPaths);
        using var sand = Union(bunkerPaths);
        var tee = proj.Pixel(a.BackTee);
        var pin = proj.Pixel(pinWorld);

        // The hole's own ground: fairway, green and sand, and the line itself; the rough band reaches one square past it.
        var mask = Mask.Build(w, h, [fairway, green, sand], tee, pin, 6 * ppy, (float)(SquareYards * ppy));
        using var bandPath = new SKPath();
        {
            var all = new SKRect(fairway.Bounds.Left, fairway.Bounds.Top, fairway.Bounds.Right, fairway.Bounds.Bottom);
            foreach (var r in new[] { green.Bounds, sand.Bounds, new SKRect(Math.Min(tee.X, pin.X), Math.Min(tee.Y, pin.Y), Math.Max(tee.X, pin.X), Math.Max(tee.Y, pin.Y)) })
                if (!r.IsEmpty) all.Union(r);
            all.Inflate((float)(SquareYards * ppy) + 10, (float)(SquareYards * ppy) + 10);
            bandPath.AddRect(all);
        }

        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var c = surface.Canvas;
        c.Clear(Paper);

        // Paper kept clear for the lettering (raster pixels).
        var (numberAt, textMid) = Labels(a, proj, upy);
        // With a hole name the number moves up a line and the name sits under it, so the clear paper grows upward.
        string? name = NameOf(holeName);
        float nameLift = name is null ? 0 : NameLift;
        float halfWidth = name is null ? 50 : Math.Max(50, NameWidth(name) / 2 + 8);
        var clear = new[]
        {
            new SKRect((numberAt.X - halfWidth) * R, (numberAt.Y - 30 - nameLift) * R, (numberAt.X + halfWidth) * R, (numberAt.Y + 8) * R),
            new SKRect((tee.X / R - 22) * R, (textMid - 60) * R, (tee.X / R + 30) * R, (textMid + 60) * R),
        };
        bool Clear(float x, float y) => clear.Any(r => r.Contains(x, y));

        // The grid: 30-yard squares across the whole sheet, one line through the tee.
        float sq = (float)(SquareYards * ppy);
        using (var grid = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.4f, Color = Grid.WithAlpha(150) })
        {
            float x0 = tee.X % sq, y0 = tee.Y % sq;
            for (float x = x0; x < w; x += sq) c.DrawLine(x, 0, x, h, grid);
            for (float y = y0; y < h; y += sq) c.DrawLine(0, y, w, y, grid);
        }

        // Rough: loose clusters of short upright ticks in the band, with an asterisk here and there for scrub.
        using (var tick = Pencil(Graphite, 2.1f, 175, 0, 0))
        {
            // Pencil marks keep their size on the page whatever the course's scale: a tick is about 1/14 in.
            float step = 17;
            var bb = bandPath.Bounds;
            for (float y = bb.Top; y < bb.Bottom; y += step)
                for (float x = bb.Left; x < bb.Right; x += step)
                {
                    float px = x + ((float)rnd.NextDouble() - 0.5f) * step, py = y + ((float)rnd.NextDouble() - 0.5f) * step;
                    if (!mask.Band(px, py) || mask.Core(px, py)) continue;
                    // The lettering's clear paper skips the drawing only, not the random draws, so a hole name changes
                    // nothing outside it.
                    bool ink = !Clear(px, py);
                    // Clusters: a slow ripple across the band keeps some patches bare, as the pencil skips.
                    double patch = Math.Sin(px / 70 + a.Hole.Number) * Math.Cos(py / 60 - a.Hole.Number);
                    if (patch < -0.2 || rnd.NextDouble() < 0.45) continue;
                    float len = 10 + (float)rnd.NextDouble() * 7;
                    if (rnd.NextDouble() < 0.04)
                    {
                        float r = len * 0.55f;
                        for (int k = 0; k < 4; k++)
                        {
                            float ang = k * MathF.PI / 4 + (float)rnd.NextDouble() * 0.3f;
                            if (ink) c.DrawLine(px - MathF.Cos(ang) * r, py - MathF.Sin(ang) * r, px + MathF.Cos(ang) * r, py + MathF.Sin(ang) * r, tick);
                        }
                        continue;
                    }
                    float lean = ((float)rnd.NextDouble() - 0.5f) * len * 0.35f;
                    if (ink) c.DrawLine(px, py, px + lean, py - len, tick);
                    if (rnd.NextDouble() < 0.5 && ink) c.DrawLine(px + len * 0.35f, py + len * 0.1f, px + len * 0.35f + lean, py - len * 0.8f, tick);
                }
        }

        // Water and trees in the band (the Raynor sheet has neither): water as level graphite lines, trees as scrub asterisks.
        using (var wb = new SKPathBuilder { FillType = SKPathFillType.EvenOdd })
        {
            foreach (var s in a.Water.Where(s => s.Count >= 3)) PlateProjection.AddPixels(wb, proj.Pixels(s));
            foreach (var body in a.WaterBodies) foreach (var shore in body.Where(s => s.Count >= 3)) PlateProjection.AddPixels(wb, proj.Pixels(shore));
            using var water = wb.Detach();
            using var near = water.Op(bandPath, SKPathOp.Intersect) ?? new SKPath();
            if (!near.IsEmpty)
            {
                using (var paper = new SKPaint { IsAntialias = true, Color = Paper }) c.DrawPath(near, paper);
                c.Save(); c.ClipPath(near, antialias: true);
                using var lines = Pencil(Graphite, 1.6f, 150, 3, 0.7f);
                var nb = near.Bounds;
                for (float y = nb.Top; y < nb.Bottom; y += 9) c.DrawLine(nb.Left, y + (float)rnd.NextDouble() * 3, nb.Right, y + (float)rnd.NextDouble() * 3, lines);
                c.Restore();
                using var shoreLine = Pencil(Graphite, 2.6f, 210, 4); c.DrawPath(near, shoreLine);
            }
        }
        using (var star = Pencil(Graphite, 2f, 210, 0, 0))
            foreach (var t in a.Trees)
            {
                var p = proj.Pixel(t.Position);
                if (!mask.Band(p.X, p.Y) || mask.Core(p.X, p.Y) || Clear(p.X, p.Y)) continue;
                float r = 9;
                for (int k = 0; k < 4; k++)
                {
                    float ang = k * MathF.PI / 4 + 0.2f;
                    c.DrawLine(p.X - MathF.Cos(ang) * r, p.Y - MathF.Sin(ang) * r, p.X + MathF.Cos(ang) * r, p.Y + MathF.Sin(ang) * r, star);
                }
            }

        // Fairway: pale mint laid in strokes running along the line of play, a soft wavering edge.
        Lay(c, fairway, SKColor.Parse("#B4D7BE"), 4f, 3f, 170, 245, 0, rnd);
        Lay(c, fairway, SKColor.Parse("#A6CDB2"), 9f, 2.4f, 70, 140, 6, rnd);
        using (var edge = Pencil(SKColor.Parse("#9DC4A8"), 2.4f, 170, (uint)a.Hole.Number, 1.4f)) c.DrawPath(fairway, edge);

        // Bunkers: solid gold, and short graphite hachures along the face only (the edge the player looks into from the tee).
        Lay(c, sand, Sand, 3f, 3.2f, 210, 255, -30, rnd);
        using (var rim = Pencil(SKColor.Parse("#D9A520"), 2f, 220, 21, 1)) c.DrawPath(sand, rim);
        using (var hach = Pencil(Graphite, 1.8f, 215, 0, 0))
            foreach (var b in bunkerPaths)
            {
                var centre = new SKPoint(b.Bounds.MidX, b.Bounds.MidY);
                var toTee = new SKPoint(tee.X - centre.X, tee.Y - centre.Y);
                float tl = MathF.Max(1, toTee.Length);
                foreach (var (at, outward) in Along(b, 7))
                {
                    if ((outward.X * toTee.X + outward.Y * toTee.Y) / tl < 0.35f) continue;
                    float len = 11;
                    c.DrawLine(at.X, at.Y, at.X + outward.X * len, at.Y + outward.Y * len, hach);
                }
            }

        // Green: deep green, light cross-hatching, a darker outline.
        Lay(c, green, GreenFill, 3f, 3.2f, 200, 250, -20, rnd);
        using (var hatch = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.3f, Color = SKColor.Parse("#D8E8DA").WithAlpha(90) })
        {
            c.Save(); c.ClipPath(green, antialias: true);
            var gb = green.Bounds; float gap = 9;
            for (float t = -gb.Height; t < gb.Width + gb.Height; t += gap)
            {
                c.DrawLine(gb.Left + t, gb.Top, gb.Left + t - gb.Height, gb.Bottom, hatch);
                c.DrawLine(gb.Left + t - gb.Height, gb.Top, gb.Left + t, gb.Bottom, hatch);
            }
            c.Restore();
        }
        using (var edge = Pencil(GreenEdge, 3.4f, 240, 43, 1)) c.DrawPath(green, edge);

        // The line: one straight graphite line from the tee to the pin.
        using (var lead = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.2f, Color = Graphite.WithAlpha(210), StrokeCap = SKStrokeCap.Round })
            c.DrawLine(tee, pin, lead);

        // The tee: a small solid dark-green block on the line with a short tick through its middle.
        {
            float tw = 16, th = 34;
            var block = new SKRect(tee.X - tw / 2, tee.Y - th / 2, tee.X + tw / 2, tee.Y + th / 2);
            using var fill = new SKPaint { IsAntialias = true, Color = GreenEdge.WithAlpha(235) };
            c.DrawRect(block, fill);
            using var lead = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2f, Color = Paper.WithAlpha(220) };
            c.DrawLine(tee.X, tee.Y - th * 0.3f, tee.X, tee.Y + th * 0.3f, lead);
        }

        // The pin: an open circle on the line, a thin stick and a pennant leaning right.
        using (var ink = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.2f, Color = Graphite })
        {
            float r = 8;
            using var paper = new SKPaint { IsAntialias = true, Color = Paper };
            c.DrawCircle(pin, r, paper); c.DrawCircle(pin, r, ink);
            var top = new SKPoint(pin.X + 14, pin.Y - 62);
            c.DrawLine(pin.X + r * 0.6f, pin.Y - r * 0.8f, top.X, top.Y, ink);
            using var pennant = new SKPath();
            pennant.MoveTo(top); pennant.LineTo(top.X + 30, top.Y + 9); pennant.LineTo(top.X + 3, top.Y + 20);
            c.DrawPath(pennant, ink);
        }

        foreach (var p in fairwayPaths.Concat(greenPaths).Concat(bunkerPaths)) p.Dispose();
        using var snap = surface.Snapshot();
        var pixels = new SKBitmap(info);
        snap.ReadPixels(pixels.Info, pixels.GetPixels(), pixels.RowBytes, 0, 0);
        return new Plate
        {
            Analysis = a, Projection = proj, RulerTop = longest, UnitsPerYard = upy, HoleName = holeName,
            Art = SKImage.FromBitmap(pixels),
            Darkness = (x, y) => { var col = pixels.GetPixel(x, y); return 1 - (col.Red + col.Green + col.Blue) / (3f * 255); },
        };
    }

    // ───────────────────────── page ─────────────────────────

    public void DrawPage(SKCanvas canvas, string courseName, Plate plate)
    {
        var a = plate.Analysis;
        var proj = (LineProjection)plate.Projection;
        canvas.DrawImage(plate.Art, new SKRect(0, 0, W, H), new SKSamplingOptions(SKFilterMode.Linear));

        using var ink = new SKPaint { IsAntialias = true, Color = Graphite.WithAlpha(235) };
        float upy = plate.UnitsPerYard;
        var tee = proj.Page(a.BackTee);
        var pinWorld = a.Hole.Pins.Count > 0 ? a.Hole.Pins[0] : a.Green;
        var pin = proj.Page(pinWorld);

        // "No. 3" just above the green, with the hole's name from the Holes card under it when it has one.
        var (numberAt, mid) = Labels(a, proj, upy);
        string? name = NameOf(plate.HoleName);
        float lift = name is null ? 0 : NameLift;
        using (var big = new SKFont(_hand, 24))
            canvas.DrawText($"No. {a.Hole.Number}", numberAt.X, numberAt.Y - lift, SKTextAlign.Center, big, ink);
        if (name is not null)
        {
            using var nameFont = new SKFont(_hand, NameSize);
            canvas.DrawText(name, numberAt.X, numberAt.Y, SKTextAlign.Center, nameFont, ink);
        }

        // The yardage on the left of the line and the template name on its right, reading bottom to top, between the
        // tee and the start of the fairway.
        using (var font = new SKFont(_hand, 16))
        {
            void Upright(string text, float x)
            {
                canvas.Save();
                canvas.Translate(x, mid); canvas.RotateDegrees(-90);
                canvas.DrawText(text, 0, 0, SKTextAlign.Center, font, ink);
                canvas.Restore();
            }
            Upright($"{a.LengthYards} yds", tee.X - 6);
            if (TemplateOf(a.Hole.Number) is { } template) Upright(template, tee.X + 18);
        }

        // Signature and credit, bottom right.
        using (var sig = new SKFont(_hand, 15))
        using (var small = new SKFont(_hand, 9))
        {
            if (!string.IsNullOrWhiteSpace(_o.Credit)) canvas.DrawText($"Designed by {_o.Credit.Trim()}", W - 40, H - 52, SKTextAlign.Right, sig, ink);
            using var muted = new SKPaint { IsAntialias = true, Color = Graphite.WithAlpha(190) };
            canvas.DrawText(StyleCredit, W - 40, H - 36, SKTextAlign.Right, small, muted);
            using var tiny = new SKFont(_hand, 6.5f);
            canvas.DrawText(Attribution.Text, W - 40, H - 24, SKTextAlign.Right, tiny, muted);
        }
    }
}

/// <summary>The Raynor plates' lettering.</summary>
public enum RaynorFont { ArchitectsDaughter, Caveat }
