using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// The 1974 Print scorecard map style, after James Paterson Izatt's 1974 architect's prints (as restored by Ted's
/// Vintage Art). The planted trees are one dark marker-green forest with a scalloped pen edge, and the holes are pale
/// stippled clearings cut into it. Fairways are near-white with a pen outline and an inner cut line, greens mid green,
/// bunkers yellow star-splats, water flat violet, the shore a yellow dune band, and mounds are nested pen rings. There
/// are no hole numbers on the map: a dashed line of play runs tee to green, and the hole table identifies them.
/// Around the map on bare white paper: the About paragraph, the course seal as a crest, the hole table (number, name,
/// yards), three site lines worked out from the course, a chequered scale bar, a compass, the title in condensed
/// Didone capitals, the course mark, and the "depicted by" credits, inside a thin double rule. 24 × 18 in, either way
/// up, or 27 × 18 for a long course. The art is a raster; type, routes and ornaments are vectors. Seeded from the
/// course name, so a course renders the same twice.
/// </summary>
public sealed class Print1974Renderer : IDisposable
{
    /// <summary>Page shapes (page units, 100 per inch): 24 × 18 either way up, and 27 × 18 wide. The one the course fills most wins.</summary>
    static readonly (float W, float H)[] Shapes = [(2400, 1800), (1800, 2400), (2700, 1800)];
    public const string StyleCredit = "MAP STYLE INSPIRED BY JAMES PATERSON IZATT (1974), VIA TED'S VINTAGE ART";
    const float Pt = 100f / 72f;

    static readonly SKColor Paper = SKColor.Parse("#fbfbf1"), Ink = SKColor.Parse("#161a16"), SoftInk = SKColor.Parse("#3c423c");

    readonly ScorecardMapOptions _o;
    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly SKTypeface _title, _sans, _serifItalic;
    readonly int _seed;
    SKImage? _art; float _artScale;
    readonly float _w, _h;

    public SKSize Page => new(_w, _h);
    public MapProjection Projection { get; }
    /// <summary>The property's land (world X/Z rings, even-odd): the hole corridors, features and trees near play.</summary>
    public IReadOnlyList<List<Vec2>> Land { get; }
    /// <summary>The three site lines, e.g. "SEASIDE COURSE", "WOODLAND UNDULATING", "ALTITUDE : SEA LEVEL".</summary>
    public IReadOnlyList<string> SiteLines { get; }

    // Panels kept clear of the course, each pinned to its side of the page.
    static SKRect LeftBoxFor(float w, float h) => new(80, 80, 600, h - 340);
    static SKRect SiteBoxFor(float w, float h) => new(80, h - 330, 820, h - 80);
    static SKRect CompassBoxFor(float w, float h) => new(w - 400, 80, w - 80, 560);
    static SKRect TitleBoxFor(float w, float h) => new(w - 1080, h - 560, w - 80, h - 80);
    static SKRect MapBoxFor(float w, float h) => new(110, 110, w - 110, h - 110);
    static SKRect[] PanelsFor(float w, float h) => [LeftBoxFor(w, h), SiteBoxFor(w, h), CompassBoxFor(w, h), TitleBoxFor(w, h)];
    /// <summary>The panels (left column, site lines, compass, title) the course is kept off, in page units.</summary>
    public IReadOnlyList<SKRect> Panels => PanelsFor(_w, _h);
    /// <summary>The area the course outline is kept inside, in page units.</summary>
    public SKRect MapArea => MapBoxFor(_w, _h);
    SKRect LeftBox => LeftBoxFor(_w, _h);
    SKRect SiteBox => SiteBoxFor(_w, _h);
    SKRect CompassBox => CompassBoxFor(_w, _h);
    SKRect TitleBox => TitleBoxFor(_w, _h);

