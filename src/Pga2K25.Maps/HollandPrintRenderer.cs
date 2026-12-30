using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// Holland Print: a line drawing in one cream ink on flat dark green, inspired by a print of Holland Country Club,
/// Michigan. Fairways are outlines that run on round their solid greens, bunkers are hairlines and water is a fine check;
/// dots follow each hole, with its number in a ring part way along. The title, the scorecard and the club's logo stand in
/// the corners the course leaves free. 16 × 12 in, wide or upright, whichever draws the course larger; page units are
/// 1/100 in. Everything is drawn from the course file; none of the original artwork is used. Laid out here, drawn in
/// HollandPrintRenderer.Sheet.cs.
/// </summary>
public sealed partial class HollandPrintRenderer : IDisposable
{
    public const float LongSide = 1600, ShortSide = 1200;
    public const string StyleCredit = "Inspired by a print of Holland Country Club, Michigan";

    /// <summary>Gap (m) up to which bunker pieces join, unless the course's Bunker merge is smaller.</summary>
    const double BunkerMergeMetres = 4;
    /// <summary>The most page units to a metre, so a course of a few holes keeps its marks in proportion.</summary>
    const float LargestScale = 1.2f;
    /// <summary>Clear page inside the edge, and the strip along the foot kept for the small print.</summary>
    const float Edge = 62, Foot = 24;
    /// <summary>The sea is worked out on a plan of its own, half a unit to a metre, with this much room round the golf.</summary>
    const float SiteScale = 0.5f;
    const double SiteRoom = 200, SeaBand = 100;
    /// <summary>How much of its size a layout counts for when it isn't the usual one, or north is more than 45° from up.</summary>
    const float NearlyUsual = 0.985f, Unusual = 0.94f, Turned = 0.93f;
    public const float RingRadius = 15;
    const float DotStep = 14.5f;

    /// <summary>Where the lettering stands on the page. A box with no width isn't used.</summary>
    public sealed record Corners(SKRect Title, SKRect Card, SKRect Logo, float Worth);

    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly ScorecardMapOptions _o;
    readonly List<Hole> _holes;
    readonly SKTypeface _italic, _roman, _numeral;
    readonly SKImage? _logo;
    readonly List<SKPath> _paths = [];

    public SKSize Page { get; }
    public bool Landscape => Page.Width > Page.Height;
    public MapProjection Projection { get; }
    /// <summary>The lettering's boxes: title, scorecard and logo. The course keeps clear of all of them.</summary>
    public Corners Lettering { get; }
    /// <summary>Where each hole's number stands on its line of dots.</summary>
    public IReadOnlyDictionary<int, SKPoint> NumberSpots => _numbers;
    public bool HasSea { get; }
    public bool HasWater { get; }

    readonly SKPath _water, _mown, _greens, _sand, _checks;
    readonly List<(SKPoint At, SKPoint On)> _tees;
    readonly List<(int Number, List<SKPoint> Line)> _play;
    readonly Dictionary<int, SKPoint> _numbers = [];
    readonly List<SKPoint> _dots = [];

    public HollandPrintRenderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options;
        _holes = course.Holes.OrderBy(h => h.Number).ToList();
        SKTypeface Serif(string file, SKFontStyle style) => OcmPlanRenderer.Variable("ptserif", file, 400, "Georgia", style);
        _italic = Serif("PT_Serif-Web-Italic.ttf", SKFontStyle.Italic); _roman = Serif("PT_Serif-Web-Regular.ttf", SKFontStyle.Normal);
        _numeral = OcmPlanRenderer.Variable("homeprint", "Inter[opsz,wght].ttf", 300, "Segoe UI Light", SKFontStyle.Normal);
        _logo = options.Logos?.Get(LogoKind.Lockup, LogoTone.Light)?.Image;

        var bunkers = layers.MergedBunkers(options.MergeBunkers ? Math.Min(BunkerMergeMetres, options.BunkerMergeMetres) : 1);
        var sea = SeaBeside();
        HasSea = sea.Count > 0;
        (Page, Projection, Lettering) = Place(OcmPlanRenderer.GolfPoints(layers).Concat(sea.SelectMany(r => r)).ToList());

