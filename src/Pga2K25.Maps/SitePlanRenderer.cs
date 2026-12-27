using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// RGD Style 3: a painted overall site plan, inspired by RGD (Renaissance Golf Design). The land is an island in gold and umber
/// on rose plaster paper with fine contours over it; the golf is flat and simple on top. 14 × 11 in landscape; page units are
/// 1/100 in. The ground is <see cref="PaintedLand"/>; the lettering and scorecard are in SitePlanRenderer.Sheet.cs.
/// </summary>
public sealed partial class SitePlanRenderer : IDisposable
{
    public const float PageW = 1400, PageH = 1100;
    public const string StyleCredit = "Inspired by RGD";

    static readonly SKColor Ink = SKColor.Parse("#3A2A20"), Line = SKColor.Parse("#1E1E14"), ContourInk = SKColor.Parse("#4A3423"), TurfContour = SKColor.Parse("#34592C");

    /// <summary>The land runs this far (m) past the golf; gaps up to twice <see cref="ClosingMetres"/> across are filled in.</summary>
    const double LandMetres = 95, ClosingMetres = 95;
    /// <summary>Trees and water farther than this (m) from a line of play are left out.</summary>
    const double ReachMetres = 120;
    /// <summary>Gap (m) up to which bunker pieces join, unless the course's Bunker merge is smaller.</summary>
    const double BunkerMergeMetres = 4;
    const float NumberSize = 21.3f;
    /// <summary>The most page units to a metre, so a course of a few holes keeps its edges and lettering in proportion.</summary>
    const float LargestScale = 1;
    /// <summary>North stays up unless turning the course draws it at least this much larger.</summary>
    const float WorthTurning = 1.2f, WorthSwapping = 1.05f;
    static readonly double[] Intervals = [0.5, 1, 2, 5, 10, 20];
    const int MostContours = 45;

    static readonly SKRect Room = new(45, 52, PageW - 58, PageH - 62);

    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly ScorecardMapOptions _o;
    readonly List<Hole> _holes;
    readonly SKTypeface _face;
    readonly List<SKPath> _paths = [];
    readonly Dictionary<int, SKPoint> _numberSpots = [];
    readonly List<(List<SKPoint> Line, bool Major)> _contours = [];
    readonly PaintedLand _paint;
    readonly IReadOnlyList<Vec2>? _clubhouse;
    readonly (SKPoint At, SKTextAlign Align, SKPoint From, SKPoint To)? _callout;
    SKPath _land = null!, _sea = null!, _ponds = null!, _rough = null!, _fairway = null!, _apron = null!, _greens = null!, _sand = null!, _tees = null!, _lines = null!;

    public SKSize Page { get; } = new(PageW, PageH);
    public MapProjection Projection { get; }
    /// <summary>True when the lettering is down the right side because the course fits better that way.</summary>
    public bool LetteringOnRight { get; }
    public IReadOnlyDictionary<int, SKPoint> NumberSpots => _numberSpots;
    public double ContourMetres { get; }
    /// <summary>Highest less lowest ground (feet) on the land shown, the sea not counted.</summary>
    public int ReliefFeet { get; }
    public int TreeCount { get; }
    public bool HasSea => !_sea.IsEmpty;
    public bool HasWater => !_ponds.IsEmpty;
    public bool HasClubhouse => _clubhouse is not null;
    public bool IsLand(SKPoint p) => _land.Contains(p.X, p.Y);

    public SitePlanRenderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options;
        _holes = course.Holes.OrderBy(h => h.Number).ToList();
        _face = OcmPlanRenderer.Variable("plansheet", "Federo-Regular.ttf", 400, "Segoe UI", SKFontStyle.Normal);
        _clubhouse = FindClubhouse(course, layers);
        (Projection, LetteringOnRight) = Place();

        var shapes = new PageShapes(_layers, Projection, Page);
        var masks = Shape(shapes);
        var field = OcmPlanRenderer.Ground(course, Projection, Page, out var heights);
        double sea = TerrainReplay.DetectSeaLevel(course) + 0.05;
        var salt = shapes.MaskOf(OcmPlanRenderer.SeaRings(field, heights, sea), holes: true).Smooth(2).Without(masks.Mown.Grow(3)).Without(masks.Sand.Grow(2)).Without(masks.Tees.Grow(2));
        _sea = Keep(salt.And(masks.Land.Grow(40)).Outline(2000, 40));
        (ContourMetres, ReliefFeet) = TraceContours(field, heights, sea, masks.Land);

