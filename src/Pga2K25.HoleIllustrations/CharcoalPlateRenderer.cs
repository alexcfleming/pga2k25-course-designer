using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.HoleIllustrations;

/// <summary>
/// The Charcoal look, in the style of Charcoal Golf's mixed-media hole plates: a precise ink plan over a loose
/// watercolour body, roughed up with drips and spatter. Portrait 18 × 24 in, green at the top, tees floating below.
/// One continuous turf mass, darker where its pigment pools at the edge, with an earthy halo bleeding into the paper;
/// bunkers left as paper with jagged lips; translucent circles, wash bands and pencil construction lines behind; wobbly
/// ink contours, hatching on the shadow side, hair strokes and seismograph lines on top; yardage rulers to each tee
/// and a hand-lettered title (Studio's own stroke capitals) in the open side. Built procedurally from the hole data:
/// nothing is traced or sampled from any plate. Every random choice is seeded from the hole, so a plate renders the
/// same pixels each time; <see cref="IllustrationOptions.SeedOffset"/> rerolls it.
/// </summary>
public sealed class CharcoalPlateRenderer : IPlateRenderer
{
    public const string StyleCredit = "Illustration style inspired by Charcoal Golf (@charcoalgolf)";

    /// <summary>18 × 24 in portrait, in units of 1/100 in.</summary>
    public const float PageWidth = 1800, PageHeight = 2400;
    public SKSize PageSize => new(PageWidth, PageHeight);

    /// <summary>The style's colours and weights in one place (tune on proofs).</summary>
    public sealed record Style
    {
        public SKColor Paper { get; init; } = SKColor.Parse("#F4F0E6");
        public SKColor Ink { get; init; } = SKColor.Parse("#2A2622");
        public SKColor Pencil { get; init; } = SKColor.Parse("#8C8880");
        public SKColor TurfDeep { get; init; } = SKColor.Parse("#4F6B2E");
        public SKColor TurfMid { get; init; } = SKColor.Parse("#8DAA55");
        public SKColor GreenSurface { get; init; } = SKColor.Parse("#A7C07A");
        public SKColor MowLight { get; init; } = SKColor.Parse("#C3D69A");
        public SKColor Sand { get; init; } = SKColor.Parse("#F1E9D4");
        public SKColor Sienna { get; init; } = SKColor.Parse("#8A6A3E");
        public SKColor Ochre { get; init; } = SKColor.Parse("#D9A83A");
        public SKColor Lavender { get; init; } = SKColor.Parse("#B8B4C6");
        public SKColor Sage { get; init; } = SKColor.Parse("#C9D3B5");
        public SKColor Blush { get; init; } = SKColor.Parse("#E3B3B3");
        public SKColor Water { get; init; } = SKColor.Parse("#9DB4BE");
        /// <summary>The pale rough band from the tees to the fairway, and its width (yds).</summary>
        public SKColor TeeBand { get; init; } = SKColor.Parse("#C3CD9C");
        public double TeeBandYards { get; init; } = 20;
        /// <summary>Ink contour width (pt) and its wobble (pt).</summary>
        public float ContourPt { get; init; } = 1.25f;
        public float WobblePt { get; init; } = 1.0f;
        public (int Min, int Max) Circles { get; init; } = (3, 7);
        public (int Min, int Max) Drips { get; init; } = (6, 16);
        public (int Min, int Max) Seismographs { get; init; } = (2, 5);
        public (int Min, int Max) HairStrokes { get; init; } = (20, 60);
        /// <summary>How far the turf reaches either side of the line of play (yds), and round a par 3's green.</summary>
        public double CorridorYards { get; init; } = 30;
        public double Par3GreenYards { get; init; } = 40;
    }

    const float R = PlateLayout.RasterScale;          // raster px per page unit (300 dpi)
    const float PT = R * 100f / 72f;                   // raster px per point
    static readonly SKRect Margin = new(110, 110, PageWidth - 110, PageHeight - 130);

    readonly IllustrationOptions _o;
    readonly Style _s;
    readonly SKTypeface _italic;

    public CharcoalPlateRenderer(IllustrationOptions options, IProgress<string>? log = null, Style? style = null)
    {
        _o = options;
        _s = style ?? new Style();
        string lora = Path.Combine(AppContext.BaseDirectory, "fonts", "lora", "Lora-Italic[wght].ttf");
        _italic = File.Exists(lora) ? SKTypeface.FromFile(lora) : SKTypeface.FromFamilyName("Georgia", SKFontStyle.Italic);
        if (!File.Exists(lora)) log?.Report("Hole illustrations: Lora isn't bundled; setting the Charcoal hole names in Georgia.");
    }

    public void Dispose() => _italic.Dispose();

    /// <summary>Called after each band of the art with a snapshot of the raster so far (for the layer contact sheet).</summary>
    public Action<string, SKImage>? OnBand { get; set; }

    /// <summary>Called with each turf shape as it is settled, in page pixels: "tee band", "fairway" (as drawn and mown), "rough", "green" and "turf" (the whole mass).</summary>
    public Action<string, SKPath>? OnShape { get; set; }

    /// <summary>Where the page's type goes, worked out with the art so they never touch.</summary>
    public sealed record Layout(SKRect Title, bool TitleRight, IReadOnlyList<(SKPoint Tee, float Y, int Yards)> Rulers, float? MarginaliaY);

    /// <summary>
    /// World → page for a portrait plate: play runs up the page (green at the top). The hole is fitted so the turf takes
    /// about 68% of the page height, set a little left of centre so the right side is open for the title.
    /// </summary>
    public sealed class PortraitProjection : IPlateProjection
    {
        readonly MapProjection _turn;
        readonly double _latMid;
        readonly float _cx, _yTee;
        public float UnitsPerMetre { get; }
        public Layout? Layout { get; internal set; }

        public PortraitProjection(HoleAnalysis a, IEnumerable<Vec2> extent)
        {
            _turn = MapProjection.Place(a.RotationDegrees, a.BackTee, 1f, new SKPoint(0, 0));
            var pts = extent.Select(p => _turn.Map(p)).ToList();
            double latMin = pts.Min(p => p.X), latMax = pts.Max(p => p.X), up = pts.Max(p => -p.Y), down = Math.Max(0, pts.Max(p => p.Y));
            _latMid = (latMin + latMax) / 2;
            float k = (float)Math.Min(PageHeight * 0.68 / (up + down + 30), PageWidth * 0.56 / (latMax - latMin + 40));
            UnitsPerMetre = k;
            _cx = PageWidth * 0.42f;
            // Centre the drawing's height a little above the middle, leaving the bottom for the rulers to breathe.
            float height = (float)(up + down) * k;
            _yTee = PageHeight * 0.47f + height / 2 - (float)down * k;
        }

        public SKPoint Page(Vec2 w)
        {
            var m = _turn.Map(w);
            return new SKPoint(_cx + (float)(m.X - _latMid) * UnitsPerMetre, _yTee + m.Y * UnitsPerMetre);
        }

        public SKPoint Pixel(Vec2 w) { var p = Page(w); return new SKPoint(p.X * R, p.Y * R); }
    }

    /// <summary>A stable seed from the hole (back-tee position and number) and the reroll offset.</summary>
    int Seed(HoleAnalysis a)
    {
        unchecked
        {
            uint h = 2166136261;
            foreach (int v in new[] { a.Hole.Number, (int)Math.Round(a.BackTee.X * 10), (int)Math.Round(a.BackTee.Z * 10), _o.SeedOffset })
                for (int b = 0; b < 4; b++) { h ^= (byte)(v >> (8 * b)); h *= 16777619; }
            return (int)(h & 0x7fffffff);
        }
    }

    // ───────────────────────── art ─────────────────────────