        var on = new PageShapes(layers, Projection, Page);
        var greens = on.MaskOf(layers.Greens.Where(g => on.Near(g, 40))).Smooth(U(0.6));
        // One mown line for a hole: the fairway carried right round the green.
        var mown = on.MaskOf(ShapeMerger.Merge(layers.Fairways.Where(f => on.Near(f, 40)).Select(f => (IReadOnlyList<Vec2>)f).ToList(), [], [], closeRadius: 0.3, smooth: 0.6, cell: 1), holes: true)
            .Or(greens.Grow(Math.Max(U(6), 3.5)));
        mown = mown.Grow(U(4)).Shrink(U(4)).Smooth(U(2.2));
        // Sand beside the fairway stops at its line; sand out in the fairway keeps its whole outline, without a second line round it.
        PageMask whole; using (var filled = mown.Outline(0, Area(2500))) whole = PageMask.Of(Page, filled);
        var rings = bunkers.Where(r => on.Near(r, 60)).ToLookup(r => MostlyOn(r, whole));
        mown = mown.Or(on.MaskOf(rings[true]).Grow(U(3)).And(whole));
        var sand = on.MaskOf(rings[true]).Or(on.MaskOf(rings[false]).Without(mown.Grow(1))).Without(greens);
        var ponds = on.Ponds(60, leastCreek: 5);
        HasWater = !ponds.IsEmpty;
        var water = ponds.Or(on.MaskOf(sea, holes: true)).Without(mown);

