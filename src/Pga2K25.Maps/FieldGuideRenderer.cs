using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// The Field Guide scorecard map style (5.5), inspired by GroundWorthKnowing's course maps: a quiet topographic course map on cream paper. Fine tan contours
/// over the whole ground with darker index lines, a soft pale band of rough round sage fairways ringed by a thin green
/// line, deep green greens with a dark edge, white bunkers with an ink edge, and each hole's line from the back tee to its
/// pin, purple on the front nine and dark green on the back, with a numbered disc and a small flag. Below the map, a
/// title panel in a high-contrast serif: the course name, an italic credit line and a ruled scorecard. A compass and a
/// "100 yards" bar sit in the map's lower corner, and the credit "Inspired by GroundWorthKnowing" at the foot. 18 × 24 in
/// portrait; page units are 1/100 in, "px" at 300 dpi.
/// </summary>
public sealed class FieldGuideRenderer : IDisposable
{
    public const float PageW = 1800, PageH = 2400;
    public const string StyleCredit = "Inspired by GroundWorthKnowing";
    const float Px = 1f / 3f;

    // Estimated by eye from the reference screenshots (to be confirmed).
    public static readonly SKColor Paper = SKColor.Parse("#F3EBDA"), PanelPaper = SKColor.Parse("#F7F1E3"),
        ContourMinor = SKColor.Parse("#D2BB97"), ContourMajor = SKColor.Parse("#B48557"), Boundary = SKColor.Parse("#8E8F86"),
        Rough = SKColor.Parse("#DCDDC3"), Fairway = SKColor.Parse("#C6D59F"), FairwayEdge = SKColor.Parse("#5F7F4F"),
        Green = SKColor.Parse("#6E9A62"), GreenEdge = SKColor.Parse("#1F3527"), Sand = SKColor.Parse("#FBF7EE"), SandEdge = SKColor.Parse("#24352A"),
        Water = SKColor.Parse("#BACAC3"), WaterEdge = SKColor.Parse("#5D7A72"), Tree = SKColor.Parse("#A9BF8D"),
        Front = SKColor.Parse("#5B3F8C"), Back = SKColor.Parse("#1F3B2A"), Ink = SKColor.Parse("#24302A"), Muted = SKColor.Parse("#6A6B62");

    readonly ScorecardMapOptions _o;
    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly SKTypeface _serif, _italic;

    public SKSize Page { get; } = new(PageW, PageH);
    public SKRect MapBox { get; } = new(0.035f * PageW, 0.025f * PageH, 0.965f * PageW, 0.775f * PageH);
    public SKRect PanelBox => new(0, MapBox.Bottom, PageW, PageH);
    public IReadOnlyList<Vec2> Parcel { get; }
    public MapProjection Projection { get; }