        using (var mown = masks.Mown.Outline())
            _paint = new PaintedLand(Page, p => field.Sample(Projection.Unmap(p)), _land, mown, _rough,
                _course.PlacedObjects.Where(Landscape.IsBush).Select(o => Projection.Map(o.Position)), Projection.PointsPerMetre);
        // Trees stand on the painted land, not out on the bare paper past its ragged edge.
        var painted = _paint.Painted();
        var trees = _course.PlacedObjects.Where(Landscape.IsTree).Where(o => Shown(o.Position)).Select(o => Projection.Map(o.Position)).Where(p => painted(p) > 0.6f).OrderBy(p => p.Y).ThenBy(p => p.X).ToList();
        TreeCount = trees.Count;
        _trees = InkedClumps(trees);

        PlaceNumbers(masks);
        _callout = PlaceCallout(masks);
    }

    public void Dispose()
    {
        foreach (var p in _paths) p.Dispose();
        foreach (var (p, _) in _trees) p.Dispose();
        _paint.Dispose(); _face.Dispose();
    }

    SKPath Keep(SKPath path) { _paths.Add(path); return path; }
    double U(double metres) => metres * Projection.PointsPerMetre;
    bool Shown(Vec2 at) => _layers.Holes.Count == 0 || _layers.DistanceToPlay(at) <= ReachMetres;

    // ---- fitting the land on the paper ----------------------------------------------------------------------------

    /// <summary>True on bare paper: inside the margin and clear of the north arrow, the title and the scorecard.</summary>
    public bool IsOpen(SKPoint p) => IsOpen(p, LetteringOnRight);
    bool IsOpen(SKPoint p, bool right) => Room.Contains(p) && !Side(NorthBox, right).Contains(p) && !Side(TitleBox, right).Contains(p);
    static SKRect Side(SKRect r, bool right) => right ? new(PageW - r.Right, r.Top, PageW - r.Left, r.Bottom) : r;

    (MapProjection, bool) Place()
    {
        var land = LandEdge();
        SKRect title = TitleBox;   // measures its lettering each time it is asked, so once for the thousands of spots tried here
        MapProjection? Fit(bool right, IEnumerable<double> turns)
        {
            SKRect north = Side(NorthBox, right), lettering = Side(title, right);
            return CourseFit.Largest(land, Room, p => Room.Contains(p) && !north.Contains(p) && !lettering.Contains(p), turns, LargestScale);
        }
        (MapProjection P, bool Right)? Better(IEnumerable<double> turns) => (Fit(false, turns), Fit(true, turns)) switch
        {
            ({ } l, { } r) => r.PointsPerMetre > l.PointsPerMetre * WorthSwapping ? (r, true) : (l, false),
            ({ } l, null) => (l, false),
            (null, { } r) => (r, true),
            _ => null,
        };
        var up = Better([0.0]);
        var turned = _o.AutoRotate ? Better(CourseFit.AllTurns) : null;
        if (turned is { } t && (up is null || t.P.PointsPerMetre > up.Value.P.PointsPerMetre * WorthTurning)) return t;
        if (up is { } n) return n;
        // Nothing clears at any size: use the strip beside the lettering.
        var strip = new SKRect(title.Right, Room.Top, Room.Right, Room.Bottom);
        return (CourseFit.Capped(MapProjection.Fit(land, strip, MapProjection.NorthUpRotation, 1.0), new SKPoint(strip.MidX, strip.MidY), LargestScale), false);
    }

    /// <summary>The land's outline on its trial page, holes in the island filled.</summary>
    (MapProjection On, SKPath Land)? _shaped;

    /// <summary>An outline drawn on another page, carried onto this one.</summary>
    SKPath Moved(MapProjection from, SKPath path)
    {
        SKPoint At(float x, float y) => Projection.Map(from.Unmap(new SKPoint(x, y)));
        SKPoint o = At(0, 0), x = At(1000, 0), y = At(0, 1000);
        var matrix = new SKMatrix((x.X - o.X) / 1000, (y.X - o.X) / 1000, o.X, (x.Y - o.Y) / 1000, (y.Y - o.Y) / 1000, o.Y, 0, 0, 1);
        var moved = new SKPath(); path.Transform(matrix, moved);
        return Keep(moved);
    }

    /// <summary>Points round the edge of the land as it will be drawn, rough and closed gaps included, found on a small trial page.</summary>
    List<Vec2> LandEdge()
    {
        var points = OcmPlanRenderer.GolfPoints(_layers).Concat(_layers.Grass.SelectMany(r => r).Where(p => _layers.DistanceToPlay(p) <= 40 + LandMetres)).ToList();
        if (_layers.Holes.Count == 0 || points.Count < 3) return PushedOut();
        var trial = CourseFit.Capped(MapProjection.Fit(points, SKRect.Inflate(new SKRect(0, 0, PageW, PageH), -PageW / 4, -PageH / 4), MapProjection.NorthUpRotation, 1.0), new SKPoint(PageW / 2, PageH / 2), LargestScale);
        var on = new PageShapes(_layers, trial, Page);
        PageMask Filled(IEnumerable<IReadOnlyList<Vec2>> rings, double near) => on.MaskOf(rings.Where(r => r.Count >= 3 && on.Near(r, near)));
        var golf = Filled(_layers.Fairways, 40).Or(Filled(_layers.Grass, 40)).Or(Filled(_layers.BunkerAreas, 60)).Or(Filled(_layers.Greens, 60))
            .Or(on.Discs(OcmPlanRenderer.GolfPoints(_layers).Select(p => (trial.Map(p), 2f))));
        double k = trial.PointsPerMetre;
        // The gaps are closed here, where there is room all round: on the finished page the closing would run into the paper's edge and stay there.
        var edge = Keep(golf.Grow((LandMetres + ClosingMetres) * k).Shrink(ClosingMetres * k).Outline(400 * k * k, double.MaxValue));
        _shaped = (trial, edge);
        var at = edge.Points.Select(trial.Unmap).DistinctBy(p => ((int)Math.Floor(p.X / 14), (int)Math.Floor(p.Z / 14))).ToList();
        return at.Count >= 3 ? at : PushedOut();
    }

    /// <summary>Every golf point pushed out to the edge, less those that fall inside.</summary>
    List<Vec2> PushedOut()
    {
        var golf = OcmPlanRenderer.GolfPoints(_layers).DistinctBy(p => ((int)Math.Floor(p.X / 16), (int)Math.Floor(p.Z / 16))).ToList();
        var out_ = golf.SelectMany(p => Enumerable.Range(0, 16).Select(i => p + new Vec2(Math.Cos(i * Math.PI / 8), Math.Sin(i * Math.PI / 8)) * LandMetres))
            .DistinctBy(p => ((int)Math.Floor(p.X / 20), (int)Math.Floor(p.Z / 20)));
        return out_.Where(p => golf.All(g => Vec2.Distance(p, g) > LandMetres - 12)).ToList();
    }

    // ---- shapes ---------------------------------------------------------------------------------------------------

    sealed record Masks(PageMask Land, PageMask Fairway, PageMask Mown, PageMask Greens, PageMask Sand, PageMask Tees, PageMask Water);

    Masks Shape(PageShapes on)
    {
        var greens = on.MaskOf(_layers.Greens.Where(g => on.Near(g, 60)));
        var merged = ShapeMerger.Merge(_layers.Fairways.Where(f => on.Near(f, 40)).Select(f => (IReadOnlyList<Vec2>)f).ToList(), [], [], closeRadius: 0.3, smooth: 0.6, cell: 1);
        var fairway = on.MaskOf(merged, holes: true).Or(greens.Grow(U(4))).Smooth(U(2));
        var rough = on.MaskOf(_layers.Grass.Where(g => on.Near(g, 40)));
        var rings = _layers.MergedBunkers(_o.MergeBunkers ? Math.Min(BunkerMergeMetres, _o.BunkerMergeMetres) : 1).Where(r => on.Near(r, 60)).ToList();
        // A gap in a bunker is sand too, unless fairway or green shows there.
        var sand = on.MaskOf(rings, holes: true).Or(on.MaskOf(rings).Without(fairway).Without(greens)).Grow(Math.Max(0.75, U(0.8)));
        var spots = _holes.SelectMany(h => h.Tees).ToList();
        _tees = Keep(TeePads(spots.Select(Projection.Map)));
        var tees = PageMask.Of(Page, _tees);
        var ponds = on.Ponds(ReachMetres, leastCreek: 1.6f);

        using (var b = new SKPathBuilder())
        {
            foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2)) b.AddPoly(LineOf(h).ToArray(), close: false);
            _lines = Keep(b.Detach());
        }
        // On a course with no holes the land follows whatever is drawn.
        var golf = fairway.Or(rough).Or(sand).Or(tees).Or(on.Discs(OcmPlanRenderer.GolfPoints(_layers).Select(p => (Projection.Map(p), 2f))));
        var land = _shaped is { } shaped ? PageMask.Of(Page, Moved(shaped.On, shaped.Land)) : golf.Grow(U(LandMetres + ClosingMetres)).Shrink(U(ClosingMetres));
        land = land.Without(on.Boxes(Side(NorthBox, LetteringOnRight), Side(TitleBox, LetteringOnRight)));
        _land = Keep(land.Outline(400, double.MaxValue));   // no holes in the island
        land = PageMask.Of(Page, _land);

        _apron = Keep(fairway.Outline(4, double.MaxValue));
        _fairway = Keep(HandDrawn(fairway.Outline(4, 4), 0.42f, 41));
        _rough = Keep(rough.Outline(4, 4));
        _greens = Keep(greens.Outline());
        _sand = Keep(sand.Outline());
        _ponds = Keep(HandDrawn(ponds.Outline(1, 2), 0.3f, 43));
        return new Masks(land, fairway, fairway.Or(rough), greens, sand, tees, ponds);
    }

    List<SKPoint> LineOf(HoleLayout h)
    {
        var pts = h.Route.Select(Projection.Map).ToList();
        if (h.Hole.Pins.Count > 0) pts[^1] = Projection.Map(h.Hole.Pins[0]);
        return pts;
    }

    /// <summary>A small wander along an outline, as a pen held by hand makes; the seed keeps it the same every time.</summary>
    static SKPath HandDrawn(SKPath outline, float wander, int seed)
    {
        var random = new Random(seed);
        using var b = new SKPathBuilder { FillType = outline.FillType };
        foreach (var ring in RingsOf(outline))
        {
            int n = ring.Count;
            var push = Enumerable.Range(0, n).Select(_ => new SKPoint(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f)).ToArray();
            SKPoint At(int i)
            {
                SKPoint a = push[(i + n - 1) % n], c = push[i], d = push[(i + 1) % n];
                return new(ring[i].X + (a.X + c.X + d.X) * wander, ring[i].Y + (a.Y + c.Y + d.Y) * wander);
            }
            b.AddPoly(Enumerable.Range(0, n).Select(At).ToArray(), close: true);
        }
        outline.Dispose();
        return b.Detach();
    }

    internal static IEnumerable<List<SKPoint>> RingsOf(SKPath path)
    {
        var rings = new List<List<SKPoint>>();
        using var it = path.CreateRawIterator();
        var p = new SKPoint[4];
        for (var verb = it.Next(p); verb != SKPathVerb.Done; verb = it.Next(p))
            if (verb == SKPathVerb.Move) rings.Add([p[0]]); else if (verb == SKPathVerb.Line) rings[^1].Add(p[1]);
        return rings.Where(r => r.Count >= 3);
    }

    /// <summary>Rounded, slightly uneven teeing grounds. The file has tee spots, not outlines, so their size is a stand-in.</summary>
    SKPath TeePads(IEnumerable<SKPoint> spots)
    {
        float a = Math.Max(4.6f, (float)U(9)), c = a * 0.78f;
        var random = new Random(17);
        using var b = new SKPathBuilder();
        foreach (var at in spots)
            b.AddPoly(Enumerable.Range(0, 12).Select(i => { float r = 0.88f + 0.24f * random.NextSingle(), t = i * MathF.Tau / 12; return new SKPoint(at.X + a * r * MathF.Cos(t), at.Y + c * r * MathF.Sin(t)); }).ToArray(), close: true);
        return b.Detach();
    }

    static readonly SKColor[] Leaves = [SKColor.Parse("#403E22"), SKColor.Parse("#5C582C"), SKColor.Parse("#2C2C1C"), SKColor.Parse("#766C38")];
    readonly List<(SKPath Dabs, SKColor Leaf)> _trees;

    /// <summary>
    /// Each placed tree as a clump of dark dabs. Bushes are never drawn as trees. Dabs lie in bands, the lower page over the
    /// upper, and trees nearer together than ink can show share a clump.
    /// </summary>
    List<(SKPath, SKColor)> InkedClumps(List<SKPoint> trees)
    {
        float crown = Math.Max(1.8f, (float)U(5.2)), apart = crown * 0.6f;
        var drawn = trees.DistinctBy(p => ((int)(p.X / apart), (int)(p.Y / apart))).ToList();
        var random = new Random(29);
        var bands = new List<(SKPath, SKColor)>();
        foreach (var band in drawn.Chunk(40))
        {
            var dabs = Leaves.Select(_ => new SKPathBuilder()).ToArray();
            foreach (var at in band)
                for (int k = 0; k < 9; k++)
                {
                    float d = crown * MathF.Sqrt(random.NextSingle()) * 0.8f, u = random.NextSingle() * MathF.Tau, r = crown * (0.28f + 0.18f * random.NextSingle());
                    float x = at.X + d * MathF.Cos(u), y = at.Y + d * MathF.Sin(u);
                    dabs[random.Next(dabs.Length)].AddPoly(Enumerable.Range(0, 8).Select(i =>
                    {
                        float s = r * (0.7f + 0.55f * random.NextSingle()), t = i * MathF.Tau / 8;
                        return new SKPoint(x + s * MathF.Cos(t), y + s * MathF.Sin(t));
                    }).ToArray(), close: true);
                }
            for (int i = 0; i < dabs.Length; i++) { bands.Add((dabs[i].Detach(), Leaves[i])); dabs[i].Dispose(); }
        }
        return bands;
    }

    // ---- contours -------------------------------------------------------------------------------------------------

    /// <summary>Contours in metres, every fifth heavier, at the first interval giving few enough over the land shown.</summary>
    (double, int) TraceContours(Heightfield field, double[] heights, double sea, PageMask land)
    {
        int w = field.Width, h = field.Height;
        var smooth = Array.ConvertAll(heights, v => (float)v);
        ShapeMerger.Blur(smooth, w, h, 1.2);
        // The blur fades towards the grid's rim, which lies off the page.
        var z = Array.ConvertAll(smooth, v => (double)v);
        var on = new bool[z.Length]; var reach = new bool[z.Length];
        var wide = land.Grow(40);
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                var p = Projection.Map(field.CellCentre(x, y));
                if (p.X < -20 || p.Y < -20 || p.X > PageW + 20 || p.Y > PageH + 20) continue;
                int i = y * w + x;
                on[i] = land.Has(p);
                reach[i] = on[i] || wide.Has(p);
            }
        });
        double lo = double.MaxValue, hi = double.MinValue;
        for (int i = 0; i < z.Length; i++) if (on[i] && heights[i] > sea) { lo = Math.Min(lo, heights[i]); hi = Math.Max(hi, heights[i]); }
        if (lo > hi) return (Intervals[0], 0);
        double step = Intervals.FirstOrDefault(s => (hi - lo) / s <= MostContours, Intervals[^1]);
        int first = (int)Math.Floor(Math.Max(lo - 5 * step, sea) / step) + 1, last = (int)Math.Floor((hi + 5 * step) / step);
        var levels = new List<(List<SKPoint>, bool)>[Math.Max(0, last - first + 1)];
        Parallel.For(0, levels.Length, i => levels[i] = MarchingSquares.Trace(field, z, reach, (first + i) * step).Where(l => l.Count >= 6)
            .Select(l => (l.Select(Projection.Map).ToList(), (first + i) % 5 == 0)).ToList());
        _contours.AddRange(levels.SelectMany(l => l));
        return (step, (int)Math.Round((hi - lo) / 0.3048));
    }

    // ---- the clubhouse --------------------------------------------------------------------------------------------

    /// <summary>
    /// The corners of the first clubhouse near play: a ready-made building, or one put together from modular pieces, whose
    /// outline is the box round its walls. The file holds no building sizes, so the outline is an estimate either way.
    /// </summary>
    public static IReadOnlyList<Vec2>? FindClubhouse(CourseModel course, CourseLayers layers)
    {
        bool Close(PlacedObject o) => layers.DistanceToPlay(o.Position) < 200;
        if (course.PlacedObjects.FirstOrDefault(o => o.AssetPath.Contains("/Clubhouses/", StringComparison.OrdinalIgnoreCase) && Close(o)) is { } whole)
            return Box([whole.Position], whole.Yaw, 20 * whole.Scale, 11 * whole.Scale);
        const string pack = "/ModularPacks/";
        if (course.PlacedObjects.FirstOrDefault(o => o.AssetPath.Contains(pack) && o.AssetPath[(o.AssetPath.LastIndexOf('/') + 1)..].Contains("Clubhouse") && Close(o)) is not { } main) return null;
        string set = main.AssetPath[..main.AssetPath.LastIndexOf('/')];
        var pieces = course.PlacedObjects.Where(o => o.AssetPath.StartsWith(set) && Vec2.Distance(o.Position, main.Position) < 45).Select(o => o.Position).ToList();
        // The box that wraps the pieces most tightly, a wall's thickness and a little roof beyond their middles.
        return pieces.Count == 1 ? Box(pieces, main.Yaw, 20, 11)
            : Enumerable.Range(0, 45).Select(i => Box(pieces, i * 2, 5, 5)).MinBy(b => Vec2.Distance(b[0], b[1]) * Vec2.Distance(b[1], b[2]));
    }

    static IReadOnlyList<Vec2> Box(List<Vec2> round, double yaw, double along, double across)
    {
        double t = yaw * Math.PI / 180;
        Vec2 a = new(Math.Cos(t), -Math.Sin(t)), c = new(Math.Sin(t), Math.Cos(t));
        double A(Vec2 p) => p.X * a.X + p.Z * a.Z; double C(Vec2 p) => p.X * c.X + p.Z * c.Z;
        double a0 = round.Min(A) - along, a1 = round.Max(A) + along, c0 = round.Min(C) - across, c1 = round.Max(C) + across;
        return [a * a0 + c * c0, a * a1 + c * c0, a * a1 + c * c1, a * a0 + c * c1];
    }

    /// <summary>Where the clubhouse's label goes: the nearest spot off the golf, its pointer crossing no green, tee, sand or number.</summary>
    (SKPoint, SKTextAlign, SKPoint, SKPoint)? PlaceCallout(Masks m)
    {
        if (_clubhouse is null) return null;
        var house = _clubhouse.Select(Projection.Map).ToArray();
        var mid = new SKPoint(house.Average(p => p.X), house.Average(p => p.Y));
        float wide = LayeredWoodRenderer.Width(CalloutText, _face, CalloutSize, 0, 400);
        double least = double.MaxValue; (SKPoint, SKTextAlign, SKPoint, SKPoint)? best = null;
        for (int turn = 0; turn < 360; turn += 6)
            for (float far = 50; far <= 420; far += 10)
            {
                float dx = MathF.Cos(turn * MathF.PI / 180), dy = MathF.Sin(turn * MathF.PI / 180);
                var end = new SKPoint(mid.X + dx * far, mid.Y + dy * far);
                bool right = dx >= 0;
                var box = new SKRect(right ? end.X + 4 : end.X - 4 - wide, end.Y - 13, right ? end.X + 4 + wide : end.X - 4, end.Y + 13);
                var spots = Enumerable.Range(0, 9).SelectMany(i => new[] { box.Top, box.MidY, box.Bottom }.Select(y => new SKPoint(box.Left + box.Width * i / 8, y))).ToList();
                if (!spots.TrueForAll(IsOpen)) continue;
                double cost = far;
                foreach (var p in spots)
                {
                    if (_numberSpots.Values.Any(q => SKPoint.Distance(p, q) < 14)) cost += 400;
                    if (m.Mown.DistanceTo(p) < 5 || m.Sand.DistanceTo(p) < 4 || m.Tees.DistanceTo(p) < 5) cost += 400;
                    else if (_land.Contains(p.X, p.Y)) cost += 9;   // it reads best on the paper
                }
                for (float along = 12; along < far; along += 3)
                {
                    var p = new SKPoint(mid.X + dx * along, mid.Y + dy * along);
                    if (m.Greens.DistanceTo(p) < 3 || m.Tees.DistanceTo(p) < 3 || m.Sand.DistanceTo(p) < 2) cost += 60;
                    else if (m.Fairway.Has(p)) cost += 12;
                    if (_numberSpots.Values.Any(q => SKPoint.Distance(p, q) < 12)) cost += 60;
                }
                if (cost >= least) continue;
                least = cost;
                best = (new SKPoint(right ? box.Left : box.Right, end.Y + CalloutSize * 0.34f), right ? SKTextAlign.Left : SKTextAlign.Right, new SKPoint(mid.X + dx * 7, mid.Y + dy * 7), end);
            }
        return least < 400 ? best : null;
    }

    // ---- hole numbers ---------------------------------------------------------------------------------------------

    /// <summary>Numbers stand beside their own line of play, on the fairway where they can, clear of greens, sand, tees and each other.</summary>
    void PlaceNumbers(Masks m)
    {
        var lines = _layers.Holes.Where(h => h.Route.Count >= 2).Select(h => (h.Hole.Number, Points: LineOf(h))).OrderBy(l => l.Number).ToList();
        foreach (var (number, pts) in lines)
        {
            double least = double.MaxValue; SKPoint best = default;
            foreach (float push in new[] { 1f, 1.7f })
                for (float share = 0.16f; share <= 0.861f; share += 0.0115f)
                    foreach (int side in new[] { -1, 1 })
                    {
                        SKPoint on = OcmPlanRenderer.Along(pts, share), next = OcmPlanRenderer.Along(pts, share + 0.02f);
                        float len = Math.Max(0.01f, SKPoint.Distance(on, next)), aside = side * push * (number > 9 ? 9.4f : 7.4f);
                        var p = new SKPoint(on.X - (next.Y - on.Y) / len * aside, on.Y + (next.X - on.X) / len * aside);
                        double cost = Math.Abs(share - 0.55) * 1.2 + (push > 1 ? 0.6 : 0) + (m.Fairway.Has(p) ? 0 : 0.5);
                        float half = number > 9 ? 10.5f : 7;
                        foreach (var mask in new[] { m.Greens, m.Sand, m.Tees, m.Water }) cost += 2.5 * Math.Max(0, 1 - mask.DistanceTo(p) / half);
                        cost += 4 * _numberSpots.Values.Count(q => SKPoint.Distance(p, q) < 25);
                        cost += 1.5 * lines.Count(l => l.Number != number && Nearest(p, l.Points) < 11);
                        if (Nearest(p, pts) < 5.5f) cost += 1;
                        if (cost < least) (least, best) = (cost, p);
                    }
            _numberSpots[number] = best;
        }
    }

    static float Nearest(SKPoint p, List<SKPoint> pts) => pts.Zip(pts.Skip(1)).Min(s => StrantzPlanRenderer.ToSegment(p, s.First, s.Second));

    // ---- drawing --------------------------------------------------------------------------------------------------

    static SKPaint Fill(SKColor c) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Fill };
    static SKPaint Pen(SKColor c, float w) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = w, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
    static SKColor Alpha(SKColor c, double strength) => c.WithAlpha((byte)Math.Clamp(strength * 255, 0, 255));

    /// <summary>Draws the sheet. A PDF takes the painting as a picture, under vector lines of play and lettering.</summary>
    public void Draw(SKCanvas canvas, bool paintingAsImage = false)
    {
        if (paintingAsImage)
        {
            const float scale = 3;
            using var surface = SKSurface.Create(new SKImageInfo((int)(PageW * scale), (int)(PageH * scale)));
            surface.Canvas.Scale(scale);
            DrawPainting(surface.Canvas);
            using var shot = surface.Snapshot();
            using var jpeg = shot.Encode(SKEncodedImageFormat.Jpeg, 90);
            using var picture = SKImage.FromEncodedData(jpeg);
            canvas.DrawImage(picture, new SKRect(0, 0, PageW, PageH), new SKSamplingOptions(SKCubicResampler.Mitchell));
        }
        else DrawPainting(canvas);
        using (var line = Pen(Alpha(Line, 0.85), 1.3f)) canvas.DrawPath(_lines, line);
        DrawSheet(canvas);
    }

    void DrawPainting(SKCanvas canvas)
    {
        var page = new SKRect(0, 0, PageW, PageH);
        var smooth = new SKSamplingOptions(SKCubicResampler.Mitchell);
        canvas.DrawImage(_paint.Ground, page, smooth);

        // Contour ink, and the sea, fade out with the land.
        void Faded(SKImage strength, Action draw)
        {
            canvas.SaveLayer(page, null);
            draw();
            using var keep = new SKPaint { BlendMode = SKBlendMode.DstIn };
            canvas.DrawImage(strength, page, smooth, keep);
            canvas.Restore();
        }
        Faded(_paint.InkStrength, () => DrawContours(canvas, ContourInk, 0.8, 1));
        if (HasSea) Faded(_paint.Fade, () => DrawWater(canvas, _sea));

        Shape(canvas, _fairway, _paint.Turf, "#2B3A1C", 1.3f, 0.85, shadow: 3, unshaded: _apron, detail: () => DrawContours(canvas, TurfContour, 0.68, 0.85));
        if (HasWater) DrawWater(canvas, _ponds);
        Shape(canvas, _tees, _paint.Tee, "#10281A", 1, 0.85, shadow: 1.3f);
        Shape(canvas, _greens, _paint.Green, "#4B6A22", 1, 0.85);
        Shape(canvas, _sand, _paint.Sand, "#4A4334", 0.8f, 0.85, shadow: 1.3f);
        DrawPaths(canvas);
        foreach (var (dabs, leaf) in _trees)
        {
            using var fill = Fill(leaf); using var edge = Pen(SKColor.Parse("#1C1A10"), 0.55f);
            canvas.DrawPath(dabs, fill); canvas.DrawPath(dabs, edge);
        }
        DrawClubhouse(canvas);
    }

    void DrawContours(SKCanvas canvas, SKColor ink, double minor, double major)
    {
        foreach (bool heavy in new[] { false, true })
        {
            using var b = new SKPathBuilder();
            foreach (var (line, _) in _contours.Where(c => c.Major == heavy)) b.AddPoly(line.ToArray(), close: SKPoint.Distance(line[0], line[^1]) < U(3));
            using var path = b.Detach(); using var pen = Pen(Alpha(ink, heavy ? major : minor), heavy ? 0.77f : 0.5f);
            canvas.DrawPath(path, pen);
        }
    }

    /// <summary>A flat painted shape with a dark pen edge just inside it, over a soft shadow that stays off <paramref name="unshaded"/> (the rough inside a fairway).</summary>
    static void Shape(SKCanvas canvas, SKPath path, SKImage paint, string edge, float width, double strength, float shadow = 0, SKPath? unshaded = null, Action? detail = null)
    {
        if (path.IsEmpty) return;
        if (shadow > 0)
        {
            using var dark = Fill(Alpha(SKColors.Black, 0.75)); dark.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, shadow);
            canvas.Save();
            if (unshaded is not null) canvas.ClipPath(unshaded, SKClipOperation.Difference, antialias: true);
            canvas.DrawPath(path, dark);
            canvas.Restore();
        }
        canvas.Save();
        canvas.ClipPath(path, antialias: true);
        using (var shader = PaintedLand.Lay(paint)) using (var fill = new SKPaint { Shader = shader }) canvas.DrawRect(0, 0, PageW, PageH, fill);
        detail?.Invoke();
        using (var pen = Pen(Alpha(SKColor.Parse(edge), strength), width * 2)) canvas.DrawPath(path, pen);
        canvas.Restore();
    }

    void DrawWater(SKCanvas canvas, SKPath water) => Shape(canvas, water, _paint.Water, "#27506F", 0.9f, 0.9, shadow: 1);

    void DrawPaths(SKCanvas canvas)
    {
        if (!_o.ShowPaths) return;
        foreach (var (ribbons, least) in new[] { (_layers.Paths, 2f), (_layers.Roads, 3f) })
        {
            var drawn = _layers.TrimToPlay(ribbons, _o.PathReachMetres).Select(r => (Path: Projection.Path(r.Points, false), Width: Math.Max(least, (float)U(r.Width) * 0.8f))).ToList();
            foreach (var (path, width) in drawn) { using var s = Pen(SKColor.Parse("#58422E"), width + 1.6f); canvas.DrawPath(path, s); }
            foreach (var (path, width) in drawn) { using var s = Pen(SKColor.Parse("#EEDEBE"), width); canvas.DrawPath(path, s); path.Dispose(); }
        }
    }

    void DrawClubhouse(SKCanvas canvas)
    {
        if (_clubhouse is null) return;
        var c = _clubhouse.Select(Projection.Map).ToArray();
        using (var shadow = Fill(Alpha(SKColors.Black, 0.6))) { shadow.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2); Poly(shadow); }
        using (var roof = Fill(SKColor.Parse("#5B3A2C"))) Poly(roof);
        using (var edge = Pen(SKColor.Parse("#1D120C"), 1)) Poly(edge);
        static SKPoint Mid(SKPoint a, SKPoint b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);
        var (from, to) = SKPoint.Distance(c[0], c[1]) >= SKPoint.Distance(c[1], c[2]) ? (Mid(c[1], c[2]), Mid(c[3], c[0])) : (Mid(c[0], c[1]), Mid(c[2], c[3]));
        using var ridge = Pen(SKColor.Parse("#8D6650"), 0.7f);
        canvas.DrawLine(from, to, ridge);

        void Poly(SKPaint paint)
        {
            using var b = new SKPathBuilder(); b.AddPoly(c, close: true); using var p = b.Detach();
            canvas.DrawPath(p, paint);
        }
    }
}
