using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// FairwayFrame: the course on warm parchment, its dunes softly shaded and fading into bare paper, inspired by FairwayFrame's
/// course prints. Muted olive fairways, dark greens, stippled bunkers and slate water, a dashed line of play from a numbered
/// disc behind each back tee, the name in spaced capitals above and the scorecard below. 18 × 24 in, upright; page units are
/// 1/100 in. Everything is drawn from the course file; none of the original artwork is used. Laid out here, the ground is
/// worked out in FairwayFrameRenderer.Land.cs and the page drawn in FairwayFrameRenderer.Sheet.cs.
/// </summary>
public sealed partial class FairwayFrameRenderer : IDisposable
{
    public const float PageW = 1800, PageH = 2400;
    public const string StyleCredit = "Inspired by FairwayFrame";
    public const float DiscRadius = 21;

    /// <summary>Gap (m) up to which bunker pieces join, unless the course's Bunker merge is smaller.</summary>
    const double BunkerMergeMetres = 4;
    /// <summary>The most page units to a metre, so a course of a few holes keeps its marks in proportion.</summary>
    const float LargestScale = 1.6f;
    /// <summary>How far outlines are rounded, in the mask's half units.</summary>
    const double Soft = 3.5;
    /// <summary>Where the golf may stand, and the wider area its ground may fade out over.</summary>
    static readonly SKRect GolfBox = new(140, 395, 1660, 1925), LandBox = new(78, 300, 1722, 2004);

    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly ScorecardMapOptions _o;
    readonly List<Hole> _holes;
    readonly SKTypeface _serif, _italic, _sans, _medium;
    readonly List<SKPath> _paths = [];

    public SKSize Page { get; } = new(PageW, PageH);
    public MapProjection Projection { get; }
    /// <summary>Where each hole's number stands, by its back tee.</summary>
    public IReadOnlyDictionary<int, SKPoint> NumberSpots => _numbers;
    /// <summary>The middle of the compass: the corner of the map with the most room.</summary>
    public SKPoint CompassSpot { get; }
    public bool HasSea => !_seaMask.IsEmpty;
    public bool HasWater { get; }

    readonly SKPath _fairways, _collars, _greens, _sand, _water, _scrub, _tees, _teesInside, _sea;
    readonly PageMask _golf, _seaMask;
    readonly List<(int Number, List<SKPoint> Line)> _play;
    readonly List<List<SKPoint>> _tracks;
    readonly Dictionary<int, SKPoint> _numbers = [];

    public FairwayFrameRenderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options;
        _holes = course.Holes.OrderBy(h => h.Number).ToList();
        _serif = OcmPlanRenderer.Variable("lora", "Lora[wght].ttf", 400, "Georgia", SKFontStyle.Normal);
        _italic = OcmPlanRenderer.Variable("lora", "Lora-Italic[wght].ttf", 400, "Georgia", SKFontStyle.Italic);
        SKTypeface Sans(float weight) => OcmPlanRenderer.Variable("homeprint", "Inter[opsz,wght].ttf", weight, "Segoe UI", SKFontStyle.Normal);
        _sans = Sans(400); _medium = Sans(500);

        var golfPoints = OcmPlanRenderer.GolfPoints(layers);
        Projection = Fit(golfPoints);
        _play = layers.Holes.Where(h => h.Route.Count >= 2).OrderBy(h => h.Hole.Number).Select(LineOfPlay).ToList();