    public FieldGuideRenderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options;
        Parcel = PortraitParcel.Build(layers, soft: true);
        var pts = layers.Holes.SelectMany(h => h.Route).Concat(layers.Greens.SelectMany(g => g)).ToList();
        if (pts.Count == 0) pts = [new Vec2(0, 0), new Vec2(1, 1)];
        double rot = options.AutoRotate ? MapProjection.BestRotation(pts, MapBox) : MapProjection.NorthUpRotation;
        Projection = MapProjection.Fit(pts, MapBox, rot, 1.10);
        _serif = Face("OldStandard-Regular.ttf", SKFontStyle.Normal);
        _italic = Face("OldStandard-Italic.ttf", SKFontStyle.Italic);
    }

    public void Dispose() { _serif.Dispose(); _italic.Dispose(); }

    static SKTypeface Face(string file, SKFontStyle style)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", "sketches", file);
        if (File.Exists(path) && SKTypeface.FromFile(path) is { } t) return t;
        return SKTypeface.FromFamilyName("Georgia", style);
    }

    static SKPaint Fill(SKColor c) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Fill };
    static SKPaint Stroke(SKColor c, float w) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = w, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };

    SKPath PathOf(IEnumerable<IReadOnlyList<Vec2>> rings, bool evenOdd = false)
    {
        using var b = new SKPathBuilder { FillType = evenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding };
        foreach (var r in rings.Where(r => r.Count >= 3)) Projection.AddPolyline(b, r, true);
        return b.Detach();
    }

    public void Draw(SKCanvas canvas)
    {
        canvas.Clear(Paper);
        float k = Projection.PointsPerMetre;

        var bunkers = _layers.MergedBunkers(10);
        using var grass = PathOf(_layers.Grass);
        using var fairways = PathOf(ShapeMerger.Merge(_layers.Fairways.Where(f => f.Count >= 3).Select(f => (IReadOnlyList<Vec2>)f).ToList(), [], [], closeRadius: 0.3, smooth: 0.4, cell: 0.5), evenOdd: true);
        using var greens = PathOf(_layers.Greens);
        using var sand = PathOf(bunkers);
        using var water = PathOf(_layers.WaterAreas.Concat(_layers.WaterWalls).Concat(_layers.WaterBodies.SelectMany(b => b)), evenOdd: true);

        canvas.Save();
        canvas.ClipRect(MapBox);

        // Contours over the whole ground: fine tan lines, every fifth darker.
        // Inside the property at full strength; outside it (often the plot's steep edges) faded well back.
        using (var aerial = Aerial.Build(_course, _layers, Projection, MapBox, maxContours: 55))
        using (var parcelClip = Parcel.Count >= 3 ? PathOf([Parcel]) : null)
        {
            using var minor = new SKPath(); using var major = new SKPath();
            foreach (var (a, b, isMajor) in aerial.Segments) { var p = isMajor ? major : minor; p.MoveTo(a); p.LineTo(b); }
            foreach (bool inside in new[] { true, false })
            {
                if (parcelClip is null && !inside) continue;
                canvas.Save();
                foreach (var off in new[] { greens, sand, water }) canvas.ClipPath(off, SKClipOperation.Difference, antialias: true);
                if (parcelClip is not null) canvas.ClipPath(parcelClip, inside ? SKClipOperation.Intersect : SKClipOperation.Difference, antialias: true);
                float fade = inside ? 1f : 0.35f;
                using (var s = Stroke(ContourMinor.WithAlpha((byte)(255 * fade)), 1.5f * Px)) canvas.DrawPath(minor, s);
                using (var s = Stroke(ContourMajor.WithAlpha((byte)(170 * fade)), 2.3f * Px)) canvas.DrawPath(major, s);
                canvas.Restore();
            }
        }

        // The property line: a thin grey dash-dot.
        if (Parcel.Count >= 3)
        {
            using var parcel = PathOf([Parcel]);
            using var line = Stroke(Boundary.WithAlpha(170), 1.6f * Px);
            line.PathEffect = SKPathEffect.CreateDash([18 * Px, 8 * Px, 3 * Px, 8 * Px], 0);
            canvas.DrawPath(parcel, line);
        }

        // Rough: a soft pale band, its edge feathered.
        using (var r = Fill(Rough.WithAlpha(200))) { r.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 6 * Px); canvas.DrawPath(grass, r); }
        using (var r = Stroke(Rough.WithAlpha(150), 10 * k)) { r.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 8 * Px); canvas.DrawPath(fairways, r); }

        // Water: a muted grey-green with a thin edge.
        using (var f = Fill(Water)) canvas.DrawPath(water, f);
        using (var e = Stroke(WaterEdge, 1.4f * Px)) canvas.DrawPath(water, e);
        foreach (var rb in _layers.TrimToPlay(_layers.WaterRibbons, 60))
        {
            using var path = Projection.Path(rb.Points, false);
            using (var o = Stroke(WaterEdge, Math.Max(3f * Px, (float)(rb.Width * k) + 1.4f * Px))) canvas.DrawPath(path, o);
            using (var i = Stroke(Water, Math.Max(1.6f * Px, (float)(rb.Width * k)))) canvas.DrawPath(path, i);
        }

        // Trees and bushes: faint soft sage, so they tint the ground rather than dot it.
        using (var t = Fill(Tree.WithAlpha(80)))
        {
            t.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2 * Px);
            foreach (var o in _course.PlacedObjects.Where(o => Landscape.IsTree(o) || Landscape.IsBush(o)))
                canvas.DrawCircle(Projection.Map(o.Position), (float)Math.Clamp(o.Scale * 1.8, 2, 6) * k, t);
        }

        // Fairways: sage, lightly see-through so the contours read across them, a thin green edge.
        using (var f = Fill(Fairway.WithAlpha(215))) canvas.DrawPath(fairways, f);
        using (var e = Stroke(FairwayEdge, 1.3f * Px)) canvas.DrawPath(fairways, e);

        // Tees: small pads of fairway.
        using (var f = Fill(Fairway)) using (var e = Stroke(FairwayEdge, 1f * Px))
            foreach (var h in _layers.Holes)
                foreach (var tee in h.Hole.Tees)
                {
                    var c = Projection.Map(tee); float r = Math.Max(4 * k, 4 * Px * 3);
                    canvas.DrawOval(c, new SKSize(r, r * 0.7f), f); canvas.DrawOval(c, new SKSize(r, r * 0.7f), e);
                }

        // Bunkers: white with an ink edge.
        using (var f = Fill(Sand)) canvas.DrawPath(sand, f);
        using (var e = Stroke(SandEdge, 1.6f * Px)) canvas.DrawPath(sand, e);

        // Greens: deep green, dark edge.
        using (var f = Fill(Green)) canvas.DrawPath(greens, f);
        using (var e = Stroke(GreenEdge, 2.2f * Px)) canvas.DrawPath(greens, e);

        DrawRoutes(canvas);
        canvas.Restore();

        // Fade the map's foot into the panel.
        using (var fade = new SKPaint())
        {
            fade.Shader = SKShader.CreateLinearGradient(new SKPoint(0, MapBox.Bottom - 60), new SKPoint(0, MapBox.Bottom),
                [Paper.WithAlpha(0), Paper], SKShaderTileMode.Clamp);
            canvas.DrawRect(new SKRect(0, MapBox.Bottom - 60, PageW, MapBox.Bottom), fade);
        }
        DrawCompassAndScale(canvas);
        DrawPanel(canvas);
    }

    static SKPoint Normalize(SKPoint v) { float l = Math.Max(1e-4f, v.Length); return new SKPoint(v.X / l, v.Y / l); }

    /// <summary>Each hole's line, back tee to pin, a dot at the tee, a flag at the pin and a numbered disc along it.</summary>
    void DrawRoutes(SKCanvas canvas)
    {
        var discs = new List<(SKPoint At, int Number, SKColor Colour)>();
        foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2))
        {
            var colour = h.Hole.Number <= 9 ? Front : Back;
            var pts = h.Route.Select(Projection.Map).ToList();
            if (h.Hole.Pins.Count > 0) pts[^1] = Projection.Map(h.Hole.Pins[0]);
            using var path = new SKPath();
            path.MoveTo(pts[0]); foreach (var q in pts.Skip(1)) path.LineTo(q);
            using (var line = Stroke(colour.WithAlpha(230), 2.6f * Px)) canvas.DrawPath(path, line);
            using (var dot = Fill(colour)) canvas.DrawCircle(pts[0], 5.5f * Px * 1.5f, dot);
            Flag(canvas, pts[^1], colour);
            discs.Add((Along(pts, 0.42f), h.Hole.Number, colour));
        }
        // Discs on top of every line.
        using var font = new SKFont(_serif, 24) { Subpixel = true };
        foreach (var (at, n, colour) in discs)
        {
            using (var ring = Fill(SKColors.White.WithAlpha(235))) canvas.DrawCircle(at, 22, ring);
            using (var disc = Fill(colour)) canvas.DrawCircle(at, 19.5f, disc);
            using var white = new SKPaint { Color = SKColors.White, IsAntialias = true };
            canvas.DrawText(n.ToString(), at.X, at.Y + 8.5f, SKTextAlign.Center, font, white);
        }
    }

    static void Flag(SKCanvas canvas, SKPoint foot, SKColor colour)
    {
        var top = new SKPoint(foot.X, foot.Y - 26);
        using (var staff = Stroke(GreenEdge, 2.2f * Px)) canvas.DrawLine(foot, top, staff);
        using var flag = new SKPath();
        flag.MoveTo(top); flag.LineTo(top.X + 15, top.Y + 4.5f); flag.LineTo(top.X, top.Y + 9); flag.Close();
        using var f = Fill(colour); canvas.DrawPath(flag, f);
    }

    static SKPoint Along(List<SKPoint> pts, float t)
    {
        float total = 0; for (int i = 1; i < pts.Count; i++) total += SKPoint.Distance(pts[i - 1], pts[i]);
        float want = t * total;
        for (int i = 1; i < pts.Count; i++)
        {
            float seg = SKPoint.Distance(pts[i - 1], pts[i]);
            if (want <= seg || i == pts.Count - 1) { var d = Normalize(pts[i] - pts[i - 1]); return new SKPoint(pts[i - 1].X + d.X * Math.Min(want, seg), pts[i - 1].Y + d.Y * Math.Min(want, seg)); }
            want -= seg;
        }
        return pts[0];
    }

    /// <summary>A ringed compass with a two-tone needle pointing north, and a "100 yards" bar, in the map's lower left.</summary>
    void DrawCompassAndScale(SKCanvas canvas)
    {
        var c = new SKPoint(MapBox.Left + 80, MapBox.Bottom - 120);
        var n = Normalize(Projection.MapDirection(MapProjection.North));
        var side = new SKPoint(-n.Y, n.X);
        float r = 46;
        using (var ring = Stroke(Ink, 1.4f)) canvas.DrawCircle(c, r, ring);
        using var dark = Fill(Back); using var light = Fill(Paper); using var edge = Stroke(Ink, 1.1f);
        SKPoint P(float along, float across) => new(c.X + n.X * along + side.X * across, c.Y + n.Y * along + side.Y * across);
        using (var a = new SKPath()) { a.MoveTo(P(r + 14, 0)); a.LineTo(P(0, 9)); a.LineTo(P(0, 0)); a.Close(); canvas.DrawPath(a, dark); canvas.DrawPath(a, edge); }
        using (var a = new SKPath()) { a.MoveTo(P(r + 14, 0)); a.LineTo(P(0, -9)); a.LineTo(P(0, 0)); a.Close(); canvas.DrawPath(a, light); canvas.DrawPath(a, edge); }
        using (var a = new SKPath()) { a.MoveTo(P(-r - 14, 0)); a.LineTo(P(0, 9)); a.LineTo(P(0, -9)); a.Close(); canvas.DrawPath(a, light); canvas.DrawPath(a, edge); }
        using var font = new SKFont(_serif, 20) { Subpixel = true };
        using var ink = new SKPaint { Color = Ink, IsAntialias = true };
        var np = P(r + 30, 0);
        canvas.DrawText("N", np.X, np.Y + 7, SKTextAlign.Center, font, ink);

        float bar = (float)(100 * 0.9144 * Projection.PointsPerMetre);
        float x0 = c.X + r + 50, y = c.Y + 24;
        using (var b = Stroke(Back, 7)) { b.StrokeCap = SKStrokeCap.Butt; canvas.DrawLine(x0, y, x0 + bar, y, b); }
        Spaced(canvas, "100 yards", x0, y - 14, 20, Ink, 0.06f, _serif, SKTextAlign.Left);
    }

    float Spaced(SKCanvas canvas, string text, float x, float baseline, float size, SKColor colour, float track, SKTypeface face, SKTextAlign align = SKTextAlign.Center)
    {
        if (text.Length == 0) return 0;
        using var font = new SKFont(face, size) { Subpixel = true };
        using var paint = new SKPaint { Color = colour, IsAntialias = true };
        float total = text.Sum(ch => font.MeasureText(ch.ToString())) + track * size * (text.Length - 1);
        float cx = align switch { SKTextAlign.Center => x - total / 2, SKTextAlign.Right => x - total, _ => x };
        foreach (char ch in text) { string s = ch.ToString(); canvas.DrawText(s, cx, baseline, SKTextAlign.Left, font, paint); cx += font.MeasureText(s) + track * size; }
        return total;
    }

    /// <summary>The title panel: a double rule, the course name, an italic credit line, the scorecard and the credits.</summary>
    void DrawPanel(SKCanvas canvas)
    {
        var p = PanelBox;
        using (var f = Fill(PanelPaper)) canvas.DrawRect(p, f);
        using (var rule = Stroke(Ink, 2.2f)) canvas.DrawLine(0, p.Top, PageW, p.Top, rule);
        using (var handle = Stroke(Muted, 1.6f)) { canvas.DrawLine(PageW / 2 - 50, p.Top + 22, PageW / 2 + 50, p.Top + 22, handle); canvas.DrawLine(PageW / 2 - 50, p.Top + 28, PageW / 2 + 50, p.Top + 28, handle); }

        string name = string.IsNullOrWhiteSpace(_o.Title) ? (_course.Name ?? "").Trim() : _o.Title.Trim();
        using (var title = new SKFont(_serif, 96) { Subpixel = true })
        {
            while (title.MeasureText(name) > PageW * 0.86f && title.Size > 20) title.Size *= 0.95f;
            using var ink = new SKPaint { Color = Ink, IsAntialias = true };
            canvas.DrawText(name, PageW / 2, p.Top + 130, SKTextAlign.Center, title, ink);
        }
        using (var it = new SKFont(_italic, 34) { Subpixel = true })
        {
            using var muted = new SKPaint { Color = SKColor.Parse("#4E5048"), IsAntialias = true };
            string credit = string.IsNullOrWhiteSpace(_o.Credit) ? "" : $"Laid out by {_o.Credit.Trim()}{(_o.Year is { } y ? $", {y}" : "")}";
            string sub = string.IsNullOrWhiteSpace(_o.Subtitle) ? "" : _o.Subtitle.Trim();
            float y0 = p.Top + 180;
            if (credit.Length > 0) { canvas.DrawText(credit, PageW / 2, y0, SKTextAlign.Center, it, muted); y0 += 42; }
            if (sub.Length > 0) canvas.DrawText(sub, PageW / 2, y0, SKTextAlign.Center, it, muted);
        }
        DrawScorecard(canvas, new SKRect(110, p.Top + 260, PageW - 110, PageH - 90));
        using (var it = new SKFont(_italic, 22) { Subpixel = true })
        using (var muted = new SKPaint { Color = Muted, IsAntialias = true })
            canvas.DrawText(StyleCredit, PageW / 2, PageH - 50, SKTextAlign.Center, it, muted);
        Spaced(canvas, Attribution.Text.ToUpperInvariant(), PageW / 2, PageH - 22, 11, Muted, 0.18f, _serif);
    }

    /// <summary>A ruled card: HOLE 1–9 OUT 10–18 IN TOTAL; a row per tee set (longest first, up to four) and PAR.</summary>
    void DrawScorecard(SKCanvas canvas, SKRect box)
    {
        var holes = _course.Holes.OrderBy(h => h.Number).ToList();
        if (holes.Count == 0) return;
        int sets = holes.Max(h => Math.Max(1, h.Tees.Count));
        var order = Enumerable.Range(0, sets).Reverse().Take(4).ToList();
        var names = _o.Holes?.Tees ?? [];
        int Yards(Hole h, int set) => (int)Math.Round(h.TeeSetLength(Math.Min(set, h.Tees.Count - 1)) / 0.9144);
        var front = holes.Take(9).ToList(); var back = holes.Skip(9).ToList();
        var cols = new List<(string Head, Func<int, string> Cell, Func<string> Par)>();
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var h in front) cols.Add((h.Number.ToString(ci), s => Yards(h, order[s]).ToString(ci), () => h.Par.ToString(ci)));
        cols.Add(("OUT", s => front.Sum(h => Yards(h, order[s])).ToString("N0", ci), () => front.Sum(h => h.Par).ToString(ci)));
        if (back.Count > 0)
        {
            foreach (var h in back) cols.Add((h.Number.ToString(ci), s => Yards(h, order[s]).ToString(ci), () => h.Par.ToString(ci)));
            cols.Add(("IN", s => back.Sum(h => Yards(h, order[s])).ToString("N0", ci), () => back.Sum(h => h.Par).ToString(ci)));
            cols.Add(("TOTAL", s => holes.Sum(h => Yards(h, order[s])).ToString("N0", ci), () => holes.Sum(h => h.Par).ToString(ci)));
        }
        int rows = 2 + order.Count;
        float labelW = 150, colW = (box.Width - labelW) / cols.Count;
        float pitch = Math.Min(46, box.Height / rows);
        using var ruleStrong = Stroke(Ink, 1.6f); using var rule = Stroke(Muted.WithAlpha(150), 0.9f);
        using var ink = new SKPaint { Color = Ink, IsAntialias = true };
        using var fig = new SKFont(_serif, pitch * 0.48f) { Subpixel = true };
        float y = box.Top;
        canvas.DrawLine(box.Left, y, box.Right, y, ruleStrong);
        void Row(string label, Func<int, string> cell, bool strong, SKColor? colour = null)
        {
            Spaced(canvas, label, box.Left + 4, y + pitch * 0.65f, pitch * 0.34f, colour ?? Ink, 0.22f, _serif, SKTextAlign.Left);
            for (int i = 0; i < cols.Count; i++)
                canvas.DrawText(cell(i), box.Left + labelW + colW * (i + 0.5f), y + pitch * 0.66f, SKTextAlign.Center, fig, ink);
            y += pitch;
            canvas.DrawLine(box.Left, y, box.Right, y, strong ? ruleStrong : rule);
        }
        Row("HOLE", i => cols[i].Head, true);
        for (int s = 0; s < order.Count; s++)
        {
            int set = s;
            string label = (order[s] < names.Count ? names[order[s]] : $"Tee {order[s] + 1}").ToUpperInvariant();
            Row(label, i => cols[i].Cell(set), false);
        }
        Row("PAR", i => cols[i].Par(), true);
        // Column rules either side of the subtotals, and the nines tinted by their colour.
        for (int i = 0; i < cols.Count; i++)
            if (cols[i].Head is "OUT" or "IN" or "TOTAL")
            {
                float x = box.Left + labelW + colW * i;
                canvas.DrawLine(x, box.Top, x, y, rule);
                canvas.DrawLine(x + colW, box.Top, x + colW, y, rule);
            }
        using (var f = Fill(Front)) canvas.DrawRect(box.Left + labelW, box.Top - 6, colW * 9, 4, f);
        if (back.Count > 0) using (var f = Fill(Back)) canvas.DrawRect(box.Left + labelW + colW * 10, box.Top - 6, colW * back.Count, 4, f);
    }
}
