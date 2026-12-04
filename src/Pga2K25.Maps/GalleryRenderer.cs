using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// The Gallery Print scorecard map style: a wall print where each hole is a smooth dark-olive island on bare paper,
/// with lighter fairways, greens and tee ovals inside it, butter-yellow bunkers, pale grey water, a hairline route from
/// tee dot to pin dot and a black ringed badge with the hole number. Under the map: the course name in widely spaced
/// capitals, one line of place, par and length, the designer credit and "IN THE STYLE OF GREEN SIDE GALLERY". No terrain,
/// trees, paths, legend, frame, compass or scorecard. 16 × 20 in, or 20 × 16 when the course is much wider than tall.
/// Everything is drawn from the course file; the paper grain is seeded, so a course renders the same twice.
/// </summary>
public sealed class GalleryRenderer : IDisposable
{
    public const float LongSide = 2000, ShortSide = 1600;   // 20 × 16 in at 100 units/in
    public const string StyleCredit = "IN THE STYLE OF GREEN SIDE GALLERY";
    const float Pt = 100f / 72f;                            // page units per point

    // Palette (starting values from the reference prints, tuned by eye).
    static readonly SKColor Paper = SKColor.Parse("#eef0ef"), Rough = SKColor.Parse("#5a6638"), RoughRim = SKColor.Parse("#3e4824"),
        Fairway = SKColor.Parse("#768245"), Green = SKColor.Parse("#979d6c"), Keyline = SKColor.Parse("#dbe4b7").WithAlpha(190),
        Sand = SKColor.Parse("#e1da91"), Scrub = SKColor.Parse("#6f7a45"), Water = SKColor.Parse("#b6bfc0"), WaterEdge = SKColor.Parse("#9ca7a9"),
        CreekCore = SKColor.Parse("#d6dbdc"), RouteInk = SKColor.Parse("#1e2118"), BadgeRing = SKColor.Parse("#f4f4f1"),
        TitleInk = SKColor.Parse("#55524c"), SubInk = SKColor.Parse("#6b665e"), FaintInk = SKColor.Parse("#8c877e");

    /// <summary>Island halo round each hole's features, the closing that joins them (gaps up to about 35 m fuse), and how near to play a feature must be.</summary>
    public const double HaloMetres = 10, CloseMetres = 30, SmoothMetres = 10, RouteStripMetres = 16, FeatureReach = 45;
    const double BigSandSquareMetres = 1500 * 0.836127;

    readonly ScorecardMapOptions _o;
    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly SKTypeface _face;

    public SKSize Page { get; }
    public bool Landscape { get; }
    public double Rotation { get; }
    public SKRect MapBox { get; }

    /// <summary>The hole islands, unioned across holes (world X/Z rings; holes in the land are separate rings, filled even-odd).</summary>
    public IReadOnlyList<List<Vec2>> Islands { get; }

