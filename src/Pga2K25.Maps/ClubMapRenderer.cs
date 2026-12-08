using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// The Club Map scorecard map style (after a Maintenance Monday course map): the property as one watercolour
/// land mass on cream paper with a soft, bled edge, every feature washed and then outlined in fine pen (bunkers left
/// as bare paper), tree clumps with scalloped outlines, thin tee-to-green lines with hand-lettered hole circles, a
/// HOLE / YDS / PAR / HCP table top left, an ornamental title cartouche top right, a sixteen-point compass bottom left
/// and the credits bottom right, inside a double rule. 18 in on the short side; square, 4:3 or 3:2 to fit the course. The art is a raster; type, routes and ornaments are
/// vectors. Seeded from the course name, so a course renders the same twice.
/// </summary>
public sealed class ClubMapRenderer : IDisposable
{
    /// <summary>The page's short side: 18 in at 100 units/in. The long side follows the course (see <see cref="Shapes"/>).</summary>
    public const float Side = 1800;
    /// <summary>
    /// Page shapes the layout chooses between, long side in page units with the short side always 18 in: square,
    /// 4:3 (24 × 18) and 3:2 (27 × 18), each either way up. The one where the course fills the most paper wins,
    /// with square favoured on a near tie.
    /// </summary>
    static readonly (float W, float H)[] Shapes = [(1800, 1800), (2400, 1800), (1800, 2400), (2700, 1800), (1800, 2700)];
    const double SquareBonus = 1.06;
    public const string StyleCredit = "MAP STYLE INSPIRED BY MAINTENANCE MONDAY";
    const float Pt = 100f / 72f;

    static readonly SKColor Paper = SKColor.Parse("#fbf6e8"), Ink = SKColor.Parse("#1c1a16"), SoftInk = SKColor.Parse("#4a463e"),
        Ochre = SKColor.Parse("#e3d59c"), OchreDeep = SKColor.Parse("#c9b46a"), Rose = SKColor.Parse("#d9a796"), Sage = SKColor.Parse("#a9b796");

    readonly ScorecardMapOptions _o;
    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly SKTypeface _lora, _title, _hand;
    readonly int _seed;
    SKImage? _art; float _artScale;

    readonly float _w, _h;
    public SKSize Page => new(_w, _h);
    public MapProjection Projection { get; }
    /// <summary>The property's land mass (world X/Z rings, even-odd).</summary>
    public IReadOnlyList<List<Vec2>> Land { get; }

    // Corners kept clear of the course: table, cartouche, compass, credits, each pinned to its corner of the page.
    static SKRect TableBoxFor(float w, float h) => new(95, 105, 560, 820);
    static SKRect CartoucheBoxFor(float w, float h) => new(w - 740, 80, w - 80, 560);
    static SKRect CompassBoxFor(float w, float h) => new(95, h - 470, 440, h - 100);
    static SKRect CreditBoxFor(float w, float h) => new(w - 600, h - 190, w - 80, h - 80);
    // The outline stays 120 units in from the page edge, so the wash, its bleed and the ragged edge clear the inner rule (at 60).
    static SKRect MapBoxFor(float w, float h) => new(120, 120, w - 120, h - 120);
    /// <summary>The four corner panels (table, cartouche, compass, credits) the course is kept off, in page units.</summary>
    public IReadOnlyList<SKRect> Panels => [TableBox, CartoucheBox, CompassBox, CreditBox];
    /// <summary>The area the course outline is kept inside, in page units.</summary>
    public SKRect MapArea => MapBoxFor(_w, _h);
    SKRect TableBox => TableBoxFor(_w, _h);
    SKRect CartoucheBox => CartoucheBoxFor(_w, _h);
    SKRect CompassBox => CompassBoxFor(_w, _h);
    SKRect CreditBox => CreditBoxFor(_w, _h);

