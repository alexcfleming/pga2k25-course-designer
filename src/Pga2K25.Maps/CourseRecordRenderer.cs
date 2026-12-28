using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// The Course Record scorecard map style (4.6): a sepia, hand-inked architect's record of the course on parchment with
/// a burned edge. Mottled tan ground inside the property with faint contours, cream fairways ringed by a double ink
/// line, brown tree stands with scalloped edges and scribbles, umber ponds, stippled bunkers, cream greens with a heavy
/// ink ring and a pennant, yellow routes with chevrons and hand-lettered "NO. 7" labels. A right-hand column holds the
/// course name in a display face, an italic subtitle, a ruled scorecard of every tee set and the credit block with
/// "PLAN STYLE INSPIRED BY HOFFMAN GOLF DESIGN". 16 × 12 in landscape. Seeded from the course name, so a course renders
/// the same twice. Page units are 1/100 in; "px" in comments are at 300 dpi (3 px a unit).
/// </summary>
public sealed class CourseRecordRenderer : IDisposable
{
    public const float PageW = 1600, PageH = 1200;
    public const string StyleCredit = "PLAN STYLE INSPIRED BY HOFFMAN GOLF DESIGN";
    public const string DefaultSubtitle = "A RECORD OF THE COURSE";
    const float Px = 1f / 3f;   // one 300 dpi pixel in page units

    static readonly SKColor Paper = SKColor.Parse("#e3cfab"), PaperLight = SKColor.Parse("#f0e2c4"), Burn = SKColor.Parse("#a88f6c"),
        Ground = SKColor.Parse("#c4ae8a"), GroundMottle = SKColor.Parse("#a8957a"), Contour = SKColor.Parse("#8f7d62"),
        Fairway = SKColor.Parse("#ecdcbb"), FirstCut = SKColor.Parse("#cdb994"), Green = SKColor.Parse("#f2e4c6"),
        Ink = SKColor.Parse("#3e3426"), InkSoft = SKColor.Parse("#5a4b35"), Canopy = SKColor.Parse("#8e7a5a"), CanopyEdge = SKColor.Parse("#4a3f2e"),
        Pond = SKColor.Parse("#63564a"), PondShore = SKColor.Parse("#9a8a70"), Sand = SKColor.Parse("#ece7dc"), SandStipple = SKColor.Parse("#8f8a7c"),
        SandEdge = SKColor.Parse("#6f6a5e"), Route = SKColor.Parse("#dbd26a"), RouteEdge = SKColor.Parse("#6f6a2c"),
        TitleInk = SKColor.Parse("#2e2618"), CardInk = SKColor.Parse("#3f3220"), Muted = SKColor.Parse("#6b665e"), Faint = SKColor.Parse("#8c877e");

    const double BigSandSquareMetres = 1500 * 0.836127;

    readonly ScorecardMapOptions _o;
    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly SKTypeface _lora, _loraItalic, _title, _hand;
    readonly int _seed;

    public SKSize Page { get; } = new(PageW, PageH);
    public SKRect MapBox { get; } = new(0.04f * PageW, 0.07f * PageH, 0.70f * PageW, 0.96f * PageH);
    public SKRect Column { get; } = new(0.70f * PageW, 0.05f * PageH, 0.96f * PageW, 0.97f * PageH);
    public IReadOnlyList<Vec2> Parcel { get; }
    public MapProjection Projection { get; }