    public GalleryRenderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options;
        _face = LoraFace();
        Islands = BuildIslands(layers);
        var pts = Islands.SelectMany(p => p).Concat(layers.Holes.SelectMany(h => h.Route)).ToList();
        if (pts.Count == 0) pts = [new Vec2(0, 0), new Vec2(1, 1)];
        // Portrait unless the course, turned for the best fit, is much wider than tall.
        var portrait = BoxFor(false);
        double rot = options.AutoRotate ? MapProjection.BestRotation(pts, portrait) : MapProjection.NorthUpRotation;
        var p = MapProjection.Fit(pts, portrait, rot, 1.0);
        var sx = pts.Select(p.Map).ToList();
        float w = sx.Max(q => q.X) - sx.Min(q => q.X), h = sx.Max(q => q.Y) - sx.Min(q => q.Y);
        Landscape = w > 1.15f * h;
        if (Landscape && options.AutoRotate) rot = MapProjection.BestRotation(pts, BoxFor(true));
        Page = Landscape ? new SKSize(LongSide, ShortSide) : new SKSize(ShortSide, LongSide);
        MapBox = BoxFor(Landscape);
        Rotation = rot;
    }

    static SKRect BoxFor(bool landscape)
    {
        var page = landscape ? new SKSize(LongSide, ShortSide) : new SKSize(ShortSide, LongSide);
        return new SKRect(0.07f * page.Width, 0.06f * page.Height, 0.93f * page.Width, (landscape ? 0.72f : 0.76f) * page.Height);
    }

    public void Dispose() => _face.Dispose();

    // ───────────────────────── islands ─────────────────────────

    /// <summary>
    /// Each hole's island: its fairways, greens, bunkers, waste and a 9 × 5 m pad at every tee within reach of its line of
    /// play, buffered by <see cref="HaloMetres"/> and closed by <see cref="CloseMetres"/>, then cut back off water (3 m
    /// clear), so a carry over water stays two islands. Holes are then united, joining only where their islands touch.
    /// </summary>
    /// <summary>How many times the last <see cref="BuildIslands"/> couldn't cut the water out (tests expect none).</summary>
    [ThreadStatic] public static int FailedUnions;

    public static List<List<Vec2>> BuildIslands(CourseLayers layers)
    {
        FailedUnions = 0;
        var bunkers = layers.MergedBunkers(10);
        var candidates = layers.Fairways.Concat(layers.Greens).Concat(bunkers).Concat(layers.WasteAreas).Where(p => p.Count >= 3).ToList();
        var boxes = candidates.Select(Box).ToList();
        var perHole = new List<List<Vec2>>[layers.Holes.Count];
        // Each hole on its own (in parallel): its pieces buffered, closed and blurred into one smooth island.
        Parallel.For(0, layers.Holes.Count, i =>
        {
            var hole = layers.Holes[i];
            var rb = Box(hole.Route); double reach = FeatureReach;
            var pieces = new List<IReadOnlyList<Vec2>>();
            for (int k = 0; k < candidates.Count; k++)
            {
                var b = boxes[k];
                if (b.MaxX < rb.MinX - reach || b.MinX > rb.MaxX + reach || b.MaxZ < rb.MinZ - reach || b.MinZ > rb.MaxZ + reach) continue;
                if (candidates[k].Min(v => DistanceToRoute(hole.Route, v)) <= reach) pieces.Add(candidates[k]);
            }
            foreach (var t in hole.Hole.Tees) pieces.Add(Pad(t, hole.Direction, 9, 5));
            if (hole.Route.Count > 0) pieces.Add(Pad(hole.Route[^1], hole.Direction, 12, 12));   // the green anchor, even with no green drawn
            // Buffer: each piece filled, and its outline stroked twice the halo wide.
            var halo = pieces.Select(p => new Ribbon(p.Append(p[0]).ToList(), 2 * HaloMetres)).ToList();
            // A strip along the first 90 m of the line of play joins the tee to its fairway, as on the prints. Not on a
            // par 3 (the tee shot is the carry) nor further out, so a hole with no fairway built stays tee and green.
            if (hole.Hole.Par > 3 && hole.Route.Count >= 2) halo.Add(new Ribbon(Head(hole.Route, StripMetresFromTee), RouteStripMetres));
            perHole[i] = ShapeMerger.Merge(pieces, halo, [], closeRadius: CloseMetres, smooth: SmoothMetres, cell: 2.0);
        });
        // The holes together on one grid (no closing, so they join only where they touch), then water cut out once,
        // with 3 m clear, so a carry over a pond stays two islands.
        var all = perHole.Where(h => h is not null).SelectMany(h => h).Where(r => r.Count >= 3).Select(r => (IReadOnlyList<Vec2>)r).ToList();
        if (all.Count == 0) return [];
        var union = ShapeMerger.Merge(all, [], [], closeRadius: 0.1, smooth: 0.8, cell: 1.5);
        var water = WaterShapes(layers, 3);
        if (water.Count > 0)
        {
            using var land = ToPath(union);
            using var cut = ToPath(water);
            using var kept = land.Op(cut, SKPathOp.Difference);
            if (kept is { IsEmpty: false }) return FromPath(kept, minHoleSquareMetres: 400);
            FailedUnions++;
        }
        return union.Where(r => Area(r) >= 400).ToList();
    }

    static (double MinX, double MaxX, double MinZ, double MaxZ) Box(IReadOnlyList<Vec2> p) => (p.Min(v => v.X), p.Max(v => v.X), p.Min(v => v.Z), p.Max(v => v.Z));

    const double StripMetresFromTee = 90;

    /// <summary>The first <paramref name="metres"/> of a polyline.</summary>
    static List<Vec2> Head(IReadOnlyList<Vec2> line, double metres)
    {
        var head = new List<Vec2> { line[0] };
        for (int i = 0; i + 1 < line.Count && metres > 0; i++)
        {
            double seg = Vec2.Distance(line[i], line[i + 1]);
            if (seg >= metres) { head.Add(line[i] + (line[i + 1] - line[i]) * (metres / seg)); break; }
            head.Add(line[i + 1]); metres -= seg;
        }
        return head;
    }

    static double DistanceToRoute(IReadOnlyList<Vec2> route, Vec2 p)
    {
        double best = double.MaxValue;
        for (int i = 0; i + 1 < route.Count; i++)
        {
            var a = route[i]; var b = route[i + 1]; var ab = b - a; double len2 = ab.X * ab.X + ab.Z * ab.Z;
            double t = len2 < 1e-9 ? 0 : Math.Clamp(((p.X - a.X) * ab.X + (p.Z - a.Z) * ab.Z) / len2, 0, 1);
            best = Math.Min(best, Vec2.Distance(p, a + ab * t));
        }
        return route.Count == 1 ? Vec2.Distance(p, route[0]) : best;
    }

    /// <summary>A rectangle <paramref name="length"/> along <paramref name="dir"/> by <paramref name="width"/> across, centred on <paramref name="c"/>.</summary>
    static List<Vec2> Pad(Vec2 c, Vec2 dir, double length, double width)
    {
        double l = Math.Sqrt(dir.X * dir.X + dir.Z * dir.Z);
        var f = l < 1e-9 ? new Vec2(0, 1) : dir * (1 / l); var r = new Vec2(f.Z, -f.X);
        return [c + f * (length / 2) + r * (width / 2), c + f * (length / 2) - r * (width / 2), c - f * (length / 2) - r * (width / 2), c - f * (length / 2) + r * (width / 2)];
    }

    /// <summary>Ponds and walled water as polygons, grown by <paramref name="grow"/> metres. Creeks aren't included: they run over the islands, as on the prints.</summary>
    static List<List<Vec2>> WaterShapes(CourseLayers layers, double grow)
    {
        var polys = layers.WaterAreas.Concat(layers.WaterWalls).Concat(layers.WaterBodies.SelectMany(b => b.Take(1))).Where(p => p.Count >= 3).Select(p => p.ToList()).ToList();
        var ribbons = new List<Ribbon>();
        if (grow > 0) ribbons.AddRange(polys.Select(p => new Ribbon(p.Append(p[0]).ToList(), 2 * grow)));
        return polys.Count + ribbons.Count == 0 ? [] : ShapeMerger.Merge(polys, ribbons, [], closeRadius: 0.5, smooth: 0.5, cell: 1.0);
    }

    static SKPath ToPath(IEnumerable<List<Vec2>> rings)
    {
        var path = new SKPath { FillType = SKPathFillType.EvenOdd };
        foreach (var r in rings.Where(r => r.Count >= 3))
        {
            path.MoveTo((float)r[0].X, (float)r[0].Z);
            for (int i = 1; i < r.Count; i++) path.LineTo((float)r[i].X, (float)r[i].Z);
            path.Close();
        }
        return path;
    }

    /// <summary>The path's rings back in world coordinates, dropping holes smaller than <paramref name="minHoleSquareMetres"/>.</summary>
    static List<List<Vec2>> FromPath(SKPath path, double minHoleSquareMetres)
    {
        var rings = new List<List<Vec2>>();
        using var iter = path.CreateRawIterator();
        var pts = new SKPoint[4]; List<Vec2>? cur = null;
        SKPathVerb verb;
        while ((verb = iter.Next(pts)) != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move: if (cur is { Count: >= 3 }) rings.Add(cur); cur = [new Vec2(pts[0].X, pts[0].Y)]; break;
                case SKPathVerb.Line: cur?.Add(new Vec2(pts[1].X, pts[1].Y)); break;
                case SKPathVerb.Quad: cur?.Add(new Vec2(pts[2].X, pts[2].Y)); break;
                case SKPathVerb.Conic: cur?.Add(new Vec2(pts[2].X, pts[2].Y)); break;
                case SKPathVerb.Cubic: cur?.Add(new Vec2(pts[3].X, pts[3].Y)); break;
            }
        }
        if (cur is { Count: >= 3 }) rings.Add(cur);
        // Rings are filled even-odd, so a ring inside another is a hole in it. Tiny rings (pinholes, specks) go.
        return rings.Where(r => Area(r) >= minHoleSquareMetres).ToList();
    }

    // ───────────────────────── drawing ─────────────────────────

    public void Draw(SKCanvas canvas, bool texture = true)
    {
        var proj = MapProjection.Fit(Islands.SelectMany(p => p).Concat(_layers.Holes.SelectMany(h => h.Route)).DefaultIfEmpty(new Vec2(0, 0)).ToList(), MapBox, Rotation, 1.0);
        canvas.Clear(Paper);
        int seed = Seed(_course.Name ?? "course");
        if (texture) Grain(canvas, new SKRect(0, 0, Page.Width, Page.Height), seed, 0.035f);

        // Water under the islands: ponds, then creeks near play as a double line.
        using (var ponds = Union(proj, _layers.WaterAreas.Concat(_layers.WaterWalls).Concat(_layers.WaterBodies.SelectMany(b => b)), evenOdd: true))
        {
            using var f = Fill(Water); canvas.DrawPath(ponds, f);
            using var s = Stroke(WaterEdge, 0.6f * Pt); canvas.DrawPath(ponds, s);
        }

        // Hole islands, with the paper's texture showing through the olive.
        using var islands = Union(proj, Islands, evenOdd: true);
        using (var f = Fill(Rough)) canvas.DrawPath(islands, f);
        if (texture)
        {
            canvas.Save(); canvas.ClipPath(islands, antialias: true);
            Grain(canvas, islands.Bounds, seed + 1, 0.10f);
            canvas.Restore();
        }
        using (var s = Stroke(RoughRim, 0.9f * Pt)) canvas.DrawPath(islands, s);

        // Creeks near play as a thin grey double line, over the islands.
        foreach (var r in _layers.TrimToPlay(_layers.WaterRibbons, 60))
        {
            using var path = proj.Path(r.Points, false);
            using (var o = Stroke(WaterEdge, 1.8f * Pt)) canvas.DrawPath(path, o);
            using (var i = Stroke(CreekCore, 1.0f * Pt)) canvas.DrawPath(path, i);
        }

        // Big sand and waste: sand fields with scrub islets.
        var bunkers = _layers.MergedBunkers(10);
        var big = bunkers.Where(b => Area(b) >= BigSandSquareMetres).ToList();
        var fields = big.Concat(_o.ShowWaste ? _layers.WasteAreas : []).Where(b => b.Count >= 3).ToList();
        foreach (var field in fields)
        {
            using var path = proj.Path(field, true);
            using (var f = Fill(Sand)) canvas.DrawPath(path, f);
            canvas.Save(); canvas.ClipPath(path, antialias: true);
            using (var f = Fill(Scrub)) foreach (var islet in Islets(field, seed)) { using var ip = proj.Path(islet, true); canvas.DrawPath(ip, f); }
            canvas.Restore();
        }

        // Fairways, tee ovals, greens: lighter fills with a pale keyline.
        using (var f = Fill(Fairway)) using (var k = Stroke(Keyline, 0.35f * Pt))
        {
            foreach (var fw in _layers.Fairways.Where(x => x.Count >= 3)) { using var path = proj.Path(fw, true); canvas.DrawPath(path, f); canvas.DrawPath(path, k); }
            float ppm = proj.PointsPerMetre;
            foreach (var h in _layers.Holes)
                foreach (var t in h.Hole.Tees)
                {
                    var c = proj.Map(t); var d = proj.MapDirection(h.Direction);
                    float ang = (float)(Math.Atan2(d.Y, d.X) * 180 / Math.PI);
                    float len = Math.Max(9 * ppm, 4.5f), wid = Math.Max(5 * ppm, 2.6f);
                    canvas.Save(); canvas.Translate(c); canvas.RotateDegrees(ang);
                    var rr = new SKRect(-len / 2, -wid / 2, len / 2, wid / 2);
                    canvas.DrawRoundRect(rr, wid / 2, wid / 2, f); canvas.DrawRoundRect(rr, wid / 2, wid / 2, k);
                    canvas.Restore();
                }
        }
        using (var f = Fill(Green)) using (var k = Stroke(Keyline, 0.35f * Pt))
            foreach (var g in _layers.Greens.Where(x => x.Count >= 3)) { using var path = proj.Path(g, true); canvas.DrawPath(path, f); canvas.DrawPath(path, k); }
        using (var f = Fill(Sand))
            foreach (var b in bunkers.Where(b => b.Count >= 3 && !big.Contains(b))) { using var path = proj.Path(b, true); canvas.DrawPath(path, f); }

        // Routes and dots, then the badges on top.
        using (var route = Stroke(RouteInk, 0.9f * Pt))
        using (var dot = Fill(RouteInk))
            foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2))
            {
                using var path = proj.Path(h.Route, false);
                canvas.DrawPath(path, route);
                canvas.DrawCircle(proj.Map(h.Route[0]), 2.2f * Pt, dot);
                canvas.DrawCircle(proj.Map(h.Route[^1]), 2.2f * Pt, dot);
            }
        DrawBadges(canvas, proj);
        DrawType(canvas);
    }

    static double Area(IReadOnlyList<Vec2> r) { double a = 0; for (int i = 0; i < r.Count; i++) { var p = r[i]; var q = r[(i + 1) % r.Count]; a += p.X * q.Z - q.X * p.Z; } return Math.Abs(a) / 2; }

    /// <summary>Scrub islets in a sand field: irregular 5–8-gons, 2–6 m across, about 9 m apart, seeded.</summary>
    static IEnumerable<List<Vec2>> Islets(IReadOnlyList<Vec2> field, int seed)
    {
        var rng = new Random(seed ^ (int)(field[0].X * 31 + field[0].Z * 17));
        double minX = field.Min(p => p.X), maxX = field.Max(p => p.X), minZ = field.Min(p => p.Z), maxZ = field.Max(p => p.Z);
        using var path = ToPath([field.ToList()]);
        for (double x = minX; x < maxX; x += 9)
            for (double z = minZ; z < maxZ; z += 9)
            {
                var c = new Vec2(x + rng.NextDouble() * 6, z + rng.NextDouble() * 6);
                if (rng.NextDouble() < 0.45 || !path.Contains((float)c.X, (float)c.Z)) continue;
                int n = 5 + rng.Next(4); double r = 1 + rng.NextDouble() * 2;
                yield return Enumerable.Range(0, n).Select(i => { double a = i * 2 * Math.PI / n; double rr = r * (0.7 + 0.5 * rng.NextDouble()); return c + new Vec2(Math.Cos(a) * rr, Math.Sin(a) * rr); }).ToList();
            }
    }

    /// <summary>Seeded paper grain over <paramref name="r"/>: fractal noise multiplied in at <paramref name="strength"/>.</summary>
    static void Grain(SKCanvas canvas, SKRect r, int seed, float strength)
    {
        using var noise = SKShader.CreatePerlinNoiseFractalNoise(0.9f, 0.9f, 2, seed);
        var m = new float[20];
        // Black, with the noise's red channel as alpha: a faint darkening that varies across the sheet.
        m[15] = strength * 1.6f; m[19] = -strength * 0.4f;
        using var cf = SKColorFilter.CreateColorMatrix(m);
        using var p = new SKPaint { Shader = noise, ColorFilter = cf, BlendMode = SKBlendMode.SrcOver, IsAntialias = false };
        canvas.DrawRect(r, p);
    }

    SKPath Union(MapProjection proj, IEnumerable<IReadOnlyList<Vec2>> rings, bool evenOdd)
    {
        using var b = new SKPathBuilder { FillType = evenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding };
        foreach (var r in rings.Where(r => r.Count >= 3)) proj.AddPolyline(b, r, true);
        return b.Detach();
    }

    // ───────────────────────── badges ─────────────────────────

    /// <summary>
    /// A black disc with an inset white ring and a white numeral, on the route halfway along it by length. One that would
    /// sit on another badge or a green slides along its own route, then ±8 m off it.
    /// </summary>
    void DrawBadges(SKCanvas canvas, MapProjection proj)
    {
        float d = 0.019f * Page.Width, rad = d / 2;
        using var greens = Union(proj, _layers.Greens, evenOdd: false);
        var placed = new List<SKPoint>();
        foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2))
        {
            var route = h.Route.Select(proj.Map).ToList();
            double total = route.Zip(route.Skip(1), (a, b) => SKPoint.Distance(a, b)).Sum();
            SKPoint At(double t)
            {
                double want = t * total;
                for (int i = 0; i + 1 < route.Count; i++)
                {
                    double seg = SKPoint.Distance(route[i], route[i + 1]);
                    if (want <= seg || i + 2 == route.Count) { float f = (float)(seg < 1e-6 ? 0 : Math.Min(1, want / seg)); return route[i] + new SKPoint((route[i + 1].X - route[i].X) * f, (route[i + 1].Y - route[i].Y) * f); }
                    want -= seg;
                }
                return route[^1];
            }
            bool Clear(SKPoint p) => placed.All(q => SKPoint.Distance(p, q) > d * 1.15f) && !greens.Contains(p.X, p.Y)
                && !greens.Contains(p.X + rad, p.Y) && !greens.Contains(p.X - rad, p.Y) && !greens.Contains(p.X, p.Y + rad) && !greens.Contains(p.X, p.Y - rad);
            SKPoint best = At(0.5);
            if (!Clear(best))
            {
                bool found = false;
                foreach (double off in new[] { 0.06, -0.06, 0.12, -0.12, 0.18, -0.18, 0.24, -0.24 })
                    if (Clear(At(0.5 + off))) { best = At(0.5 + off); found = true; break; }
                if (!found)
                {
                    var a = At(0.49); var b = At(0.51); var n = new SKPoint(-(b.Y - a.Y), b.X - a.X); float nl = Math.Max(1e-3f, n.Length);
                    float o = (float)(8 * proj.PointsPerMetre);
                    foreach (var s in new[] { 1, -1 }) { var p = best + new SKPoint(n.X / nl * o * s, n.Y / nl * o * s); if (Clear(p)) { best = p; break; } }
                }
            }
            placed.Add(best);
            using (var f = Fill(RouteInk)) canvas.DrawCircle(best, rad, f);
            using (var ring = Stroke(BadgeRing, 1.2f * Pt)) canvas.DrawCircle(best, rad * 0.82f, ring);
            string num = h.Hole.Number.ToString();
            using var font = new SKFont(_face, d * 0.42f / 0.7f * (num.Length > 1 ? 0.9f : 1f)) { Embolden = true, Subpixel = true };
            using var ink = new SKPaint { Color = BadgeRing, IsAntialias = true };
            font.MeasureText(num, out var bounds);
            canvas.DrawText(num, best.X - bounds.MidX, best.Y - bounds.MidY, SKTextAlign.Left, font, ink);
        }
    }

    // ───────────────────────── type ─────────────────────────

    /// <summary>The longest tee set's length, summed hole by hole in whole yards as the scorecard does.</summary>
    public static int LengthYards(CourseModel course)
    {
        int sets = course.Holes.Count == 0 ? 0 : course.Holes.Max(h => Math.Max(1, h.Tees.Count));
        return course.Holes.Sum(h => (int)Math.Round(h.TeeSetLength(sets - 1) / 0.9144));
    }

    /// <summary>"OLKHON ISLAND, LAKE BAIKAL · PAR 72 · LENGTH 7,218 YARDS": the place (when the Place card has one), par and length.</summary>
    public string Subline
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(_o.Location)) parts.Add(_o.Location.Trim().ToUpperInvariant());
            else if (_o.PlaceLines.Count > 0) parts.Add(string.Join(", ", _o.PlaceLines).ToUpperInvariant());
            parts.Add($"PAR {_course.Holes.Sum(h => h.Par)}");
            parts.Add($"LENGTH {LengthYards(_course).ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} YARDS");
            return string.Join(" · ", parts);
        }
    }

    void DrawType(SKCanvas canvas)
    {
        float H = Page.Height;
        string title = string.IsNullOrWhiteSpace(_o.Title) ? (_course.Name ?? "").ToUpperInvariant() : _o.Title.Trim().ToUpperInvariant();
        int year = _o.Year ?? DateTime.Now.Year;
        string credit = string.IsNullOrWhiteSpace(_o.Credit) ? $"{year}" : $"{_o.Credit.Trim().ToUpperInvariant()} · {year}";
        float ty = (Landscape ? 0.82f : 0.84f) * H;
        // Sizes are cap heights as shares of the page height; Lora's capitals are about 0.7 of its size.
        Spaced(canvas, title, ty, 0.026f * H / 0.7f, TitleInk, 0.38f);
        float sy = ty + 0.032f * H;
        Spaced(canvas, Subline, sy, 0.0115f * H / 0.7f, SubInk, 0.04f);
        float cy = sy + 0.026f * H;
        Spaced(canvas, credit, cy, 0.0075f * H / 0.7f, SubInk, 0.28f);
        Spaced(canvas, StyleCredit, cy + 0.016f * H, 0.0062f * H / 0.7f, FaintInk, 0.28f);
        Spaced(canvas, Attribution.Text, cy + 0.030f * H, 0.0048f * H / 0.7f, FaintInk.WithAlpha(200), 0.12f);
    }

    /// <summary>Centred text with letter spacing <paramref name="track"/> × size, shrunk to fit 84 % of the page width.</summary>
    void Spaced(SKCanvas canvas, string text, float baseline, float size, SKColor colour, float track)
    {
        if (text.Length == 0) return;
        using var font = new SKFont(_face, size) { Subpixel = true };
        using var paint = new SKPaint { Color = colour, IsAntialias = true };
        float Total(SKFont f) => text.Sum(ch => f.MeasureText(ch.ToString())) + track * f.Size * (text.Length - 1);
        while (Total(font) > Page.Width * 0.84f && font.Size > 4) font.Size *= 0.95f;
        float x = Page.Width / 2 - Total(font) / 2;
        foreach (char ch in text)
        {
            string s = ch.ToString();
            canvas.DrawText(s, x, baseline, SKTextAlign.Left, font, paint);
            x += font.MeasureText(s) + track * font.Size;
        }
    }

    static SKTypeface LoraFace()
    {
        string file = Path.Combine(AppContext.BaseDirectory, "fonts", "lora", "Lora[wght].ttf");
        if (File.Exists(file) && SKTypeface.FromFile(file) is { } bundled) return bundled;
        foreach (var f in new[] { "Lora", "Georgia" })
            if (SKTypeface.FromFamilyName(f) is { } t && string.Equals(t.FamilyName, f, StringComparison.OrdinalIgnoreCase)) return t;
        return SKTypeface.Default;
    }

    static int Seed(string name)
    {
        uint h = 2166136261;
        foreach (char ch in name) { h ^= ch; h *= 16777619; }
        return (int)(h % 100000) + 7;
    }

    static SKPaint Fill(SKColor c) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Fill };
    static SKPaint Stroke(SKColor c, float w) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = w, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
}
