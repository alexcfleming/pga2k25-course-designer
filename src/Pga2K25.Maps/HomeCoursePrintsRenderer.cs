using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// Home Course Prints: a flat, quiet wall print of the course, inspired by homecourseprints.com. Cream paper in a thin
/// frame, the land in pale green, fairways, greens, sand, woods and water as plain shapes, a dashed line of play a hole
/// with its number at the back tee, then the title and a scorecard. 12 × 16 in, upright or wide, whichever draws the
/// course larger; page units are 1/100 in. Everything is drawn from the course file; none of the original artwork is
/// used. Laid out here, drawn in HomeCoursePrintsRenderer.Sheet.cs.
/// </summary>
public sealed partial class HomeCoursePrintsRenderer : IDisposable
{
    public const float LongSide = 1600, ShortSide = 1200;
    public const string StyleCredit = "Inspired by Home Course Prints";

    /// <summary>Gap (m) up to which bunker pieces join, unless the course's Bunker merge is smaller.</summary>
    const double BunkerMergeMetres = 4;
    /// <summary>The most page units to a metre, so a course of a few holes keeps its marks in proportion.</summary>
    const float LargestScale = 1.2f;
    /// <summary>The land is worked out on a plan of its own, half a unit to a metre, with this much room round the golf.</summary>
    const float SiteScale = 0.5f;
    const double SiteRoom = 320;
    /// <summary>The land reaches this far (m) past the lines of play, and fills gaps between holes up to twice the second.</summary>
    const double LandReach = 40, LandGap = 100;
    /// <summary>Where the sea is this near (m), the land runs on to the shore, filling gaps up to twice the second and holes up to the third (sq m), with a band of sea beside it.</summary>
    const double ShoreReach = 100, ShoreGap = 40, ShoreHole = 30000, SeaBand = 42;
    /// <summary>How many times larger the course must draw before north is turned more than 45° from up.</summary>
    const float WorthTurning = 1.08f;
    internal const float BadgeRadius = 11.5f;
    /// <summary>How far, in <see cref="PageMask"/> cells, the broad shapes' corners are softened.</summary>
    const double Soft = 3.5;
    const float BadgeGap = 3.5f;

    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly ScorecardMapOptions _o;
    readonly List<Hole> _holes;
    readonly SKTypeface _display, _regular, _medium, _semibold;
    readonly List<SKPath> _paths = [];

    public SKSize Page { get; }
    public bool Landscape => Page.Width > Page.Height;
    public MapProjection Projection { get; }
    /// <summary>The land's outline: worked out from the golf, not a property line.</summary>
    public IReadOnlyList<List<Vec2>> Land { get; }
    /// <summary>Where each hole's number stands: on its back tee, or just off it where that is crowded.</summary>
    public IReadOnlyDictionary<int, SKPoint> NumberSpots => _numbers;
    public bool HasSea { get; }
    public bool HasWater { get; }
    /// <summary>Trees and bushes standing on the land. Bushes are a paler mass of their own, never drawn as trees.</summary>
    public int TreeCount { get; }
    public int BushCount { get; }

    readonly SKPath _land, _sea, _bushes, _trees, _fairways, _water, _tees, _greens, _sand;
    readonly List<(int Number, List<SKPoint> Line)> _play;
    readonly Dictionary<int, SKPoint> _numbers = [];

    public HomeCoursePrintsRenderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options;
        _holes = course.Holes.OrderBy(h => h.Number).ToList();
        _display = OcmPlanRenderer.Variable("homeprint", "PlayfairDisplay[wght].ttf", 700, "Georgia", SKFontStyle.Bold);
        SKTypeface Sans(float weight, SKFontStyle style) => OcmPlanRenderer.Variable("homeprint", "Inter[opsz,wght].ttf", weight, "Segoe UI", style);
        _regular = Sans(400, SKFontStyle.Normal); _medium = Sans(500, SKFontStyle.Normal); _semibold = Sans(600, SKFontStyle.Bold);

        var bunkers = layers.MergedBunkers(options.MergeBunkers ? Math.Min(BunkerMergeMetres, options.BunkerMergeMetres) : 1);
        (Land, var sea) = Survey(bunkers);
        HasSea = sea.Count > 0;
        (Page, Projection) = Place(Land.Concat(sea).SelectMany(r => r).ToList());