        var on = new PageShapes(layers, Projection, Page);
        // Practice greens are left off: a hole's green is the one its line of play ends on.
        var ends = layers.Holes.Where(h => h.Route.Count >= 2).Select(h => h.Route[^1]).ToList();
        var greens = on.MaskOf(layers.Greens.Where(g => ends.Count == 0 ? g.Count >= 3 : ends.Any(e => Geometry.Contains(g, e) || g.Any(p => Vec2.Distance(p, e) < 15)))).Smooth(U(0.6));
        var fairways = on.MaskOf(ShapeMerger.Merge(layers.Fairways.Where(f => on.Near(f, 40)).Select(f => (IReadOnlyList<Vec2>)f).ToList(), [], [], closeRadius: 0.3, smooth: 0.6, cell: 1), holes: true).Smooth(U(0.8));
        var rings = layers.MergedBunkers(options.MergeBunkers ? Math.Min(BunkerMergeMetres, options.BunkerMergeMetres) : 1).Where(r => on.Near(r, 60)).ToList();
        // A gap in a bunker is sand too, unless fairway or green shows there.
        var sand = on.MaskOf(rings, holes: true).Or(on.MaskOf(rings).Without(fairways)).Without(greens);
        var ponds = on.Ponds(60, leastCreek: 3);
        HasWater = !ponds.IsEmpty;
        var lines = on.Bands(layers.Holes.Where(h => h.Route.Count >= 2).Select(h => new Ribbon([h.BackTee, .. h.Route.Skip(1)], 20)), 1);
        _golf = fairways.Or(greens).Or(sand).Or(lines);
        // A file with no holes, fairways or greens still gets the ground its shapes stand on.
        if (_golf.IsEmpty) _golf = on.Discs(golfPoints.Select(p => (Projection.Map(p), (float)U(8))));

        _fairways = Keep(fairways.Outline(Area(60), 4, Soft));
        _collars = Keep(greens.Grow(U(3.4)).Smooth(U(1)).Outline(4, 4, Soft));
        _greens = Keep(greens.Outline(4, 4, Soft));
        _sand = Keep(sand.Outline(Area(12), 4, 1.8));
        _water = Keep(ponds.Outline(6, 6, Soft));

        // Planting near the golf runs together into faint patches that keep off it.
        var spots = PlantSpots.On(course, Projection, HurdzanStyleRenderer.StableSeed(course.Name ?? "") + 81, PlantKind.Tree, PlantKind.Bush)
            .Where(p => LandBox.Contains(p.At)).Select(p => (p.At, (float)U(4))).ToList();
        _scrub = Keep(spots.Count == 0 ? new SKPath() : on.Discs(spots).Grow(U(6)).Shrink(U(6)).Without(fairways.Or(greens).Grow(U(3))).Without(sand.Grow(U(1.5))).Without(ponds)
            .And(_golf.Grow(U(65))).Smooth(U(1.5)).Outline(Area(20), Area(20), 2));
        _tracks = layers.TrimToPlay(layers.Roads.Concat(layers.Paths), 45).Select(r => r.Points.Select(Projection.Map).ToList()).Where(l => Length(l) >= U(12)).ToList();

        _tees = Keep(TeePads(0.75f)); _teesInside = Keep(TeePads(-0.75f));
        var teeMask = PageMask.Of(Page, _tees);
        var drawn = fairways.Or(greens).Or(sand).Or(teeMask);
        PlaceNumbers(drawn, greens);
        CompassSpot = CompassCorner(drawn.Or(lines));