    public Plate Render(HoleAnalysis a, string? holeName = null, WasteShapes? waste = null)
    {
        int seed = Seed(a);
        var rnd = new Random(seed);
        bool par3 = a.Hole.Par == 3;
        double yd = HoleAnalysis.Yard;
        bool Own(List<Vec2> s) => !a.Foreign.Contains(s) && s.Count >= 3;

        // What the turf mass covers in the world, to fit the projection to it.
        var extent = new List<Vec2>(a.Route) { a.BackTee };
        extent.AddRange(a.TeeSets.Select(t => t.Tee));
        extent.AddRange(a.Greens.Where(Own).SelectMany(g => g));
        var proj = new PortraitProjection(a, extent);
        int w = (int)(PageWidth * R), h = (int)(PageHeight * R);
        var bounds = new SKRect(0, 0, w, h);
        float ppm = proj.UnitsPerMetre * R, ppy = (float)(ppm * yd);

        SKPath P(IReadOnlyList<Vec2> pts)
        {
            using var b = new SKPathBuilder();
            b.MoveTo(proj.Pixel(pts[0]));
            foreach (var q in pts.Skip(1)) b.LineTo(proj.Pixel(q));
            b.Close();
            return b.Detach();
        }
        SKPath Disk(Vec2 c, double metres) { var p = new SKPath(); var cp = proj.Pixel(c); p.AddCircle(cp.X, cp.Y, (float)(metres * ppm)); return p; }

        // ── shapes ──
        var route = a.Route.Select(proj.Pixel).ToList();
        var teePixels = a.TeeSets.Select(t => proj.Pixel(t.Tee)).ToList();
        float teeClearPx = (float)(18 * yd) * ppm;
        // The rough's corridor starts past the tees, so its round end stops short of them: the tees float as their own
        // pads, with no rough notched round them or left in scraps between them.
        var roughLine = TrimStart(route, ClearOfTees(route, teePixels, teeClearPx) + (float)_s.CorridorYards * ppy);
        using var corridor = new SKPath();
        using (var stroke = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = (float)(2 * _s.CorridorYards) * ppy, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round })
        using (var line = new SKPath())
        {
            line.MoveTo(roughLine[0]);
            foreach (var q in roughLine.Skip(1)) line.LineTo(q);
            stroke.GetFillPath(line, corridor);
        }
        using var green = InkLines.Union(a.Greens.Where(Own).Select(P));
        using var roughAll = InkLines.Union(a.Rough.Where(Own).Select(P));
        // The turf reaches out an organic shape round the line of play (round the green on a par 3): a corridor whose
        // edge swells and narrows, so the mass never shows a compass-drawn edge.
        var shapeRnd = new Random(seed ^ 0x5bd1e995);
        using var teeClear = InkLines.Union(a.TeeSets.Select(t => t.Tee).Distinct().Select(t => Disk(t, 18 * yd)));
        using var reachBase = par3 ? Disk(a.Green, _s.Par3GreenYards * yd) : new SKPath(corridor);
        using var reachPath = Blob(reachBase, shapeRnd, (float)(9 * yd) * ppm, (float)(45 * yd) * ppm);
        // A wider organic reach: how far waste fields are drawn. One can run on far past this hole, so only the part
        // near play is shown.
        using var wideBase = new SKPath();
        if (par3) { var gp = proj.Pixel(a.Green); wideBase.AddCircle(gp.X, gp.Y, (float)(60 * yd) * ppm); }
        else
        {
            using var wideStroke = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = (float)(100 * yd) * ppm, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
            using var wideLine = new SKPath();
            wideLine.MoveTo(route[0]);
            foreach (var q in route.Skip(1)) wideLine.LineTo(q);
            wideStroke.GetFillPath(wideLine, wideBase);
        }
        using var wideReach = Blob(wideBase, shapeRnd, (float)(10 * yd) * ppm, (float)(50 * yd) * ppm);
        using var roughReach = roughAll.IsEmpty ? new SKPath() : roughAll.Op(reachPath, SKPathOp.Intersect) ?? new SKPath();
        // Slivers (narrower than 10 yds) and specks (under 20 yds across) that the reach leaves of a rough spline are
        // dropped: they read as cuts.
        using var roughCut = roughReach.Op(teeClear, SKPathOp.Difference) ?? new SKPath();
        using var roughOpen = Open(roughCut, (float)(5 * yd) * ppm);
        using var roughNear = DropSpecks(roughOpen, (float)(20 * yd) * ppm);
        // Fairways and greens keep their true outline, never cut to fit (see ShowsFairway).
        using var fairNear = InkLines.Union(a.Fairways.Where(Own).Where(f => ShowsFairway(f, a.Route)).Select(P));
        // A pale rough band from the tees to where play reaches the fairway (or rough), so the tees read as part of
        // the hole. It is drawn under the turf, never mown, and left out where water or a green comes first (a carry).
        using var water = InkLines.Union(a.Water.Where(Own).Concat(a.WaterBodies.SelectMany(b => b).Where(s => s.Count >= 3)).Select(P));
        using var teeBand = TeeBand(route, teePixels, [fairNear, roughNear], [green, water], (float)(6 * yd) * ppm,
            (float)(_s.TeeBandYards * yd) * ppm, (float)yd * ppm, shapeRnd);
        OnShape?.Invoke("tee band", teeBand);
        OnShape?.Invoke("fairway", fairNear);
        OnShape?.Invoke("rough", roughNear);
        OnShape?.Invoke("green", green);
        using var turfRaw = InkLines.Union([new SKPath(roughNear), new SKPath(fairNear), new SKPath(green)]);
        using var smooth = SmoothUnion(turfRaw, (float)(4 * yd) * ppm);
        // Never off the page: whatever still reaches past the margin is cut there.
        using var pageBox = new SKPath();
        pageBox.AddRect(new SKRect(70 * R, 70 * R, w - 70 * R, h - 150 * R));
        using var turf = smooth.Op(pageBox, SKPathOp.Intersect) ?? new SKPath(smooth);
        OnShape?.Invoke("turf", turf);
        var teePads = TeePads(a, proj, ppm);

        double wasteM2 = _o.WasteThresholdSqYd * yd * yd;
        var bunkers = a.Bunkers.Where(Own).Select(b => (Shape: b, Path: P(b), Waste: Geometry.Area(b) > wasteM2))
            .Where(b => SKRect.Intersect(b.Path.Bounds, SKRect.Inflate(turf.Bounds, 40 * ppy, 40 * ppy)) != SKRect.Empty).ToList();
        foreach (var s in (waste ?? WasteShapes.None).Areas.Where(s => s.Count >= 3)) bunkers.Add((s, P(s), true));

        // The title and rulers are placed now, so the bands behind them (wash bands, construction lines) line up.
        var layout = PlaceType(a, proj, turf, teePads);
        proj.Layout = layout;

        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var c = surface.Canvas;
        c.Clear(_s.Paper);
        void Band(string name) { if (OnBand is { } hook) { using var shot = surface.Snapshot(); hook(name, shot); } }
        Band("paper");

        ConstructionLines(c, a, proj, layout, w, h, rnd); Band("construction lines");
        WashBands(c, layout, w, rnd); Band("wash bands");
        var circles = BackgroundCircles(c, turf, green, layout, w, rnd); Band("background circles");
        RoughHalo(c, turf, rnd);
        PaleWash(c, teeBand, seed + 2);
        foreach (var pad in teePads) RoughHalo(c, pad, rnd, 0.5f);
        Band("rough halo");
        TurfWash(c, turf, _s.TurfMid, seed);
        foreach (var pad in teePads) TurfWash(c, pad, _s.TurfDeep.WithAlpha(255), seed + 1);
        Band("turf wash");
        WaterWash(c, a, proj, P, Own); Band("water");
        GreenWash(c, green, seed); Band("green wash");
        if (_o.Mowing) Mowing(c, fairNear, green, ppy);
        Band("mowing");
        Bunkers(c, bunkers.Select(b => (b.Path, b.Waste)).ToList(), a, proj, rnd, wideReach); Band("bunkers");
        Hatching(c, turf, rnd); Band("hatching");
        Contours(c, turf, rnd, _s.ContourPt, _s.WobblePt, 0.4f); Band("ink contours");
        HairStrokes(c, turf, rnd); Band("hair strokes");
        Seismographs(c, turf, rnd); Band("seismograph lines");
        Trees(c, a, proj, turf, green, ppm, rnd); Band("trees");
        foreach (var pad in teePads) TeeMarks(c, pad, rnd);
        Band("tees");
        GreenInk(c, green, proj.Pixel(a.Hole.Pins.Count > 0 ? a.Hole.Pins[0] : a.Green)); Band("green ink");
        Drips(c, turf, circles, h, rnd); Band("drips");
        Splatter(c, turf, rnd); Band("splatter");
        Grain(c, w, h, seed); Band("grain");
        foreach (var b in bunkers) b.Path.Dispose();
        foreach (var pad in teePads) pad.Dispose();