        var on = new PageShapes(layers, Projection, Page);
        var land = on.MaskOf(Land, holes: true);
        _land = Keep(land.Outline(round: Soft));
        _sea = Keep(on.MaskOf(sea, holes: true).Outline(round: Soft));
        var fairways = on.MaskOf(ShapeMerger.Merge(layers.Fairways.Where(f => on.Near(f, 40)).Select(f => (IReadOnlyList<Vec2>)f).ToList(), [], [], closeRadius: 0.3, smooth: 0.6, cell: 1), holes: true).Smooth(U(1.5));
        var greens = on.MaskOf(layers.Greens.Where(g => on.Near(g, 60))).Smooth(U(0.8));
        var rings = bunkers.Where(r => on.Near(r, 60)).ToList();
        // A gap in a bunker is sand too, unless fairway or green shows there.
        var sand = on.MaskOf(rings, holes: true).Or(on.MaskOf(rings).Without(fairways)).Without(greens);
        var ponds = on.Ponds(60, leastCreek: 3);
        HasWater = !ponds.IsEmpty;

        // Planting runs together into masses that stop short of the golf and may lap just over the land's edge.
        var clear = fairways.Or(greens.Grow(U(4))).Or(sand.Grow(U(2))).Or(ponds);
        var ground = land.Grow(U(5));
        (SKPath, int) Mass(PlantKind kind, double radius, double join, double least, double hole)
        {
            var spots = PlantSpots.On(course, Projection, HurdzanStyleRenderer.StableSeed(course.Name ?? "") + 81, kind).Where(p => ground.Has(p.At)).ToList();
            if (spots.Count == 0) return (Keep(new SKPath()), 0);
            var mass = on.Discs(spots.Select(p => (p.At, (float)U(radius)))).Grow(U(join)).Shrink(U(join));
            return (Keep(mass.Without(clear).And(ground).Smooth(U(1.5)).Outline(Area(least), Area(hole), Soft)), spots.Count);
        }
        (_bushes, BushCount) = Mass(PlantKind.Bush, 3, 7, 140, 400);
        (_trees, TreeCount) = Mass(PlantKind.Tree, 6, 11, 60, 1500);