        _mown = Keep(mown.Outline(Area(40), Area(250), 3.5));
        _greens = Keep(greens.Outline(4, 4, 2));
        _sand = Keep(sand.Outline(Area(25), 6, 2));
        _water = Keep(water.Outline(Area(60), Area(60), 2.4));
        _checks = Keep(Checks(water));
        _tees = layers.Holes.Where(h => h.Route.Count >= 2)
            .SelectMany(h => h.Hole.Tees.Select(t => (At: Projection.Map(t), On: Unit(Projection.Map(h.Route[1]) - Projection.Map(t)))))
            .Where(t => !mown.Has(t.At)).ToList();   // a tee with its own drawn outline needs no stand-in
        _play = layers.Holes.Where(h => h.Route.Count >= 2).OrderBy(h => h.Hole.Number).Select(LineOfPlay).ToList();
        PlaceNumbers(mown, greens, sand);
        PlaceDots(greens);
    }

    public void Dispose()
    {
        foreach (var p in _paths) p.Dispose();
        _italic.Dispose(); _roman.Dispose(); _numeral.Dispose();
    }

    SKPath Keep(SKPath path) { _paths.Add(path); return path; }
    double U(double metres) => metres * Projection.PointsPerMetre;
    double Area(double squareMetres) => squareMetres * Projection.PointsPerMetre * Projection.PointsPerMetre;

    /// <summary>True when at least half of a bunker lies inside the mown line.</summary>
    bool MostlyOn(List<Vec2> ring, PageMask mown)
    {
        const int across = 14;
        double x0 = ring.Min(p => p.X), x1 = ring.Max(p => p.X), z0 = ring.Min(p => p.Z), z1 = ring.Max(p => p.Z);
        int all = 0, on = 0;
        for (int i = 0; i < across * across; i++)
        {
            var p = new Vec2(x0 + (x1 - x0) * (i % across + 0.5) / across, z0 + (z1 - z0) * (i / across + 0.5) / across);
            if (!Geometry.Contains(ring, p)) continue;
            all++; if (mown.Has(Projection.Map(p))) on++;
        }
        return all > 0 && on * 2 >= all;
    }

    /// <summary>The sea within a band beside the golf, so a coast reads as water and not as an outline round the page.</summary>
    List<List<Vec2>> SeaBeside()
    {
        var golf = OcmPlanRenderer.GolfPoints(_layers);
        Vec2 min = new(golf.Min(p => p.X) - SiteRoom, golf.Min(p => p.Z) - SiteRoom), max = new(golf.Max(p => p.X) + SiteRoom, golf.Max(p => p.Z) + SiteRoom);
        var page = new SKSize((float)(max.X - min.X) * SiteScale, (float)(max.Z - min.Z) * SiteScale);
        var plan = MapProjection.Place(MapProjection.NorthUpRotation, (min + max) * 0.5, SiteScale, new SKPoint(page.Width / 2, page.Height / 2));
        var on = new PageShapes(_layers, plan, page);
        var field = OcmPlanRenderer.Ground(_course, plan, page, out var heights);
        var sea = on.MaskOf(OcmPlanRenderer.SeaRings(field, heights, TerrainReplay.DetectSeaLevel(_course) + 0.05), holes: true);
        if (sea.IsEmpty) return [];
        var beside = sea.And(on.Discs(golf.Select(p => (plan.Map(p), 4 * SiteScale))).Grow(SeaBand * SiteScale)).Smooth(5 * SiteScale);
        using var shore = beside.Outline(1500 * SiteScale * SiteScale, 200 * SiteScale * SiteScale);
        return SitePlanRenderer.RingsOf(shore).Select(r => r.Select(plan.Unmap).ToList()).ToList();
    }

    // ---- fitting the page -----------------------------------------------------------------------------------------

    /// <summary>The way up that draws the course larger, unless one is asked for; wide on a tie.</summary>
    (SKSize, MapProjection, Corners) Place(IReadOnlyList<Vec2> golf)
    {
        var points = golf.GroupBy(p => ((int)Math.Floor(p.X / 12), (int)Math.Floor(p.Z / 12))).Select(g => g.First()).ToList();
        SKSize wide = new(LongSide, ShortSide), upright = new(ShortSide, LongSide);
        (SKSize, MapProjection At, Corners) On(SKSize page) { var (at, corners) = Fit(points, page); return (page, at, corners); }
        if (_o.Orientation == PageOrientation.Landscape) return On(wide);
        if (_o.Orientation == PageOrientation.Portrait) return On(upright);
        var (w, u) = (On(wide), On(upright));
        return u.At.PointsPerMetre > w.At.PointsPerMetre * 1.005f ? u : w;
    }

    /// <summary>The largest placing over every turn and every arrangement of the lettering, favouring the usual ones on a near thing.</summary>
    (MapProjection, Corners) Fit(List<Vec2> points, SKSize page)
    {
        var turns = _o.AutoRotate ? Enumerable.Range(-35, 72).Select(i => i * 5.0).OrderBy(Math.Abs) : Enumerable.Repeat(0.0, 1);
        var ways = Arrangements(page);
        var origin = new Vec2(points.Average(p => p.X), points.Average(p => p.Z));
        float best = 0; (MapProjection, Corners)? found = null;
        foreach (double turn in turns)
        {
            var unit = MapProjection.Place(MapProjection.NorthUpRotation + turn, origin, 1, default);
            var shape = points.Select(unit.Map).ToArray();
            var box = new SKRect(shape.Min(p => p.X), shape.Min(p => p.Y), shape.Max(p => p.X), shape.Max(p => p.Y));
            foreach (var way in ways)
            {
                float worth = way.Worth * (Math.Abs(turn) <= 45 ? 1 : Turned);
                float low = (best + 1e-4f) / worth, high = LargestScale;
                if (low > high || Clear(shape, box, way, page, low) is not { } at) continue;
                if (Clear(shape, box, way, page, high) is { } top) (low, at) = (high, top);
                else
                    for (int i = 0; i < 9; i++)
                    {
                        float mid = (low + high) / 2;
                        if (Clear(shape, box, way, page, mid) is { } spot) (low, at) = (mid, spot); else high = mid;
                    }
                best = low * worth;
                found = (MapProjection.Place(MapProjection.NorthUpRotation + turn, origin, low, at), way);
            }
        }
        if (found is { } f) return f;
        // Nothing clears at any size (a course of one spot): the middle of the page will do.
        var room = new SKRect(Edge, page.Height * 0.4f, page.Width - Edge, page.Height * 0.6f);
        return (CourseFit.Capped(MapProjection.Fit(points, room, MapProjection.NorthUpRotation), new SKPoint(room.MidX, room.MidY), LargestScale), ways[0]);
    }

    /// <summary>The shift nearest the middle of the page that keeps the course clear of the edge and the lettering at this scale; null for none.</summary>
    static SKPoint? Clear(SKPoint[] shape, SKRect box, Corners way, SKSize page, float scale)
    {
        const float step = 14;
        float x0 = Edge - box.Left * scale, x1 = page.Width - Edge - box.Right * scale, y0 = Edge - box.Top * scale, y1 = page.Height - Edge - Foot - box.Bottom * scale;
        if (x0 > x1 || y0 > y1) return null;
        var taken = new[] { way.Title, way.Card, way.Logo }.Where(r => r.Width > 0).Select(r => SKRect.Inflate(r, 24, 22)).ToArray();
        int nx = (int)((x1 - x0) / step) + 1, ny = (int)((y1 - y0) / step) + 1;
        float mx = (x0 + x1) / 2, my = (y0 + y1) / 2, nearest = float.MaxValue; SKPoint? at = null;
        for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= ny; j++)
            {
                float x = x0 + (x1 - x0) * i / nx, y = y0 + (y1 - y0) * j / ny, off = (x - mx) * (x - mx) + (y - my) * (y - my);
                if (off >= nearest) continue;
                bool hit = false;
                foreach (var p in shape)
                {
                    float px = p.X * scale + x, py = p.Y * scale + y;
                    foreach (var r in taken) if (px > r.Left && px < r.Right && py > r.Top && py < r.Bottom) { hit = true; break; }
                    if (hit) break;
                }
                if (!hit) (nearest, at) = (off, new SKPoint(x, y));
            }
        return at;
    }

    // ---- lines of play --------------------------------------------------------------------------------------------

    /// <summary>From the back tee by the turns to the green, the turns eased into curves.</summary>
    (int, List<SKPoint>) LineOfPlay(HoleLayout h)
    {
        var end = h.Route[^1];
        var m = h.Route.Skip(1).SkipLast(1).Where(p => h.Hole.Par > 3 && Vec2.Distance(p, end) > 30).Prepend(h.BackTee).Append(end).Select(Projection.Map).ToList();
        var line = new List<SKPoint> { m[0] };
        for (int i = 1; i < m.Count - 1; i++)
        {
            SKPoint a = m[i - 1], b = m[i], c = m[i + 1];
            float r = Math.Min((float)U(70), 0.45f * Math.Min(SKPoint.Distance(a, b), SKPoint.Distance(b, c)));
            SKPoint into = Along(b, Unit(a - b), r), outOf = Along(b, Unit(c - b), r);
            for (int k = 0; k <= 13; k++)
            {
                float s = k / 13f, u = 1 - s;
                line.Add(new SKPoint(u * u * into.X + 2 * u * s * b.X + s * s * outOf.X, u * u * into.Y + 2 * u * s * b.Y + s * s * outOf.Y));
            }
        }
        line.Add(m[^1]);
        return (h.Hole.Number, line);
    }

    static SKPoint Unit(SKPoint v) => v.Length < 1e-4f ? new SKPoint(1, 0) : new SKPoint(v.X / v.Length, v.Y / v.Length);
    static SKPoint Along(SKPoint from, SKPoint way, float far) => new(from.X + way.X * far, from.Y + way.Y * far);

    static float Length(List<SKPoint> line) => line.Zip(line.Skip(1), SKPoint.Distance).Sum();

    static SKPoint Point(List<SKPoint> line, float far)
    {
        for (int i = 1; i < line.Count; i++)
        {
            float d = SKPoint.Distance(line[i - 1], line[i]);
            if (far <= d && d > 0) return Along(line[i - 1], Unit(line[i] - line[i - 1]), far);
            far -= d;
        }
        return line[^1];
    }

    /// <summary>Each number near the middle of its line, moved along it to keep clear of other numbers, greens, tees, sand and lines.</summary>
    void PlaceNumbers(PageMask mown, PageMask greens, PageMask sand)
    {
        foreach (var (number, line) in _play)
        {
            float all = Length(line), least = float.MaxValue, spot = 0;
            for (float f = 0.22f; f < 0.8f; f += 0.02f)
            {
                var p = Point(line, all * f);
                float cost = Math.Abs(f - 0.52f) * 40
                    + 1000 * _numbers.Values.Sum(o => Math.Max(0, 2 * RingRadius + 4 - SKPoint.Distance(p, o)))
                    + (greens.DistanceTo(p) < RingRadius + 3 ? 60 : 0) + (_tees.Any(t => SKPoint.Distance(t.At, p) < RingRadius + TeeLong + 2) ? 25 : 0)
                    + (sand.DistanceTo(p) < RingRadius ? 14 : 0) - (mown.Has(p) ? 9 : 0)
                    + 30 * _play.Count(o => o.Number != number && ToLine(p, o.Line) < RingRadius + 2);
                if (cost < least) (least, spot) = (cost, f);
            }
            _numbers[number] = Point(line, all * spot);
            _along[number] = all * spot;
        }
    }

    readonly Dictionary<int, float> _along = [];

    /// <summary>Dots counted out from the number both ways, so the gaps beside it match; none on a green or under a number.</summary>
    void PlaceDots(PageMask greens)
    {
        foreach (var (number, line) in _play)
        {
            float all = Length(line), from = _along[number];
            foreach (int way in new[] { -1, 1 })
                for (float s = from + way * (RingRadius + 9); s >= 0 && s <= all; s += way * DotStep)
                {
                    var p = Point(line, s);
                    if (greens.DistanceTo(p) >= 4.5f && _numbers.Values.All(n => SKPoint.Distance(p, n) >= RingRadius + 4)) _dots.Add(p);
                }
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