        using var snap = surface.Snapshot();
        var pixels = new SKBitmap(info);
        snap.ReadPixels(pixels.Info, pixels.GetPixels(), pixels.RowBytes, 0, 0);
        var paper = _s.Paper;
        return new Plate
        {
            Analysis = a, Projection = proj, RulerTop = a.LengthYards, UnitsPerYard = (float)(proj.UnitsPerMetre * yd), HoleName = holeName,
            Art = SKImage.FromBitmap(pixels),
            Darkness = (x, y) =>
            {
                var col = pixels.GetPixel(x, y);
                return Math.Clamp(1 - (col.Red + col.Green + col.Blue) / (float)(paper.Red + paper.Green + paper.Blue), 0, 1);
            },
        };
    }

    // ───────────────────────── shape helpers ─────────────────────────

    internal static SKPath Grow(SKPath p, float by)
    {
        using var stroke = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 2 * by, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
        using var ring = new SKPath();
        stroke.GetFillPath(p, ring);
        return p.Op(ring, SKPathOp.Union) ?? new SKPath(p);
    }

    /// <summary>The path without its small pieces: every contour whose bounds are under <paramref name="size"/> px both ways.</summary>
    internal static SKPath DropSpecks(SKPath p, float size)
    {
        var result = new SKPath { FillType = p.FillType };
        using var it = p.CreateRawIterator();
        var pts = new SKPoint[4];
        SKPath? contour = null;
        void Flush()
        {
            if (contour is null) return;
            var b = contour.TightBounds;
            if (b.Width >= size || b.Height >= size) result.AddPath(contour);
            contour.Dispose(); contour = null;
        }
        SKPathVerb verb;
        while ((verb = it.Next(pts)) != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move: Flush(); contour = new SKPath(); contour.MoveTo(pts[0]); break;
                case SKPathVerb.Line: contour!.LineTo(pts[1]); break;
                case SKPathVerb.Quad: contour!.QuadTo(pts[1], pts[2]); break;
                case SKPathVerb.Conic: contour!.ConicTo(pts[1], pts[2], it.ConicWeight()); break;
                case SKPathVerb.Cubic: contour!.CubicTo(pts[1], pts[2], pts[3]); break;
                case SKPathVerb.Close: contour!.Close(); break;
            }
        }
        Flush();
        return result;
    }

    /// <summary>Drops every part narrower than twice <paramref name="by"/> (shrink, then grow back).</summary>
    internal static SKPath Open(SKPath p, float by)
    {
        if (p.IsEmpty) return new SKPath();
        using var stroke = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 2 * by, StrokeJoin = SKStrokeJoin.Round };
        using var ring = new SKPath();
        stroke.GetFillPath(p, ring);
        using var shrunk = p.Op(ring, SKPathOp.Difference);
        return shrunk is null || shrunk.IsEmpty ? new SKPath() : Grow(shrunk, by);
    }

    /// <summary>Closes small gaps between the parts (grow, then shrink back), so the turf reads as one body.</summary>
    static SKPath SmoothUnion(SKPath p, float by)
    {
        using var grown = Grow(p, by);
        using var stroke = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 2 * by, StrokeJoin = SKStrokeJoin.Round };
        using var ring = new SKPath();
        stroke.GetFillPath(grown, ring);
        return grown.Op(ring, SKPathOp.Difference) ?? new SKPath(p);
    }

    /// <summary>
    /// Whether the plate draws a fairway: one with at least half its outline within 75 yds of the line of play is this
    /// hole's and is drawn whole, as its spline outlines it. One mostly away from play (another hole's, touching this
    /// one's line) is left out: cutting it to fit made a straight edge no spline has.
    /// </summary>
    public static bool ShowsFairway(IReadOnlyList<Vec2> fairway, IReadOnlyList<Vec2> route)
    {
        double near = 75 * HoleAnalysis.Yard;
        int close = fairway.Count(p => DistanceToLine(p, route) <= near);
        return close * 2 >= fairway.Count;
    }

    /// <summary>
    /// The tee band: <paramref name="width"/> px wide along the line of play, from where it leaves the last tee
    /// (<paramref name="teeClear"/> px past it) to where the band first meets a shape in <paramref name="ends"/> (the
    /// fairway or rough); empty if the line meets one of <paramref name="stops"/> (green, water) first, or never meets one.
    /// Its sides wobble a little, as drawn.
    /// </summary>
    public static SKPath TeeBand(IReadOnlyList<SKPoint> route, IReadOnlyList<SKPoint> tees, IReadOnlyList<SKPath> ends,
        IReadOnlyList<SKPath> stops, float teeClear, float width, float yard, Random rnd)
    {
        var result = new SKPath();
        var line = TrimStart(route, ClearOfTees(route, tees, teeClear));
        if (line.Count < 2) return result;
        using var end = InkLines.Union(ends);
        if (end.IsEmpty) return result;
        using var reach = Grow(end, width / 2);
        var pts = new List<SKPoint> { line[0] };
        bool met = false;
        for (int i = 0; i + 1 < line.Count && !met; i++)
        {
            float len = SKPoint.Distance(line[i], line[i + 1]);
            for (float d = yard; d <= len; d += yard)
            {
                var p = line[i] + new SKPoint((line[i + 1].X - line[i].X) * d / len, (line[i + 1].Y - line[i].Y) * d / len);
                if (stops.Any(x => !x.IsEmpty && x.Contains(p.X, p.Y))) return result;
                pts.Add(p);
                if (reach.Contains(p.X, p.Y)) { met = true; break; }
            }
        }
        if (!met || pts.Count < 3) return result;
        using var stroke = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
        using var path = new SKPath();
        path.MoveTo(pts[0]);
        foreach (var p in pts.Skip(1)) path.LineTo(p);
        using var band = new SKPath();
        stroke.GetFillPath(path, band);
        using var organic = Blob(band, rnd, 2 * yard, 30 * yard);
        result.AddPath(organic);
        return result;
    }

    /// <summary>A pale, thin wash with soft edges and a light mottle: rough, quieter than the turf.</summary>
    void PaleWash(SKCanvas c, SKPath shape, int seed)
    {
        if (shape.IsEmpty) return;
        using (var f = new SKPaint { IsAntialias = true, Color = _s.TeeBand.WithAlpha(200), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 3 * PT) })
            c.DrawPath(shape, f);
        c.Save();
        c.ClipPath(shape, antialias: true);
        using (var noise = SKShader.CreatePerlinNoiseFractalNoise(0.003f / (R / 3), 0.003f / (R / 3), 2, seed % 977))
        using (var tint = SKColorFilter.CreateColorMatrix(Tint(_s.TurfMid, 0.35f)))
        using (var blot = new SKPaint { Shader = noise, ColorFilter = tint, BlendMode = SKBlendMode.Multiply })
            c.DrawRect(shape.Bounds, blot);
        c.Restore();
    }

    /// <summary>How far along <paramref name="line"/> (px) it last passes within <paramref name="clear"/> px of a tee; 0 if never.</summary>
    public static float ClearOfTees(IReadOnlyList<SKPoint> line, IReadOnlyList<SKPoint> tees, float clear)
    {
        float along = 0, last = 0;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            float len = SKPoint.Distance(line[i], line[i + 1]);
            for (float d = 0; d <= len; d += Math.Max(1, clear / 20))
            {
                var p = line[i] + new SKPoint((line[i + 1].X - line[i].X) * d / Math.Max(len, 1e-3f), (line[i + 1].Y - line[i].Y) * d / Math.Max(len, 1e-3f));
                if (tees.Any(t => SKPoint.Distance(t, p) <= clear)) last = along + d;
            }
            along += len;
        }
        return last;
    }

    /// <summary><paramref name="line"/> with its first <paramref name="distance"/> px cut off; its last point if that is all of it.</summary>
    public static List<SKPoint> TrimStart(IReadOnlyList<SKPoint> line, float distance)
    {
        for (int i = 0; i + 1 < line.Count; i++)
        {
            float len = SKPoint.Distance(line[i], line[i + 1]);
            if (distance < len)
            {
                float t = distance / len;
                var start = new SKPoint(line[i].X + (line[i + 1].X - line[i].X) * t, line[i].Y + (line[i + 1].Y - line[i].Y) * t);
                return [start, .. line.Skip(i + 1)];
            }
            distance -= len;
        }
        return [line[^1]];
    }

    static double DistanceToLine(Vec2 p, IReadOnlyList<Vec2> line)
    {
        if (line.Count == 1) return Vec2.Distance(p, line[0]);
        double best = double.MaxValue;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            var (a, b) = (line[i], line[i + 1]);
            var d = b - a;
            double l2 = d.X * d.X + d.Z * d.Z;
            double t = l2 == 0 ? 0 : Math.Clamp(((p.X - a.X) * d.X + (p.Z - a.Z) * d.Z) / l2, 0, 1);
            best = Math.Min(best, Vec2.Distance(p, a + d * t));
        }
        return best;
    }

