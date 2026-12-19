using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.HoleIllustrations;

/// <summary>
/// The Field Guide look (5.5), inspired by GroundWorthKnowing's hole maps: the hole page to the Field Guide scorecard map: a quiet topographic hole map on
/// cream paper, play straight up the page. Fine tan contours over the ground with darker index lines, a soft pale band of
/// rough round a sage fairway with a thin green edge, white bunkers with an ink edge, a deep green green and a purple
/// flag; dashed purple arcs every 50 yds from the pin; the tee sets as pairs of small squares (the back tee filled) on
/// green pads, the hole's numbered disc below the tee, and the neighbouring holes faint. A panel below the map holds a
/// large purple hole number, the hole's name and "PAR 4 · 430 YARDS" in spaced capitals. The art is a 300 dpi raster;
/// the lettering is vector.
/// </summary>
public sealed class FieldGuidePlateRenderer : IPlateRenderer
{
    public const string StyleCredit = "Inspired by GroundWorthKnowing";

    const float W = PlateLayout.PageWidth, H = PlateLayout.PageHeight, R = PlateLayout.RasterScale;

    /// <summary>The map's foot (page units); the title panel fills the page below it.</summary>
    public const float MapBottom = 880;

    /// <summary>6.1.0: the profile graph, in the panel right of the hole's name.</summary>
    public static readonly SKRect ProfileBox = new(470, MapBottom + 46, W - 44, MapBottom + 108);

    /// <summary>Yards of ground drawn below the back tee (tee squares and the disc) and past the green.</summary>
    const double BelowTeeYards = 45, BeyondGreenYards = 28, SideYards = 45;

    // Shared with the scorecard map, estimated by eye from the reference screenshots (to be confirmed).
    static readonly SKColor Paper = FieldGuideRenderer.Paper, PanelPaper = FieldGuideRenderer.PanelPaper,
        ContourMinor = FieldGuideRenderer.ContourMinor, ContourMajor = FieldGuideRenderer.ContourMajor, Rough = FieldGuideRenderer.Rough,
        Fairway = FieldGuideRenderer.Fairway, FairwayEdge = FieldGuideRenderer.FairwayEdge, GreenFill = FieldGuideRenderer.Green,
        GreenEdge = FieldGuideRenderer.GreenEdge, Sand = FieldGuideRenderer.Sand, SandEdge = FieldGuideRenderer.SandEdge,
        Water = FieldGuideRenderer.Water, WaterEdge = FieldGuideRenderer.WaterEdge, Tree = FieldGuideRenderer.Tree,
        Purple = FieldGuideRenderer.Front, BackNine = FieldGuideRenderer.Back, Ink = FieldGuideRenderer.Ink, Muted = FieldGuideRenderer.Muted;
    static readonly SKColor Arc = SKColor.Parse("#6A4FA0"), Route = SKColor.Parse("#9A9A93");

    readonly IllustrationOptions _o;
    readonly SKTypeface _serif, _italic;

    public FieldGuidePlateRenderer(IllustrationOptions options, IProgress<string>? log = null)
    {
        _o = options;
        _serif = Face("OldStandard-Regular.ttf", SKFontStyle.Normal);
        _italic = Face("OldStandard-Italic.ttf", SKFontStyle.Italic);
    }

    public void Dispose() { _serif.Dispose(); _italic.Dispose(); }

