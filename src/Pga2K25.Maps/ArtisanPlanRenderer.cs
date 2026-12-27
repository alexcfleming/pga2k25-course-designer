using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// The Artisan Plan scorecard map style, inspired by Artisan Golf Design's renovation master plans: the whole course as
/// one wide poster, seen from high overhead at an angle (<see cref="ObliqueView"/>), turned and tilted to fill the page.
/// Playing surfaces are inked cels (flat olive fairways and greens with a heavy black outline, small outlined tee pads,
/// pale sand bunkers with a thin edge); the scrub is soft mottled grey-green watercolour merged from the trees and plants
/// placed in the course; the ground is pale warm sand fading to white at the edge. Short black ticks mark where a
/// fairway steps down and where ground falls away from a green, read from the course's heights. A title block in the
/// upper left, a borderless three-row scorecard strip, the course mark and a credit line at the foot. 40 × 24 in
/// landscape; page units are 1/100 in.
/// </summary>
public sealed class ArtisanPlanRenderer : IDisposable
{
    public const float PageW = 4000, PageH = 2400;
    public const string StyleCredit = "Inspired by Artisan Golf Design";
    public const string PlanType = "Golf Course Master Plan";

    // Estimated by eye from the reference screenshots (to be checked with an eyedropper).
    public static readonly SKColor Ink = SKColor.Parse("#1E1E1C"), Fairway = SKColor.Parse("#8CA05A"), Green = SKColor.Parse("#6E8A3E"),
        Sand = SKColor.Parse("#E9D7B0"), Water = SKColor.Parse("#5E6E78"), Scrub = SKColor.Parse("#9AA08A"), ScrubEdge = SKColor.Parse("#6B7062"),
        Ground = SKColor.Parse("#E6DED0"), FlagAccent = SKColor.Parse("#4A90C8"), Muted = SKColor.Parse("#55554F");

    // PLACEHOLDER: slope thresholds to set in the pilot against the built course. Grade = rise over run.
    public const double FairwayStepGrade = 0.09, GreenFallGrade = 0.10;

    /// <summary>Scrub reaches this far from the holes; plantings further out are left off so the edge can fade.</summary>
    const double ScrubReachMetres = 90;
    const double Relief = 1.0;   // true height
    /// <summary>How far the sea is drawn past the drawn ground before it fades out.</summary>
    const double SeaReachMetres = 120;

    readonly ScorecardMapOptions _o;
    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly Heightfield _field;
    readonly double _base;
    readonly SKTypeface _bold, _semi, _light, _condensed;
    readonly int _seed;

    public SKSize Page { get; } = new(PageW, PageH);
    /// <summary>Where the course map is fitted: centre and right, clear of the title column.</summary>
    public SKRect MapBox { get; } = new(0.25f * PageW, 0.05f * PageH, 0.975f * PageW, 0.80f * PageH);
    public SKRect TitleBox { get; } = new(0.03f * PageW, 0.05f * PageH, 0.27f * PageW, 0.30f * PageH);
    public ObliqueView View { get; }

    /// <summary>The scrub masses in the world, merged from the course's plantings near the holes.</summary>
    public IReadOnlyList<List<Vec2>> ScrubMasses { get; }
    readonly List<List<Vec2>> _fairways, _teePads, _ground;
    readonly double _seaLevel;

    /// <summary>The sea in the world: replayed ground below the sea level, merged into smooth shores.</summary>
    public IReadOnlyList<List<Vec2>> Sea { get; }
    readonly SKPath _fairwayWorld, _greenWorld;

    public ArtisanPlanRenderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options;
        _seed = StableSeed(course.Name ?? "");

        _fairways = ShapeMerger.Merge(layers.Fairways.Where(f => f.Count >= 3).Select(f => (IReadOnlyList<Vec2>)f).ToList(), [], [],
            closeRadius: 0.3, smooth: 0.4, cell: 0.5);
        _teePads = TeePads();
        var fit = FitPoints();
        ScrubMasses = MergeScrub(fit);
        _ground = GroundRings();
        // The whole drawn ground is fitted to the page, scrub and all, so nothing runs off the sheet.
        var land = _ground.SelectMany(r => r).Concat(fit).ToList();
        var min = new Vec2(land.Min(p => p.X) - 60, land.Min(p => p.Z) - 60);
        var max = new Vec2(land.Max(p => p.X) + 60, land.Max(p => p.Z) + 60);
        _field = TerrainReplay.Build(course, min, max, new TerrainModelOptions { CellMetres = 2, LargeBrushHardness = 0.3 });
        var heights = fit.Where((_, i) => i % Math.Max(1, fit.Count / 2000) == 0).Select(_field.Sample).OrderBy(h => h).ToList();
        _base = heights.Count > 0 ? heights[heights.Count / 2] : 0;
        View = ObliqueView.Fit(land, w => (_field.Sample(w) - _base) * Relief, MapBox, padding: 1.08);