    public ClubMapRenderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options;
        _seed = Seed(course.Name ?? "course");
        Land = BuildLand(course, layers);
        var pts = Land.SelectMany(r => r).Concat(layers.Holes.SelectMany(h => h.Route)).ToList();
        if (pts.Count == 0) pts = [new Vec2(0, 0), new Vec2(1, 1)];
        // Every page shape gets its own best layout; keep the shape the course fills most (scale² over page area).
        double bestFill = -1;
        foreach (var (w, h) in Shapes)
        {
            var (proj, scale) = Place(pts, options.AutoRotate, w, h);
            double fill = scale * scale / (w * h) * (w == h ? SquareBonus : 1);
            if (fill > bestFill) { bestFill = fill; Projection = proj; _w = w; _h = h; }
        }
        Projection ??= MapProjection.Fit(pts, MapBoxFor(Side, Side), MapProjection.NorthUpRotation, 1.05);
        if (_w == 0) { _w = Side; _h = Side; }
        _lora = Face("lora", "Lora[wght].ttf", "Lora");
        _title = Face("clubmap", "Sancreek-Regular.ttf", "Sancreek");
        _hand = Face("sketches", "ArchitectsDaughter-Regular.ttf", "Architects Daughter");
    }

    public void Dispose() { _art?.Dispose(); _lora.Dispose(); _title.Dispose(); _hand.Dispose(); }

    static SKTypeface Face(string folder, string file, string family)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", folder, file);
        if (File.Exists(path) && SKTypeface.FromFile(path) is { } t) return t;
        var f = SKTypeface.FromFamilyName(family);
        return f is not null && string.Equals(f.FamilyName, family, StringComparison.OrdinalIgnoreCase) ? f : SKTypeface.FromFamilyName("Georgia");
    }

    static int Seed(string name) { uint h = 2166136261; foreach (char ch in name) { h ^= ch; h *= 16777619; } return (int)(h % 100000) + 17; }

    // ───────────────────────── land and layout ─────────────────────────

    /// <summary>
    /// The land mass: every hole's corridor (a 70 m ribbon along its line of play), its fairways, greens, bunkers and
    /// tees grown by 25 m, and the trees within 90 m of play, closed by 45 m so neighbouring holes share one property.
    /// </summary>
    public static List<List<Vec2>> BuildLand(CourseModel course, CourseLayers layers)
    {
        var polys = layers.Fairways.Concat(layers.Greens).Concat(layers.MergedBunkers(10)).Concat(layers.WasteAreas)
            .Where(p => p.Count >= 3).Select(p => (IReadOnlyList<Vec2>)p).ToList();
        var ribbons = new List<Ribbon>();
        ribbons.AddRange(polys.Select(p => new Ribbon(p.Append(p[0]).ToList(), 50)));
        foreach (var h in layers.Holes.Where(h => h.Route.Count >= 2)) ribbons.Add(new Ribbon(h.Route, 70));
        var routes = layers.Holes.Where(h => h.Route.Count >= 1).Select(h => h.Route).ToList();
        var discs = course.PlacedObjects.Where(o => Landscape.IsTree(o) || Landscape.IsBush(o))
            .Where(o => routes.Any(r => Near(r, o.Position, 90)))
            .Select(o => new Disc(o.Position, 6 + 3 * o.Scale)).ToList();
        if (polys.Count + ribbons.Count + discs.Count == 0) return [];
        return ShapeMerger.Merge(polys, ribbons, discs, closeRadius: 45, smooth: 14, cell: 3.0).Where(r => r.Count >= 3).ToList();
    }

    static bool Near(IReadOnlyList<Vec2> route, Vec2 p, double reach)
    {
        for (int i = 0; i + 1 < route.Count; i++)
        {
            var a = route[i]; var ab = route[i + 1] - a; double l2 = ab.X * ab.X + ab.Z * ab.Z;
            double t = l2 < 1e-9 ? 0 : Math.Clamp(((p.X - a.X) * ab.X + (p.Z - a.Z) * ab.Z) / l2, 0, 1);
            if (Vec2.Distance(p, a + ab * t) <= reach) return true;
        }
        return route.Count == 1 && Vec2.Distance(p, route[0]) <= reach;
    }

    /// <summary>
    /// The turn, scale and placement that show the course largest while keeping the four corner panels on bare paper:
    /// every 3° of turn, a few nudges of the centre, and the largest scale (by halving) that keeps the outline in the
    /// frame and out of the panels. The search uses a thinned outline for speed; the winner is then checked against
    /// every point and eased down until all of them clear.
    /// </summary>
    static (MapProjection Projection, float Scale) Place(List<Vec2> pts, bool autoRotate, float pageW, float pageH)
    {
        var MapBox = MapBoxFor(pageW, pageH);
        var sample = pts.Count > 1500 ? pts.Where((_, i) => i % (pts.Count / 1500 + 1) == 0).ToList() : pts;
        var c = new Vec2((sample.Min(p => p.X) + sample.Max(p => p.X)) / 2, (sample.Min(p => p.Z) + sample.Max(p => p.Z)) / 2);
        var panels = new[] { TableBoxFor(pageW, pageH), CartoucheBoxFor(pageW, pageH), CompassBoxFor(pageW, pageH), CreditBoxFor(pageW, pageH) };
        MapProjection? best = null; float bestScale = 0; double bestRot = 0; var bestCentre = SKPoint.Empty;
        bool Clear(double rot, SKPoint centre, float s, List<Vec2> points)
        {
            var p = MapProjection.Place(rot, c, s, centre);
            foreach (var w in points)
            {
                var q = p.Map(w);
                if (!MapBox.Contains(q)) return false;
                foreach (var r in panels) if (r.Contains(q)) return false;
            }
            return true;
        }
        var turns = autoRotate ? Enumerable.Range(0, 120).Select(i => i * 3.0) : [MapProjection.NorthUpRotation];
        var nudges = new[] { (0f, 0f), (60f, 40f), (60f, 100f), (0f, 80f), (-40f, 60f), (100f, 60f), (40f, 150f) };
        foreach (double rot in turns)
            foreach (var (dx, dy) in nudges)
            {
                var centre = new SKPoint(MapBox.MidX + dx, MapBox.MidY + dy);
                bool Fits(float s) => Clear(rot, centre, s, sample);
                float lo = 0, hi = 4;
                if (!Fits(bestScale * 1.001f + 1e-4f)) continue;
                lo = bestScale;
                for (int k = 0; k < 18; k++) { float m = (lo + hi) / 2; if (Fits(m)) lo = m; else hi = m; }
                if (lo > bestScale) { bestScale = lo; bestRot = rot; bestCentre = centre; best = MapProjection.Place(rot, c, lo, centre); }
            }
        if (best is not null && !ReferenceEquals(sample, pts))
        {
            for (int k = 0; k < 60 && !Clear(bestRot, bestCentre, bestScale, pts); k++) bestScale *= 0.995f;
            best = MapProjection.Place(bestRot, c, bestScale, bestCentre);
        }
        return best is null ? (MapProjection.Fit(pts, MapBox, MapProjection.NorthUpRotation, 1.05), 0f) : (best, bestScale);
    }

    // ───────────────────────── page ─────────────────────────

    public void Draw(SKCanvas canvas, float pxPerUnit, bool jpegArt = false)
    {
        var art = Art(Math.Min(pxPerUnit, 2f));
        var page = new SKRect(0, 0, _w, _h);
        using var sampling = new SKPaint();
        if (jpegArt)
        {
            using var data = art.Encode(SKEncodedImageFormat.Jpeg, 92);
            using var jpeg = SKImage.FromEncodedData(data);
            canvas.DrawImage(jpeg, page, new SKSamplingOptions(SKFilterMode.Linear), sampling);
        }
        else canvas.DrawImage(art, page, new SKSamplingOptions(SKFilterMode.Linear), sampling);
        DrawRoutes(canvas);
        DrawFrame(canvas);
        DrawTable(canvas);
        DrawCartouche(canvas);
        DrawCompass(canvas);
        DrawCredits(canvas);
    }

    public SKImage Art(float pxPerUnit)
    {
        if (_art is not null && _artScale == pxPerUnit) return _art;
        _art?.Dispose(); _artScale = pxPerUnit;
        return _art = Paint(pxPerUnit);
    }

    // ───────────────────────── art ─────────────────────────

    SKImage Paint(float px)
    {
        int W = (int)Math.Round(_w * px), H = (int)Math.Round(_h * px);
        float U(float units) => units * px;
        int N(float units) => Math.Max(2, (int)Math.Round(units * px));
        var cv = new WatercolourCanvas(W, H, _seed, (N(260), 4), (N(45), 3), (N(5), 2));
        var big = cv.N1; var mid = cv.N2; var fine = cv.NF;
        float ppm = Projection.PointsPerMetre * px;          // pixels per metre
        SKPoint P(Vec2 v) { var q = Projection.Map(v); return new(q.X * px, q.Y * px); }
        SKPath Poly(IReadOnlyList<Vec2> ring)
        {
            using var b = new SKPathBuilder();
            b.MoveTo(P(ring[0])); foreach (var q in ring.Skip(1)) b.LineTo(P(q)); b.Close();
            return b.Detach();
        }
        float[] Polys(IEnumerable<IReadOnlyList<Vec2>> rings, float blur, bool evenOdd = false) => cv.Mask((c, p) =>
        {
            using var b = new SKPathBuilder { FillType = evenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding };
            foreach (var r in rings.Where(r => r.Count >= 3)) { b.MoveTo(P(r[0])); foreach (var q in r.Skip(1)) b.LineTo(P(q)); b.Close(); }
            using var path = b.Detach(); c.DrawPath(path, p);
        }, blur);
        float[] Lines(IEnumerable<(IReadOnlyList<Vec2> Pts, float Width)> lines, float blur) => cv.Mask((c, p) =>
        {
            p.Style = SKPaintStyle.Stroke; p.StrokeCap = SKStrokeCap.Round; p.StrokeJoin = SKStrokeJoin.Round;
            foreach (var (pts, w) in lines.Where(l => l.Pts.Count >= 2))
            {
                p.StrokeWidth = Math.Max(1, w);
                using var b = new SKPathBuilder(); b.MoveTo(P(pts[0])); foreach (var q in pts.Skip(1)) b.LineTo(P(q));
                using var path = b.Detach(); c.DrawPath(path, p);
            }
        }, blur);
        float[] Discs(IEnumerable<(Vec2 At, float R)> discs, float blur) => cv.Mask((c, p) => { foreach (var (at, r) in discs) c.DrawCircle(P(at), r, p); }, blur);
        float S(float t) => t * t * (3 - 2 * t);

        // Pen outline of a painted mask: the mask softened, cut at a threshold that wanders a little (the hand), and
        // inked within a pen width inside that cut.
        void InkEdge(float[] mask, float pen, float alpha = 0.9f, float soften = 1.0f)
        {
            var soft = cv.Blur(mask, U(soften));
            var shape = cv.Map(i => soft[i] >= 0.5f + 0.16f * (mid[i] - 0.5f) + 0.10f * (fine[i] - 0.5f) ? 1f : 0f);
            var dIn = cv.Distance(shape, v => v < 0.5f);
            var ink = cv.Map(i => shape[i] > 0 ? S(Math.Clamp(pen + 0.5f - dIn[i], 0, 1)) : 0);
            cv.Cover(ink, Ink, alpha);
        }
        void Wash(float[] m, string hex, float strength, float edge = 0.25f, float grain = 0.25f) => cv.Wash(m, SKColor.Parse(hex), strength, edge, grain);
        void Paper0(float[] m, float amount = 1) => cv.Cover(m, SKColors.White, amount);

        // 1. The land: a wash of rough with a soft, ragged edge, a faint bleed onto the paper beyond it, and pigment
        // pooled where the wash dried.
        var lm = Polys(Land, 0, evenOdd: true);
        var dOut = cv.Distance(lm, v => v >= 0.5f);
        var dIn0 = cv.Distance(lm, v => v < 0.5f);
        var edge = cv.Map(i => (lm[i] >= 0.5f ? dIn0[i] : -dOut[i]) + (big[i] - 0.5f) * U(16) + (mid[i] - 0.5f) * U(7));
        var inside = cv.Map(i => S(Math.Clamp(0.5f + edge[i] / U(3), 0, 1)));
        var bleed = cv.Map(i => edge[i] >= 0 ? 0 : MathF.Pow(Math.Clamp(1 + edge[i] / (U(22) * (0.4f + big[i])), 0, 1), 1.6f));
        dOut = null; dIn0 = null;
        Wash(cv.Map(i => bleed[i] * (0.5f + 0.5f * mid[i])), "#c9d2bd", 0.55f, edge: 0, grain: 0.3f);
        Wash(cv.Map(i => inside[i] * (0.80f + 0.20f * big[i])), "#b8c4a8", 0.75f, edge: 0, grain: 0.35f);
        Wash(cv.Map(i => inside[i] * Math.Clamp((mid[i] - 0.52f) * 3, 0, 1)), "#9fb08f", 0.35f, edge: 0, grain: 0.2f);
        Wash(cv.Map(i => inside[i] * MathF.Exp(-Math.Max(0, edge[i]) / U(4))), "#7c8c6c", 0.40f, edge: 0, grain: 0.3f);

        // 2. Out of bounds: a pink band painted just inside each out-of-bounds line, as on the print, with a faint
        // tint over the rest of the area. Kept to the land and a little past its edge, so a large area off the
        // property doesn't flood the paper.
        if (_layers.OutOfBounds.Count > 0)
        {
            var ob = Polys(_layers.OutOfBounds.Select(r => (IReadOnlyList<Vec2>)r), 0);
            var dOb = cv.Distance(ob, v => v < 0.5f);
            float band = U(11);
            var near = cv.Map(i => S(Math.Clamp(1 + (edge[i] + U(30)) / U(12), 0, 1)));
            var strip = cv.Map(i => ob[i] < 0.5f ? 0 : S(Math.Clamp((band * (0.8f + 0.4f * mid[i]) - dOb[i]) / U(2.5f) + 0.5f, 0, 1)) * near[i]);
            strip = cv.Blur(strip, U(0.8f));
            Wash(cv.Map(i => ob[i] * near[i] * 0.6f), "#ecc6c2", 0.35f, edge: 0, grain: 0.3f);
            Wash(strip, "#df9e9b", 0.7f, edge: 0.35f, grain: 0.3f);
            ob = null; dOb = null;
        }

        // 3. Cart paths and roads: bare paper ribbons; their outline gives the double pen line.
        var paths = Lines(_layers.Paths.Select(r => ((IReadOnlyList<Vec2>)r.Points, Math.Max(U(2.2f), (float)r.Width * ppm)))
            .Concat(_layers.Roads.Select(r => ((IReadOnlyList<Vec2>)r.Points, Math.Max(U(3.5f), (float)r.Width * ppm)))), 0);
        paths = cv.Map(i => paths[i] * inside[i]);
        Paper0(paths, 0.75f);
        InkEdge(paths, U(0.55f), 0.75f, soften: 0.3f);
        paths = null;

        // 4. Fairways and tees: pale yellow-green, darker toward the edges.
        var tees = new List<IReadOnlyList<Vec2>>();
        foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2))
        {
            var u = (h.Route[1] - h.Route[0]).Normalized(); var v = new Vec2(-u.Z, u.X);
            foreach (var t in h.Hole.Tees) tees.Add(new[] { (-5.0, -3.0), (5.0, -3.0), (5.0, 3.0), (-5.0, 3.0) }.Select(d => t + u * d.Item1 + v * d.Item2).ToList());
        }
        var fw = Polys(_layers.Fairways.Select(f => (IReadOnlyList<Vec2>)f).Concat(tees), U(0.4f));
        Paper0(fw, 0.85f);
        Wash(fw, "#cddb98", 0.80f, edge: 0.35f, grain: 0.3f);
        InkEdge(fw, U(0.9f));
        fw = null;

        // 5. Trees: clumps washed grey-green to dark, teal in places, with a scalloped pen outline.
        var trees = _course.PlacedObjects.Where(o => Landscape.IsTree(o) || Landscape.IsBush(o))
            .Select(o => (o.Position, Math.Max(U(2.6f), (3.2f + 2.0f * (float)o.Scale) * ppm))).ToList();
        var tm0 = Discs(trees, 0);
        var tm = cv.Map(i => tm0[i] * inside[i]);          // only the trees on the property
        tm0 = null;
        var clump = cv.Blur(tm, U(3.2f));
        var body = cv.Map(i => S(Math.Clamp((clump[i] - 0.24f + 0.12f * (mid[i] - 0.5f)) * 6, 0, 1)));
        tm = null; clump = null;
        Wash(cv.Map(i => body[i] * (0.65f + 0.35f * big[i])), "#6d8167", 0.85f, edge: 0.45f, grain: 0.35f);
        Wash(cv.Map(i => body[i] * Math.Clamp((big[i] - 0.58f) * 4, 0, 1)), "#4c7570", 0.35f, edge: 0);
        Wash(cv.Map(i => body[i] * Math.Clamp((mid[i] - 0.6f) * 4, 0, 1)), "#3d4d36", 0.35f, edge: 0);
        InkEdge(body, U(0.8f), 0.85f, soften: 0.6f);
        body = null;

        // 6. Water: pale lavender-blue, outlined.
        var water = Polys(_layers.WaterAreas.Concat(_layers.WaterWalls).Concat(_layers.WaterBodies.SelectMany(b => b)).Select(r => (IReadOnlyList<Vec2>)r), U(0.5f));
        var creeks = Lines(_layers.WaterRibbons.Select(r => ((IReadOnlyList<Vec2>)r.Points, Math.Max(U(1.6f), (float)r.Width * ppm))), U(0.4f));
        var wm = cv.Map(i => Math.Max(water[i], creeks[i]));
        water = null; creeks = null;
        Paper0(wm, 0.9f);
        Wash(wm, "#bcc0e2", 0.85f, edge: 0.4f, grain: 0.3f);
        InkEdge(wm, U(0.9f));
        wm = null;

        // 7. Greens: a touch deeper than the fairways, outlined.
        var gm = Polys(_layers.Greens.Select(g => (IReadOnlyList<Vec2>)g), U(0.4f));
        Paper0(gm, 0.9f);
        Wash(gm, "#aac684", 0.85f, edge: 0.4f, grain: 0.25f);
        InkEdge(gm, U(1.0f));
        gm = null;

        // 8. Bunkers: bare paper with a crisp outline.
        var bm = Polys(_layers.MergedBunkers(_o.BunkerMergeMetres).Select(b => (IReadOnlyList<Vec2>)b), U(0.3f));
        Paper0(bm, 1);
        InkEdge(bm, U(0.9f), 0.95f, soften: 0.5f);
        bm = null;

        // 9. Buildings: grey-violet, outlined.
        var houses = _course.PlacedObjects.Where(o => o.AssetPath.Contains("/Clubhouses/", StringComparison.OrdinalIgnoreCase)
                                                  || o.AssetPath.Contains("/Buildings/", StringComparison.OrdinalIgnoreCase))
            .Select(o => (o.Position, Math.Max(U(3), 9f * (float)o.Scale * ppm))).ToList();
        if (houses.Count > 0)
        {
            var hm0 = Discs(houses, U(0.3f)); var hm = cv.Map(i => hm0[i] * inside[i]);
            Paper0(hm, 1);
            Wash(hm, "#9d97b6", 0.8f, edge: 0.3f);
            InkEdge(hm, U(0.9f));
        }

        // 10. Cream paper over everything, and grain.
        var paper = Paper;
        float pr = paper.Red / 255f, pg = paper.Green / 255f, pb = paper.Blue / 255f;
        cv.Multiply(i => 1 - 0.03f * (fine[i] - 0.5f));
        var img = cv.ToImage();
        // Multiply by the paper colour on the way out (the canvas works on white).
        using var surface = SKSurface.Create(new SKImageInfo(W, H));
        surface.Canvas.Clear(paper);
        using (var p = new SKPaint { BlendMode = SKBlendMode.Multiply }) surface.Canvas.DrawImage(img, 0, 0, p);
        img.Dispose();
        _ = pr + pg + pb;
        return surface.Snapshot();
    }

    // ───────────────────────── routes and hole circles ─────────────────────────

    SKPathEffect Wobble(float dev, int salt) =>
        SKPathEffect.CreateCompose(SKPathEffect.CreateCorner(2f), SKPathEffect.CreateDiscrete(14, dev, (uint)(_seed + salt)));

    void DrawRoutes(SKCanvas canvas)
    {
        var proj = Projection;
        using var line = new SKPaint { Color = Ink.WithAlpha(210), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.55f * Pt, StrokeCap = SKStrokeCap.Round };
        int salt = 0;
        foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2))
        {
            using var fx = Wobble(0.5f, ++salt); line.PathEffect = fx;
            using var path = proj.Path(h.Route, false);
            canvas.DrawPath(path, line);
        }
        line.PathEffect = null;

        // Hole circles, halfway along each line by length, slid along it off greens and other circles.
        float rad = 0.0105f * Side;
        using var greens = new SKPath();
        foreach (var g in _layers.Greens.Where(g => g.Count >= 3)) { using var gp = proj.Path(g, true); greens.AddPath(gp); }
        var placed = new List<SKPoint>();
        foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2))
        {
            var r = h.Route.Select(proj.Map).ToList();
            double total = r.Zip(r.Skip(1), (a, b) => SKPoint.Distance(a, b)).Sum();
            SKPoint At(double t)
            {
                double want = t * total;
                for (int i = 0; i + 1 < r.Count; i++)
                {
                    double seg = SKPoint.Distance(r[i], r[i + 1]);
                    if (want <= seg || i + 2 == r.Count) { float f = (float)(seg < 1e-6 ? 0 : Math.Min(1, want / seg)); return r[i] + new SKPoint((r[i + 1].X - r[i].X) * f, (r[i + 1].Y - r[i].Y) * f); }
                    want -= seg;
                }
                return r[^1];
            }
            bool Clear(SKPoint p) => placed.All(q => SKPoint.Distance(p, q) > 2.3f * rad) && !greens.Contains(p.X, p.Y);
            var best = At(0.55);
            foreach (double t in new[] { 0.55, 0.62, 0.48, 0.70, 0.40, 0.76, 0.33 }) if (Clear(At(t))) { best = At(t); break; }
            placed.Add(best);
            using (var fill = new SKPaint { Color = Paper, IsAntialias = true }) canvas.DrawCircle(best, rad, fill);
            using (var ring = new SKPaint { Color = Ink, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.6f * Pt })
            using (var hand = HandCircle(best, rad, 200 + h.Hole.Number))
                canvas.DrawPath(hand, ring);
            string num = h.Hole.Number.ToString();
            using var font = new SKFont(_hand, rad * (num.Length > 1 ? 1.15f : 1.35f)) { Subpixel = true };
            using var ink = new SKPaint { Color = Ink, IsAntialias = true };
            font.MeasureText(num, out var bb);
            canvas.DrawText(num, best.X - bb.MidX, best.Y - bb.MidY, SKTextAlign.Left, font, ink);
        }
    }

    /// <summary>A circle drawn by hand: the radius wanders a little and the stroke overshoots its start.</summary>
    SKPath HandCircle(SKPoint c, float r, int salt)
    {
        var rng = new Random(_seed + salt);
        double a0 = rng.NextDouble() * 2 * Math.PI, w1 = rng.NextDouble() * 6, w2 = rng.NextDouble() * 6;
        var path = new SKPath();
        for (int k = 0; k <= 72; k++)
        {
            double t = a0 + k / 64.0 * 2 * Math.PI;
            float rr = r * (1 + 0.035f * (float)Math.Sin(2 * t + w1) + 0.02f * (float)Math.Sin(3 * t + w2) + (k > 64 ? 0.05f * (k - 64) / 8f : 0));
            var q = new SKPoint(c.X + rr * (float)Math.Cos(t), c.Y + rr * (float)Math.Sin(t));
            if (k == 0) path.MoveTo(q); else path.LineTo(q);
        }
        return path;
    }

    // ───────────────────────── frame ─────────────────────────

    void DrawFrame(SKCanvas canvas)
    {
        using var heavy = new SKPaint { Color = Ink, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 4.5f * Pt };
        using var thin = new SKPaint { Color = Ink, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.0f * Pt };
        canvas.DrawRect(new SKRect(45, 45, _w - 45, _h - 45), heavy);
        canvas.DrawRect(new SKRect(60, 60, _w - 60, _h - 60), thin);
    }

    // ───────────────────────── table ─────────────────────────

    void DrawTable(SKCanvas canvas)
    {
        var holes = _course.Holes.OrderBy(h => h.Number).ToList();
        if (holes.Count == 0) return;
        int sets = holes.Max(h => Math.Max(1, h.Tees.Count));
        int Yds(Hole h) => (int)Math.Round(h.TeeSetLength(sets - 1) / 0.9144);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        float x0 = TableBox.Left + 10, x1 = TableBox.Right - 20;
        float[] cols = [x0 + 40, x0 + 175, x0 + 285, x0 + 390];      // centres: HOLE, YDS, PAR, HCP
        float y = TableBox.Top + 18, row = holes.Count > 9 ? 29 : 34;
        using var rule = new SKPaint { Color = Ink, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.6f * Pt };
        using var hair = new SKPaint { Color = Ink, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.9f * Pt };
        using var head = new SKFont(_lora, 17) { Embolden = true, Subpixel = true };
        using var num = new SKFont(_lora, 21) { Subpixel = true };
        using var bold = new SKFont(_lora, 21) { Embolden = true, Subpixel = true };
        using var ink = new SKPaint { Color = Ink, IsAntialias = true };
        canvas.DrawLine(x0, y, x1, y, rule); y += 7;
        canvas.DrawLine(x0, y, x1, y, hair); y += 34;
        string[] heads = ["HOLE", "YDS", "PAR", "HCP"];
        for (int c = 0; c < 4; c++) canvas.DrawText(heads[c], cols[c], y, SKTextAlign.Center, head, ink);
        y += 12; canvas.DrawLine(x0, y, x1, y, hair); y += row;
        void Row(string a, string b, string c, string d, SKFont lead)
        {
            canvas.DrawText(a, cols[0], y, SKTextAlign.Center, lead, ink);
            canvas.DrawText(b, cols[1], y, SKTextAlign.Center, bold, ink);
            canvas.DrawText(c, cols[2], y, SKTextAlign.Center, bold, ink);
            canvas.DrawText(d, cols[3], y, SKTextAlign.Center, num, ink);
            y += row;
        }
        string Hcp(Hole h) => _o.StrokeIndex is { } si && si.TryGetValue(h.Number, out int v) ? v.ToString(inv) : "–";
        void Total(string label, IEnumerable<Hole> part, bool close = true)
        {
            var list = part.ToList();
            y -= row * 0.45f; canvas.DrawLine(x0, y, x1, y, hair); y += row * 0.95f;
            Row(label, list.Sum(Yds).ToString("N0", inv), list.Sum(h => h.Par).ToString(inv), "", head);
            if (close) { y -= row * 0.35f; canvas.DrawLine(x0, y, x1, y, hair); y += row * 0.9f; }
        }
        bool split = holes.Count == 18;
        foreach (var h in holes.Take(split ? 9 : holes.Count)) Row(h.Number.ToString(inv), Yds(h).ToString("N0", inv), h.Par.ToString(inv), Hcp(h), num);
        if (split)
        {
            Total("OUT", holes.Take(9));
            foreach (var h in holes.Skip(9)) Row(h.Number.ToString(inv), Yds(h).ToString("N0", inv), h.Par.ToString(inv), Hcp(h), num);
            // IN, then the course total straight under it, with one rule closing both (as on the print).
            Total("IN", holes.Skip(9), close: false);
            Row("", holes.Sum(Yds).ToString("N0", inv), holes.Sum(h => h.Par).ToString(inv), "", head);
            y -= row * 0.35f; canvas.DrawLine(x0, y, x1, y, hair);
        }
        else Total("", holes);
    }

    // ───────────────────────── cartouche ─────────────────────────

    /// <summary>
    /// An ornamental title frame drawn for this style (not copied from the print): a scalloped oval band washed in ochre,
    /// C-scrolls and leaves round it, and the title inside: "MAP OF", the course name in Sancreek wood type on a gentle arc, and
    /// the place in spaced capitals.
    /// </summary>
    void DrawCartouche(SKCanvas canvas)
    {
        var c = new SKPoint(CartoucheBox.MidX, CartoucheBox.MidY + 10);
        float rx = 255, ry = 150;
        var rng = new Random(_seed);
        using var inkLine = new SKPaint { Color = Ink, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.1f * Pt, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
        using var fine = new SKPaint { Color = Ink, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.6f * Pt, StrokeCap = SKStrokeCap.Round };
        using var wash = new SKPaint { Color = Ochre.WithAlpha(215), IsAntialias = true };
        using var deep = new SKPaint { Color = OchreDeep.WithAlpha(200), IsAntialias = true };
        using var paperFill = new SKPaint { Color = Paper, IsAntialias = true };

        // Leaves behind the band: almond shapes fanned round the oval, thicker at the sides and bottom.
        for (int i = 0; i < 46; i++)
        {
            double a = rng.NextDouble() * 2 * Math.PI;
            if (Math.Sin(a) < -0.75 && rng.NextDouble() < 0.6) continue;     // fewer on top
            float spread = 1.12f + 0.22f * (float)rng.NextDouble();
            var at = new SKPoint(c.X + rx * spread * (float)Math.Cos(a), c.Y + ry * spread * (float)Math.Sin(a));
            float len = 26 + 22 * (float)rng.NextDouble(), wid = len * 0.38f;
            float ang = (float)(a * 180 / Math.PI) + (float)(rng.NextDouble() * 70 - 35);
            canvas.Save(); canvas.Translate(at); canvas.RotateDegrees(ang);
            using var leaf = new SKPath();
            leaf.MoveTo(-len / 2, 0); leaf.QuadTo(0, -wid, len / 2, 0); leaf.QuadTo(0, wid, -len / 2, 0); leaf.Close();
            canvas.DrawPath(leaf, rng.NextDouble() < 0.3 ? deep : wash); canvas.DrawPath(leaf, fine);
            canvas.DrawLine(-len / 2, 0, len / 2.4f, 0, fine);
            canvas.Restore();
        }

        // The band: a scalloped outer oval, filled ochre, then the paper oval inside it.
        using var outer = new SKPath();
        int lobes = 26;
        for (int i = 0; i <= lobes * 8; i++)
        {
            double t = i * 2 * Math.PI / (lobes * 8);
            float bump = 1.10f + 0.035f * (float)Math.Abs(Math.Sin(t * lobes / 2));
            var q = new SKPoint(c.X + rx * bump * (float)Math.Cos(t), c.Y + ry * bump * (float)Math.Sin(t));
            if (i == 0) outer.MoveTo(q); else outer.LineTo(q);
        }
        outer.Close();
        canvas.DrawPath(outer, wash); canvas.DrawPath(outer, inkLine);
        var inner = new SKRect(c.X - rx, c.Y - ry, c.X + rx, c.Y + ry);
        canvas.DrawOval(inner, paperFill); canvas.DrawOval(inner, inkLine);
        var inner2 = inner; inner2.Inflate(9, 9);
        canvas.DrawOval(inner2, fine);

        // C-scrolls at eight places round the band.
        foreach (double deg in new[] { 0.0, 38, 142, 180, 218, 322, 270, 90 })
        {
            double a = deg * Math.PI / 180;
            var at = new SKPoint(c.X + rx * 1.16f * (float)Math.Cos(a), c.Y + ry * 1.2f * (float)Math.Sin(a));
            bool flip = Math.Cos(a) < 0;
            float size = deg is 90 or 270 ? 30 : 38;
            using var curl = new SKPath();
            for (int k = 0; k <= 60; k++)
            {
                double t = k / 60.0 * 2.6 * Math.PI;
                float rr = size * (float)(1 - t / (2.9 * Math.PI));
                float x = rr * (float)Math.Cos(t) * (flip ? -1 : 1), y = rr * (float)Math.Sin(t);
                var q = new SKPoint(at.X + x, at.Y + y);
                if (k == 0) curl.MoveTo(q); else curl.LineTo(q);
            }
            using var thick = new SKPaint { Color = Ink, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.0f * Pt, StrokeCap = SKStrokeCap.Round };
            using var under = new SKPaint { Color = OchreDeep, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 7f, StrokeCap = SKStrokeCap.Round };
            canvas.DrawPath(curl, under); canvas.DrawPath(curl, thick);
        }

        // The title.
        string name = string.IsNullOrWhiteSpace(_o.Title) ? (_course.Name ?? "").ToUpperInvariant() : _o.Title.Trim().ToUpperInvariant();
        string place = !string.IsNullOrWhiteSpace(_o.Location) ? _o.Location.Trim().ToUpperInvariant()
            : _o.PlaceLines.Count > 0 ? string.Join(", ", _o.PlaceLines).ToUpperInvariant() : "";
        using var ink = new SKPaint { Color = Ink, IsAntialias = true };
        using (var f = new SKFont(_lora, 34) { Embolden = true, Subpixel = true })
            Spaced(canvas, "MAP OF", c.X, c.Y - 62, f, ink, 0.08f);
        using (var f = new SKFont(_title, 70) { Subpixel = true })
        {
            float wid = f.MeasureText(name);
            while (wid > 2 * rx * 0.86f && f.Size > 20) { f.Size *= 0.95f; wid = f.MeasureText(name); }
            // A gentle arc, bulging up, through the oval's middle: each letter turned to the arc's tangent.
            float arcR = 900, top = c.Y + 28;
            var centre = new SKPoint(c.X, top + arcR);
            float s0 = -wid / 2;
            foreach (char ch in name)
            {
                string g = ch.ToString(); float gw = f.MeasureText(g);
                float mid = s0 + gw / 2; double th = mid / arcR;            // angle from the top
                var at = new SKPoint(centre.X + arcR * (float)Math.Sin(th), centre.Y - arcR * (float)Math.Cos(th));
                canvas.Save(); canvas.Translate(at); canvas.RotateDegrees((float)(th * 180 / Math.PI));
                canvas.DrawText(g, -gw / 2, 0, SKTextAlign.Left, f, ink);
                canvas.Restore();
                s0 += gw;
            }
        }
        if (place.Length > 0)
            using (var f = new SKFont(_lora, 21) { Subpixel = true })
            {
                while (f.MeasureText(place) * 1.25f > 2 * rx * 0.78f && f.Size > 10) f.Size *= 0.95f;
                Spaced(canvas, place, c.X, c.Y + 78, f, ink, 0.18f);
            }
    }

    static void Spaced(SKCanvas canvas, string text, float cx, float baseline, SKFont font, SKPaint paint, float track)
    {
        float total = text.Sum(ch => font.MeasureText(ch.ToString())) + track * font.Size * (text.Length - 1);
        float x = cx - total / 2;
        foreach (char ch in text)
        {
            string s = ch.ToString();
            canvas.DrawText(s, x, baseline, SKTextAlign.Left, font, paint);
            x += font.MeasureText(s) + track * font.Size;
        }
    }

    // ───────────────────────── compass ─────────────────────────

    /// <summary>A sixteen-point star in ochre, rose and sage inside a double ring, a fleur-de-lis on its north point, turned to the map's north.</summary>
    void DrawCompass(SKCanvas canvas)
    {
        var c = new SKPoint(CompassBox.MidX, CompassBox.MidY + 25);
        float R = 120;
        var d = Projection.MapDirection(MapProjection.North);
        float north = (float)(Math.Atan2(d.Y, d.X) * 180 / Math.PI) + 90;    // degrees to turn "up" onto north
        using var ink = new SKPaint { Color = Ink, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f * Pt, StrokeJoin = SKStrokeJoin.Round };
        using var fill = new SKPaint { IsAntialias = true };
        canvas.Save(); canvas.Translate(c); canvas.RotateDegrees(north);
        fill.Color = SKColor.Parse("#f3ecd2"); canvas.DrawCircle(0, 0, R, fill);
        canvas.DrawCircle(0, 0, R, ink); canvas.DrawCircle(0, 0, R * 0.92f, ink);
        // Minor points first, then intercardinal, then cardinal on top.
        foreach (int pass in new[] { 2, 1, 0 })
            for (int k = 0; k < 16; k++)
            {
                int kind = k % 4 == 0 ? 0 : k % 2 == 0 ? 1 : 2;
                if (kind != pass) continue;
                float len = kind == 0 ? R * 0.98f : kind == 1 ? R * 0.70f : R * 0.48f, half = kind == 0 ? R * 0.13f : kind == 1 ? R * 0.10f : R * 0.07f;
                float ang = k * 22.5f;
                canvas.Save(); canvas.RotateDegrees(ang);
                using var left = new SKPath(); left.MoveTo(0, 0); left.LineTo(0, -len); left.LineTo(-half, -half); left.Close();
                using var right = new SKPath(); right.MoveTo(0, 0); right.LineTo(0, -len); right.LineTo(half, -half); right.Close();
                SKColor light = kind == 0 ? (k % 8 == 0 ? Ochre : Rose) : kind == 1 ? Sage : SKColor.Parse("#efe6c6");
                fill.Color = light; canvas.DrawPath(left, fill);
                fill.Color = light.WithAlpha(255).Mix(SKColor.Parse("#6b6455"), 0.35f); canvas.DrawPath(right, fill);
                canvas.DrawPath(left, ink); canvas.DrawPath(right, ink);
                canvas.Restore();
            }
        fill.Color = Paper; canvas.DrawCircle(0, 0, R * 0.09f, fill); canvas.DrawCircle(0, 0, R * 0.09f, ink);
        // Fleur-de-lis above north: a centre petal, two curled side petals and a band.
        canvas.Translate(0, -R - 6);
        fill.Color = Ochre;
        using (var petal = new SKPath())
        {
            petal.MoveTo(0, -62); petal.CubicTo(16, -40, 12, -18, 0, 0); petal.CubicTo(-12, -18, -16, -40, 0, -62); petal.Close();
            canvas.DrawPath(petal, fill); canvas.DrawPath(petal, ink);
        }
        foreach (int s in new[] { -1, 1 })
            using (var side = new SKPath())
            {
                side.MoveTo(s * 4, -4); side.CubicTo(s * 10, -30, s * 34, -40, s * 34, -22); side.CubicTo(s * 34, -12, s * 24, -12, s * 22, -18);
                side.CubicTo(s * 24, -26, s * 14, -18, s * 6, -2); side.Close();
                canvas.DrawPath(side, fill); canvas.DrawPath(side, ink);
            }
        fill.Color = OchreDeep; var band = new SKRect(-16, -8, 16, 2); canvas.DrawRect(band, fill); canvas.DrawRect(band, ink);
        canvas.Restore();
    }

    // ───────────────────────── credits ─────────────────────────

    void DrawCredits(SKCanvas canvas)
    {
        float right = CreditBox.Right - 10;
        using var ink = new SKPaint { Color = SoftInk, IsAntialias = true };
        float y = CreditBox.Top + 40;
        if (!string.IsNullOrWhiteSpace(_o.Credit))
            using (var f = new SKFont(_hand, 30) { Subpixel = true })
            { canvas.DrawText(_o.Credit.Trim(), right, y, SKTextAlign.Right, f, ink); y += 30; }
        using (var f = new SKFont(_lora, 12) { Subpixel = true }) { canvas.DrawText(StyleCredit, right, y, SKTextAlign.Right, f, ink); y += 18; }
        ink.Color = SoftInk.WithAlpha(170);
        using (var f = new SKFont(_lora, 10) { Subpixel = true }) canvas.DrawText(Attribution.Text, right, y, SKTextAlign.Right, f, ink);
    }
}

static class ColourMix
{
    public static SKColor Mix(this SKColor a, SKColor b, float t) =>
        new((byte)(a.Red + (b.Red - a.Red) * t), (byte)(a.Green + (b.Green - a.Green) * t), (byte)(a.Blue + (b.Blue - a.Blue) * t), a.Alpha);
}