        SurveyGround();
        _seaMask = SeaOnPage(on);
        _sea = Keep(_seaMask.Outline(SmallestSea, SmallestSea / 4, 3));
    }

    public void Dispose()
    {
        foreach (var p in _paths) p.Dispose();
        _serif.Dispose(); _italic.Dispose(); _sans.Dispose(); _medium.Dispose();
    }

    SKPath Keep(SKPath path) { _paths.Add(path); return path; }
    double U(double metres) => metres * Projection.PointsPerMetre;
    double Area(double squareMetres) => squareMetres * Projection.PointsPerMetre * Projection.PointsPerMetre;

    /// <summary>The turn, north never more than 90° from up, that draws the course largest; a smaller turn wins a near thing.</summary>
    MapProjection Fit(IReadOnlyList<Vec2> golf)
    {
        var turns = _o.AutoRotate ? Enumerable.Range(-45, 91).Select(i => i * 2.0) : [0.0];
        var best = turns.Select(t => (Turn: t, At: MapProjection.Fit(golf, GolfBox, MapProjection.NorthUpRotation + t, 1.0)))
            .MaxBy(f => f.At.PointsPerMetre * (1 - 0.0006 * Math.Abs(f.Turn))).At;
        return CourseFit.Capped(best, new SKPoint(GolfBox.MidX, GolfBox.MidY), LargestScale);
    }

    /// <summary>From the back tee by the turns to the green.</summary>
    (int, List<SKPoint>) LineOfPlay(HoleLayout h)
    {
        var end = h.Route[^1];
        return (h.Hole.Number, h.Route.Skip(1).SkipLast(1).Where(p => h.Hole.Par > 3 && Vec2.Distance(p, end) > 30).Prepend(h.BackTee).Append(end).Select(Projection.Map).ToList());
    }

    /// <summary>A rounded pad at every tee, looking down the hole. The file has tee spots, not outlines, so their size is a stand-in.</summary>
    SKPath TeePads(float grow)
    {
        static float Squarer(float v) => MathF.Sign(v) * MathF.Pow(MathF.Abs(v), 0.62f);
        float a = Math.Max((float)U(7), 9.5f) + grow, c = Math.Max((float)U(4), 5.4f) + grow;
        using var b = new SKPathBuilder { FillType = SKPathFillType.Winding };
        foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2))
            foreach (var tee in h.Hole.Tees)
            {
                SKPoint at = Projection.Map(tee), on = Unit(Projection.Map(h.Route[1]) - at);
                b.AddPoly(Enumerable.Range(0, 32).Select(i =>
                {
                    float x = a * Squarer(MathF.Cos(i * MathF.Tau / 32)), y = c * Squarer(MathF.Sin(i * MathF.Tau / 32));
                    return new SKPoint(at.X + on.X * x - on.Y * y, at.Y + on.Y * x + on.X * y);
                }).ToArray(), close: true);
            }
        return b.Detach();
    }

    /// <summary>Each number just behind its back tee, swung round or moved out to keep clear of the other numbers and the golf.</summary>
    void PlaceNumbers(PageMask drawn, PageMask greens)
    {
        const float r = DiscRadius;
        foreach (var (_, line) in _play)
        {
            SKPoint tee = line[0], back = Unit(line[0] - line[1]); var best = tee; float least = float.MaxValue;
            foreach (float off in new[] { r + 13, r + 20, r + 30, r + 44, r + 60 })
                for (int turn = -170; turn <= 180; turn += 10)
                {
                    float a = turn * MathF.PI / 180;
                    var p = new SKPoint(tee.X + (back.X * MathF.Cos(a) - back.Y * MathF.Sin(a)) * off, tee.Y + (back.X * MathF.Sin(a) + back.Y * MathF.Cos(a)) * off);
                    if (p.X < 85 + r || p.X > PageW - 85 - r || p.Y < 350 || p.Y > 1985) continue;
                    float cost = Math.Abs(turn) * 0.11f + off * 0.22f
                        + 1000 * _numbers.Values.Sum(o => Math.Max(0, 2 * r + 5 - SKPoint.Distance(p, o)))
                        + 45 * Math.Max(0, r + 4 - drawn.DistanceTo(p)) / r + (greens.DistanceTo(p) < r + 5 ? 55 : 0)
                        + 20 * _play.Count(o => ToLine(p, o.Line) < r + 2);
                    if (cost < least) (least, best) = (cost, p);
                }
            _numbers[_play.First(p => p.Line == line).Number] = best;
        }
    }

    /// <summary>The corner of the map with the most room; top right on a near thing.</summary>
    SKPoint CompassCorner(PageMask taken)
    {
        SKPoint[] corners = [new(1612, 356), new(188, 356), new(1612, 1890), new(188, 1890)];
        float Room(SKPoint c) => Math.Min(150, Math.Min(taken.DistanceTo(c), _numbers.Values.Select(n => SKPoint.Distance(n, c) - DiscRadius).DefaultIfEmpty(1000).Min()));
        return corners.MaxBy(c => Room(c) + (c == corners[0] ? 8 : 0));
    }

    static SKPoint Unit(SKPoint v) => v.Length < 1e-4f ? new SKPoint(1, 0) : new SKPoint(v.X / v.Length, v.Y / v.Length);
    static float Length(List<SKPoint> line) => line.Zip(line.Skip(1), SKPoint.Distance).Sum();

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