        _seaLevel = TerrainReplay.DetectSeaLevel(course);
        Sea = SeaRings(min, max);

        _fairwayWorld = WorldPath(_fairways);
        _greenWorld = WorldPath(layers.Greens);

        string fonts = Path.Combine(AppContext.BaseDirectory, "fonts", "artisan");
        SKTypeface Var(string file, float weight, string fallback, SKFontStyle style) =>
            ScorecardMapRenderer.Weight(File.Exists(Path.Combine(fonts, file)) ? SKTypeface.FromFile(Path.Combine(fonts, file)) : null, weight)
            ?? SKTypeface.FromFamilyName(fallback, style);
        _bold = Var("Montserrat[wght].ttf", 700, "Arial", SKFontStyle.Bold);
        _semi = Var("Montserrat[wght].ttf", 600, "Arial", SKFontStyle.Bold);
        _light = Var("Montserrat[wght].ttf", 300, "Arial", SKFontStyle.Normal);
        _condensed = Var("Oswald[wght].ttf", 600, "Arial Narrow", SKFontStyle.Bold);
    }

    public void Dispose()
    {
        _bold.Dispose(); _semi.Dispose(); _light.Dispose(); _condensed.Dispose();
        _fairwayWorld.Dispose(); _greenWorld.Dispose();
    }

    /// <summary>A seed from the course's name, so a course redraws the same every time (string.GetHashCode changes per run).</summary>
    static int StableSeed(string s) { unchecked { int h = 17; foreach (char c in s) h = h * 31 + c; return h & 0x7fffffff; } }

    // ---- world geometry ------------------------------------------------------------------------------------------

    List<Vec2> FitPoints()
    {
        var pts = new List<Vec2>();
        foreach (var h in _layers.Holes)
            for (int i = 0; i + 1 < h.Route.Count; i++)
                for (int k = 0; k <= 8; k++) pts.Add(h.Route[i] + (h.Route[i + 1] - h.Route[i]) * (k / 8.0));
        foreach (var h in _course.Holes) pts.AddRange(h.Tees);
        pts.AddRange(_fairways.SelectMany(f => f));
        pts.AddRange(_layers.Greens.SelectMany(g => g));
        if (pts.Count == 0) pts.AddRange([new Vec2(0, 0), new Vec2(1, 1)]);
        return pts;
    }

    static SKPath WorldPath(IEnumerable<IReadOnlyList<Vec2>> rings)
    {
        using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
        foreach (var r in rings.Where(r => r.Count >= 3))
        {
            b.MoveTo((float)r[0].X, (float)r[0].Z);
            for (int i = 1; i < r.Count; i++) b.LineTo((float)r[i].X, (float)r[i].Z);
            b.Close();
        }
        return b.Detach();
    }

    static bool Inside(SKPath world, Vec2 p) => world.Contains((float)p.X, (float)p.Z);

    /// <summary>
    /// Small rounded pads at every tee spot (all sets), squared to the hole's line; spots within 9 m of each other
    /// share one pad.
    /// </summary>
    List<List<Vec2>> TeePads()
    {
        var pads = new List<List<Vec2>>();
        foreach (var h in _layers.Holes)
        {
            var spots = h.Hole.Tees.ToList();
            if (spots.Count == 0) spots.Add(h.BackTee);
            var along = h.Direction.Length > 1e-6 ? h.Direction.Normalized() : new Vec2(0, 1);
            var across = new Vec2(-along.Z, along.X);
            var groups = new List<List<Vec2>>();
            foreach (var s in spots)
            {
                var g = groups.FirstOrDefault(g => g.Any(o => Vec2.Distance(o, s) < 9));
                if (g is null) groups.Add([s]); else g.Add(s);
            }
            foreach (var g in groups)
            {
                double a0 = g.Min(p => p.X * along.X + p.Z * along.Z), a1 = g.Max(p => p.X * along.X + p.Z * along.Z);
                double c0 = g.Min(p => p.X * across.X + p.Z * across.Z), c1 = g.Max(p => p.X * across.X + p.Z * across.Z);
                double halfL = (a1 - a0) / 2 + 6, halfW = (c1 - c0) / 2 + 4.5;
                var mid = along * ((a0 + a1) / 2) + across * ((c0 + c1) / 2);
                // A superellipse: a rectangle with well-rounded corners.
                var ring = new List<Vec2>();
                for (int i = 0; i < 32; i++)
                {
                    double t = i * Math.PI * 2 / 32, c = Math.Cos(t), s = Math.Sin(t);
                    double x = Math.Sign(c) * Math.Pow(Math.Abs(c), 0.5) * halfL, y = Math.Sign(s) * Math.Pow(Math.Abs(s), 0.5) * halfW;
                    ring.Add(mid + along * x + across * y);
                }
                pads.Add(ring);
            }
        }
        return pads;
    }

    /// <summary>
    /// The scrub: every tree, bush and grass the designer placed within reach of the holes (and the game's scatter groups
    /// and planted areas), each grown to a disc of its spread and fused into irregular clumps. Fairways and greens are
    /// kept out so clumps don't bridge across play. Nothing placed, nothing drawn: the ground stays bare sand.
    /// </summary>
    List<List<Vec2>> MergeScrub(List<Vec2> fit)
    {
        // A coarse "near the holes" grid, 10 m cells.
        const double cell = 10;
        double minX = fit.Min(p => p.X) - ScrubReachMetres, minZ = fit.Min(p => p.Z) - ScrubReachMetres;
        int w = (int)Math.Ceiling((fit.Max(p => p.X) + ScrubReachMetres - minX) / cell) + 1;
        int h = (int)Math.Ceiling((fit.Max(p => p.Z) + ScrubReachMetres - minZ) / cell) + 1;
        var near = new bool[w * h];
        int reach = (int)Math.Ceiling(ScrubReachMetres / cell);
        foreach (var p in fit)
        {
            int cx = (int)((p.X - minX) / cell), cz = (int)((p.Z - minZ) / cell);
            for (int dz = -reach; dz <= reach; dz++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    if (dx * dx + dz * dz > reach * reach) continue;
                    int x = cx + dx, z = cz + dz;
                    if (x >= 0 && z >= 0 && x < w && z < h) near[z * w + x] = true;
                }
        }
        bool Near(Vec2 p)
        {
            int x = (int)((p.X - minX) / cell), z = (int)((p.Z - minZ) / cell);
            return x >= 0 && z >= 0 && x < w && z < h && near[z * w + x];
        }

        var discs = new List<Disc>();
        var areas = new List<IReadOnlyList<Vec2>>();
        foreach (var o in _course.PlacedObjects)
        {
            if (PlantSpecies.Of(o.AssetPath) is not { } sp || !Near(o.Position)) continue;
            double scale = Math.Clamp(o.Scale, 0.5, 2.5);
            double r = sp.Kind switch { PlantKind.Tree => 4.5 * scale, PlantKind.Bush => 2.5 * scale, PlantKind.Grass => 2.0 * scale, _ => 0 };
            if (r > 0) discs.Add(new Disc(o.Position, r));
        }
        foreach (var g in _course.PlacedClusters)
            if (PlantSpecies.Of(g.AssetPath) is { Kind: not PlantKind.Flower } && g.Count > 0 && Near(g.Centre))
                discs.Add(new Disc(g.Centre, Math.Max(3, g.Radius)));
        foreach (var a in _course.PlacedAreas)
            if (PlantSpecies.Of(a.AssetPath) is { Kind: not PlantKind.Flower } && a.Outline.Count >= 3 && a.Outline.Any(Near))
                areas.Add(a.Outline);
        if (discs.Count == 0 && areas.Count == 0) return [];

        var keepOut = _fairways.Cast<IReadOnlyList<Vec2>>().Concat(_layers.Greens).Concat(_teePads).ToList();
        return ShapeMerger.Merge(areas, [], discs, closeRadius: 3, smooth: 1.2, cell: 1.5, keepOut: keepOut, keepOutReach: 1);
    }

    /// <summary>The drawn ground: the holes, their scrub and water fused into one loose shape, drawn with a soft edge.</summary>
    List<List<Vec2>> GroundRings()
    {
        var polys = _fairways.Cast<IReadOnlyList<Vec2>>().Concat(_layers.Greens).Concat(_teePads).Concat(ScrubMasses)
            .Concat(_layers.WaterAreas).Concat(_layers.WaterBodies.SelectMany(b => b)).Where(r => r.Count >= 3).ToList();
        var ribbons = _layers.Holes.Where(h => h.Route.Count >= 2).Select(h => new Ribbon(h.Route, 70)).ToList();
        return ShapeMerger.Merge(polys, ribbons, [], closeRadius: 25, smooth: 6, cell: 3);
    }

    /// <summary>
    /// The sea: every 4 m cell of the replayed ground that lies below the sea level (the ocean props' height, else the
    /// game's 0 m sea plane), the same test as the other styles, fused into smooth shores. Shallow puddles under 2,000
    /// sq m are left off. Nothing below the sea level, nothing drawn.
    /// </summary>
    List<List<Vec2>> SeaRings(Vec2 min, Vec2 max)
    {
        const double step = 4;
        // Its own coarser replay, wide enough for the sea's reach past the ground, with 40 m spare: a replay's outermost
        // cells sink toward 0 m with no brushes beyond them, so they are left out.
        const double edge = 40;
        var pad = new Vec2(SeaReachMetres + edge, SeaReachMetres + edge);
        var field = TerrainReplay.Build(_course, min - pad, max + pad, new TerrainModelOptions { CellMetres = 4, LargeBrushHardness = 0.3 });
        double level = _seaLevel + 0.05;
        var discs = new List<Disc>();
        for (double z = field.Origin.Z + edge; z < field.Origin.Z + field.Height * field.Cell - edge; z += step)
            for (double x = field.Origin.X + edge; x < field.Origin.X + field.Width * field.Cell - edge; x += step)
            {
                var w = new Vec2(x, z);
                // Only on the plot (±1000 m).
                if (Math.Abs(x) > 1000 || Math.Abs(z) > 1000) continue;
                if (field.Sample(w) <= level) discs.Add(new Disc(w, step * 0.75));
            }
        if (discs.Count == 0) return [];
        return ShapeMerger.Merge([], [], discs, closeRadius: 4, smooth: 4, cell: 2)
            .Where(r => Math.Abs(Area(r)) >= 2000).ToList();
    }

    static double Area(List<Vec2> r)
    {
        double a = 0;
        for (int i = 0; i < r.Count; i++) { var p = r[i]; var q = r[(i + 1) % r.Count]; a += p.X * q.Z - q.X * p.Z; }
        return a / 2;
    }

    /// <summary>The sea drawn flat at the sea level, not on the sea bed, so the shore sits where the water meets the land.</summary>
    SKPath SeaPath()
    {
        using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
        double h = (_seaLevel - _base) * Relief;
        foreach (var r in Sea.Where(r => r.Count >= 3))
        {
            b.MoveTo(View.Map(r[0], h));
            for (int i = 1; i < r.Count; i++) b.LineTo(View.Map(r[i], h));
            b.Close();
        }
        return b.Detach();
    }

    // ---- drawing -------------------------------------------------------------------------------------------------

    static SKPaint Fill(SKColor c) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Fill };
    static SKPaint Stroke(SKColor c, float w) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = w, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };

    SKPath PathOf(IEnumerable<IReadOnlyList<Vec2>> rings, bool evenOdd = false)
    {
        using var b = new SKPathBuilder { FillType = evenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding };
        foreach (var r in rings.Where(r => r.Count >= 3)) View.AddPolyline(b, r, true);
        return b.Detach();
    }

    /// <summary>Metres for a length in page units, at the map's scale.</summary>
    double Metres(double units) => units / View.PointsPerMetre;

    public void Draw(SKCanvas canvas)
    {
        canvas.Clear(SKColors.White);
        float k = View.PointsPerMetre;
        var rnd = new Random(_seed);

        using var fairways = PathOf(_fairways, evenOdd: true);
        using var greens = PathOf(_layers.Greens);
        using var tees = PathOf(_teePads);
        using var sand = PathOf(_layers.MergedBunkers(4));
        using var water = PathOf(_layers.WaterAreas.Concat(_layers.WaterWalls).Concat(_layers.WaterBodies.SelectMany(b => b)), evenOdd: true);
        using var scrub = PathOf(ScrubMasses, evenOdd: true);
        using var ground = PathOf(_ground);

        // Ground: pale warm sand, its edge wobbled and blurred into the white page.
        using (var g = Fill(Ground))
        {
            g.Style = SKPaintStyle.StrokeAndFill; g.StrokeWidth = (float)(30 * k);
            g.PathEffect = SKPathEffect.CreateDiscrete(60, 16, (uint)_seed);
            g.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 16);
            canvas.DrawPath(ground, g);
        }

        DrawSea(canvas, ground, k);
        DrawScrub(canvas, scrub, rnd);

        // A margin of bare sand between the scrub and play.
        using (var apron = Stroke(Ground, (float)(9 * k)))
        {
            apron.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2);
            canvas.DrawPath(fairways, apron); canvas.DrawPath(greens, apron); canvas.DrawPath(tees, apron);
        }

        // Water: flat slate with the heavy outline.
        using (var f = Fill(Water)) canvas.DrawPath(water, f);
        using (var e = Stroke(Ink, 3f)) canvas.DrawPath(water, e);
        foreach (var rb in _layers.TrimToPlay(_layers.WaterRibbons, 60))
        {
            using var b = new SKPathBuilder(); View.AddPolyline(b, rb.Points, false); using var path = b.Detach();
            using (var o = Stroke(Ink, Math.Max(5f, (float)(rb.Width * k) + 6f))) canvas.DrawPath(path, o);
            using (var i = Stroke(Water, Math.Max(2f, (float)(rb.Width * k)))) canvas.DrawPath(path, i);
        }

        // Inked cels: flat fill, heavy black edge.
        using (var f = Fill(Fairway)) canvas.DrawPath(fairways, f);
        using (var e = Stroke(Ink, 3.2f)) canvas.DrawPath(fairways, e);
        using (var f = Fill(Fairway)) canvas.DrawPath(tees, f);
        using (var e = Stroke(Ink, 2.4f)) canvas.DrawPath(tees, e);
        using (var f = Fill(Sand)) canvas.DrawPath(sand, f);
        using (var e = Stroke(Ink, 1.4f)) canvas.DrawPath(sand, e);
        using (var f = Fill(Green)) canvas.DrawPath(greens, f);
        using (var e = Stroke(Ink, 3.2f)) canvas.DrawPath(greens, e);

        using (var ticks = Stroke(Ink, 1.5f)) { ticks.StrokeCap = SKStrokeCap.Butt; DrawSlopeTicks(canvas, ticks); }
        DrawFlags(canvas);
        DrawHoleNumbers(canvas);

        DrawTitle(canvas);
        DrawScorecard(canvas);
        DrawLogo(canvas);
        DrawCredits(canvas);
    }

    public static readonly SKColor SeaWash = SKColor.Parse("#9FB3BC"), SeaDeep = SKColor.Parse("#7D939D");

    /// <summary>
    /// The sea: a soft blue-grey wash, a shade deeper away from the shore, fading into the white page with the ground,
    /// and a single ink shoreline, set apart from the slate ponds and streams.
    /// </summary>
    void DrawSea(SKCanvas canvas, SKPath ground, float k)
    {
        if (Sea.Count == 0) return;
        using var sea = SeaPath();
        canvas.SaveLayer();
        // The shore: bare sand from the drawn ground out to the sea, so the coast doesn't float on the white page.
        using (var shore = Fill(Ground))
        {
            shore.Style = SKPaintStyle.StrokeAndFill; shore.StrokeWidth = (float)(2 * SeaReachMetres * k); shore.StrokeJoin = SKStrokeJoin.Round;
            shore.PathEffect = SKPathEffect.CreateDiscrete(60, 16, (uint)_seed + 7);
            shore.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 16);
            canvas.DrawPath(sea, shore);
        }
        using (var f = Fill(SeaWash)) canvas.DrawPath(sea, f);
        // Deeper away from the shore: the same shape, pulled in and blurred.
        using (var d = Fill(SeaDeep.WithAlpha(150)))
        {
            canvas.Save(); canvas.ClipPath(sea, antialias: true);
            using var inner = Stroke(SeaWash, (float)(60 * k)); inner.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (float)(18 * k));
            d.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 4);
            canvas.DrawPath(sea, d); canvas.DrawPath(sea, inner);
            canvas.Restore();
        }
        // The sea reaches SeaReachMetres past the drawn ground, then fades softly into the white page.
        using var reach = new SKPaint { IsAntialias = true, Color = SKColors.Black, Style = SKPaintStyle.StrokeAndFill,
            StrokeWidth = (float)(2 * SeaReachMetres * k), StrokeJoin = SKStrokeJoin.Round };
        using (var mask = new SKPaint { BlendMode = SKBlendMode.DstIn })
        {
            canvas.SaveLayer(mask);
            reach.PathEffect = SKPathEffect.CreateDiscrete(60, 16, (uint)_seed);
            reach.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (float)(25 * k));
            canvas.DrawPath(ground, reach);
            canvas.Restore();
        }
        canvas.Restore();
        // The shoreline, fading out with the sea.
        canvas.SaveLayer();
        using (var e = Stroke(Ink, 2f)) canvas.DrawPath(sea, e);
        using (var mask = new SKPaint { BlendMode = SKBlendMode.DstIn })
        {
            canvas.SaveLayer(mask);
            canvas.DrawPath(ground, reach);
            canvas.Restore();
        }
        canvas.Restore();
    }

    /// <summary>Soft mottled watercolour: a see-through wash, darker and paler blots inside, and a sketchy darker edge.</summary>
    void DrawScrub(SKCanvas canvas, SKPath scrub, Random rnd)
    {
        if (scrub.IsEmpty) return;
        using (var wash = Fill(Scrub.WithAlpha(170))) { wash.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 1.5f); canvas.DrawPath(scrub, wash); }

        canvas.Save();
        canvas.ClipPath(scrub, antialias: true);
        var box = scrub.Bounds;
        int blots = (int)Math.Clamp(box.Width * box.Height / 260, 0, 60000);
        using var dark = Fill(ScrubEdge.WithAlpha(46)); using var pale = Fill(Ground.WithAlpha(70));
        dark.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2.5f);
        pale.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2.5f);
        var holds = PathCells.Test(scrub);
        for (int i = 0; i < blots; i++)
        {
            float x = box.Left + (float)rnd.NextDouble() * box.Width, y = box.Top + (float)rnd.NextDouble() * box.Height;
            if (!holds(x, y)) continue;
            float r = 2.5f + (float)rnd.NextDouble() * 7f;
            canvas.DrawOval(new SKPoint(x, y), new SKSize(r, r * (0.6f + (float)rnd.NextDouble() * 0.5f)), rnd.NextDouble() < 0.55 ? dark : pale);
        }
        // Paint pooling at the clump's edge: a soft darker rim inside it.
        using (var rim = Stroke(ScrubEdge.WithAlpha(110), 7f)) { rim.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2.5f); canvas.DrawPath(scrub, rim); }
        canvas.Restore();

        // The edge, gone over twice with a shaky pen.
        for (int pass = 0; pass < 2; pass++)
        {
            using var edge = Stroke(ScrubEdge.WithAlpha(pass == 0 ? (byte)150 : (byte)90), pass == 0 ? 1.6f : 1.0f);
            edge.PathEffect = SKPathEffect.CreateDiscrete(5, 1.6f, (uint)(_seed + pass));
            canvas.DrawPath(scrub, edge);
        }
    }

    /// <summary>
    /// The only landform cue. Fairway steps: along each hole's line, inside the fairway, where the grade passes
    /// <see cref="FairwayStepGrade"/>, a band of short ticks across the fairway. Green surrounds: where the ground
    /// falls away from a green's edge past <see cref="GreenFallGrade"/>, ticks fanning outward. Tick length and
    /// spacing are fixed on the page; only where they go comes from the heights.
    /// </summary>
    void DrawSlopeTicks(SKCanvas canvas, SKPaint ink)
    {
        double H(Vec2 p) => _field.Sample(p);
        void Tick(Vec2 a, Vec2 b) => canvas.DrawLine(View.Map(a), View.Map(b), ink);

        // Fairway steps.
        double stepLen = Metres(18), stepGap = Metres(8);
        foreach (var hole in _layers.Holes.Where(h => h.Route.Count >= 2))
        {
            var samples = new List<(Vec2 At, Vec2 Dir, double Grade, double Dist)>();
            double dist = 0;
            for (int i = 0; i + 1 < hole.Route.Count; i++)
            {
                var a = hole.Route[i]; var b = hole.Route[i + 1];
                double len = Vec2.Distance(a, b);
                if (len < 1e-6) continue;
                var d = (b - a) * (1 / len);
                for (double t = 0; t < len; t += 2, dist += 2)
                {
                    var p = a + d * t;
                    if (!Inside(_fairwayWorld, p) || Inside(_greenWorld, p)) { samples.Add((p, d, 0, dist)); continue; }
                    samples.Add((p, d, (H(p + d * 4) - H(p - d * 4)) / 8, dist));
                }
            }
            double lastBand = double.MinValue;
            int j = 0;
            while (j < samples.Count)
            {
                if (Math.Abs(samples[j].Grade) < FairwayStepGrade) { j++; continue; }
                int best = j;
                while (j < samples.Count && Math.Abs(samples[j].Grade) >= FairwayStepGrade) { if (Math.Abs(samples[j].Grade) > Math.Abs(samples[best].Grade)) best = j; j++; }
                var (at, dir, _, d0) = samples[best];
                if (d0 - lastBand < 50) continue;
                lastBand = d0;
                var across = new Vec2(-dir.Z, dir.X);
                double left = 0, right = 0;
                while (left < 45 && Inside(_fairwayWorld, at + across * (left + 0.5))) left += 0.5;
                while (right < 45 && Inside(_fairwayWorld, at - across * (right + 0.5))) right += 0.5;
                double margin = Math.Max(1.5, Metres(6));
                if (left + right < 2 * margin + 3 * stepGap) continue;
                for (double c = -right + margin; c <= left - margin; c += stepGap)
                {
                    var mid = at + across * c;
                    Tick(mid - dir * (stepLen / 2), mid + dir * (stepLen / 2));
                }
            }
        }

        // Green surrounds.
        double greenLen = Metres(13), greenGap = Metres(5.5);
        foreach (var ring in _layers.Greens.Where(r => r.Count >= 3))
        {
            double carry = 0;
            for (int i = 0; i < ring.Count; i++)
            {
                var a = ring[i]; var b = ring[(i + 1) % ring.Count];
                double len = Vec2.Distance(a, b);
                if (len < 1e-6) continue;
                var t = (b - a) * (1 / len);
                for (double s = carry; s < len; s += greenGap)
                {
                    var e = a + t * s;
                    var n = new Vec2(t.Z, -t.X);
                    if (Inside(_greenWorld, e + n * 0.6)) n = n * -1;
                    if ((H(e + n * 0.5) - H(e + n * 7)) / 6.5 < GreenFallGrade) continue;
                    Tick(e + n * Math.Max(0.8, Metres(3)), e + n * (Math.Max(0.8, Metres(3)) + greenLen));
                }
                carry = ((carry - len) % greenGap + greenGap) % greenGap;
            }
        }
    }

    /// <summary>A tiny white flag with a blue accent on a thin pin, on every green.</summary>
    void DrawFlags(SKCanvas canvas)
    {
        using var pole = Stroke(Ink, 1.6f); using var white = Fill(SKColors.White); using var blue = Fill(FlagAccent); using var edge = Stroke(Ink, 1f);
        foreach (var h in _course.Holes)
        {
            if (h.Pins.Count == 0 && h.Route.Count == 0) continue;
            var at = View.Map(h.Pins.Count > 0 ? h.Pins[0] : h.GreenAnchor);
            var top = new SKPoint(at.X, at.Y - 24);
            canvas.DrawLine(at, top, pole);
            var flag = new SKRect(top.X, top.Y, top.X + 13, top.Y + 8);
            canvas.DrawRect(flag, white);
            canvas.DrawRect(new SKRect(flag.Left, flag.MidY, flag.Right, flag.Bottom), blue);
            canvas.DrawRect(flag, edge);
        }
    }

    /// <summary>Bold condensed white numerals with a dark outline, upright, on the fairway along its length.</summary>
    void DrawHoleNumbers(SKCanvas canvas)
    {
        using var font = new SKFont(_condensed, 46) { Subpixel = true };
        using var outline = Stroke(Ink, 5f); using var white = Fill(SKColors.White);
        foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2))
        {
            var spot = NumberSpot(h);
            string s = h.Hole.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var at = View.Map(spot);
            using var text = font.GetTextPath(s, new SKPoint(at.X - font.MeasureText(s) / 2, at.Y + 16));
            canvas.DrawPath(text, outline);
            canvas.DrawPath(text, white);
        }
    }

    /// <summary>A point on the hole's line inside its fairway, as near the middle of the hole as there is one.</summary>
    Vec2 NumberSpot(HoleLayout h)
    {
        Vec2 At(double f)
        {
            double total = h.Route.Zip(h.Route.Skip(1), Vec2.Distance).Sum(), want = total * f, run = 0;
            for (int i = 0; i + 1 < h.Route.Count; i++)
            {
                double len = Vec2.Distance(h.Route[i], h.Route[i + 1]);
                if (run + len >= want && len > 0) return h.Route[i] + (h.Route[i + 1] - h.Route[i]) * ((want - run) / len);
                run += len;
            }
            return h.Route[^1];
        }
        foreach (double f in new[] { 0.55, 0.5, 0.6, 0.45, 0.65, 0.4, 0.7, 0.35, 0.75 })
            if (At(f) is var p && Inside(_fairwayWorld, p) && !Inside(_greenWorld, p)) return p;
        return At(0.45);
    }

    // ---- page furniture ------------------------------------------------------------------------------------------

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

    /// <summary>The course name in large bold caps, then small centred lines: where it is, the plan type and the date.</summary>
    void DrawTitle(SKCanvas canvas)
    {
        var box = TitleBox;
        string name = (string.IsNullOrWhiteSpace(_o.Title) ? _course.Name ?? "" : _o.Title).Trim().ToUpperInvariant();
        float size = 92;
        using (var probe = new SKFont(_bold, size)) while (probe.MeasureText(name) + 0.02f * size * name.Length > box.Width && size > 30) probe.Size = size *= 0.96f;
        float y = box.Top + size;
        Spaced(canvas, name, box.MidX, y, size, Ink, 0.02f, _bold);
        y += 70;
        var place = !string.IsNullOrWhiteSpace(_o.Location)
            ? _o.Location.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : _o.PlaceLines;
        if (place.Count > 0)
        {
            Spaced(canvas, string.Join(", ", place).ToUpperInvariant(), box.MidX, y, 22, Ink, 0.04f, _semi);
            y += 70;
        }
        Spaced(canvas, PlanType.ToUpperInvariant(), box.MidX, y, 22, Ink, 0.04f, _semi);
        y += 44;
        var date = _o.PlanDate ?? DateOnly.FromDateTime(DateTime.Today);
        Spaced(canvas, date.ToString("MMMM d yyyy", System.Globalization.CultureInfo.InvariantCulture).ToUpperInvariant(), box.MidX, y, 22, Ink, 0.04f, _semi);
    }

    /// <summary>
    /// The scorecard strip's columns: hole number, yards from the back tee set and par for each hole, then OUT, IN and
    /// TOTAL summed from the holes (never typed). The bool marks a totals column.
    /// </summary>
    public IReadOnlyList<(string Hole, string Yards, string Par, bool Total)> ScorecardColumns()
    {
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var holes = _course.Holes.OrderBy(h => h.Number).ToList();
        var cols = new List<(string, string, string, bool)>();
        if (holes.Count == 0) return cols;
        int back = holes.Max(h => Math.Max(1, h.Tees.Count)) - 1;
        int Yards(Hole h) => (int)Math.Round(h.TeeSetLength(back) / 0.9144);
        var front = holes.Take(9).ToList(); var rest = holes.Skip(9).ToList();
        foreach (var h in front) cols.Add((h.Number.ToString(ci), Yards(h).ToString(ci), h.Par.ToString(ci), false));
        if (rest.Count > 0)
        {
            cols.Add(("OUT", front.Sum(Yards).ToString("N0", ci), front.Sum(h => h.Par).ToString(ci), true));
            foreach (var h in rest) cols.Add((h.Number.ToString(ci), Yards(h).ToString(ci), h.Par.ToString(ci), false));
            cols.Add(("IN", rest.Sum(Yards).ToString("N0", ci), rest.Sum(h => h.Par).ToString(ci), true));
        }
        cols.Add(("TOTAL", holes.Sum(Yards).ToString("N0", ci), holes.Sum(h => h.Par).ToString(ci), true));
        return cols;
    }

    /// <summary>One borderless strip, three rows: no cell lines or shading, only spacing.</summary>
    void DrawScorecard(SKCanvas canvas)
    {
        var cols = ScorecardColumns();
        if (cols.Count == 0) return;
        float left = 0.40f * PageW, right = 0.87f * PageW, top = 0.865f * PageH, row = 46, size = 22;
        using var bold = new SKFont(_bold, size) { Subpixel = true };
        using var light = new SKFont(_light, size) { Subpixel = true };
        using var ink = new SKPaint { Color = Ink, IsAntialias = true };
        string[] labels = ["HOLE", "YARDS", "PAR"];
        float labelW = labels.Max(l => bold.MeasureText(l)) + 0.06f * size * 4 + 30;
        for (int r = 0; r < 3; r++) Spaced(canvas, labels[r], left, top + r * row, size, Ink, 0.06f, _bold, SKTextAlign.Left);
        // Totals columns get more room.
        float weights = cols.Sum(c => c.Total ? 1.8f : 1f), unit = (right - left - labelW) / weights, x = left + labelW;
        foreach (var c in cols)
        {
            float w = unit * (c.Total ? 1.8f : 1f), mid = x + w / 2;
            var face = c.Total ? bold : light;
            canvas.DrawText(c.Hole, mid, top, SKTextAlign.Center, c.Total ? bold : light, ink);
            canvas.DrawText(c.Yards, mid, top + row, SKTextAlign.Center, face, ink);
            canvas.DrawText(c.Par, mid, top + 2 * row, SKTextAlign.Center, face, ink);
            x += w;
        }
    }

    /// <summary>The course's mark in the bottom right corner, multiplied onto the paper so a white ground doesn't print as a box.</summary>
    void DrawLogo(SKCanvas canvas)
    {
        if ((_o.Logos?.Get(LogoKind.Mark, LogoTone.Colour) ?? _o.Logos?.Get(LogoKind.Seal, LogoTone.Colour))?.Image is not { } image) return;
        var box = new SKRect(0.895f * PageW, 0.835f * PageH, 0.965f * PageW, 0.945f * PageH);
        float s = Math.Min(box.Width / image.Width, box.Height / image.Height);
        float w = image.Width * s, h = image.Height * s;
        var at = new SKRect(box.MidX - w / 2, box.MidY - h / 2, box.MidX + w / 2, box.MidY + h / 2);
        using var p = new SKPaint { BlendMode = SKBlendMode.Multiply };
        canvas.DrawImage(image, at, new SKSamplingOptions(SKCubicResampler.Mitchell), p);
    }

    /// <summary>The foot: designer credit and year, the style credit, in small tracked caps; the Studio line under it.</summary>
    void DrawCredits(SKCanvas canvas)
    {
        int year = _o.Year ?? (_o.PlanDate ?? DateOnly.FromDateTime(DateTime.Today)).Year;
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(_o.Credit)) parts.Add($"Master plan by {_o.Credit.Trim()}");
        parts.Add(year.ToString(System.Globalization.CultureInfo.InvariantCulture));
        parts.Add(StyleCredit);
        Spaced(canvas, string.Join("  |  ", parts).ToUpperInvariant(), PageW / 2, 0.965f * PageH, 16, Ink, 0.14f, _semi);
        Spaced(canvas, Attribution.Text.ToUpperInvariant(), PageW / 2, 0.988f * PageH, 11, Muted, 0.16f, _semi);
    }
}