    public CourseRecordRenderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options;
        _seed = Seed(course.Name ?? "course");
        Parcel = PortraitParcel.Build(layers, soft: true);
        var pts = Parcel.Count >= 3 ? Parcel.ToList() : layers.Holes.SelectMany(h => h.Route).ToList();
        if (pts.Count == 0) pts = [new Vec2(0, 0), new Vec2(1, 1)];
        double rot = options.AutoRotate ? MapProjection.BestRotation(pts, MapBox) : MapProjection.NorthUpRotation;
        Projection = MapProjection.Fit(pts, MapBox, rot, 1.03);
        _lora = Face("lora", "Lora[wght].ttf", "Lora", SKFontStyle.Normal);
        _loraItalic = Face("lora", "Lora-Italic[wght].ttf", "Lora", SKFontStyle.Italic);
        _title = Face("record", "Rye-Regular.ttf", "Rye", SKFontStyle.Normal);
        _hand = Face("sketches", "ArchitectsDaughter-Regular.ttf", "Architects Daughter", SKFontStyle.Normal);
    }

    public void Dispose() { _lora.Dispose(); _loraItalic.Dispose(); _title.Dispose(); _hand.Dispose(); }

    static SKTypeface Face(string folder, string file, string family, SKFontStyle style)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", folder, file);
        if (File.Exists(path) && SKTypeface.FromFile(path) is { } t) return t;
        var f = SKTypeface.FromFamilyName(family, style);
        return f is not null && string.Equals(f.FamilyName, family, StringComparison.OrdinalIgnoreCase) ? f : SKTypeface.FromFamilyName("Georgia", style);
    }

    static int Seed(string name) { uint h = 2166136261; foreach (char ch in name) { h ^= ch; h *= 16777619; } return (int)(h % 100000) + 13; }

    // ───────────────────────── ink helpers ─────────────────────────

    /// <summary>A pen line: a small seeded wobble along the path (0.5 px every 28 px), rounded so it never looks like noise.</summary>
    SKPathEffect Wobble(float deviation = 0.5f * Px, int salt = 0) =>
        SKPathEffect.CreateCompose(SKPathEffect.CreateCorner(1.2f), SKPathEffect.CreateDiscrete(28 * Px, deviation, (uint)(_seed + salt)));

    static SKPaint Fill(SKColor c) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Fill };
    static SKPaint Stroke(SKColor c, float w) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = w, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };

    SKPath PathOf(IEnumerable<IReadOnlyList<Vec2>> rings, bool evenOdd = false)
    {
        using var b = new SKPathBuilder { FillType = evenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding };
        foreach (var r in rings.Where(r => r.Count >= 3)) Projection.AddPolyline(b, r, true);
        return b.Detach();
    }

    /// <summary>
    /// A scalloped edge: small arcs stamped outward along the outline, <paramref name="spacing"/> apart and
    /// <paramref name="depth"/> deep (page units), as the reference draws tree stands and bunker lips.
    /// </summary>
    static SKPathEffect Scallop(float spacing, float depth)
    {
        using var arc = new SKPath();
        arc.MoveTo(-spacing / 2, 0);
        arc.QuadTo(0, -2 * depth, spacing / 2, 0);
        using var stroke = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(0.25f, depth * 0.45f) };
        using var outline = stroke.GetFillPath(arc) ?? new SKPath(arc);
        return SKPathEffect.Create1DPath(outline, spacing, 0, SKPath1DPathEffectStyle.Rotate);
    }

    // ───────────────────────── page ─────────────────────────

    public void Draw(SKCanvas canvas, bool grade = true)
    {
        var rng = new Random(_seed);
        canvas.Clear(PaperLight);
        float k = Projection.PointsPerMetre;
        using var parcel = Parcel.Count >= 3 ? PathOf([Parcel]) : new SKPath();

        // 5.1 Ground: mottled tan inside the parcel, its edge feathered like a wash.
        using (var g = Fill(Ground)) { g.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 10 * Px); canvas.DrawPath(parcel, g); }
        canvas.Save(); canvas.ClipPath(parcel, antialias: true);
        Mottle(canvas, Page, GroundMottle, 0.35f, 0.006f, _seed);
        canvas.Restore();

        // Playing ground the contours and canopy stay off.
        var bunkers = _layers.MergedBunkers(10);
        // Overlapping fairway pieces joined into one outline, so the double ink line runs only round the outside.
        using var fairways = PathOf(ShapeMerger.Merge(_layers.Fairways.Where(f => f.Count >= 3).Select(f => (IReadOnlyList<Vec2>)f).ToList(), [], [], closeRadius: 0.3, smooth: 0.4, cell: 0.5), evenOdd: true);
        using var greens = PathOf(_layers.Greens);
        using var sand = PathOf(bunkers);
        using var ponds = PathOf(_layers.WaterAreas.Concat(_layers.WaterWalls).Concat(_layers.WaterBodies.SelectMany(b => b)), evenOdd: true);
        var trees = Trees(k);
        using var canopy = trees.Path;

        // Contours: faint, inside the parcel, off play, water, sand and canopy.
        using (var aerial = Aerial.Build(_course, _layers, Projection, MapBox, maxContours: 45))
        {
            canvas.Save();
            canvas.ClipPath(parcel, antialias: true);
            foreach (var off in new[] { fairways, greens, sand, ponds, canopy }) canvas.ClipPath(off, SKClipOperation.Difference, antialias: true);
            using var minor = new SKPath(); using var major = new SKPath();
            foreach (var (a, b, isMajor) in aerial.Segments) { var p = isMajor ? major : minor; p.MoveTo(a); p.LineTo(b); }
            using (var s = Stroke(Contour.WithAlpha(85), 0.9f * Px)) canvas.DrawPath(minor, s);
            using (var s = Stroke(InkSoft.WithAlpha(105), 1.3f * Px)) canvas.DrawPath(major, s);
            canvas.Restore();
        }

        // 5.2 Ponds: umber core, lighter toward the shore, ink edge.
        using (var f = Fill(Pond)) canvas.DrawPath(ponds, f);
        canvas.Save(); canvas.ClipPath(ponds, antialias: true);
        using (var shore = Stroke(PondShore, 14 * Px)) { shore.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 6 * Px); canvas.DrawPath(ponds, shore); }
        canvas.Restore();
        using (var e = Stroke(Ink, 1.6f * Px)) { e.PathEffect = Wobble(); canvas.DrawPath(ponds, e); }
        foreach (var r in _layers.TrimToPlay(_layers.WaterRibbons, 60))
        {
            using var path = Projection.Path(r.Points, false);
            using (var o = Stroke(Ink, Math.Max(3.2f * Px, (float)(r.Width * k) + 1.6f * Px))) canvas.DrawPath(path, o);
            using (var i = Stroke(Pond, Math.Max(1.8f * Px, (float)(r.Width * k)))) canvas.DrawPath(path, i);
        }

        // 5.3 Tree stands.
        DrawCanopy(canvas, trees, rng);

        // 5.4 Big sand fields, fairways with the double outline, bunkers, greens, tees.
        var big = bunkers.Where(b => Area(b) >= BigSandSquareMetres).ToList();
        foreach (var field in big.Concat(_o.ShowWaste ? _layers.WasteAreas : []).Where(b => b.Count >= 3))
        {
            using var path = Projection.Path(field, true);
            DrawSand(canvas, path, rng, islets: true);
        }
        DrawFairways(canvas, fairways);
        foreach (var b in bunkers.Where(b => b.Count >= 3 && !big.Contains(b)))
        {
            using var path = Projection.Path(b, true);
            DrawSand(canvas, path, rng, islets: false);
        }
        using (var f = Fill(Green)) canvas.DrawPath(greens, f);
        using (var ring = Stroke(Ink, 3.0f * Px)) { ring.PathEffect = Wobble(salt: 3); canvas.DrawPath(greens, ring); }
        DrawTees(canvas, k);

        // 5.5–5.7 Routes with chevrons, pennants and hole labels.
        DrawRoutes(canvas, k, greens);
        DrawLabels(canvas, k, fairways, canopy);

        // 6 The right column.
        DrawWatermark(canvas);
        float titleBottom = DrawTitle(canvas);
        float creditTop = DrawCredit(canvas);
        DrawScorecard(canvas, titleBottom + 22, creditTop - 26);

        // Final grade: paper fibre and cloud, then the burned edge.
        if (grade) Grade(canvas);
    }

    static double Area(IReadOnlyList<Vec2> r) { double a = 0; for (int i = 0; i < r.Count; i++) { var p = r[i]; var q = r[(i + 1) % r.Count]; a += p.X * q.Z - q.X * p.Z; } return Math.Abs(a) / 2; }

    /// <summary>Low-frequency cloud of <paramref name="tint"/> at up to <paramref name="strength"/> over the page.</summary>
    static void Mottle(SKCanvas canvas, SKSize page, SKColor tint, float strength, float freq, int seed)
    {
        using var noise = SKShader.CreatePerlinNoiseFractalNoise(freq, freq, 3, seed);
        var m = new float[20];
        m[4] = tint.Red / 255f; m[9] = tint.Green / 255f; m[14] = tint.Blue / 255f;   // flat tint
        m[15] = strength * 2.2f; m[19] = -strength * 0.6f;                         // alpha from the noise
        using var cf = SKColorFilter.CreateColorMatrix(m);
        using var p = new SKPaint { Shader = noise, ColorFilter = cf };
        canvas.DrawRect(new SKRect(0, 0, page.Width, page.Height), p);
    }

    // ───────────────────────── canopy ─────────────────────────

    sealed record Stands(SKPath Path, List<List<Vec2>> Rings);

    /// <summary>
    /// Bushes and trees inside the parcel as stands: a disc each (scale × 2.2 m, 2.5–9 m), closed at 6 m, small specks
    /// dropped, and kept 2 m clear of fairways, greens, tees and bunkers.
    /// </summary>
    Stands Trees(float k)
    {
        using var parcel = Parcel.Count >= 3 ? PathOf([Parcel]) : null;
        var discs = _course.AsPlanted().Where(o => Landscape.IsTree(o) || Landscape.IsBush(o))
            .Where(o => parcel is null || parcel.Contains(Projection.Map(o.Position).X, Projection.Map(o.Position).Y))
            .Select(o => new Disc(o.Position, Math.Clamp(o.Scale * 2.2, 2.5, 9))).ToList();
        if (discs.Count == 0) return new(new SKPath(), []);
        var keepOff = _layers.Fairways.Concat(_layers.Greens).Concat(_layers.MergedBunkers(10)).Where(p => p.Count >= 3)
            .Select(p => (IReadOnlyList<Vec2>)p).ToList();
        foreach (var h in _layers.Holes) foreach (var t in h.Hole.Tees) keepOff.Add(Square(t, 7));
        var rings = ShapeMerger.Merge([], [], discs, closeRadius: 6, smooth: 1.2, cell: 1.0, discInflate: 1.0)
            .Where(r => Area(r) >= 60 || r.Count < 40).ToList();
        using var raw = PathOf(rings, evenOdd: true);
        using var off = PathOf(keepOff);
        using var grown = new SKPath();
        using (var s = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 4f * k, StrokeJoin = SKStrokeJoin.Round }) s.GetFillPath(off, grown);
        grown.AddPath(off);
        var kept = raw.Op(grown, SKPathOp.Difference) ?? new SKPath(raw);
        return new(kept, rings);
    }

    static List<Vec2> Square(Vec2 c, double half) => [c + new Vec2(-half, -half), c + new Vec2(half, -half), c + new Vec2(half, half), c + new Vec2(-half, half)];

    void DrawCanopy(SKCanvas canvas, Stands stands, Random rng)
    {
        var path = stands.Path;
        if (path.IsEmpty) return;
        using (var f = Fill(Canopy)) canvas.DrawPath(path, f);
        canvas.Save(); canvas.ClipPath(path, antialias: true);
        Mottle(canvas, Page, CanopyEdge, 0.18f, 0.03f, _seed + 5);
        using (var inner = Stroke(CanopyEdge.WithAlpha(64), 16 * Px)) { inner.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 5 * Px); canvas.DrawPath(path, inner); }
        // Scribbles: short open arcs, "c" and "ɔ", about 5 m apart.
        float k = Projection.PointsPerMetre;
        var b = path.Bounds; float step = Math.Max(5 * k, 4f);
        using var scribble = Stroke(InkSoft, 1.1f * Px);
        var holds = PathCells.Test(path);
        for (float y = b.Top; y < b.Bottom; y += step)
            for (float x = b.Left; x < b.Right; x += step)
            {
                var at = new SKPoint(x + (float)rng.NextDouble() * step, y + (float)rng.NextDouble() * step);
                if (!holds(at.X, at.Y)) continue;
                float r = (float)(1.2 + rng.NextDouble() * 0.8) * k; r = Math.Max(r, 1.3f);
                float start = (float)(rng.NextDouble() * 360), sweep = (float)(110 + rng.NextDouble() * 90);
                canvas.DrawArc(new SKRect(at.X - r, at.Y - r, at.X + r, at.Y + r), start, sweep, false, scribble);
            }
        canvas.Restore();
        using var edge = Stroke(CanopyEdge, 1.8f * Px);
        edge.PathEffect = SKPathEffect.CreateCompose(Scallop(Math.Max(3.5f * k, 2.2f), Math.Max(0.9f * k * 0.5f, 0.5f)), Wobble());
        canvas.DrawPath(path, edge);
        using var line = Stroke(CanopyEdge, 1.0f * Px); line.PathEffect = Wobble(salt: 9);
        canvas.DrawPath(path, line);
    }

    // ───────────────────────── surfaces ─────────────────────────

    /// <summary>Fairways: cream fill, a heavy outer ink line, a narrow first-cut band just inside it, then a thin inner line.</summary>
    void DrawFairways(SKCanvas canvas, SKPath fairways)
    {
        using (var f = Fill(Fairway)) canvas.DrawPath(fairways, f);
        canvas.Save(); canvas.ClipPath(fairways, antialias: true);
        float band = 5 * Px, inner = 1.0f * Px;
        using (var s = Stroke(Ink, 2 * (band + inner))) { s.PathEffect = Wobble(salt: 1); canvas.DrawPath(fairways, s); }
        using (var s = Stroke(FirstCut, 2 * band)) { s.PathEffect = Wobble(salt: 1); canvas.DrawPath(fairways, s); }
        canvas.Restore();
        using var outer = Stroke(Ink, 2.6f * Px); outer.PathEffect = Wobble(salt: 1);
        canvas.DrawPath(fairways, outer);
    }

    /// <summary>Sand: pale fill, stipple denser toward the upper left, a soft shadow on the low side and a scalloped lip.</summary>
    void DrawSand(SKCanvas canvas, SKPath path, Random rng, bool islets)
    {
        using (var sh = Fill(SandStipple.WithAlpha(76))) { canvas.Save(); canvas.Translate(2 * Px, 3 * Px); canvas.DrawPath(path, sh); canvas.Restore(); }
        using (var f = Fill(Sand)) canvas.DrawPath(path, f);
        canvas.Save(); canvas.ClipPath(path, antialias: true);
        var b = path.Bounds; float step = 3.5f * Px;
        using var dot = Fill(SandStipple);
        for (float y = b.Top; y < b.Bottom; y += step)
            for (float x = b.Left; x < b.Right; x += step)
            {
                // Denser toward the upper left of each bunker: a shaded face.
                double shade = 1 - ((x - b.Left) / Math.Max(1, b.Width) + (y - b.Top) / Math.Max(1, b.Height)) / 2;
                if (rng.NextDouble() > 0.18 + 0.5 * shade * shade) continue;
                canvas.DrawCircle(x + (float)rng.NextDouble() * step, y + (float)rng.NextDouble() * step, (float)(0.6 + rng.NextDouble() * 0.5) * Px, dot);
            }
        if (islets)
        {
            float k = Projection.PointsPerMetre;
            using var g = Fill(Ground);
            using var e = Stroke(SandEdge, 0.8f * Px);
            for (float y = b.Top; y < b.Bottom; y += 10 * k)
                for (float x = b.Left; x < b.Right; x += 10 * k)
                {
                    if (rng.NextDouble() < 0.5) continue;
                    var c = new SKPoint(x + (float)rng.NextDouble() * 8 * k, y + (float)rng.NextDouble() * 8 * k);
                    int n = 5 + rng.Next(4); float r = (float)(2 + rng.NextDouble() * 3) * k * 0.5f;
                    using var islet = new SKPath();
                    for (int i = 0; i < n; i++) { double a = i * 2 * Math.PI / n; float rr = r * (float)(0.7 + 0.5 * rng.NextDouble()); var q = new SKPoint(c.X + (float)Math.Cos(a) * rr, c.Y + (float)Math.Sin(a) * rr); if (i == 0) islet.MoveTo(q); else islet.LineTo(q); }
                    islet.Close();
                    canvas.DrawPath(islet, g); canvas.DrawPath(islet, e);
                }
        }
        canvas.Restore();
        float kk = Projection.PointsPerMetre;
        using var lip = Stroke(SandEdge, 1.2f * Px);
        lip.PathEffect = SKPathEffect.CreateCompose(Scallop(Math.Max(1.6f * kk, 1.2f), Math.Max(0.35f * kk, 0.3f)), Wobble(salt: 2));
        canvas.DrawPath(path, lip);
    }

    /// <summary>Tees: a 9 × 5 m cream pad per tee set with an ink edge, or a ring dot when the pad would be under 6 px.</summary>
    void DrawTees(SKCanvas canvas, float k)
    {
        using var f = Fill(Fairway); using var e = Stroke(Ink, 1.6f * Px); using var white = Fill(PaperLight); using var ring = Stroke(Ink, 1.4f * Px);
        foreach (var h in _layers.Holes)
            foreach (var t in h.Hole.Tees)
            {
                var c = Projection.Map(t); var d = Projection.MapDirection(h.Direction);
                float len = 9 * k, wid = 5 * k;
                if (wid < 6 * Px) { canvas.DrawCircle(c, 2.4f * Px * 1.5f, white); canvas.DrawCircle(c, 2.4f * Px * 1.5f, ring); continue; }
                canvas.Save(); canvas.Translate(c); canvas.RotateDegrees((float)(Math.Atan2(d.Y, d.X) * 180 / Math.PI));
                var rr = new SKRect(-len / 2, -wid / 2, len / 2, wid / 2);
                canvas.DrawRoundRect(rr, wid * 0.35f, wid * 0.35f, f); canvas.DrawRoundRect(rr, wid * 0.35f, wid * 0.35f, e);
                canvas.Restore();
            }
    }

    // ───────────────────────── routes and labels ─────────────────────────

    /// <summary>
    /// Yellow routes, back tee to green, ruled straight: an olive edge under a yellow core, a ring dot at the tee, an open
    /// chevron at each landing point and at the green, the line ending at the green's edge; a pennant at each pin.
    /// </summary>
    void DrawRoutes(SKCanvas canvas, float k, SKPath greens)
    {
        foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2))
        {
            var pts = h.Route.Select(Projection.Map).ToList();
            // End at the green's edge: back off from the anchor until leaving the green, plus a little.
            var end = pts[^1]; var before = pts[^2];
            var dir = Normalize(end - before);
            float back = 0;
            while (back < 60 && greens.Contains(end.X - dir.X * back, end.Y - dir.Y * back)) back += 0.5f;
            back = Math.Max(back + 3 * Px, 8 * k);
            var stop = new SKPoint(end.X - dir.X * back, end.Y - dir.Y * back);
            var line = pts.Take(pts.Count - 1).Append(stop).ToList();
            using var path = new SKPath();
            path.MoveTo(line[0]); foreach (var q in line.Skip(1)) path.LineTo(q);
            using (var edge = Stroke(RouteEdge, 7.5f * Px)) canvas.DrawPath(path, edge);
            using (var core = Stroke(Route, 5.0f * Px)) canvas.DrawPath(path, core);
            for (int i = 1; i < line.Count; i++) Chevron(canvas, line[i], Normalize(line[i] - line[i - 1]));
            using (var w = Fill(PaperLight)) canvas.DrawCircle(line[0], 4.5f * Px, w);
            using (var r = Stroke(Ink, 1.6f * Px)) canvas.DrawCircle(line[0], 4.5f * Px, r);
            using (var dot = Fill(Ink)) canvas.DrawCircle(line[0], 1.6f * Px, dot);
            Pennant(canvas, end, dir);
        }
    }

    static SKPoint Normalize(SKPoint v) { float l = Math.Max(1e-4f, v.Length); return new SKPoint(v.X / l, v.Y / l); }

    static void Chevron(SKCanvas canvas, SKPoint at, SKPoint dir)
    {
        var tip = new SKPoint(at.X - dir.X * 4 * Px, at.Y - dir.Y * 4 * Px);
        float arm = 16 * Px; double a = 32 * Math.PI / 180;
        SKPoint Arm(double sign)
        {
            double c = Math.Cos(Math.PI + sign * a), s = Math.Sin(Math.PI + sign * a);
            return new SKPoint(tip.X + (float)(dir.X * c - dir.Y * s) * arm, tip.Y + (float)(dir.X * s + dir.Y * c) * arm);
        }
        using var path = new SKPath(); path.MoveTo(Arm(1)); path.LineTo(tip); path.LineTo(Arm(-1));
        using (var e = Stroke(RouteEdge, 7.0f * Px)) canvas.DrawPath(path, e);
        using (var c = Stroke(Route, 4.4f * Px)) canvas.DrawPath(path, c);
    }

    /// <summary>A pennant: an ink staff with a small filled flag pointing away from the approach.</summary>
    static void Pennant(SKCanvas canvas, SKPoint foot, SKPoint dir)
    {
        var top = new SKPoint(foot.X, foot.Y - 26 * Px);
        float side = dir.X >= 0 ? 1 : -1;
        using (var staff = Stroke(Ink, 1.3f * Px)) canvas.DrawLine(foot, top, staff);
        using var flag = new SKPath();
        flag.MoveTo(top); flag.LineTo(top.X + side * 9 * Px, top.Y + 3 * Px); flag.LineTo(top.X, top.Y + 6 * Px); flag.Close();
        using var f = Fill(Ink); canvas.DrawPath(flag, f);
        using var d = Fill(Ink); canvas.DrawCircle(foot, 1.2f * Px, d);
    }

    /// <summary>"NO. 7" in hand lettering about a third along the route, 14–22 m off it on the side with less under it.</summary>
    void DrawLabels(SKCanvas canvas, float k, SKPath fairways, SKPath canopy)
    {
        using var font = new SKFont(_hand, 0.010f * PageH / 0.7f) { Subpixel = true };
        using var ink = new SKPaint { Color = Ink, IsAntialias = true };
        using var halo = new SKPaint { Color = PaperLight.WithAlpha(210), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 3 * Px * 2, StrokeJoin = SKStrokeJoin.Round };
        var placed = new List<SKRect>();
        foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2))
        {
            var pts = h.Route.Select(Projection.Map).ToList();
            var (at, dir) = Along(pts, 0.35f);
            var n = new SKPoint(-dir.Y, dir.X);
            string text = $"NO. {h.Hole.Number}";
            float w = font.MeasureText(text), capH = font.Size * 0.7f;
            SKRect RectAt(SKPoint c) => new(c.X - w / 2, c.Y - capH / 2, c.X + w / 2, c.Y + capH / 2);
            int Busy(SKRect r)
            {
                int s = 0;
                foreach (var q in new[] { new SKPoint(r.Left, r.Top), new SKPoint(r.Right, r.Top), new SKPoint(r.Left, r.Bottom), new SKPoint(r.Right, r.Bottom), new SKPoint(r.MidX, r.MidY) })
                    s += (fairways.Contains(q.X, q.Y) ? 2 : 0) + (canopy.Contains(q.X, q.Y) ? 1 : 0);
                if (placed.Any(p => p.IntersectsWith(r))) s += 20;
                return s;
            }
            var options = new List<SKPoint>();
            foreach (float m in new[] { 18f, 14f, 22f })
                foreach (float sgn in new[] { 1f, -1f })
                    options.Add(new SKPoint(at.X + n.X * sgn * (m * k + w / 2), at.Y + n.Y * sgn * (m * k + capH)));
            var best = options.OrderBy(o => Busy(RectAt(o))).First();
            bool onLine = Busy(RectAt(best)) >= 20;
            if (onLine) best = at;
            var rect = RectAt(best); placed.Add(rect);
            float x = best.X - w / 2, y = best.Y + capH / 2;
            if (onLine || Busy(rect) > 0) canvas.DrawText(text, x, y, SKTextAlign.Left, font, halo);
            canvas.DrawText(text, x, y, SKTextAlign.Left, font, ink);
        }
    }

    static (SKPoint At, SKPoint Dir) Along(List<SKPoint> pts, float t)
    {
        float total = 0; for (int i = 1; i < pts.Count; i++) total += SKPoint.Distance(pts[i - 1], pts[i]);
        float want = t * total;
        for (int i = 1; i < pts.Count; i++)
        {
            float seg = SKPoint.Distance(pts[i - 1], pts[i]);
            var dir = Normalize(pts[i] - pts[i - 1]);
            if (want <= seg || i == pts.Count - 1) return (new SKPoint(pts[i - 1].X + dir.X * Math.Min(want, seg), pts[i - 1].Y + dir.Y * Math.Min(want, seg)), dir);
            want -= seg;
        }
        return (pts[0], new SKPoint(0, -1));
    }

    // ───────────────────────── right column ─────────────────────────

    void DrawWatermark(SKCanvas canvas)
    {
        if (_o.Logos?.Get(LogoKind.Seal, LogoTone.Ink)?.Image is not { } logo) return;
        float size = 0.32f * PageW;
        var r = SKRect.Create(Column.MidX - size / 2, Column.MidY - size / 2, size, size);
        float s = Math.Min(r.Width / logo.Width, r.Height / logo.Height);
        var dst = SKRect.Create(r.MidX - logo.Width * s / 2, r.MidY - logo.Height * s / 2, logo.Width * s, logo.Height * s);
        using var p = new SKPaint { ColorFilter = SKColorFilter.CreateBlendMode(InkSoft, SKBlendMode.SrcIn), Color = SKColors.White.WithAlpha(18) };
        canvas.DrawImage(logo, dst, new SKSamplingOptions(SKFilterMode.Linear), p);
    }

    /// <summary>The course name in the display face (two lines past nine letters) with a letterpress shadow, the italic subtitle and a swash rule. Returns the bottom.</summary>
    float DrawTitle(SKCanvas canvas)
    {
        string name = string.IsNullOrWhiteSpace(_o.Title) ? (_course.Name ?? "").Trim().ToUpperInvariant() : _o.Title.Trim().ToUpperInvariant();
        var lines = name.Length > 9 && name.Contains(' ') ? SplitTwo(name) : [name];
        using var font = new SKFont(_title, 0.042f * PageH / 0.7f) { Subpixel = true };
        float maxW = Column.Width * 0.96f;
        while (lines.Max(l => font.MeasureText(l)) > maxW && font.Size > 10) font.Size *= 0.95f;
        float y = 0.10f * PageH + font.Size * 0.72f;
        using var shadow = new SKPaint { Color = TitleInk.WithAlpha(64), IsAntialias = true };
        using var ink = new SKPaint { Color = TitleInk, IsAntialias = true };
        foreach (var l in lines)
        {
            canvas.DrawText(l, Column.MidX + 1, y + 1, SKTextAlign.Center, font, shadow);
            canvas.DrawText(l, Column.MidX, y, SKTextAlign.Center, font, ink);
            y += font.Size * 0.95f;
        }
        y += 0.035f * PageH - font.Size * 0.95f + font.Size * 0.3f;
        string sub = string.IsNullOrWhiteSpace(_o.Subtitle) || _o.Subtitle == "PGA TOUR 2K25" ? DefaultSubtitle : _o.Subtitle.Trim().ToUpperInvariant();
        using var subFont = new SKFont(_loraItalic, 0.015f * PageH / 0.7f) { Subpixel = true };
        while (subFont.MeasureText(sub) > maxW && subFont.Size > 6) subFont.Size *= 0.95f;
        using var subInk = new SKPaint { Color = Ink, IsAntialias = true };
        canvas.DrawText(sub, Column.MidX, y, SKTextAlign.Center, subFont, subInk);
        // A swash rule with a curl at each end.
        float ry = y + subFont.Size * 0.9f, half = Column.Width * 0.30f;
        using var rule = new SKPath();
        rule.MoveTo(Column.MidX - half + 6, ry);
        rule.CubicTo(Column.MidX - half / 3, ry + 3, Column.MidX + half / 3, ry - 3, Column.MidX + half - 6, ry);
        rule.AddCircle(Column.MidX - half + 3, ry - 1, 3);
        rule.AddCircle(Column.MidX + half - 3, ry - 1, 3);
        using var rs = Stroke(Ink, 1.2f * Px * 1.5f); rs.PathEffect = Wobble(salt: 4);
        canvas.DrawPath(rule, rs);
        return ry + 6;
    }

    static List<string> SplitTwo(string s)
    {
        var words = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int best = 1; double bestDiff = double.MaxValue;
        for (int i = 1; i < words.Length; i++) { double d = Math.Abs(string.Join(' ', words.Take(i)).Length - string.Join(' ', words.Skip(i)).Length); if (d < bestDiff) { bestDiff = d; best = i; } }
        return [string.Join(' ', words.Take(best)), string.Join(' ', words.Skip(best))];
    }

    /// <summary>The credit block at the foot of the column: a landform line, the designer credit and the style credit. Returns its top.</summary>
    float DrawCredit(SKCanvas canvas)
    {
        float y = Column.Bottom - 8;
        Spaced(canvas, Attribution.Text, y, 0.0048f * PageH / 0.7f, Faint.WithAlpha(200), 0.10f, _lora);
        y -= 0.016f * PageH;
        Spaced(canvas, StyleCredit, y, 0.0062f * PageH / 0.7f, Faint, 0.20f, _lora);
        y -= 0.020f * PageH;
        if (!string.IsNullOrWhiteSpace(_o.Credit))
        {
            Spaced(canvas, "GOLF COURSE DESIGN", y, 0.008f * PageH / 0.7f, Muted, 0.40f, _lora);
            y -= 0.024f * PageH;
            Spaced(canvas, _o.Credit.Trim().ToUpperInvariant(), y, 0.016f * PageH / 0.7f, TitleInk, 0.30f, _lora);
            y -= 0.016f * PageH / 0.7f + 6;
        }
        // A hand-drawn hill profile.
        float w = 0.22f * PageW, x0 = Column.MidX - w / 2;
        using var hill = new SKPath();
        hill.MoveTo(x0, y);
        hill.CubicTo(x0 + w * 0.25f, y - 4, x0 + w * 0.35f, y - 26, x0 + w * 0.55f, y - 18);
        hill.CubicTo(x0 + w * 0.70f, y - 12, x0 + w * 0.80f, y - 2, x0 + w, y);
        using var s = Stroke(Ink, 1.2f * Px * 1.5f); s.PathEffect = Wobble(0.8f * Px, 6);
        canvas.DrawPath(hill, s);
        return y - 30;
    }

    void Spaced(SKCanvas canvas, string text, float baseline, float size, SKColor colour, float track, SKTypeface face)
    {
        if (text.Length == 0) return;
        using var font = new SKFont(face, size) { Subpixel = true };
        using var paint = new SKPaint { Color = colour, IsAntialias = true };
        float Total() => text.Sum(ch => font.MeasureText(ch.ToString())) + track * font.Size * (text.Length - 1);
        while (Total() > Column.Width * 0.98f && font.Size > 3) font.Size *= 0.95f;
        float x = Column.MidX - Total() / 2;
        foreach (char ch in text) { string c = ch.ToString(); canvas.DrawText(c, x, baseline, SKTextAlign.Left, font, paint); x += font.MeasureText(c) + track * font.Size; }
    }

    /// <summary>
    /// The ruled scorecard between <paramref name="top"/> and <paramref name="bottom"/>: hole, one column per tee set
    /// (longest first, headed with the Holes card's names), par; 1–9, Out, 10–18, In, then Total. Italic figures.
    /// </summary>
    void DrawScorecard(SKCanvas canvas, float top, float bottom)
    {
        var holes = _course.Holes.OrderBy(h => h.Number).ToList();
        if (holes.Count == 0) return;
        int sets = holes.Max(h => Math.Max(1, h.Tees.Count));
        var order = Enumerable.Range(0, sets).Reverse().ToList();   // longest first
        var names = TeeSets.Labels(_course, _o.Holes?.Tees);
        int Yards(Hole h, int set) => (int)Math.Round(h.TeeSetLength(set) / 0.9144);
        var front = holes.Take(9).ToList(); var back = holes.Skip(9).ToList();
        var rows = new List<(string Label, int[] Yds, int Par, bool Total)>();
        foreach (var h in front) rows.Add((h.Number.ToString(), order.Select(s => Yards(h, s)).ToArray(), h.Par, false));
        rows.Add(("Out", order.Select(s => front.Sum(h => Yards(h, s))).ToArray(), front.Sum(h => h.Par), true));
        if (back.Count > 0)
        {
            rows.Add(("", [], 0, false));
            foreach (var h in back) rows.Add((h.Number.ToString(), order.Select(s => Yards(h, s)).ToArray(), h.Par, false));
            rows.Add(("In", order.Select(s => back.Sum(h => Yards(h, s))).ToArray(), back.Sum(h => h.Par), true));
            rows.Add(("Total", order.Select(s => holes.Sum(h => Yards(h, s))).ToArray(), holes.Sum(h => h.Par), true));
        }
        int lines = rows.Count + 1;   // + the header
        float pitch = Math.Min(26, (bottom - top - 24) / lines);
        float size = pitch / 1.7f;
        float panelH = pitch * lines + 22;
        var panel = new SKRect(Column.Left + 4, top + Math.Max(0, (bottom - top - panelH) / 2), Column.Right - 4, 0);
        panel.Bottom = panel.Top + panelH;
        using (var f = Fill(PaperLight.WithAlpha(140))) canvas.DrawRect(panel, f);
        using (var o = Stroke(InkSoft, 1.2f * Px * 1.5f)) canvas.DrawRect(panel, o);
        using (var i = Stroke(InkSoft, 0.6f * Px * 1.5f)) canvas.DrawRect(SKRect.Inflate(panel, -6 * Px * 1.5f, -6 * Px * 1.5f), i);

        int cols = 2 + order.Count;
        float inner = panel.Width - 24;
        float labelW = inner * 0.16f, parW = inner * 0.10f, teeW = (inner - labelW - parW) / order.Count;
        var colX = new List<float> { panel.Left + 12 };
        colX.Add(colX[0] + labelW);
        for (int c = 0; c < order.Count; c++) colX.Add(colX[^1] + teeW);
        using var font = new SKFont(_loraItalic, size) { Subpixel = true };
        using var headFont = new SKFont(_loraItalic, size * 0.78f) { Subpixel = true };
        using var ink = new SKPaint { Color = CardInk, IsAntialias = true };
        using var muted = new SKPaint { Color = InkSoft, IsAntialias = true };
        float y = panel.Top + 12 + pitch * 0.72f;
        // Header: the tee set names.
        for (int c = 0; c < order.Count; c++)
        {
            string n = names[order[c]];
            canvas.DrawText(n, colX[1 + c] + teeW / 2, y, SKTextAlign.Center, headFont, muted);
        }
        canvas.DrawText("Par", colX[^1] + parW / 2, y, SKTextAlign.Center, headFont, muted);
        float firstRowTop = y + pitch * 0.3f;
        y += pitch;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var r in rows)
        {
            if (r.Label.Length == 0) { y += pitch; continue; }
            if (r.Label == "Total")
                using (var rule = Stroke(InkSoft, 0.7f * Px * 1.5f)) canvas.DrawLine(panel.Left + 12, y - pitch * 0.72f, panel.Right - 12, y - pitch * 0.72f, rule);
            canvas.DrawText(r.Label, colX[0] + 4, y, SKTextAlign.Left, font, ink);
            for (int c = 0; c < r.Yds.Length; c++)
                canvas.DrawText(r.Total ? r.Yds[c].ToString("N0", ci) : r.Yds[c].ToString(ci), colX[1 + c] + teeW / 2, y, SKTextAlign.Center, font, ink);
            canvas.DrawText(r.Par.ToString(ci), colX[^1] + parW / 2, y, SKTextAlign.Center, font, ink);
            y += pitch;
        }
        using var vr = Stroke(InkSoft, 0.7f * Px * 1.5f);
        for (int c = 1; c < colX.Count; c++) canvas.DrawLine(colX[c], firstRowTop, colX[c], panel.Bottom - 10, vr);
        _ = cols;
    }

    // ───────────────────────── final grade ─────────────────────────

    /// <summary>Paper fibre and cloud multiplied over the page, then the burned edge: a radial darkening toward the corners.</summary>
    void Grade(SKCanvas canvas)
    {
        var page = new SKRect(0, 0, PageW, PageH);
        Mottle(canvas, Page, Burn, 0.10f, 0.0035f, _seed + 21);
        Mottle(canvas, Page, InkSoft, 0.05f, 0.9f, _seed + 22);
        float half = (float)Math.Sqrt(PageW * PageW + PageH * PageH) / 2;
        using var shader = SKShader.CreateRadialGradient(new SKPoint(PageW / 2, PageH / 2), half,
            [Burn.WithAlpha(0), Burn.WithAlpha(0), Burn.WithAlpha(150)], [0f, 0.55f, 1f], SKShaderTileMode.Clamp);
        using var p = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Multiply };
        canvas.DrawRect(page, p);
    }
}