/// <summary>A closed outline pushed in and out along its normals by smooth noise: an organic version of a shape.</summary>
    internal static SKPath Blob(SKPath path, Random rnd, float amplitude, float wavelength)
    {
        var result = new SKPath();
        using var measure = new SKPathMeasure(path, true);
        var noise = new Noise1(rnd);
        double offset = rnd.NextDouble() * 300;
        do
        {
            float len = measure.Length, step = Math.Max(2f, wavelength / 12);
            if (len < step * 4) continue;
            bool first = true;
            for (float d = 0; d < len; d += step)
            {
                if (!measure.GetPositionAndTangent(d, out var p, out var tan)) continue;
                double n = noise.At(offset + d / wavelength) * amplitude;
                var q = new SKPoint(p.X + tan.Y * (float)n, p.Y - tan.X * (float)n);
                if (first) { result.MoveTo(q); first = false; } else result.LineTo(q);
            }
            result.Close();
            offset += len / wavelength + 17;
        } while (measure.NextContour());
        result.FillType = SKPathFillType.Winding;
        return result.Simplify() ?? result;
    }

    /// <summary>Points round every contour of a path, every <paramref name="step"/> px, with their outward normal.</summary>
    static List<(SKPoint P, SKPoint N)> Samples(SKPath path, float step)
    {
        var list = new List<(SKPoint, SKPoint)>();
        using var measure = new SKPathMeasure(path, true);
        do
        {
            float len = measure.Length;
            if (len < step * 3) continue;
            // Contours run either way round; the normal is turned outward by testing a point a little along it.
            for (float d = 0; d < len; d += step)
            {
                if (!measure.GetPositionAndTangent(d, out var p, out var t)) continue;
                var n = new SKPoint(t.Y, -t.X);
                if (path.Contains(p.X + n.X * 3, p.Y + n.Y * 3)) n = new SKPoint(-n.X, -n.Y);
                list.Add((p, n));
            }
        } while (measure.NextContour());
        return list;
    }

    /// <summary>Smooth 1D value noise, −1…1, wavelength in samples.</summary>
    sealed class Noise1
    {
        readonly double[] _v;
        public Noise1(Random rnd, int n = 512) { _v = Enumerable.Range(0, n).Select(_ => rnd.NextDouble() * 2 - 1).ToArray(); }
        public double At(double t)
        {
            int i = (int)Math.Floor(t);
            double f = t - i, s = f * f * (3 - 2 * f);
            double a = _v[((i % _v.Length) + _v.Length) % _v.Length], b = _v[(((i + 1) % _v.Length) + _v.Length) % _v.Length];
            return a + (b - a) * s;
        }
    }

    /// <summary>
    /// A wobbly pen line round every contour: resampled every 3 pt, each point pushed along its normal by smooth noise
    /// (<paramref name="amplitudePt"/>), with one to three short gaps per contour where the pen lifted.
    /// </summary>
    static SKPath Wobble(SKPath path, Random rnd, float amplitudePt, float wavelengthPt = 14, bool gaps = true, float stepPt = 3)
    {
        var result = new SKPath();
        using var measure = new SKPathMeasure(path, true);
        var noise = new Noise1(rnd);
        double offset = rnd.NextDouble() * 400;
        do
        {
            float len = measure.Length, step = stepPt * PT;
            if (len < step * 4) continue;
            var lifts = new List<(float From, float To)>();
            if (gaps) for (int g = 0; g < 1 + rnd.Next(3); g++) { float at = (float)rnd.NextDouble() * len; lifts.Add((at, at + (2 + (float)rnd.NextDouble() * 5) * PT)); }
            bool pen = false;
            for (float d = 0; d <= len; d += step)
            {
                if (!measure.GetPositionAndTangent(d, out var p, out var t)) continue;
                if (lifts.Any(l => d >= l.From && d <= l.To)) { pen = false; continue; }
                double n = noise.At(offset + d / (wavelengthPt * PT)) * amplitudePt * PT;
                var q = new SKPoint(p.X + t.Y * (float)n, p.Y - t.X * (float)n);
                if (!pen) { result.MoveTo(q); pen = true; } else result.LineTo(q);
            }
            offset += len / (wavelengthPt * PT) + 37;
        } while (measure.NextContour());
        return result;
    }

    // ───────────────────────── layout ─────────────────────────

    /// <summary>Tee pads: one box per tee spot (tees within 4 m share one), 5 × 9 m, turned along the line of play, never under 10 pt.</summary>
    static List<SKPath> TeePads(HoleAnalysis a, PortraitProjection proj, float ppm)
    {
        var spots = new List<Vec2>();
        foreach (var t in a.TeeSets.Select(t => t.Tee))
            if (spots.All(s => Vec2.Distance(s, t) > 4)) spots.Add(t);
        var pads = new List<SKPath>();
        foreach (var s in spots)
        {
            var p = proj.Pixel(s);
            float halfW = Math.Max(5 * PT, 2.5f * ppm), halfH = Math.Max(9 * PT, 4.5f * ppm);
            var path = new SKPath();
            path.AddRoundRect(new SKRect(p.X - halfW, p.Y - halfH, p.X + halfW, p.Y + halfH), 3 * PT, 3 * PT);
            pads.Add(path);
        }
        return pads;
    }

    /// <summary>
    /// The title in the open side, low on the page, sliding until it touches neither turf nor tees; one ruler per tee
    /// set at its tee's height, staggered when two would sit on one line.
    /// </summary>
    Layout PlaceType(HoleAnalysis a, PortraitProjection proj, SKPath turf, List<SKPath> pads)
    {
        using var art = new SKPath(turf);
        foreach (var pad in pads) art.AddPath(pad);
        var artPage = new SKPath();
        art.Transform(SKMatrix.CreateScale(1 / R, 1 / R), artPage);
        var artBox = artPage.Bounds;
        float titleW = 560, titleH = 260;
        bool right = PageWidth - artBox.Right >= artBox.Left;
        SKRect? found = null;
        foreach (bool side in new[] { right, !right })
        {
            for (float y = PageHeight * 0.6f; y + titleH <= Margin.Bottom - 40 && found is null; y += 20)
            {
                float x = side ? Margin.Right - titleW : Margin.Left;
                var rect = new SKRect(x, y, x + titleW, y + titleH);
                using var box = new SKPath();
                box.AddRect(SKRect.Inflate(rect, 24, 24));
                using var hit = box.Op(artPage, SKPathOp.Intersect);
                if (hit is null || hit.IsEmpty) { found = rect; right = side; }
            }
            if (found is not null) break;
        }
        // Nowhere clear: the bottom corner on the open side, the type made a little smaller to fit.
        var title = found ?? (right ? new SKRect(Margin.Right - titleW, Margin.Bottom - titleH, Margin.Right, Margin.Bottom)
                                    : new SKRect(Margin.Left, Margin.Bottom - titleH, Margin.Left + titleW, Margin.Bottom));
        artPage.Dispose();

        var rulers = new List<(SKPoint, float, int)>();
        foreach (var t in a.TeeSets.OrderBy(t => t.Yards).GroupBy(t => t.Yards).Select(g => g.First()))
        {
            var tp = proj.Page(t.Tee);
            float y = tp.Y;
            while (rulers.Any(r => Math.Abs(r.Item2 - y) < 26)) y += 26;
            rulers.Add((tp, y, t.Yards));
        }
        float? marginalia = string.IsNullOrWhiteSpace(_o.Credit) ? null : title.Bottom + 70;
        return new Layout(title, right, rulers, marginalia);
    }

    // ───────────────────────── bands ─────────────────────────

    void ConstructionLines(SKCanvas c, HoleAnalysis a, PortraitProjection proj, Layout layout, int w, int h, Random rnd)
    {
        using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.4f * PT, Color = _s.Pencil.WithAlpha(110) };
        var xs = new List<float> { proj.Pixel(a.Green).X, proj.Pixel(a.BackTee).X };
        foreach (float x in xs) c.DrawLine(x + (float)(rnd.NextDouble() - 0.5) * 30, 60 * R, x, h - 60 * R, pen);
        foreach (var r in layout.Rulers) c.DrawLine(30 * R, r.Y * R + 6 * R, w - 30 * R, r.Y * R + 6 * R, pen);
        c.DrawLine(30 * R, layout.Title.MidY * R, w - 30 * R, layout.Title.MidY * R, pen);
        // A few faint topo arcs off the green.
        var g = proj.Pixel(a.Green);
        pen.Color = _s.Pencil.WithAlpha(70);
        for (int i = 0; i < 3; i++)
        {
            float rr = (90 + i * 70 + (float)rnd.NextDouble() * 40) * R;
            c.DrawArc(new SKRect(g.X - rr, g.Y - rr, g.X + rr, g.Y + rr), 200 + (float)rnd.NextDouble() * 40, 50 + (float)rnd.NextDouble() * 40, false, pen);
        }
    }

    /// <summary>Dry-brush bands behind the title and up to three rulers: many thin strokes with ragged ends.</summary>
    void WashBands(SKCanvas c, Layout layout, int w, Random rnd)
    {
        var ys = new List<(float Y, bool FromLeft)> { (layout.Title.MidY, !layout.TitleRight) };
        ys.AddRange(layout.Rulers.Take(3).Select(r => (r.Y, true)));
        using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Butt, BlendMode = SKBlendMode.Multiply };
        foreach (var (y, fromLeft) in ys.Take(4))
        {
            var colour = rnd.NextDouble() < 0.6 ? _s.Lavender : _s.Sage;
            float band = (18 + (float)rnd.NextDouble() * 22) * PT, cy = y * R, length = (0.35f + 0.3f * (float)rnd.NextDouble()) * w;
            for (float dy = -band / 2; dy < band / 2; dy += 1.6f * PT)
            {
                float start = (float)rnd.NextDouble() * 40 * PT, end = length - (float)rnd.NextDouble() * 120 * PT;
                stroke.StrokeWidth = (1.4f + (float)rnd.NextDouble() * 1.4f) * PT;
                stroke.Color = colour.WithAlpha((byte)(40 + rnd.Next(40)));
                float x0 = fromLeft ? start : w - start, x1 = fromLeft ? end : w - end;
                c.DrawLine(x0, cy + dy, x1, cy + dy, stroke);
            }
        }
    }

    /// <summary>3–7 translucent discs on or just outside the turf edge, kept off the green and the title; each with a pencil rim.</summary>
    List<SKPoint> BackgroundCircles(SKCanvas c, SKPath turf, SKPath green, Layout layout, int w, Random rnd)
    {
        var edge = Samples(turf, 12 * PT);
        var bottoms = new List<SKPoint>();
        if (edge.Count == 0) return bottoms;
        int n = _s.Circles.Min + rnd.Next(_s.Circles.Max - _s.Circles.Min + 1);
        var title = SKRect.Inflate(new SKRect(layout.Title.Left * R, layout.Title.Top * R, layout.Title.Right * R, layout.Title.Bottom * R), 10 * R, 10 * R);
        var greenBox = green.Bounds;
        bool blushUsed = false;
        using var fill = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.Multiply };
        using var rim = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.45f * PT, Color = _s.Pencil.WithAlpha(150) };
        for (int tries = 0; tries < 200 && bottoms.Count < n; tries++)
        {
            var (p, nrm) = edge[rnd.Next(edge.Count)];
            float r = (0.04f + 0.10f * (float)rnd.NextDouble()) * w;
            var centre = new SKPoint(p.X + nrm.X * r * (0.2f + 0.4f * (float)rnd.NextDouble()), p.Y + nrm.Y * r * (0.2f + 0.4f * (float)rnd.NextDouble()));
            var box = new SKRect(centre.X - r, centre.Y - r, centre.X + r, centre.Y + r);
            if (box.IntersectsWith(greenBox) || box.IntersectsWith(title)) continue;
            var colours = new List<SKColor> { _s.Lavender, _s.Sage, _s.Lavender, _s.Ochre.WithAlpha(255) };
            if (!blushUsed) colours.Add(_s.Blush);
            var colour = colours[rnd.Next(colours.Count)];
            if (colour == _s.Blush) blushUsed = true;
            byte alpha = (byte)((colour == _s.Ochre ? 0.18 : 0.25 + 0.15 * rnd.NextDouble()) * 255);
            fill.Color = colour.WithAlpha(alpha);
            c.DrawCircle(centre, r, fill);
            c.DrawCircle(centre, r, rim);
            bottoms.Add(new SKPoint(centre.X, centre.Y + r));
        }
        return bottoms;
    }

    /// <summary>An earthy bleed behind the turf: blurred dabs of sienna, ochre, lavender and green feathering into the paper.</summary>
    void RoughHalo(SKCanvas c, SKPath turf, Random rnd, float strength = 1)
    {
        var edge = Samples(turf, 9 * PT);
        using var dab = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.Multiply };
        var colours = new[] { _s.Sienna, _s.Ochre, _s.Lavender, _s.TurfMid, _s.TurfMid };
        foreach (var (p, n) in edge)
        {
            if (rnd.NextDouble() > 0.7) continue;
            float r = (6 + (float)rnd.NextDouble() * 22) * PT * strength, off = (float)rnd.NextDouble() * 18 * PT * strength;
            var colour = colours[rnd.Next(colours.Length)];
            dab.Color = colour.WithAlpha((byte)((colour == _s.TurfMid ? 40 : 55) + rnd.Next(40)));
            dab.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, r * 0.6f);
            c.DrawCircle(p.X + n.X * off, p.Y + n.Y * off, r, dab);
        }
        dab.MaskFilter = null;
    }

    /// <summary>
    /// Turf as paint, not a fill: a flat body, then bold mottling (deep pools and thinned, bright patches), brushwork
    /// laid roughly along the hole in darker and lighter greens, a fine pigment grain, and a heavy, irregular pooled rim
    /// inside the edge where the wash dried darkest.
    /// </summary>
    void TurfWash(SKCanvas c, SKPath turf, SKColor body, int seed)
    {
        if (turf.IsEmpty) return;
        var rnd = new Random(seed * 7 + 13);
        var box = turf.Bounds;
        c.Save();
        c.ClipPath(turf, antialias: true);
        using (var f = new SKPaint { IsAntialias = true, Color = body }) c.DrawPath(turf, f);

        // Mottling: two scales of noise, the deep green pooled in, then pale patches where the wash ran thin.
        using (var noise = SKShader.CreatePerlinNoiseFractalNoise(0.0014f / (R / 3), 0.0014f / (R / 3), 3, seed % 997))
        using (var tint = SKColorFilter.CreateColorMatrix(Tint(_s.TurfDeep, 0.95f)))
        using (var blot = new SKPaint { Shader = noise, ColorFilter = tint, BlendMode = SKBlendMode.Multiply })
            c.DrawRect(box, blot);
        using (var noise = SKShader.CreatePerlinNoiseFractalNoise(0.0045f / (R / 3), 0.0045f / (R / 3), 2, seed % 983 + 5))
        using (var tint = SKColorFilter.CreateColorMatrix(Tint(SKColor.Parse("#3E5524"), 0.45f)))
        using (var blot = new SKPaint { Shader = noise, ColorFilter = tint, BlendMode = SKBlendMode.Multiply })
            c.DrawRect(box, blot);
        using (var noise = SKShader.CreatePerlinNoiseFractalNoise(0.0010f / (R / 3), 0.0010f / (R / 3), 2, seed % 991 + 3))
        using (var tint = SKColorFilter.CreateColorMatrix(Tint(SKColor.Parse("#EEF3CF"), 0.8f)))
        using (var lift = new SKPaint { Shader = noise, ColorFilter = tint, BlendMode = SKBlendMode.Screen })
            c.DrawRect(box, lift);

        // Brushwork: broad, soft-edged strokes running mostly up the page (the hole's direction), some darker, some
        // lighter, overlapping so the body shows the hand that laid it.
        using (var brush = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round })
        {
            int strokes = (int)Math.Clamp(box.Width * box.Height / (55 * PT * 55 * PT), 40, 900);
            for (int i = 0; i < strokes; i++)
            {
                var start = new SKPoint(box.Left + (float)rnd.NextDouble() * box.Width, box.Top + (float)rnd.NextDouble() * box.Height);
                if (!turf.Contains(start.X, start.Y)) continue;
                double ang = -Math.PI / 2 + (rnd.NextDouble() - 0.5) * 0.9;
                float len = (25 + (float)rnd.NextDouble() * 70) * PT, bend = (float)(rnd.NextDouble() - 0.5) * len * 0.25f;
                var end = new SKPoint(start.X + (float)Math.Cos(ang) * len, start.Y + (float)Math.Sin(ang) * len);
                bool dark = rnd.NextDouble() < 0.55;
                brush.StrokeWidth = (5 + (float)rnd.NextDouble() * 12) * PT;
                brush.Color = dark ? _s.TurfDeep.WithAlpha((byte)(28 + rnd.Next(30))) : SKColor.Parse("#DDE8B4").WithAlpha((byte)(24 + rnd.Next(28)));
                brush.BlendMode = dark ? SKBlendMode.Multiply : SKBlendMode.Screen;
                brush.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 1.6f * PT);
                using var path = new SKPath();
                path.MoveTo(start);
                path.QuadTo((start.X + end.X) / 2 + bend, (start.Y + end.Y) / 2, end.X, end.Y);
                c.DrawPath(path, brush);
                brush.MaskFilter = null;
            }
        }

        // Granulation: a fine pigment grain settling into the paper.
        using (var noise = SKShader.CreatePerlinNoiseTurbulence(0.09f / (R / 3), 0.09f / (R / 3), 2, seed % 977 + 9))
        using (var tint = SKColorFilter.CreateColorMatrix(Tint(SKColor.Parse("#2F4219"), 0.28f)))
        using (var grain = new SKPaint { Shader = noise, ColorFilter = tint, BlendMode = SKBlendMode.Multiply })
            c.DrawRect(box, grain);

        // The pooled rim: a broad soft dark band, then a tighter, irregular one hard against the edge.
        using (var pool = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 30 * PT, Color = _s.TurfDeep.WithAlpha(200),
            MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 6 * PT), BlendMode = SKBlendMode.Multiply,
        })
            c.DrawPath(turf, pool);
        using (var rim = Wobble(turf, rnd, 2.5f, 22, gaps: false, stepPt: 3))
        using (var tight = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 9 * PT, Color = SKColor.Parse("#33471C").WithAlpha(150),
            MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 1.5f * PT), BlendMode = SKBlendMode.Multiply,
        })
            c.DrawPath(rim, tight);
        c.Restore();
    }

    /// <summary>A colour matrix turning noise into <paramref name="colour"/> at an alpha that follows the noise.</summary>
    static float[] Tint(SKColor colour, float strength) =>
    [
        0, 0, 0, 0, colour.Red / 255f,
        0, 0, 0, 0, colour.Green / 255f,
        0, 0, 0, 0, colour.Blue / 255f,
        strength * 2.2f, 0, 0, 0, -strength * 0.7f,
    ];

    void WaterWash(SKCanvas c, HoleAnalysis a, PortraitProjection proj, Func<IReadOnlyList<Vec2>, SKPath> P, Func<List<Vec2>, bool> own)
    {
        foreach (var s in a.Water.Where(own).Concat(a.WaterBodies.SelectMany(b => b).Where(s => s.Count >= 3)))
        {
            using var wp = P(s);
            using (var f = new SKPaint { IsAntialias = true, Color = _s.Water.WithAlpha(225) }) c.DrawPath(wp, f);
            c.Save();
            c.ClipPath(wp, antialias: true);
            using (var edge = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 8 * PT, Color = SKColor.Parse("#5E7C8A").WithAlpha(150), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2.5f * PT) })
                c.DrawPath(wp, edge);
            c.Restore();
            using (var ink = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f * PT, Color = _s.Ink.WithAlpha(190) }) c.DrawPath(wp, ink);
        }
    }

    void GreenWash(SKCanvas c, SKPath green, int seed)
    {
        if (green.IsEmpty) return;
        c.Save();
        c.ClipPath(green, antialias: true);
        using (var f = new SKPaint { IsAntialias = true, Color = _s.GreenSurface }) c.DrawPath(green, f);
        using (var noise = SKShader.CreatePerlinNoiseFractalNoise(0.004f / (R / 3), 0.004f / (R / 3), 2, seed % 983 + 7))
        using (var tint = SKColorFilter.CreateColorMatrix(Tint(_s.TurfMid, 0.25f)))
        using (var blot = new SKPaint { Shader = noise, ColorFilter = tint, BlendMode = SKBlendMode.Multiply })
            c.DrawRect(green.Bounds, blot);
        using (var pool = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 6 * PT, Color = _s.TurfMid.WithAlpha(120), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2 * PT) })
            c.DrawPath(green, pool);
        c.Restore();
    }

    /// <summary>Two sets of 45° stripes, low opacity, on the fairway and green: the checker of a fresh cut.</summary>
    void Mowing(SKCanvas c, SKPath fairway, SKPath green, float ppy)
    {
        using var area = fairway.Op(green, SKPathOp.Union) ?? new SKPath(fairway);
        if (area.IsEmpty) return;
        var b = area.Bounds;
        float stripe = Math.Clamp(9 * ppy, 14 * PT, 40 * PT), span = b.Width + b.Height;
        c.Save();
        c.ClipPath(area, antialias: true);
        using var paint = new SKPaint { IsAntialias = true, Color = _s.MowLight.WithAlpha(28), Style = SKPaintStyle.Stroke, StrokeWidth = stripe };
        for (float d = -span; d < span; d += stripe * 2)
        {
            c.DrawLine(b.Left + d, b.Top, b.Left + d + b.Height, b.Bottom, paint);
            c.DrawLine(b.Left + d, b.Bottom, b.Left + d + b.Height, b.Top, paint);
        }
        c.Restore();
    }

    /// <summary>
    /// Bunkers: a sienna or lavender bleed round each, then paper with a jagged, flashed lip, the heaviest ink and a
    /// hatch on the far lip (away from the player). Waste is a big scalloped white field with a soft line.
    /// </summary>
    /// <remarks>
    /// Waste is drawn only inside <paramref name="reach"/> (the hole's wide reach), by clipping the canvas rather than
    /// intersecting paths: merged sand outlines can cross themselves, and a path intersection gives up on those.
    /// </remarks>
    void Bunkers(SKCanvas c, List<(SKPath Path, bool Waste)> bunkers, HoleAnalysis a, PortraitProjection proj, Random rnd, SKPath reach)
    {
        var tee = proj.Pixel(a.BackTee);
        void Clip(bool isWaste) { c.Save(); if (isWaste) c.ClipPath(reach, antialias: true); }
        using var bleed = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.Multiply };
        foreach (var (path, isWaste) in bunkers)
        {
            bleed.Color = (rnd.NextDouble() < 0.6 ? _s.Sienna : _s.Lavender).WithAlpha((byte)(isWaste ? 60 : 90));
            bleed.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (isWaste ? 10 : 6) * PT);
            using var grown = Grow(path, (isWaste ? 6 : 4) * PT);
            Clip(isWaste);
            c.DrawPath(grown, bleed);
            c.Restore();
        }
        bleed.MaskFilter = null;
        foreach (var (path, isWaste) in bunkers)
        {
            using var lip = isWaste ? Scallop(path, rnd) : Wobble(Closed(path), rnd, 2.2f, 4, gaps: false, stepPt: 1.5f);
            using var closed = Closed(lip);
            using var line = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = (isWaste ? 0.9f : 1.3f) * PT, Color = _s.Ink.WithAlpha((byte)(isWaste ? 170 : 235)), StrokeJoin = SKStrokeJoin.Round };
            Clip(isWaste);
            using (var paper = new SKPaint { IsAntialias = true, Color = isWaste ? _s.Paper : _s.Sand }) c.DrawPath(closed, paper);
            c.DrawPath(lip, line);
            c.Restore();
            if (isWaste) continue;
            // The far lip: heavy ink and a short hatch just outside it, on the side facing away from the tee.
            var centre = new SKPoint(path.Bounds.MidX, path.Bounds.MidY);
            float tx = centre.X - tee.X, ty = centre.Y - tee.Y, tl = MathF.Max(1, MathF.Sqrt(tx * tx + ty * ty));
            using var hatch = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.6f * PT, Color = _s.Ink.WithAlpha(190) };
            using var heavy = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.4f * PT, Color = _s.Ink, StrokeCap = SKStrokeCap.Round };
            foreach (var (p, n) in Samples(path, 2.2f * PT))
            {
                float facing = (n.X * tx + n.Y * ty) / tl;
                if (facing < 0.35f) continue;
                c.DrawCircle(p, heavy.StrokeWidth / 2, heavy);
                float len = (4 + (float)rnd.NextDouble() * 6) * PT;
                c.DrawLine(p.X + n.X * 1.5f * PT, p.Y + n.Y * 1.5f * PT, p.X + (n.X + 0.7f) * len, p.Y + (n.Y - 0.7f) * len, hatch);
            }
        }
    }

    static SKPath Closed(SKPath p)
    {
        var copy = new SKPath(p);
        copy.Close();
        return copy;
    }

    /// <summary>A scalloped outline: small arcs bulging outward along every contour (waste fields).</summary>
    static SKPath Scallop(SKPath path, Random rnd)
    {
        var result = new SKPath();
        var pts = Samples(path, 18 * PT);
        if (pts.Count < 3) return new SKPath(path);
        result.MoveTo(pts[0].P);
        for (int i = 1; i <= pts.Count; i++)
        {
            var (p0, _) = pts[i - 1];
            var (p1, _) = pts[i % pts.Count];
            var n = pts[i - 1].N;
            float bulge = (5 + (float)rnd.NextDouble() * 4) * PT;
            result.QuadTo((p0.X + p1.X) / 2 + n.X * bulge, (p0.Y + p1.Y) / 2 + n.Y * bulge, p1.X, p1.Y);
        }
        result.Close();
        return result;
    }

    /// <summary>Dense 45° pen strokes in a 6–14 pt band inside the turf edge on its shadow side (light from the upper left).</summary>
    void Hatching(SKCanvas c, SKPath turf, Random rnd)
    {
        c.Save();
        c.ClipPath(turf, antialias: true);
        using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.55f * PT, Color = _s.Ink.WithAlpha(150), StrokeCap = SKStrokeCap.Round };
        var light = new SKPoint(0.7071f, 0.7071f);
        foreach (var (p, n) in Samples(turf, 2.4f * PT))
        {
            float shade = n.X * light.X + n.Y * light.Y;
            if (shade < 0.3f) continue;
            float band = (6 + 8 * shade) * PT * (0.8f + 0.4f * (float)rnd.NextDouble());
            double angle = Math.PI / 4 + (rnd.NextDouble() - 0.5) * 0.1;   // ±3°
            float dx = (float)Math.Cos(angle) * band / 2, dy = -(float)Math.Sin(angle) * band / 2;
            var mid = new SKPoint(p.X - n.X * band / 2, p.Y - n.Y * band / 2);
            c.DrawLine(mid.X - dx, mid.Y - dy, mid.X + dx, mid.Y + dy, pen);
        }
        c.Restore();
    }

    /// <summary>The ink contour: a wobbly pen line, with a second offset pass along part of it.</summary>
    void Contours(SKCanvas c, SKPath shape, Random rnd, float widthPt, float wobblePt, float doubled)
    {
        using var line = Wobble(shape, rnd, wobblePt);
        using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = widthPt * PT, Color = _s.Ink.WithAlpha(230), StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
        c.DrawPath(line, pen);
        // The second pass: a fresh wobble, thinner, drawn only on part of the length.
        using var again = Wobble(shape, rnd, wobblePt * 0.9f, 18);
        using var measure = new SKPathMeasure(again, false);
        pen.StrokeWidth = widthPt * 0.6f * PT;
        pen.Color = _s.Ink.WithAlpha(170);
        do
        {
            float len = measure.Length;
            if (len <= 0) continue;
            float from = (float)rnd.NextDouble() * len * (1 - doubled), span = len * (doubled * (0.75f + 0.5f * (float)rnd.NextDouble()));
            using var part = new SKPath();
            if (measure.GetSegment(from, Math.Min(len, from + span), part, true)) c.DrawPath(part, pen);
        } while (measure.NextContour());
    }

    /// <summary>Short tapered ink whiskers off the contour into the rough, in clusters.</summary>
    void HairStrokes(SKCanvas c, SKPath turf, Random rnd)
    {
        var edge = Samples(turf, 4 * PT);
        if (edge.Count == 0) return;
        int total = _s.HairStrokes.Min + rnd.Next(_s.HairStrokes.Max - _s.HairStrokes.Min + 1), made = 0;
        using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, Color = _s.Ink.WithAlpha(200), StrokeCap = SKStrokeCap.Round };
        while (made < total)
        {
            int at = rnd.Next(edge.Count), cluster = 4 + rnd.Next(8);
            for (int k = 0; k < cluster && made < total; k++, made++)
            {
                var (p, n) = edge[(at + k * 2) % edge.Count];
                double ang = Math.Atan2(n.Y, n.X) + (rnd.NextDouble() - 0.5) * 1.4;   // ±40°
                float len = (4 + (float)Math.Pow(rnd.NextDouble(), 1.6) * 26) * PT;
                var tip = new SKPoint(p.X + (float)Math.Cos(ang) * len, p.Y + (float)Math.Sin(ang) * len);
                var mid = new SKPoint((p.X + tip.X) / 2, (p.Y + tip.Y) / 2);
                pen.StrokeWidth = 0.9f * PT; c.DrawLine(p, mid, pen);
                pen.StrokeWidth = 0.5f * PT; c.DrawLine(mid, tip, pen);
            }
        }
    }

    /// <summary>Thin ink lines running out from the turf's left or right edge that break into a burst of sharp peaks.</summary>
    void Seismographs(SKCanvas c, SKPath turf, Random rnd)
    {
        var sides = Samples(turf, 10 * PT).Where(s => Math.Abs(s.N.X) > 0.85f).ToList();
        if (sides.Count == 0) return;
        int n = _s.Seismographs.Min + rnd.Next(_s.Seismographs.Max - _s.Seismographs.Min + 1);
        using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.7f * PT, Color = _s.Ink.WithAlpha(210), StrokeJoin = SKStrokeJoin.Miter };
        for (int i = 0; i < n; i++)
        {
            var (p, nrm) = sides[rnd.Next(sides.Count)];
            float dir = Math.Sign(nrm.X), length = (40 + (float)rnd.NextDouble() * 80) * PT;
            using var path = new SKPath();
            path.MoveTo(p);
            float x = 0, quiet = length * (0.55f + 0.2f * (float)rnd.NextDouble());
            while (x < quiet) { x += 3 * PT; path.LineTo(p.X + dir * x, p.Y + (float)(rnd.NextDouble() - 0.5) * 1.2f * PT); }
            int peaks = 3 + rnd.Next(4);
            float step = (length - quiet) / (peaks * 2);
            for (int k = 0; k < peaks * 2; k++)
            {
                x += step;
                float amp = (6 + (float)rnd.NextDouble() * 14) * PT * (k % 2 == 0 ? -1 : 1);
                path.LineTo(p.X + dir * x, p.Y + amp);
            }
            path.LineTo(p.X + dir * (x + 8 * PT), p.Y);
            c.DrawPath(path, pen);
        }
    }

    /// <summary>
    /// Trees near play and off the turf: dark spiky starbursts for clumps; a lone big tree as a pencil circle labelled
    /// TREE (at most four).
    /// </summary>
    void Trees(SKCanvas c, HoleAnalysis a, PortraitProjection proj, SKPath turf, SKPath green, float ppm, Random rnd)
    {
        var line = a.Route.Select(proj.Pixel).ToList();
        float FromPlay(SKPoint p)
        {
            float best = float.MaxValue;
            for (int i = 1; i < line.Count; i++)
            {
                var (s, e) = (line[i - 1], line[i]);
                float dx = e.X - s.X, dy = e.Y - s.Y, l2 = dx * dx + dy * dy;
                float t = l2 == 0 ? 0 : Math.Clamp(((p.X - s.X) * dx + (p.Y - s.Y) * dy) / l2, 0, 1);
                best = Math.Min(best, SKPoint.Distance(p, new SKPoint(s.X + t * dx, s.Y + t * dy)));
            }
            return best;
        }
        float near = (float)(55 * HoleAnalysis.Yard) * ppm;
        var trees = a.Trees.Select(t => (Tree: t, P: proj.Pixel(t.Position)))
            .Where(t => FromPlay(t.P) < near && !turf.Contains(t.P.X, t.P.Y) && !green.Contains(t.P.X, t.P.Y)).ToList();
        int labelled = 0;
        using var crown = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#33452A").WithAlpha(215) };
        using var spike = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.6f * PT, Color = _s.Ink.WithAlpha(220) };
        using var rim = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.5f * PT, Color = _s.Pencil.WithAlpha(200) };
        foreach (var (t, p) in trees)
        {
            float r = Math.Clamp((float)(3.2 * Math.Max(0.6, t.Scale)) * ppm, 5 * PT, 22 * PT);
            bool lone = trees.All(o => o.Tree == t || Vec2.Distance(o.Tree.Position, t.Position) > 14) && t.Scale >= 1.1 && labelled < 4;
            if (lone)
            {
                labelled++;
                c.DrawCircle(p, r * 1.6f, rim);
                using var cap = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.55f * PT, Color = _s.Ink.WithAlpha(200), StrokeCap = SKStrokeCap.Round };
                StrokeCaps.Draw(c, "TREE", p.X + r * 1.8f, p.Y + 3 * PT, 7 * PT, cap, rnd.Next());
                continue;
            }
            int rays = 9 + rnd.Next(6);
            using var star = new SKPath();
            for (int k = 0; k <= rays * 2; k++)
            {
                double ang = k * Math.PI / rays + rnd.NextDouble() * 0.2;
                float rr = k % 2 == 0 ? r : r * (0.35f + 0.15f * (float)rnd.NextDouble());
                var q = new SKPoint(p.X + (float)Math.Cos(ang) * rr, p.Y + (float)Math.Sin(ang) * rr);
                if (k == 0) star.MoveTo(q); else star.LineTo(q);
            }
            star.Close();
            c.DrawPath(star, crown);
            c.DrawPath(star, spike);
        }
    }

    /// <summary>A tee pad's ink: a wobbly outline and its two tee-marker dots.</summary>
    void TeeMarks(SKCanvas c, SKPath pad, Random rnd)
    {
        using var line = Wobble(pad, rnd, 0.5f, 8, gaps: false, stepPt: 1.5f);
        using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.0f * PT, Color = _s.Ink.WithAlpha(230) };
        c.DrawPath(line, pen);
        var b = pad.Bounds;
        using var dot = new SKPaint { IsAntialias = true, Color = _s.Ink };
        c.DrawCircle(b.MidX - b.Width * 0.22f, b.MidY - b.Height * 0.2f, 1.3f * PT, dot);
        c.DrawCircle(b.MidX + b.Width * 0.22f, b.MidY - b.Height * 0.2f, 1.3f * PT, dot);
    }

    /// <summary>The green's ink: the cleanest line on the plate, a double outline with no wobble, and a small flag tick.</summary>
    void GreenInk(SKCanvas c, SKPath green, SKPoint pin)
    {
        if (green.IsEmpty) return;
        using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.0f * PT, Color = _s.Ink.WithAlpha(235), StrokeJoin = SKStrokeJoin.Round };
        c.DrawPath(green, pen);
        using var ring = new SKPath();
        using (var stroke = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 7 * PT, StrokeJoin = SKStrokeJoin.Round })
            stroke.GetFillPath(green, ring);
        using var inner = green.Op(ring, SKPathOp.Difference);
        if (inner is not null && !inner.IsEmpty) { pen.StrokeWidth = 0.6f * PT; pen.Color = _s.Ink.WithAlpha(170); c.DrawPath(inner, pen); }
        pen.StrokeWidth = 1.0f * PT; pen.Color = _s.Ink;
        c.DrawLine(pin.X, pin.Y, pin.X, pin.Y - 14 * PT, pen);
        c.DrawLine(pin.X, pin.Y - 14 * PT, pin.X + 7 * PT, pin.Y - 11 * PT, pen);
    }

    /// <summary>Vertical paint runs falling from the turf's lower edge and from circles, tapering, with a bulb at the end.</summary>
    void Drips(SKCanvas c, SKPath turf, List<SKPoint> circles, int h, Random rnd)
    {
        var starts = Samples(turf, 6 * PT).Where(s => s.N.Y > 0.4f).Select(s => s.P).ToList();
        starts.AddRange(circles);
        if (starts.Count == 0) return;
        int n = _s.Drips.Min + rnd.Next(_s.Drips.Max - _s.Drips.Min + 1);
        var colours = new[] { _s.Pencil, _s.TurfMid, _s.Ochre, _s.Pencil };
        using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, BlendMode = SKBlendMode.Multiply };
        using var bulb = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.Multiply };
        for (int i = 0; i < n; i++)
        {
            var p = starts[rnd.Next(starts.Count)];
            float length = (0.04f + (float)Math.Pow(rnd.NextDouble(), 1.8) * 0.22f) * h, end = Math.Min(h - 70 * R, p.Y + length);
            var colour = colours[rnd.Next(colours.Length)].WithAlpha((byte)(80 + rnd.Next(60)));
            pen.Color = colour; bulb.Color = colour;
            float x = p.X + (float)(rnd.NextDouble() - 0.5) * 2 * PT;
            int segs = 6;
            for (int k = 0; k < segs; k++)
            {
                float y0 = p.Y + (end - p.Y) * k / segs, y1 = p.Y + (end - p.Y) * (k + 1) / segs;
                pen.StrokeWidth = (2.6f - 1.6f * k / segs) * PT;
                c.DrawLine(x, y0, x, y1, pen);
            }
            c.DrawOval(new SKRect(x - 1.6f * PT, end - 1.2f * PT, x + 1.6f * PT, end + 2.6f * PT), bulb);
        }
    }

    /// <summary>Fine dots near the turf's edge in clusters, mostly ochre and grey, sizes from a power law.</summary>
    void Splatter(SKCanvas c, SKPath turf, Random rnd)
    {
        var edge = Samples(turf, 20 * PT);
        if (edge.Count == 0) return;
        using var dot = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.Multiply };
        int clusters = 6 + rnd.Next(5);
        for (int k = 0; k < clusters; k++)
        {
            var (p, n) = edge[rnd.Next(edge.Count)];
            var centre = new SKPoint(p.X + n.X * 25 * PT, p.Y + n.Y * 25 * PT);
            var colour = rnd.NextDouble() < 0.6 ? _s.Ochre : _s.Pencil;
            int dots = 30 + rnd.Next(60);
            for (int i = 0; i < dots; i++)
            {
                double ang = rnd.NextDouble() * Math.PI * 2, dist = Math.Pow(rnd.NextDouble(), 0.7) * 45 * PT;
                float r = Math.Min(3.2f * PT, 0.25f * PT * (float)Math.Pow(1 - rnd.NextDouble(), -1 / 1.8));
                dot.Color = colour.WithAlpha((byte)(90 + rnd.Next(90)));
                c.DrawCircle(centre.X + (float)(Math.Cos(ang) * dist), centre.Y + (float)(Math.Sin(ang) * dist), r, dot);
            }
        }
    }

    /// <summary>Paper grain over the whole plate at about 4 %.</summary>
    static void Grain(SKCanvas c, int w, int h, int seed)
    {
        using var noise = SKShader.CreatePerlinNoiseTurbulence(0.35f, 0.35f, 2, seed % 977 + 11);
        using var tint = SKColorFilter.CreateColorMatrix(Tint(SKColor.Parse("#6E6658"), 0.04f));
        using var paint = new SKPaint { Shader = noise, ColorFilter = tint, BlendMode = SKBlendMode.Multiply };
        c.DrawRect(0, 0, w, h, paint);
    }

    // ───────────────────────── page ─────────────────────────

    public void DrawPage(SKCanvas canvas, string courseName, Plate plate)
    {
        var a = plate.Analysis;
        var proj = (PortraitProjection)plate.Projection;
        var layout = proj.Layout ?? throw new InvalidOperationException("The plate was not rendered by the Charcoal renderer.");
        canvas.Clear(_s.Paper);
        using (var paint = new SKPaint { IsAntialias = true }) canvas.DrawImage(plate.Art, new SKRect(0, 0, PageWidth, PageHeight), new SKSamplingOptions(SKFilterMode.Linear), paint);
        int seed = a.Hole.Number * 31 + _o.SeedOffset;

        using var ink = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.1f, Color = _s.Ink, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
        using var rule = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.6f, Color = _s.Ink.WithAlpha(200) };

        // Yardage rulers: one per tee set, from the margin on the side away from the title to the tee, "NNN YDS" at the
        // outer end, a drop line where the rule was moved off the tee's own height.
        bool fromLeft = layout.TitleRight;
        foreach (var (tee, y, yards) in layout.Rulers)
        {
            float start = fromLeft ? Margin.Left - 40 : Margin.Right + 40, stop = tee.X + (fromLeft ? -16 : 16);
            canvas.DrawLine(start, y, stop, y, rule);
            if (Math.Abs(y - tee.Y) > 2) canvas.DrawLine(stop, y, stop, tee.Y, rule);
            string label = $"{yards} YDS";
            float cap = 13, width = StrokeCaps.Measure(label, cap);
            float lx = fromLeft ? start + 6 : start - 6 - width;
            using var small = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f, Color = _s.Ink, StrokeCap = SKStrokeCap.Round };
            StrokeCaps.Draw(canvas, label, lx, y - 5, cap, small, seed + yards);
        }

        // Title block: the course name large, "NO. N  PAR P", then the hole's name in italic; each on a guide rule.
        var t = layout.Title;
        string name = courseName.ToUpperInvariant();
        float nameCap = 54;
        while (StrokeCaps.Measure(name, nameCap) > t.Width && nameCap > 24) nameCap -= 2;
        float x0 = layout.TitleRight ? t.Right - StrokeCaps.Measure(name, nameCap) : t.Left;
        float y1 = t.Top + nameCap + 10;
        ink.StrokeWidth = 1.6f;
        StrokeCaps.Draw(canvas, name, x0, y1, nameCap, ink, seed + 1);
        canvas.DrawLine(x0 - 30, y1 + 1, x0 + StrokeCaps.Measure(name, nameCap) + 40, y1 + 1, rule);

        string hole = $"NO. {a.Hole.Number}   PAR {a.Hole.Par}";
        float holeCap = 34, hw = StrokeCaps.Measure(hole, holeCap);
        float hx = layout.TitleRight ? t.Right - hw : t.Left, y2 = y1 + holeCap + 30;
        ink.StrokeWidth = 1.3f;
        StrokeCaps.Draw(canvas, hole, hx, y2, holeCap, ink, seed + 2);
        canvas.DrawLine(hx - 20, y2 + 1, hx + hw + 30, y2 + 1, rule);

        if (!string.IsNullOrWhiteSpace(plate.HoleName))
        {
            using var font = new SKFont(_italic, 26) { Subpixel = true };
            using var fill = new SKPaint { IsAntialias = true, Color = _s.Ink };
            canvas.DrawText(plate.HoleName.Trim(), layout.TitleRight ? t.Right : t.Left, y2 + 46, layout.TitleRight ? SKTextAlign.Right : SKTextAlign.Left, font, fill);
        }

        // Marginalia: the designer and the year on a short rule.
        if (layout.MarginaliaY is float my)
        {
            string line = $"{_o.Credit.Trim()}  {_o.Year}";
            float cap = 14, lw = StrokeCaps.Measure(line, cap), lx = layout.TitleRight ? t.Right - lw : t.Left;
            using var small = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f, Color = _s.Ink, StrokeCap = SKStrokeCap.Round };
            StrokeCaps.Draw(canvas, line, lx, my, cap, small, seed + 3);
            canvas.DrawLine(lx - 50, my + 1, lx + lw + 20, my + 1, rule);
        }

        // Credits along the bottom margin, tiny: the style's inspiration in stroke caps, then the Studio note. No signature.
        using (var tiny = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.6f, Color = _s.Ink.WithAlpha(190), StrokeCap = SKStrokeCap.Round })
        {
            string credit = StyleCredit.ToUpperInvariant();
            float cap = 10, cw = StrokeCaps.Measure(credit, cap);
            StrokeCaps.Draw(canvas, credit, (PageWidth - cw) / 2, PageHeight - 62, cap, tiny, seed + 4, wobble: 0.02f);
        }
        using (var font = new SKFont(_italic, 11) { Subpixel = true })
        using (var fill = new SKPaint { IsAntialias = true, Color = _s.Ink.WithAlpha(150) })
            canvas.DrawText(Attribution.Text, PageWidth / 2, PageHeight - 40, SKTextAlign.Center, font, fill);
    }
}