    public Print1974Renderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options;
        _seed = Seed(course.Name ?? "course");
        Land = ClubMapRenderer.BuildLand(course, layers);
        var pts = Land.SelectMany(r => r).Concat(layers.Holes.SelectMany(h => h.Route)).ToList();
        if (pts.Count == 0) pts = [new Vec2(0, 0), new Vec2(1, 1)];
        double bestFill = -1;
        foreach (var (w, h) in Shapes)
        {
            var (proj, scale) = ClubMapRenderer.Place(pts, options.AutoRotate, MapBoxFor(w, h), PanelsFor(w, h));
            double fill = scale * scale / (w * h);
            if (fill > bestFill) { bestFill = fill; Projection = proj; _w = w; _h = h; }
        }
        if (_w == 0) { _w = 2400; _h = 1800; }
        Projection ??= MapProjection.Fit(pts, MapBoxFor(_w, _h), MapProjection.NorthUpRotation, 1.05);
        _title = Face("sketches", "OldStandard-Regular.ttf", "Old Standard TT");
        _serifItalic = Face("sketches", "OldStandard-Italic.ttf", "Old Standard TT");
        _sans = Face("archivo", "Archivo-Regular.ttf", "Archivo");
        SiteLines = DescribeSite(course, layers, Land);
    }

    public void Dispose() { _art?.Dispose(); _title.Dispose(); _sans.Dispose(); _serifItalic.Dispose(); }

    static SKTypeface Face(string folder, string file, string family)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", folder, file);
        if (File.Exists(path) && SKTypeface.FromFile(path) is { } t) return t;
        var f = SKTypeface.FromFamilyName(family);
        return f is not null && string.Equals(f.FamilyName, family, StringComparison.OrdinalIgnoreCase) ? f : SKTypeface.FromFamilyName("Georgia");
    }

    static int Seed(string name) { uint h = 2166136261; foreach (char ch in name) { h ^= ch; h *= 16777619; } return (int)(h % 100000) + 31; }

    // ───────────────────────── site lines ─────────────────────────

    /// <summary>
    /// The print's three lines about the site, worked out from the course: by the sea or a lake (or inland); how
    /// wooded it is near play and how much the ground rises along the holes; and the height above the sea.
    /// </summary>
    public static List<string> DescribeSite(CourseModel course, CourseLayers layers, IReadOnlyList<List<Vec2>> land)
    {
        var routes = layers.Holes.Where(h => h.Route.Count >= 1).Select(h => h.Route).ToList();
        if (routes.Count == 0) return [];
        var all = routes.SelectMany(r => r).ToList();
        var min = new Vec2(all.Min(p => p.X) - 150, all.Min(p => p.Z) - 150);
        var max = new Vec2(all.Max(p => p.X) + 150, all.Max(p => p.Z) + 150);
        var field = TerrainReplay.Build(course, min, max, new TerrainModelOptions { CellMetres = 4, LargeBrushHardness = 0.3 });
        double sea = TerrainReplay.DetectSeaLevel(course);

        // Heights every 10 m along the lines of play.
        var heights = new List<double>();
        foreach (var r in routes)
            for (int i = 0; i + 1 < r.Count; i++)
            {
                double len = Vec2.Distance(r[i], r[i + 1]);
                for (double t = 0; t < len; t += 10) heights.Add(field.Sample(r[i] + (r[i + 1] - r[i]) * (t / Math.Max(len, 1e-6))));
            }
        if (heights.Count == 0) heights.Add(field.Sample(all[0]));
        heights.Sort();
        double lo = heights[(int)(heights.Count * 0.05)], hi = heights[(int)(heights.Count * 0.95)];
        double relief = hi - lo, meanAbove = heights.Average() - sea;

        // Sea: ground below the sea plane within 300 m of play.
        int below = 0, probes = 0;
        for (double x = min.X; x <= max.X; x += 25)
            for (double z = min.Z; z <= max.Z; z += 25)
            {
                var at = new Vec2(x, z);
                if (!all.Any(p => Vec2.Distance(p, at) < 300)) continue;
                probes++;
                if (field.Sample(at) <= sea + 0.05) below++;
            }
        bool seaside = probes > 0 && below > probes * 0.02;
        double landArea = land.Sum(r => Math.Abs(Area(r)));
        double waterArea = layers.WaterAreas.Concat(layers.WaterWalls).Concat(layers.WaterBodies.SelectMany(b => b)).Sum(r => Math.Abs(Area(r)));
        string first = seaside ? "SEASIDE COURSE" : landArea > 0 && waterArea > landArea * 0.04 ? "LAKESIDE COURSE" : "INLAND COURSE";

        // Tree cover: the share of the land within 12 m of a planted tree or bush (sampled on a 15 m grid).
        var trees = course.PlacedObjects.Where(o => Landscape.IsTree(o) || Landscape.IsBush(o)).Select(o => o.Position).ToList();
        int inLand = 0, wooded = 0;
        var landMin = land.Count > 0 ? new Vec2(land.Min(r => r.Min(p => p.X)), land.Min(r => r.Min(p => p.Z))) : min;
        var landMax = land.Count > 0 ? new Vec2(land.Max(r => r.Max(p => p.X)), land.Max(r => r.Max(p => p.Z))) : max;
        var grid = new HashSet<(int, int)>(trees.Select(t => ((int)Math.Floor(t.X / 12), (int)Math.Floor(t.Z / 12))));
        for (double x = landMin.X; x <= landMax.X; x += 15)
            for (double z = landMin.Z; z <= landMax.Z; z += 15)
            {
                var at = new Vec2(x, z);
                if (!InsideEvenOdd(land, at)) continue;
                inLand++;
                int cx = (int)Math.Floor(x / 12), cz = (int)Math.Floor(z / 12);
                bool near = false;
                for (int dx = -1; dx <= 1 && !near; dx++) for (int dz = -1; dz <= 1 && !near; dz++) near = grid.Contains((cx + dx, cz + dz));
                if (near) wooded++;
            }
        double cover = inLand == 0 ? 0 : wooded / (double)inLand;
        string kind = cover >= 0.30 ? "WOODLAND" : cover >= 0.12 ? "PARKLAND" : seaside ? "LINKSLAND" : "HEATHLAND";
        string lie = relief < 5 ? "FLAT" : relief < 12 ? "GENTLY ROLLING" : relief < 30 ? "UNDULATING" : "HILLY";
        string third = meanAbove < 12 ? "ALTITUDE : SEA LEVEL" : $"ALTITUDE : {Math.Round(meanAbove / 0.3048 / 10) * 10:N0} FT";
        return [first, $"{kind} {lie}", third];
    }

    static double Area(IReadOnlyList<Vec2> r)
    {
        double a = 0;
        for (int i = 0, j = r.Count - 1; i < r.Count; j = i++) a += (r[j].X + r[i].X) * (r[j].Z - r[i].Z);
        return a / 2;
    }

    static bool InsideEvenOdd(IReadOnlyList<List<Vec2>> rings, Vec2 p)
    {
        bool inside = false;
        foreach (var r in rings)
            for (int i = 0, j = r.Count - 1; i < r.Count; j = i++)
                if ((r[i].Z > p.Z) != (r[j].Z > p.Z) && p.X < (r[j].X - r[i].X) * (p.Z - r[i].Z) / (r[j].Z - r[i].Z) + r[i].X) inside = !inside;
        return inside;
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
        DrawLeftColumn(canvas);
        DrawSiteAndScale(canvas);
        DrawCompass(canvas);
        DrawTitleBlock(canvas);
    }

    public SKImage Art(float pxPerUnit)
    {
        if (_art is not null && _artScale == pxPerUnit) return _art;
        _art?.Dispose(); _artScale = pxPerUnit;
        return _art = Paint(pxPerUnit);
    }

    // ───────────────────────── art ─────────────────────────

    /// <summary>Value noise on a hashed lattice: smooth, cheap, and stretchable into marker streaks.</summary>
    static float Lattice(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177; h ^= h >> 16;
            return (h & 0xffffff) / 16777215f;
        }
    }

    static float ValueNoise(float u, float v, int seed)
    {
        int x0 = (int)MathF.Floor(u), y0 = (int)MathF.Floor(v);
        float fx = u - x0, fy = v - y0;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        float a = Lattice(x0, y0, seed), b = Lattice(x0 + 1, y0, seed), c = Lattice(x0, y0 + 1, seed), d = Lattice(x0 + 1, y0 + 1, seed);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }

    SKImage Paint(float px)
    {
        int W = (int)Math.Round(_w * px), H = (int)Math.Round(_h * px);
        float U(float units) => units * px;
        var cv = new WatercolourCanvas(W, H, _seed, (Math.Max(2, (int)U(220)), 4), (Math.Max(2, (int)U(30)), 3), (Math.Max(2, (int)U(2.2f)), 2));
        var big = cv.N1; var mid = cv.N2; var fine = cv.NF;
        float ppm = Projection.PointsPerMetre * px;          // pixels per metre
        float M(double metres) => (float)metres * ppm;
        SKPoint P(Vec2 v) { var q = Projection.Map(v); return new(q.X * px, q.Y * px); }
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
        float[] Cut(float[] m, float threshold = 0.5f) => cv.Map(i => m[i] >= threshold ? 1f : 0f);
        void Flat(float[] m, string hex, float amount = 1) => cv.Cover(m, SKColor.Parse(hex), amount);

        // A pen line along the inside of a mask's edge: the edge wanders a little with the noise (the hand).
        void Pen(float[] mask, float pen, float alpha = 0.95f, float wander = 0.10f)
        {
            var soft = cv.Blur(mask, U(0.5f));
            var shape = cv.Map(i => soft[i] >= 0.5f + wander * (mid[i] - 0.5f) ? 1f : 0f);
            var dIn = cv.Distance(shape, v => v < 0.5f);
            cv.Cover(cv.Map(i => shape[i] > 0 ? S(Math.Clamp(pen + 0.5f - dIn[i], 0, 1)) : 0), Ink, alpha);
        }
        // A pen line a set distance inside a mask's edge (a fairway's cut line, a green's inner ring).
        void InnerLine(float[] mask, float inset, float pen, float alpha = 0.8f)
        {
            var shape = Cut(cv.Blur(mask, U(0.4f)));
            var dIn = cv.Distance(shape, v => v < 0.5f);
            cv.Cover(cv.Map(i => shape[i] > 0 ? S(Math.Clamp(pen / 2 + 0.5f - Math.Abs(dIn[i] - inset), 0, 1)) : 0), Ink, alpha);
        }

        // ── Ground heights over the page, for the sea, the dune band and the mound rings ──
        int step = Math.Max(2, (int)Math.Round(M(2)));                     // one height every ~2 m
        int gw = W / step + 2, gh = H / step + 2;
        var corners = new[] { new SKPoint(0, 0), new SKPoint(W, 0), new SKPoint(0, H), new SKPoint(W, H) }
            .Select(q => Projection.Unmap(new SKPoint(q.X / px, q.Y / px))).ToList();
        var field = TerrainReplay.Build(_course, new Vec2(corners.Min(c => c.X) - 20, corners.Min(c => c.Z) - 20),
            new Vec2(corners.Max(c => c.X) + 20, corners.Max(c => c.Z) + 20), new TerrainModelOptions { CellMetres = 2, LargeBrushHardness = 0.3 });
        double seaLevel = TerrainReplay.DetectSeaLevel(_course) + 0.05;
        var zg = new float[gw * gh];
        Parallel.For(0, gh, y =>
        {
            for (int x = 0; x < gw; x++)
                zg[y * gw + x] = (float)field.Sample(Projection.Unmap(new SKPoint(x * step / px, y * step / px)));
        });
        // Local relief: the ground minus its 18 m blur, so humps and hollows read as closed rings.
        var zBlur = WatercolourCanvas.Blur(zg, gw, gh, 18 * ppm / step);
        var hpg = new float[gw * gh];
        for (int i = 0; i < hpg.Length; i++) hpg[i] = zg[i] - zBlur[i];
        float Grid(float[] g, int i)
        {
            int x = i % W, y = i / W;
            float gx = x / (float)step, gy = y / (float)step;
            int x0 = Math.Min((int)gx, gw - 2), y0 = Math.Min((int)gy, gh - 2);
            float fx = gx - x0, fy = gy - y0;
            float a = g[y0 * gw + x0], b = g[y0 * gw + x0 + 1], c = g[(y0 + 1) * gw + x0], d = g[(y0 + 1) * gw + x0 + 1];
            return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
        }
        var sea = cv.Map(i => Grid(zg, i) <= seaLevel ? 1f : 0f);
        bool hasSea = sea.Any(v => v > 0);

        // ── Masks ──
        var landMask = Cut(Polys(Land, 0, evenOdd: true));
        var trees = _course.PlacedObjects.Where(o => Landscape.IsTree(o) || Landscape.IsBush(o))
            .Select(o => (o.Position, Math.Max(U(1.8f), (3.0f + 2.2f * (float)o.Scale) * ppm))).ToList();
        var discs = Discs(trees, 0);
        // The planted trees merged generously into one mass, keeping the crowns' scallops on its edge.
        var massed = Cut(cv.Blur(discs, M(5)), 0.22f);
        var crownsAll = Cut(discs, 0.5f);
        // Only the woods on the property: trees reaching past its edge keep their crowns' scallops, the rest are left off.
        var dLand = cv.Distance(landMask, v => v >= 0.5f);
        var woods = cv.Map(i => dLand[i] <= M(4) ? Math.Max(crownsAll[i], massed[i] * (landMask[i] >= 0.5f ? 1 : 0)) : 0);
        crownsAll = null; dLand = null;
        discs = null; massed = null;

        // The holes' clearings: a corridor along every line of play, and every playing surface grown by 9 m.
        var tees = new List<IReadOnlyList<Vec2>>();
        foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2))
        {
            var u = (h.Route[1] - h.Route[0]).Normalized(); var v = new Vec2(-u.Z, u.X);
            foreach (var t in h.Hole.Tees) tees.Add(new[] { (-5.0, -3.0), (5.0, -3.0), (5.0, 3.0), (-5.0, 3.0) }.Select(d => t + u * d.Item1 + v * d.Item2).ToList());
        }
        var playing = Polys(_layers.Fairways.Select(f => (IReadOnlyList<Vec2>)f).Concat(_layers.Greens).Concat(tees)
            .Concat(_layers.MergedBunkers(_o.BunkerMergeMetres)).Concat(_layers.WasteAreas), 0);
        var corridor = Lines(_layers.Holes.Where(h => h.Route.Count >= 2).Select(h => ((IReadOnlyList<Vec2>)h.Route, M(44))), 0);
        var dPlay = cv.Distance(Cut(playing), v => v >= 0.5f);
        var clearing = cv.Map(i => corridor[i] >= 0.5f || dPlay[i] <= M(9) + U(3) * (mid[i] - 0.5f) ? 1f : 0f);
        corridor = null; dPlay = null;
        woods = cv.Map(i => woods[i] * (1 - clearing[i]) * (1 - sea[i]));
        // Land: the property plus its woods, without the sea.
        var land = cv.Map(i => Math.Max(landMask[i], woods[i]) * (1 - sea[i]));
        landMask = null;
        var open = cv.Map(i => land[i] * (1 - woods[i]));              // the clearings and open ground

        // 1. Open ground: pale mint, stippled with teal dots, densest toward the trees.
        var dWoods = cv.Distance(woods, v => v >= 0.5f);
        Flat(open, "#cfe6d3");
        cv.Cover(cv.Map(i =>
        {
            if (open[i] <= 0) return 0f;
            float near = Math.Clamp(1 - dWoods[i] / M(14), 0, 1);
            return fine[i] > 0.70f - 0.12f * near + 0.05f * (big[i] - 0.5f) ? 1f : 0f;
        }), SKColor.Parse("#6f9e80"), 0.85f);

        // 2. The dune band: yellow along the shore, about 18 m deep.
        if (hasSea)
        {
            var dSea = cv.Distance(sea, v => v >= 0.5f);
            var band = cv.Map(i => land[i] > 0 && dSea[i] <= M(18) + U(6) * (mid[i] - 0.5f) ? 1f : 0f);
            Flat(band, "#f1d43c");
            Pen(band, U(0.8f), 0.9f);
        }

        // 3. The woods: flat mid green with long marker streaks at a slant, darker toward the edge, a few paper flecks,
        // and a heavy scalloped pen outline.
        var dIn = cv.Distance(woods, v => v < 0.5f);
        float cs = MathF.Cos(0.55f), sn = MathF.Sin(0.55f);
        float streakLen = U(26), streakWid = U(2.2f);
        cv.Cover(woods, i =>
        {
            int x = i % W, y = i / W;
            float u = (x * cs + y * sn) / streakLen, v = (-x * sn + y * cs) / streakWid;
            float st = ValueNoise(u, v, _seed) * 0.6f + ValueNoise(u * 2.3f, v * 1.7f, _seed + 7) * 0.4f;
            float edge = Math.Clamp(1 - dIn[i] / M(6), 0, 1);
            float dark = Math.Clamp(0.15f + 0.55f * (st - 0.45f) * 2 + 0.35f * (big[i] - 0.5f) * 2 + 0.55f * edge, 0, 1);
            // Mid green #4b8559 to deep #1d3923.
            return (Lerp(0x4b, 0x1d, dark) / 255f, Lerp(0x85, 0x39, dark) / 255f, Lerp(0x59, 0x23, dark) / 255f);
        });
        var flecks = cv.Map(i => woods[i] > 0 && dIn[i] > M(4) && Lattice(i % W / 3, i / W / 3, _seed + 3) > 0.9965f ? 1f : 0f);
        cv.Cover(cv.Blur(flecks, U(0.25f)), SKColor.Parse("#e8f2e6"), 0.9f);
        flecks = null; dIn = null;
        Pen(woods, U(1.15f), 0.95f, 0.14f);
        // Lone trees in the clearings: small black crowns with a green core.
        var lone = trees.Where(t => { var q = P(t.Position); int x = (int)q.X, y = (int)q.Y; return x >= 0 && y >= 0 && x < W && y < H && open[y * W + x] > 0; }).ToList();
        if (lone.Count > 0)
        {
            var crowns = Cut(Discs(lone.Select(t => (t.Position, t.Item2 * 0.55f)), 0));
            Flat(crowns, "#26452c");
            Pen(crowns, U(0.7f), 0.95f);
        }

        // 4. The outer edge of the land, in pen.
        Pen(land, U(1.0f), 0.9f, 0.14f);

        // 5. Mounds: nested pen rings round the humps and hollows in the open ground.
        float ringStep = 0.45f;
        var mound = cv.Map(i =>
        {
            if (open[i] <= 0 || dWoods[i] < M(2)) return 0f;
            int x = i % W, y = i / W;
            if (x == 0 || y == 0 || x == W - 1 || y == H - 1) return 0f;
            float hp = Grid(hpg, i);
            if (Math.Abs(hp) < ringStep * 0.7f) return 0f;
            float gx = (Grid(hpg, i + 1) - Grid(hpg, i - 1)) / 2, gy = (Grid(hpg, i + W) - Grid(hpg, i - W)) / 2;
            float g = MathF.Sqrt(gx * gx + gy * gy);
            if (g < 1e-5f) return 0f;
            if (ringStep / g < U(3.5f)) return 0f;                                       // rings packed tight on a steep bank: leave them out
            float k = hp / ringStep, d = MathF.Abs(k - MathF.Round(k)) * ringStep / g;    // pixels to the nearest ring
            return S(Math.Clamp(U(0.45f) - d + 0.5f, 0, 1));
        });
        cv.Cover(mound, Ink, 0.7f);
        mound = null; dWoods = null;

        // 6. Paths and roads: tan double lines.
        var paths = Lines(_layers.Paths.Select(r => ((IReadOnlyList<Vec2>)r.Points, Math.Max(U(2.6f), (float)r.Width * ppm)))
            .Concat(_layers.Roads.Select(r => ((IReadOnlyList<Vec2>)r.Points, Math.Max(U(4f), (float)r.Width * ppm)))), 0);
        var pathCut = Cut(paths, 0.5f);
        paths = cv.Map(i => pathCut[i] * land[i]);
        pathCut = null;
        Flat(paths, "#d9bb7c");
        Pen(paths, U(0.55f), 0.85f, 0.04f);
        paths = null;

        // 7. Fairways and tees: near-white with a faint blue-green, a pen outline and an inner cut line.
        var fw = Cut(Polys(_layers.Fairways.Select(f => (IReadOnlyList<Vec2>)f), U(0.3f)));
        Flat(fw, "#eef6f1");
        InnerLine(fw, M(2.2), U(0.4f), 0.55f);
        Pen(fw, U(0.85f));
        fw = null;
        var tm = Cut(Polys(tees, U(0.3f)));
        Flat(tm, "#68b064");
        Pen(tm, U(0.7f));
        tm = null;

        // 8. Water: flat violet.
        var water = Polys(_layers.WaterAreas.Concat(_layers.WaterWalls).Concat(_layers.WaterBodies.SelectMany(b => b)).Select(r => (IReadOnlyList<Vec2>)r), 0);
        var creeks = Lines(_layers.WaterRibbons.Select(r => ((IReadOnlyList<Vec2>)r.Points, Math.Max(U(1.8f), (float)r.Width * ppm))), 0);
        var wm = cv.Map(i => Math.Max(water[i], creeks[i]) >= 0.5f ? 1f - sea[i] : 0f);
        water = null; creeks = null;
        Flat(wm, "#a934e0");
        Pen(wm, U(0.5f), 0.7f, 0.04f);
        wm = null;

        // 9. Greens: mid green, a pen outline and a darker inner ring.
        var gm = Cut(Polys(_layers.Greens.Select(g => (IReadOnlyList<Vec2>)g), U(0.3f)));
        Flat(gm, "#5fae5c");
        InnerLine(gm, M(1.4), U(0.5f), 0.45f);
        Pen(gm, U(1.0f));
        gm = null;

        // 10. Bunkers: butter yellow star-splats: the traced shape with spiky lobes pushed out along its edge.
        var bm = Cut(Polys(_layers.MergedBunkers(_o.BunkerMergeMetres).Select(b => (IReadOnlyList<Vec2>)b), U(0.2f)));
        var dB = cv.Distance(bm, v => v >= 0.5f);
        var star = cv.Map(i =>
        {
            if (bm[i] > 0) return 1f;
            if (dB[i] > M(2.6)) return 0f;
            float spike = Math.Clamp((fine[i] - 0.48f) * 3.2f, 0, 1);
            return dB[i] <= M(2.6) * spike ? 1f : 0f;
        });
        dB = null; bm = null;
        star = Cut(cv.Blur(star, U(0.35f)));
        Flat(star, "#f4cf24");
        Pen(star, U(0.8f));
        star = null;

        // 11. Buildings: burnt orange, outlined.
        var houses = _course.PlacedObjects.Where(o => o.AssetPath.Contains("/Clubhouses/", StringComparison.OrdinalIgnoreCase)
                                                  || o.AssetPath.Contains("/Buildings/", StringComparison.OrdinalIgnoreCase))
            .Select(o => (o.Position, Math.Max(U(3), 9f * (float)o.Scale * ppm))).ToList();
        if (houses.Count > 0)
        {
            var hm0 = Cut(Discs(houses, 0));
            var hm = cv.Map(i => hm0[i] * land[i]);                    // only the buildings on the property
            Flat(hm, "#d8762c");
            Pen(hm, U(0.8f));
        }

        // 12. Paper, with a faint grain.
        cv.Multiply(i => 1 - 0.02f * (fine[i] - 0.5f));
        var img = cv.ToImage();
        using var surface = SKSurface.Create(new SKImageInfo(W, H));
        surface.Canvas.Clear(Paper);
        using (var p = new SKPaint { BlendMode = SKBlendMode.Multiply }) surface.Canvas.DrawImage(img, 0, 0, p);
        img.Dispose();
        return surface.Snapshot();
    }

    static float Lerp(int a, int b, float t) => a + (b - a) * t;

    // ───────────────────────── routes ─────────────────────────

    /// <summary>The line of play, tee to green, as a fine dashed pen line.</summary>
    void DrawRoutes(SKCanvas canvas)
    {
        using var dash = SKPathEffect.CreateDash([7f, 5f], 0);
        using var line = new SKPaint { Color = Ink.WithAlpha(200), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.5f * Pt, PathEffect = dash };
        foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2))
        {
            using var path = Projection.Path(h.Route, false);
            canvas.DrawPath(path, line);
        }
    }

    // ───────────────────────── frame ─────────────────────────

    void DrawFrame(SKCanvas canvas)
    {
        using var rule = new SKPaint { Color = Ink, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.2f * Pt };
        using var thin = new SKPaint { Color = Ink, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.5f * Pt };
        canvas.DrawRect(new SKRect(50, 50, _w - 50, _h - 50), rule);
        canvas.DrawRect(new SKRect(58, 58, _w - 58, _h - 58), thin);
    }

    // ───────────────────────── left column: about, crest, table ─────────────────────────

    SKFont Narrow(float size) => new(_sans, size) { ScaleX = 0.80f, Subpixel = true };

    static List<string> Wrap(string text, SKFont font, float width)
    {
        var lines = new List<string>(); string cur = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string next = cur.Length == 0 ? word : cur + " " + word;
            if (font.MeasureText(next) > width && cur.Length > 0) { lines.Add(cur); cur = word; } else cur = next;
        }
        if (cur.Length > 0) lines.Add(cur);
        return lines;
    }

    void DrawLeftColumn(SKCanvas canvas)
    {
        using var ink = new SKPaint { Color = Ink, IsAntialias = true };
        float x = LeftBox.Left + 40, width = LeftBox.Width - 70, y = LeftBox.Top + 50;

        // The About paragraph, in narrow capitals.
        if (!string.IsNullOrWhiteSpace(_o.About))
        {
            using var f = Narrow(17);
            foreach (var para in _o.About.Trim().ToUpperInvariant().Split('\n'))
                foreach (var l in Wrap(para.Trim(), f, width)) { canvas.DrawText(l, x, y, SKTextAlign.Left, f, ink); y += 27; }
            y += 30;
        }

        // The course seal as the crest.
        if (_o.Logos?.Get(LogoKind.Seal, LogoTone.Colour)?.Image is { } seal)
        {
            float size = 190;
            var box = SKRect.Create(x + 40, y, size, size);
            DrawLogo(canvas, seal, box);
            y += size + 50;
        }
        else y += 20;

        DrawTable(canvas, x, y, width);
    }

    /// <summary>A logo multiplied onto the paper, so a white ground behind it doesn't print as a box.</summary>
    static void DrawLogo(SKCanvas canvas, SKImage image, SKRect box)
    {
        float s = Math.Min(box.Width / image.Width, box.Height / image.Height);
        float w = image.Width * s, h = image.Height * s;
        var at = new SKRect(box.Left, box.MidY - h / 2, box.Left + w, box.MidY + h / 2);
        using var p = new SKPaint { BlendMode = SKBlendMode.Multiply };
        canvas.DrawImage(image, at, new SKSamplingOptions(SKCubicResampler.Mitchell), p);
    }

    /// <summary>"CHAMPIONSHIP COURSE", then one line per hole (number, name, yards), out and in after each nine, and the course total.</summary>
    void DrawTable(SKCanvas canvas, float x, float y, float width)
    {
        var holes = _course.Holes.OrderBy(h => h.Number).ToList();
        if (holes.Count == 0) return;
        int sets = holes.Max(h => Math.Max(1, h.Tees.Count));
        int Yds(Hole h) => (int)Math.Round(h.TeeSetLength(sets - 1) / 0.9144);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        float bottom = LeftBox.Bottom - 10;
        int lines = holes.Count + (holes.Count == 18 ? 4 : 2) + 2;
        float row = Math.Min(31, (bottom - y) / lines);
        float size = Math.Clamp(row * 0.66f, 11, 20);
        using var ink = new SKPaint { Color = Ink, IsAntialias = true };
        using var head = Narrow(size * 1.1f);
        using var f = Narrow(size);
        float numX = x + 14, nameX = x + 48, ydsX = x + width - 10;
        canvas.DrawText("CHAMPIONSHIP COURSE", x + width / 2, y, SKTextAlign.Center, head, ink);
        y += row * 1.5f;
        void Hole(Hole h)
        {
            canvas.DrawText(h.Number.ToString(inv), numX, y, SKTextAlign.Center, f, ink);
            string name = _o.Holes?.NameOf(h.Number) ?? "";
            while (name.Length > 0 && f.MeasureText(name) > ydsX - nameX - 60) name = name[..^1];
            canvas.DrawText(name, nameX, y, SKTextAlign.Left, f, ink);
            canvas.DrawText(Yds(h).ToString(inv), ydsX, y, SKTextAlign.Right, f, ink);
            y += row;
        }
        void Sum(string label, IEnumerable<Hole> part)
        {
            canvas.DrawText($"{label}  {part.Sum(Yds).ToString(inv)}", ydsX, y, SKTextAlign.Right, f, ink);
            y += row * 1.6f;
        }
        if (holes.Count == 18)
        {
            foreach (var h in holes.Take(9)) Hole(h);
            Sum("out", holes.Take(9));
            foreach (var h in holes.Skip(9)) Hole(h);
            Sum("in", holes.Skip(9));
            y -= row * 0.5f;
        }
        else foreach (var h in holes) Hole(h);
        canvas.DrawText($"Championship Course  –  {holes.Sum(Yds).ToString("N0", inv)} yds.", ydsX, y, SKTextAlign.Right, f, ink);
    }

    // ───────────────────────── site lines and scale ─────────────────────────

    void DrawSiteAndScale(SKCanvas canvas)
    {
        using var ink = new SKPaint { Color = Ink, IsAntialias = true };
        using var f = Narrow(19);
        float x = SiteBox.Left + 40, y = SiteBox.Top + 50;
        foreach (var l in SiteLines) { canvas.DrawText(l, x, y, SKTextAlign.Left, f, ink); y += 30; }

        // A chequered scale bar in yards: the longest round length that fits, in ten-yard cells.
        double unitsPerYard = Projection.PointsPerMetre * 0.9144;
        float room = SiteBox.Width - 130;
        int yards = new[] { 1000, 800, 600, 500, 400, 300, 200, 100 }.FirstOrDefault(n => n * unitsPerYard <= room, 100);
        float len = (float)(yards * unitsPerYard), bx = x + 50, by = SiteBox.Bottom - 50, hgt = 12;
        int cells = yards / 10;
        float cw = len / cells;
        using var black = new SKPaint { Color = Ink, IsAntialias = true };
        using var outline = new SKPaint { Color = Ink, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.7f * Pt };
        for (int k = 0; k < cells; k++)
        {
            canvas.DrawRect(SKRect.Create(bx + k * cw, k % 2 == 0 ? by - hgt : by - hgt / 2, cw, hgt / 2), black);
        }
        canvas.DrawRect(SKRect.Create(bx, by - hgt, len, hgt), outline);
        using var small = Narrow(13);
        int labelEvery = yards <= 300 ? 50 : 100;
        for (int n = 0; n <= yards; n += labelEvery)
            canvas.DrawText(n.ToString(System.Globalization.CultureInfo.InvariantCulture), bx + (float)(n * unitsPerYard), by - hgt - 8, SKTextAlign.Center, small, ink);
        canvas.DrawText("Scale", bx - 10, by, SKTextAlign.Right, small, ink);
        canvas.DrawText("Yds", bx + len + 10, by, SKTextAlign.Left, small, ink);
    }

    // ───────────────────────── compass ─────────────────────────

    /// <summary>
    /// A ring round a sixteen-point star of alternating black and white points, turned to the map's north, with the
    /// letters for the other three quarters kept upright and a long tail toward north ending in a small fleur.
    /// </summary>
    void DrawCompass(SKCanvas canvas)
    {
        // Centred in its panel, sized so the tail stays inside it whichever way north points.
        var c = new SKPoint(CompassBox.MidX, CompassBox.MidY);
        float R = 62;
        var d = Projection.MapDirection(MapProjection.North);
        float north = (float)(Math.Atan2(d.Y, d.X) * 180 / Math.PI) + 90;
        using var ink = new SKPaint { Color = Ink, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f * Pt, StrokeJoin = SKStrokeJoin.Round };
        using var heavy = new SKPaint { Color = Ink, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.2f * Pt };
        using var fill = new SKPaint { IsAntialias = true };
        canvas.Save(); canvas.Translate(c); canvas.RotateDegrees(north);
        fill.Color = Paper; canvas.DrawCircle(0, 0, R, fill);
        canvas.DrawCircle(0, 0, R, heavy); canvas.DrawCircle(0, 0, R * 0.88f, ink);
        for (int k = 0; k < 16; k++)
        {
            float len = k % 4 == 0 ? R * 0.86f : k % 2 == 0 ? R * 0.70f : R * 0.55f, half = R * 0.16f;
            canvas.Save(); canvas.RotateDegrees(k * 22.5f);
            using var tri = new SKPath(); tri.MoveTo(-half, -half * 0.4f); tri.LineTo(0, -len); tri.LineTo(half, -half * 0.4f); tri.Close();
            fill.Color = k % 2 == 0 ? Ink : Paper;
            canvas.DrawPath(tri, fill); canvas.DrawPath(tri, ink);
            canvas.Restore();
        }
        fill.Color = Paper; canvas.DrawCircle(0, 0, R * 0.12f, fill); canvas.DrawCircle(0, 0, R * 0.12f, ink);
        // The tail toward north: a line with a loop and a small three-petal fleur.
        canvas.DrawLine(0, -R, 0, -R - 66, ink);
        canvas.DrawOval(new SKRect(-7, -R - 34, 7, -R - 14), ink);
        using (var petal = new SKPath())
        {
            petal.MoveTo(0, -R - 66); petal.CubicTo(8, -R - 78, 5, -R - 88, 0, -R - 96); petal.CubicTo(-5, -R - 88, -8, -R - 78, 0, -R - 66);
            foreach (int s in new[] { -1, 1 }) { petal.MoveTo(0, -R - 66); petal.CubicTo(s * 14, -R - 72, s * 17, -R - 82, s * 11, -R - 86); }
            canvas.DrawPath(petal, ink);
        }
        canvas.Restore();
        // Letters for south, east and west, upright, just outside the ring.
        using var f = new SKFont(_title, 30) { Subpixel = true };
        using var letters = new SKPaint { Color = Ink, IsAntialias = true };
        foreach (var (label, turn) in new[] { ("S", 180f), ("E", 90f), ("W", 270f) })
        {
            double a = (north + turn - 90) * Math.PI / 180;
            var at = new SKPoint(c.X + (R + 30) * (float)Math.Cos(a), c.Y + (R + 30) * (float)Math.Sin(a));
            f.MeasureText(label, out var bb);
            canvas.DrawText(label, at.X - bb.MidX, at.Y - bb.MidY, SKTextAlign.Left, f, letters);
        }
    }

    // ───────────────────────── title and credits ─────────────────────────

    void DrawTitleBlock(SKCanvas canvas)
    {
        using var ink = new SKPaint { Color = Ink, IsAntialias = true };
        string name = string.IsNullOrWhiteSpace(_o.Title) ? (_course.Name ?? "").Trim().ToUpperInvariant() : _o.Title.Trim().ToUpperInvariant();
        var lines = new List<string> { name };
        if (!string.IsNullOrWhiteSpace(_o.Location)) lines.AddRange(_o.Location.Split(',').Select(s => s.Trim().ToUpperInvariant()).Where(s => s.Length > 0));
        else lines.AddRange(_o.PlaceLines.Take(2).Select(s => s.ToUpperInvariant()));
        float left = TitleBox.Left + 20, maxW = TitleBox.Width - 40;
        using var title = new SKFont(_title, 86) { ScaleX = 0.78f, Subpixel = true, Embolden = true };
        while (lines.Max(l => title.MeasureText(l)) > maxW && title.Size > 30) title.Size *= 0.96f;
        float y = TitleBox.Top + 40 + title.Size * 0.75f;
        foreach (var l in lines) { canvas.DrawText(l, left, y, SKTextAlign.Left, title, ink); y += title.Size * 1.08f; }

        // The credits, bottom right; the course mark to their left.
        float right = TitleBox.Right - 20, by = TitleBox.Bottom - 30;
        using var small = Narrow(12);
        using var mid = Narrow(19);
        using var hand = new SKFont(_serifItalic, 19) { Subpixel = true };
        var credit = new List<(string Text, SKFont Font)>();
        if (!string.IsNullOrWhiteSpace(_o.Credit))
        {
            credit.Add(("depicted by", hand));
            credit.Add((_o.Credit.Trim().ToUpperInvariant(), mid));
            credit.Add(("GOLF COURSE ARCHITECT", mid));
        }
        credit.Add(($"COPYRIGHT {_o.Year ?? DateTime.Now.Year}", small));
        credit.Add((StyleCredit, small));
        credit.Add((Attribution.Text, small));
        float lineH(SKFont f) => f.Size * 1.45f;
        float top = by - credit.Sum(c => lineH(c.Font)) + lineH(credit[0].Font);
        float yy = top;
        foreach (var (text, font) in credit) { canvas.DrawText(text, right, yy, SKTextAlign.Right, font, ink); yy += lineH(font); }

        if (_o.Logos?.Get(LogoKind.Mark, LogoTone.Colour)?.Image is { } mark)
        {
            float size = 150;
            float creditW = credit.Max(c => c.Font.MeasureText(c.Text));
            var box = SKRect.Create(right - creditW - size - 40, by - size - 10, size, size);
            if (box.Left > left && box.Top > y - title.Size * 0.6f) DrawLogo(canvas, mark, box);
        }
    }
}