    static SKTypeface Face(string file, SKFontStyle style)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", "sketches", file);
        return File.Exists(path) && SKTypeface.FromFile(path) is { } t ? t : SKTypeface.FromFamilyName("Georgia", style);
    }

    /// <summary>World → page: back tee to pin straight up, the hole's own ground fitted into the map above the panel.</summary>
    public sealed class UpProjection : IPlateProjection
    {
        readonly double _cos, _sin, _u0, _v0;
        public float UnitsPerMetre { get; }
        public float PixelsPerMetre => UnitsPerMetre * R;
        readonly float _x0, _y0;

        public UpProjection(Vec2 tee, Vec2 pin, IEnumerable<Vec2> ground)
        {
            var up = (pin - tee).Normalized();
            _cos = up.Z; _sin = up.X;
            var pts = ground.Append(tee).Append(pin).ToList();
            double vMin = V(tee) - BelowTeeYards * HoleAnalysis.Yard, vMax = Math.Max(V(pin), pts.Max(V)) + BeyondGreenYards * HoleAnalysis.Yard;
            double uMin = pts.Min(U) - SideYards * HoleAnalysis.Yard, uMax = pts.Max(U) + SideYards * HoleAnalysis.Yard;
            float top = 30, bottom = MapBottom - 10;
            UnitsPerMetre = (float)Math.Min((bottom - top) / (vMax - vMin), (W - 40) / (uMax - uMin));
            _u0 = (uMin + uMax) / 2; _v0 = vMin;
            _x0 = W / 2;
            // Sit the tee's margin on the map's foot; any spare height goes above the green.
            _y0 = bottom;
        }

        double V(Vec2 p) => p.X * _sin + p.Z * _cos;
        double U(Vec2 p) => p.X * _cos - p.Z * _sin;

        public SKPoint Page(Vec2 w) => new(_x0 + (float)((U(w) - _u0) * UnitsPerMetre), _y0 - (float)((V(w) - _v0) * UnitsPerMetre));
        public SKPoint Pixel(Vec2 w) { var p = Page(w); return new SKPoint(p.X * R, p.Y * R); }
        public List<SKPoint> Pixels(IReadOnlyList<Vec2> pts) => pts.Select(Pixel).ToList();
        public SKPath Path(IReadOnlyList<Vec2> pts, bool close = true) => PlateProjection.PixelPath(Pixels(pts), close);
        /// <summary>A world direction as a page direction (unit).</summary>
        public SKPoint Direction(Vec2 d) { var a = Page(new Vec2(0, 0)); var b = Page(d * 100); var v = new SKPoint(b.X - a.X, b.Y - a.Y); float l = Math.Max(1e-4f, v.Length); return new SKPoint(v.X / l, v.Y / l); }
    }

    static SKPaint Fill(SKColor c) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Fill };
    static SKPaint Stroke(SKColor c, float w) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = w, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };

    static SKPath Union(IEnumerable<SKPath> paths)
    {
        var u = new SKPath();
        foreach (var p in paths) if (u.Op(p, SKPathOp.Union) is { } next) { u.Dispose(); u = next; }
        return u;
    }

    static Vec2 PinOf(HoleAnalysis a) => a.Hole.Pins.Count > 0 ? a.Hole.Pins[0] : a.Green;

    static UpProjection ProjectionFor(HoleAnalysis a)
    {
        bool Own(List<Vec2> s) => !a.Foreign.Contains(s);
        var ground = a.Fairways.Where(Own).Concat(a.Greens.Where(Own)).Concat(a.Bunkers.Where(Own)).SelectMany(s => s)
            .Concat(a.Route).Concat(a.TeeSets.Select(t => t.Tee));
        return new UpProjection(a.BackTee, PinOf(a), ground);
    }

    /// <summary>The distance arcs' radii (<see cref="PinArcs"/>), in yards.</summary>
    static IEnumerable<int> ArcYards(HoleAnalysis a) => PinArcs.Radii(Vec2.Distance(a.BackTee, PinOf(a)) / HoleAnalysis.Yard);

    // ───────────────────────── art ─────────────────────────

    public Plate Render(HoleAnalysis a, string? holeName = null, WasteShapes? waste = null)
    {
        var proj = ProjectionFor(a);
        int w = (int)(W * R), h = (int)(H * R);
        float ppm = proj.PixelsPerMetre;
        bool Own(List<Vec2> s) => !a.Foreign.Contains(s);
        SKPath PathOf(IEnumerable<List<Vec2>> rings) => Union(rings.Where(r => r.Count >= 3).Select(r => proj.Path(r)).ToList());

        using var fairway = PathOf(a.Fairways.Where(Own));
        using var green = PathOf(a.Greens.Where(Own));
        using var sand = PathOf(a.Bunkers.Where(Own));
        using var rough = PathOf(a.Rough.Where(Own));
        using var otherFairway = PathOf(a.Fairways.Where(f => !Own(f)));
        using var otherGreen = PathOf(a.Greens.Where(g => !Own(g)));
        using var otherSand = PathOf(a.Bunkers.Where(b => !Own(b)));
        using var water = PathOf(a.Water.Concat(a.WaterBodies.SelectMany(b => b)));

        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var c = surface.Canvas;
        c.Clear(Paper);
        c.Save();
        c.ClipRect(new SKRect(0, 0, w, MapBottom * R));

        // Contours: 1 ft lines on gentle ground, wider on steep (about 60 lines across the hole), every fifth darker.
        DrawContours(c, a, proj, [green, sand, water]);

        // Neighbouring holes, faint.
        using (var f = Fill(Fairway.WithAlpha(70))) c.DrawPath(otherFairway, f);
        using (var e = Stroke(FairwayEdge.WithAlpha(50), 1.6f)) c.DrawPath(otherFairway, e);
        using (var f = Fill(GreenFill.WithAlpha(75))) c.DrawPath(otherGreen, f);
        using (var e = Stroke(GreenEdge.WithAlpha(70), 1.6f)) c.DrawPath(otherGreen, e);
        using (var f = Fill(Sand.WithAlpha(120))) c.DrawPath(otherSand, f);
        using (var e = Stroke(SandEdge.WithAlpha(60), 1.4f)) c.DrawPath(otherSand, e);

        // Rough: a soft pale band round the hole.
        using (var r = Fill(Rough.WithAlpha(190))) { r.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 10); c.DrawPath(rough, r); }
        using (var r = Stroke(Rough.WithAlpha(170), (float)(16 * ppm))) { r.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 18); c.DrawPath(fairway, r); c.DrawPath(green, r); }

        // Water and trees.
        using (var f = Fill(Water)) c.DrawPath(water, f);
        using (var e = Stroke(WaterEdge, 2.4f)) c.DrawPath(water, e);
        using (var t = Fill(Tree.WithAlpha(90)))
        {
            t.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 4);
            foreach (var o in a.Trees.Concat(a.Scrub)) c.DrawCircle(proj.Pixel(o.Position), (float)Math.Clamp(o.Scale * 1.8, 2, 6) * ppm, t);
        }

        // Fairway: sage, see-through enough for the contours, thin green edge.
        using (var f = Fill(Fairway.WithAlpha(205))) c.DrawPath(fairway, f);
        using (var e = Stroke(FairwayEdge, 2.6f)) c.DrawPath(fairway, e);

        // Tee pads: small soft green ovals under each tee set.
        using (var f = Fill(Fairway.WithAlpha(230)))
        using (var e = Stroke(FairwayEdge.WithAlpha(150), 1.6f))
            foreach (var t in a.TeeSets)
            {
                var p = proj.Pixel(t.Tee);
                var oval = new SKRect(p.X - 5 * ppm, p.Y - 8 * ppm, p.X + 5 * ppm, p.Y + 8 * ppm);
                c.DrawOval(oval, f); c.DrawOval(oval, e);
            }

        // Bunkers: white, a light shade inside the far lip, an ink edge.
        using (var f = Fill(Sand)) c.DrawPath(sand, f);
        c.Save(); c.ClipPath(sand, antialias: true);
        using (var shade = Stroke(SKColor.Parse("#E2DCCD"), 10)) { c.Translate(0, -4); c.DrawPath(sand, shade); }
        c.Restore();
        using (var e = Stroke(SandEdge, 3f)) c.DrawPath(sand, e);

        // Green.
        using (var f = Fill(GreenFill)) c.DrawPath(green, f);
        using (var e = Stroke(GreenEdge, 4.2f)) c.DrawPath(green, e);

        // The route, faint grey, back tee to pin.
        var tee = proj.Pixel(a.BackTee); var pin = proj.Pixel(PinOf(a));
        using (var route = new SKPath())
        {
            var pts = a.Route.Select(proj.Pixel).ToList(); pts[^1] = pin;
            route.MoveTo(pts[0]); foreach (var q in pts.Skip(1)) route.LineTo(q);
            using var s = Stroke(Route.WithAlpha(160), 3f); c.DrawPath(route, s);
        }

        // Distance arcs from the pin, dashed purple, about 60 yds either side of the line.
        using (var arc = Stroke(Arc.WithAlpha(220), 3.4f))
        {
            arc.PathEffect = SKPathEffect.CreateDash([22, 16], 0);
            foreach (int y in ArcYards(a)) PinArcs.Draw(c, pin, tee, (float)(HoleAnalysis.Yard * ppm), y, arc);
        }

        // Tee squares: a pair across the line at each tee set, open, the back tee filled.
        foreach (var t in a.TeeSets)
        {
            var p = proj.Pixel(t.Tee);
            bool back = Vec2.Distance(t.Tee, a.BackTee) < 0.5;
            using var f = Fill(back ? Purple : Paper); using var e = Stroke(Purple, 2.4f);
            foreach (float dx in new[] { -22f, 22f })
            {
                var sq = new SKRect(p.X + dx - 10, p.Y - 10, p.X + dx + 10, p.Y + 10);
                c.DrawRect(sq, f); c.DrawRect(sq, e);
            }
        }

        // Flag: dark staff and a purple pennant.
        using (var staff = Stroke(GreenEdge, 4f)) c.DrawLine(pin.X, pin.Y, pin.X, pin.Y - 120, staff);
        using (var pennant = new SKPath())
        {
            pennant.MoveTo(pin.X, pin.Y - 120); pennant.LineTo(pin.X + 50, pin.Y - 104); pennant.LineTo(pin.X, pin.Y - 88); pennant.Close();
            using var f = Fill(Purple); c.DrawPath(pennant, f);
        }
        using (var dot = Fill(GreenEdge)) c.DrawCircle(pin, 6, dot);
        c.Restore();

        // Fade the map's foot into the panel, then the panel.
        using (var fade = new SKPaint())
        {
            float y1 = MapBottom * R, y0 = y1 - 150;
            fade.Shader = SKShader.CreateLinearGradient(new SKPoint(0, y0), new SKPoint(0, y1), [Paper.WithAlpha(0), Paper], SKShaderTileMode.Clamp);
            c.DrawRect(new SKRect(0, y0, w, y1), fade);
        }
        using (var f = Fill(PanelPaper)) c.DrawRect(new SKRect(0, MapBottom * R, w, h), f);
        using (var rule = Stroke(Ink, 5)) c.DrawLine(0, MapBottom * R, w, MapBottom * R, rule);

        using var snap = surface.Snapshot();
        var pixels = new SKBitmap(info);
        snap.ReadPixels(pixels.Info, pixels.GetPixels(), pixels.RowBytes, 0, 0);
        return new Plate
        {
            Analysis = a, Projection = proj, RulerTop = a.LengthYards, UnitsPerYard = (float)(proj.UnitsPerMetre * HoleAnalysis.Yard), HoleName = holeName,
            Art = SKImage.FromBitmap(pixels),
            Darkness = (x, y) => { var col = pixels.GetPixel(x, y); return 1 - (col.Red + col.Green + col.Blue) / (3f * 255); },
        };
    }

    /// <summary>
    /// Contours from the hole's ground model: the interval (1, 2 or 5 ft) giving at most about 60 lines over the map,
    /// every fifth line darker; kept off the green, sand and water.
    /// </summary>
    static void DrawContours(SKCanvas c, HoleAnalysis a, UpProjection proj, SKPath[] off)
    {
        if (a.Field is not { } field) return;
        var values = field.Values;
        double lo = values.Min(), hi = values.Max();
        double reliefFt = (hi - lo) / HoleAnalysis.Foot;
        double stepFt = new[] { 1.0, 2.0, 5.0, 10.0 }.FirstOrDefault(s => reliefFt / s <= 60, 10.0);
        double step = stepFt * HoleAnalysis.Foot;
        var mask = new bool[values.Length]; Array.Fill(mask, true);
        c.Save();
        foreach (var o in off) c.ClipPath(o, SKClipOperation.Difference, antialias: true);
        using var minor = Stroke(ContourMinor, 2.2f);
        using var major = Stroke(ContourMajor.WithAlpha(185), 3.4f);
        minor.PathEffect = SKPathEffect.CreateCorner(8); major.PathEffect = SKPathEffect.CreateCorner(8);
        int first = (int)Math.Ceiling(lo / step), last = (int)Math.Floor(hi / step);
        for (int i = first; i <= last; i++)
            foreach (var line in MarchingSquares.Trace(field, values, mask, i * step))
            {
                if (line.Count < 4) continue;
                using var path = proj.Path(line, false);
                c.DrawPath(path, i % 5 == 0 ? major : minor);
            }
        c.Restore();
    }

    // ───────────────────────── page ─────────────────────────

    public void DrawPage(SKCanvas canvas, string courseName, Plate plate)
    {
        var a = plate.Analysis;
        var proj = (UpProjection)plate.Projection;
        canvas.DrawImage(plate.Art, new SKRect(0, 0, W, H), new SKSamplingOptions(SKFilterMode.Linear));
        using var ink = new SKPaint { IsAntialias = true, Color = Ink };
        var pin = proj.Page(PinOf(a));

        // Arc labels, purple serif, at each arc's right end.
        using (var f = new SKFont(_serif, 15) { Subpixel = true })
        using (var purple = new SKPaint { IsAntialias = true, Color = Arc })
        using (var halo = new SKPaint { IsAntialias = true, Color = Paper.WithAlpha(220), Style = SKPaintStyle.Stroke, StrokeWidth = 5, StrokeJoin = SKStrokeJoin.Round })
            foreach (int y in ArcYards(a))
            {
                var (end, outward) = PinArcs.LabelEnd(pin, proj.Page(a.BackTee), (float)(HoleAnalysis.Yard * proj.UnitsPerMetre), y);
                var at = new SKPoint(end.X + outward.X * 6, end.Y + outward.Y * 6 + 5);
                if (at.Y > MapBottom - 20) continue;
                canvas.DrawText(y.ToString(), at.X, at.Y, SKTextAlign.Left, f, halo);
                canvas.DrawText(y.ToString(), at.X, at.Y, SKTextAlign.Left, f, purple);
            }

        // The hole's disc below the back tee.
        var tee = proj.Page(a.BackTee);
        var disc = new SKPoint(tee.X, Math.Min(MapBottom - 30, tee.Y + 26));
        using (var ring = new SKPaint { IsAntialias = true, Color = SKColors.White.WithAlpha(235) }) canvas.DrawCircle(disc, 14, ring);
        using (var d = new SKPaint { IsAntialias = true, Color = a.Hole.Number <= 9 ? Purple : BackNine }) canvas.DrawCircle(disc, 12.5f, d);
        using (var f = new SKFont(_serif, 14) { Subpixel = true })
        using (var white = new SKPaint { IsAntialias = true, Color = SKColors.White })
            canvas.DrawText(a.Hole.Number.ToString(), disc.X, disc.Y + 5, SKTextAlign.Center, f, white);

        DrawCompassAndScale(canvas, proj);

        // The panel: the double handle, the big number, the name, and PAR · YARDS.
        using (var handle = new SKPaint { IsAntialias = true, Color = Muted, Style = SKPaintStyle.Stroke, StrokeWidth = 0.9f })
        { canvas.DrawLine(W / 2 - 26, MapBottom + 12, W / 2 + 26, MapBottom + 12, handle); canvas.DrawLine(W / 2 - 26, MapBottom + 15, W / 2 + 26, MapBottom + 15, handle); }
        float baseline = MapBottom + 110;
        using var numFont = new SKFont(_serif, 92) { Subpixel = true };
        using var purpleInk = new SKPaint { IsAntialias = true, Color = Purple };
        string num = a.Hole.Number.ToString();
        canvas.DrawText(num, 60, baseline, SKTextAlign.Left, numFont, purpleInk);
        float x = 60 + numFont.MeasureText(num) + 26;
        string name = string.IsNullOrWhiteSpace(plate.HoleName) ? courseName : plate.HoleName.Trim();
        using (var nameFont = new SKFont(_serif, 36) { Subpixel = true })
        {
            while (nameFont.MeasureText(name) > ProfileBox.Left - x - 24 && nameFont.Size > 14) nameFont.Size *= 0.95f;
            canvas.DrawText(name, x, baseline - 44, SKTextAlign.Left, nameFont, ink);
        }
        Spaced(canvas, $"PAR {a.Hole.Par}  ·  {a.LengthYards} YARDS", x, baseline - 8, 14, Ink, 0.22f);

        DrawProfile(canvas, a);

        // The tee sets, spaced capitals, under a hairline.
        using (var hair = new SKPaint { IsAntialias = true, Color = Muted.WithAlpha(150), Style = SKPaintStyle.Stroke, StrokeWidth = 0.7f })
            canvas.DrawLine(40, baseline + 26, W - 40, baseline + 26, hair);
        string tees = string.Join("   ·   ", a.TeeSets.Reverse().Select(t => $"{t.Name.ToUpperInvariant()} {t.Yards}"));
        Spaced(canvas, tees, W / 2, baseline + 50, 10.5f, Muted, 0.16f, SKTextAlign.Center);

        // Credits along the foot.
        using (var it = new SKFont(_italic, 11) { Subpixel = true })
        using (var muted = new SKPaint { IsAntialias = true, Color = Muted })
        {
            if (!string.IsNullOrWhiteSpace(_o.Credit)) canvas.DrawText($"Laid out by {_o.Credit.Trim()}", 40, H - 22, SKTextAlign.Left, it, muted);
            canvas.DrawText(courseName, W - 40, H - 22, SKTextAlign.Right, it, muted);
            canvas.DrawText(StyleCredit, W / 2, H - 22, SKTextAlign.Center, it, muted);
        }
        Spaced(canvas, Attribution.Text.ToUpperInvariant(), W / 2, H - 8, 5.5f, Muted, 0.16f, SKTextAlign.Center);
    }

    /// <summary>
    /// 6.1.0: the hole's height from the back tee to the green, a purple line over a faint purple wash with yards under it
    /// every 100. The tee is 0 ft; the low point (or the high point, when the hole climbs) is dotted and labelled.
    /// </summary>
    void DrawProfile(SKCanvas canvas, HoleAnalysis a)
    {
        var profile = HoleProfile.Of(a);
        if (profile.Count < 2) return;
        var box = ProfileBox;
        var span = HoleProfile.Span(profile);
        var pts = HoleProfile.Points(profile, box, span);
        double last = profile[^1].Yards;
        Spaced(canvas, "PROFILE  ·  TEE TO GREEN", box.Left, box.Top - 16, 9, Ink, 0.16f);
        var (line, area) = HoleProfile.Paths(pts, box.Bottom);
        using (line) using (area)
        {
            using (var wash = new SKPaint { IsAntialias = true, Color = Purple.WithAlpha(26) }) canvas.DrawPath(area, wash);
            using var pen = new SKPaint { IsAntialias = true, Color = Purple, Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f, StrokeJoin = SKStrokeJoin.Round };
            canvas.DrawPath(line, pen);
        }
        using var axis = new SKPaint { IsAntialias = true, Color = Muted, Style = SKPaintStyle.Stroke, StrokeWidth = 0.7f };
        canvas.DrawLine(box.Left, box.Bottom, box.Right, box.Bottom, axis);
        using var small = new SKFont(_serif, 10) { Subpixel = true };
        using var muted = new SKPaint { IsAntialias = true, Color = Muted };
        for (int y = 0; y <= last; y += 100)
        {
            float x = (float)(box.Left + box.Width * y / last);
            canvas.DrawLine(x, box.Bottom, x, box.Bottom + 4, axis);
            canvas.DrawText(y.ToString(), x, box.Bottom + 15, SKTextAlign.Center, small, muted);
        }
        using var it = new SKFont(_italic, 12) { Subpixel = true };
        using var purple = new SKPaint { IsAntialias = true, Color = Purple };
        static string Ft(double f) { int r = (int)Math.Round(f); return r > 0 ? $"+{r} ft" : $"{r} ft"; }
        canvas.DrawText("0 ft", box.Left - 5, pts[0].Y + 4, SKTextAlign.Right, it, purple);   // left of the tee, clear of the heading
        // The point furthest from the tee's height: the low point on a hole that falls, the high point on one that climbs.
        var low = profile.MinBy(p => p.Feet)!; var high = profile.MaxBy(p => p.Feet)!;
        var mark = -low.Feet >= high.Feet ? low : high;
        if (Math.Abs(mark.Feet) >= 3 && mark.Yards > 20)
        {
            var at = pts[profile.ToList().IndexOf(mark)];
            canvas.DrawCircle(at, 3, purple);
            string text = $"{(mark == low ? "low" : "high")} {Ft(mark.Feet)}";
            float tx = Math.Min(at.X, box.Right - it.MeasureText(text) / 2);
            canvas.DrawText(text, tx, Math.Max(box.Top + 2, at.Y - 22), SKTextAlign.Center, it, purple);   // above the dot, clear of the line
        }
    }

    void DrawCompassAndScale(SKCanvas canvas, UpProjection proj)
    {
        var c = new SKPoint(58, MapBottom - 62);
        var n = proj.Direction(MapProjection.North);
        var side = new SKPoint(-n.Y, n.X);
        float r = 22;
        using (var ring = new SKPaint { IsAntialias = true, Color = Ink, Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f }) canvas.DrawCircle(c, r, ring);
        SKPoint P(float along, float across) => new(c.X + n.X * along + side.X * across, c.Y + n.Y * along + side.Y * across);
        using var dark = new SKPaint { IsAntialias = true, Color = BackNine }; using var light = new SKPaint { IsAntialias = true, Color = Paper };
        using var edge = new SKPaint { IsAntialias = true, Color = Ink, Style = SKPaintStyle.Stroke, StrokeWidth = 0.6f };
        using (var p = new SKPath()) { p.MoveTo(P(r + 7, 0)); p.LineTo(P(0, 4.5f)); p.LineTo(P(0, 0)); p.Close(); canvas.DrawPath(p, dark); canvas.DrawPath(p, edge); }
        using (var p = new SKPath()) { p.MoveTo(P(r + 7, 0)); p.LineTo(P(0, -4.5f)); p.LineTo(P(0, 0)); p.Close(); canvas.DrawPath(p, light); canvas.DrawPath(p, edge); }
        using (var p = new SKPath()) { p.MoveTo(P(-r - 7, 0)); p.LineTo(P(0, 4.5f)); p.LineTo(P(0, -4.5f)); p.Close(); canvas.DrawPath(p, light); canvas.DrawPath(p, edge); }
        using (var f = new SKFont(_italic, 10)) using (var ink = new SKPaint { IsAntialias = true, Color = Ink })
        { var np = P(r + 15, 0); canvas.DrawText("N", np.X, np.Y + 3.5f, SKTextAlign.Center, f, ink); }
        float bar = (float)(100 * HoleAnalysis.Yard * proj.UnitsPerMetre);
        float x0 = c.X + r + 22, y = c.Y + 14;
        using (var b = new SKPaint { IsAntialias = true, Color = BackNine, StrokeWidth = 3.5f, Style = SKPaintStyle.Stroke }) canvas.DrawLine(x0, y, x0 + bar, y, b);
        Spaced(canvas, "100 yards", x0, y - 7, 10, Ink, 0.06f, SKTextAlign.Left);
    }

    void Spaced(SKCanvas canvas, string text, float x, float baseline, float size, SKColor colour, float track, SKTextAlign align = SKTextAlign.Left)
    {
        using var font = new SKFont(_serif, size) { Subpixel = true };
        using var paint = new SKPaint { Color = colour, IsAntialias = true };
        float total = text.Sum(ch => font.MeasureText(ch.ToString())) + track * size * (text.Length - 1);
        float cx = align switch { SKTextAlign.Center => x - total / 2, SKTextAlign.Right => x - total, _ => x };
        foreach (char ch in text) { string s = ch.ToString(); canvas.DrawText(s, cx, baseline, SKTextAlign.Left, font, paint); cx += font.MeasureText(s) + track * size; }
    }
}