        _fairways = Keep(fairways.Outline(4, 4, Soft));
        _water = Keep(ponds.Outline(6, 6, Soft));
        _greens = Keep(greens.Outline(round: 2));
        _sand = Keep(sand.Outline(2, 4, 1.8));
        _tees = Keep(TeePads());
        _play = layers.Holes.Where(h => h.Route.Count >= 2).OrderBy(h => h.Hole.Number).Select(LineOfPlay).ToList();
        PlaceNumbers(greens, sand);
    }

    public void Dispose()
    {
        foreach (var p in _paths) p.Dispose();
        _display.Dispose(); _regular.Dispose(); _medium.Dispose(); _semibold.Dispose();
    }

    SKPath Keep(SKPath path) { _paths.Add(path); return path; }
    double U(double metres) => metres * Projection.PointsPerMetre;
    double Area(double squareMetres) => squareMetres * Projection.PointsPerMetre * Projection.PointsPerMetre;

    // ---- the land -------------------------------------------------------------------------------------------------

    /// <summary>
    /// The land the holes stand on, and the band of sea beside it. The land is every line of play, fairway, green, bunker and
    /// tee with room round it, the gaps between holes filled, and the edge drawn as long runs with soft corners.
    /// </summary>
    (List<List<Vec2>> Land, List<List<Vec2>> Sea) Survey(List<List<Vec2>> bunkers)
    {
        var golf = OcmPlanRenderer.GolfPoints(_layers);
        Vec2 min = new(golf.Min(p => p.X) - SiteRoom, golf.Min(p => p.Z) - SiteRoom), max = new(golf.Max(p => p.X) + SiteRoom, golf.Max(p => p.Z) + SiteRoom);
        var page = new SKSize((float)(max.X - min.X) * SiteScale, (float)(max.Z - min.Z) * SiteScale);
        var plan = MapProjection.Place(MapProjection.NorthUpRotation, (min + max) * 0.5, SiteScale, new SKPoint(page.Width / 2, page.Height / 2));
        var on = new PageShapes(_layers, plan, page);

        var holes = _layers.Holes.Where(h => h.Route.Count >= 2).ToList();
        var land = on.Bands(holes.Select(h => new Ribbon([h.BackTee, .. h.Route.Skip(1)], LandReach * 2)), 1)
            .Or(on.MaskOf(_layers.Fairways.Where(f => on.Near(f, 40))).Grow(20 * SiteScale))
            .Or(on.MaskOf(_layers.Greens.Where(g => on.Near(g, 60))).Grow(26 * SiteScale))
            .Or(on.MaskOf(bunkers.Where(b => on.Near(b, 60))).Grow(18 * SiteScale))
            .Or(on.Ponds(60, 1).Grow(12 * SiteScale))
            .Or(on.Discs(_course.Holes.SelectMany(h => h.Tees).Select(t => (plan.Map(t), 24 * SiteScale))));
        // A file with no holes, fairways or greens still gets the ground its shapes stand on.
        if (land.IsEmpty) land = on.Discs(golf.Select(p => (plan.Map(p), 24 * SiteScale)));
        land = land.Grow(LandGap * SiteScale).Shrink(LandGap * SiteScale);
        using (var edge = land.Outline(0, double.MaxValue))
        using (var b = new SKPathBuilder())
        {
            foreach (var ring in SitePlanRenderer.RingsOf(edge)) plan.AddPolyline(b, [.. ring.Append(ring[0]).Select(plan.Unmap)], close: true, tolerance: 7 * SiteScale);
            using var runs = b.Detach();
            land = PageMask.Of(page, runs).Smooth(16 * SiteScale);
        }

        var field = OcmPlanRenderer.Ground(_course, plan, page, out var heights);
        var sea = on.MaskOf(OcmPlanRenderer.SeaRings(field, heights, TerrainReplay.DetectSeaLevel(_course) + 0.05), holes: true);
        var beside = sea;
        if (!sea.IsEmpty)
        {
            land = land.Or(land.Grow(ShoreReach * SiteScale).And(sea.Grow(ShoreReach * SiteScale))).Smooth(12 * SiteScale).Grow(ShoreGap * SiteScale).Shrink(ShoreGap * SiteScale);
            // Bare paper shut in between the golf and the shore is land too.
            using (var shut = land.Or(sea).Outline(0, ShoreHole * SiteScale * SiteScale)) land = land.Or(PageMask.Of(page, shut).And(land.Grow(ShoreReach * SiteScale))).Without(sea);
            // Reaching for the shore can touch the far side of a bay: only ground with golf on it is kept.
            using var all = land.Outline(400 * SiteScale * SiteScale, 60 * SiteScale * SiteScale);
            var rings = SitePlanRenderer.RingsOf(all).ToList();
            var spots = golf.Select(plan.Map).ToList();
            var ours = rings.Where(r => spots.Any(p => Inside(r, p))).ToList();
            using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
            foreach (var r in rings.Where(r => ours.Contains(r) || ours.Any(o => Inside(o, r[0])))) b.AddPoly([.. r], close: true);
            using var kept = b.Detach();
            land = PageMask.Of(page, kept);
            beside = sea.And(land.Grow(SeaBand * SiteScale)).Smooth(5 * SiteScale);
            // Slivers too small to draw as sea are left to the land.
            using var wide = beside.Outline(1500 * SiteScale * SiteScale);
            beside = PageMask.Of(page, wide);
            land = land.Or(sea.And(land.Grow(10 * SiteScale)).Without(beside));
        }
        List<List<Vec2>> Rings(PageMask m, double least) { using var o = m.Outline(least * SiteScale * SiteScale, least * SiteScale * SiteScale); return SitePlanRenderer.RingsOf(o).Select(r => r.Select(plan.Unmap).ToList()).ToList(); }
        return (Rings(land, 60), Rings(beside, 1500));
    }

    static bool Inside(List<SKPoint> ring, SKPoint p)
    {
        bool inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            if (ring[i].Y > p.Y != ring[j].Y > p.Y && p.X < (ring[j].X - ring[i].X) * (p.Y - ring[i].Y) / (ring[j].Y - ring[i].Y) + ring[i].X) inside = !inside;
        return inside;
    }

    // ---- fitting the page -----------------------------------------------------------------------------------------

    /// <summary>The way up that draws the course larger, unless one is asked for; wide on a tie.</summary>
    (SKSize, MapProjection) Place(IReadOnlyList<Vec2> land)
    {
        // The hull's worth of points is all a fit needs.
        var points = land.GroupBy(p => ((int)Math.Floor(p.X / 8), (int)Math.Floor(p.Z / 8))).Select(g => g.First()).ToList();
        MapProjection On(SKSize page)
        {
            var room = new SKRect(75, 62, page.Width - 75, SheetFor(page).Top);
            var arrow = new SKRect(page.Width - 122, 38, page.Width - 38, 150);
            MapProjection? Turned(IEnumerable<double> turns) => CourseFit.Largest(points, room, p => !arrow.Contains(p), turns, LargestScale);
            if (!_o.AutoRotate) return Turned([0.0]) ?? Plain();
            // North stays within 45° of up unless turning further draws the course clearly larger.
            MapProjection? near = Turned(CourseFit.AllTurns.Where(t => Math.Abs(t) <= 45)), any = Turned(CourseFit.AllTurns);
            return near is not null && near.PointsPerMetre * WorthTurning >= any!.PointsPerMetre ? near : any ?? Plain();
            MapProjection Plain() => CourseFit.Capped(MapProjection.Fit(points, room, MapProjection.NorthUpRotation, 1.0), new SKPoint(room.MidX, room.MidY), LargestScale);
        }
        SKSize wide = new(LongSide, ShortSide), upright = new(ShortSide, LongSide);
        if (_o.Orientation == PageOrientation.Landscape) return (wide, On(wide));
        if (_o.Orientation == PageOrientation.Portrait) return (upright, On(upright));
        MapProjection w = On(wide), u = On(upright);
        return u.PointsPerMetre > w.PointsPerMetre * 1.005f ? (upright, u) : (wide, w);
    }

    // ---- lines of play --------------------------------------------------------------------------------------------

    /// <summary>From the back tee by the turns to the green.</summary>
    (int, List<SKPoint>) LineOfPlay(HoleLayout h)
    {
        var end = h.Route[^1];
        return (h.Hole.Number, h.Route.Skip(1).SkipLast(1).Where(p => h.Hole.Par > 3 && Vec2.Distance(p, end) > 30).Prepend(h.BackTee).Append(end).Select(Projection.Map).ToList());
    }

    /// <summary>A small oval at every tee, looking down the hole. The file has tee spots, not outlines, so their size is a stand-in.</summary>
    SKPath TeePads()
    {
        using var b = new SKPathBuilder { FillType = SKPathFillType.Winding };
        foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2))
            foreach (var tee in h.Hole.Tees)
            {
                SKPoint at = Projection.Map(tee), on = Unit(Projection.Map(h.Route[1]) - at); float a = (float)U(7.5), c = (float)U(4.2);
                b.AddPoly(Enumerable.Range(0, 28).Select(i =>
                {
                    float x = a * MathF.Cos(i * MathF.Tau / 28), y = c * MathF.Sin(i * MathF.Tau / 28);
                    return new SKPoint(at.X + on.X * x - on.Y * y, at.Y + on.Y * x + on.X * y);
                }).ToArray(), close: true);
            }
        return b.Detach();
    }

    static SKPoint Unit(SKPoint v) => v.Length < 1e-4f ? new SKPoint(1, 0) : new SKPoint(v.X / v.Length, v.Y / v.Length);

    /// <summary>Each number on its back tee, or a little behind, beside or ahead of it, clear of the other numbers and, where it can be, of the golf.</summary>
    void PlaceNumbers(PageMask greens, PageMask sand)
    {
        const float r = BadgeRadius;
        foreach (var (number, line) in _play)
        {
            var back = Unit(line[0] - line[1]); var best = line[0]; float least = float.MaxValue;
            foreach (float off in new float[] { 0, 5, 10, 15, 20, 26, 34, 44 })
                foreach (float turn in new float[] { 0, 25, -25, 50, -50, 80, -80, 180 })
                {
                    float a = turn * MathF.PI / 180;
                    var p = new SKPoint(line[0].X + (back.X * MathF.Cos(a) - back.Y * MathF.Sin(a)) * off, line[0].Y + (back.X * MathF.Sin(a) + back.Y * MathF.Cos(a)) * off);
                    if (p.X < 38 + r + 4 || p.Y < 38 + r + 4 || p.X > Page.Width - 38 - r - 4) continue;
                    float cost = off * 0.5f + (turn == 180 ? off * 0.7f : MathF.Abs(turn) * 0.06f)
                        + 1000 * _numbers.Values.Sum(o => Math.Max(0, 2 * r + BadgeGap - SKPoint.Distance(p, o)))
                        + (greens.DistanceTo(p) < r + 2 ? 60 : 0) + (sand.DistanceTo(p) < r * 0.6f ? 12 : 0)
                        + _play.Where(o => o.Number != number).Sum(o => (ToLine(p, o.Line) < r + 2 ? 25 : 0) + (SKPoint.Distance(p, o.Line[0]) < r + 4 ? 6 : 0));
                    if (cost < least) (least, best) = (cost, p);
                }
            _numbers[number] = best;
        }
    }

    static float ToLine(SKPoint p, List<SKPoint> line)
    {
        float best = float.MaxValue;
        for (int i = 1; i < line.Count; i++)
        {
            SKPoint a = line[i - 1], d = line[i] - a; float len2 = d.X * d.X + d.Y * d.Y;
            float t = len2 < 1e-6f ? 0 : Math.Clamp(((p.X - a.X) * d.X + (p.Y - a.Y) * d.Y) / len2, 0, 1);
            best = Math.Min(best, SKPoint.Distance(p, new SKPoint(a.X + d.X * t, a.Y + d.Y * t)));
        }
        return best;
    }
}
