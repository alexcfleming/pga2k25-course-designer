using System.Globalization;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// Compass Plaque: the course as a round bronze plaque set in granite, inspired by gradegolf. Four layers: the course's
/// outlines, cut in; the landform, raised and weathered green, with a flag at the last green; a compass rose of the holes,
/// one line each through the middle, from its number at the tee end to an arrow at the green end; and the lettering. The
/// scorecard runs round the rim. 12 × 12 in, always north up; page units are 1/100 in. Everything is drawn from the course
/// file; none of the original artwork is used. Laid out here, engraved in CompassPlaqueRenderer.Sheet.cs and cast in
/// CompassPlaqueRenderer.Bronze.cs.
/// </summary>
public sealed partial class CompassPlaqueRenderer : IDisposable
{
    public const float PageSide = 1200, Middle = PageSide / 2;
    /// <summary>The plaque's edge, and the ring inside its rim.</summary>
    public const float Radius = 540, Ring = 452;
    public const float NumberRadius = 12.5f;
    public const string StyleCredit = "Inspired by gradegolf";

    /// <summary>Gap (m) up to which bunker pieces join, unless the course's Bunker merge is smaller.</summary>
    const double BunkerMergeMetres = 4;
    const float LargestScale = 1.2f;
    /// <summary>The longest hole's line, and the shortest any line is drawn, from the middle to its end.</summary>
    const float LongestLine = Ring * 0.80f, ShortestLine = Ring * 0.2f;
    /// <summary>Ground is read every 4 m across the plot, which reaches 1,000 m each way.</summary>
    const double GroundCell = 4, PlotHalf = 1000;
    /// <summary>High ground is drawn only where it stands this far (m) above the rest, on average.</summary>
    const double LeastRise = 2;

    /// <summary>One hole's line on the rose. <see cref="Way"/> points from tee to green; <see cref="Tail"/> is where the line starts, short of its number.</summary>
    public sealed record Ray(int Number, int Bearing, SKPoint Way, float Length, float Tail, SKPoint NumberAt);

    public enum LandformKind { None, AboveTheSea, HighGround }

    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly ScorecardMapOptions _o;
    readonly List<Hole> _holes;
    readonly SKTypeface _bold, _semi;
    readonly List<SKPath> _paths = [];

    public SKSize Page { get; } = new(PageSide, PageSide);
    public MapProjection Projection { get; }
    public IReadOnlyList<Ray> Rose { get; }
    public LandformKind Landform { get; }
    /// <summary>The height (m) the landform starts at.</summary>
    public double LandformLevel { get; }

    readonly Heightfield _ground;
    readonly SKPath _land, _mown, _greens, _sand;

    public CompassPlaqueRenderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options;
        _holes = course.Holes.OrderBy(h => h.Number).ToList();
        _bold = OcmPlanRenderer.Variable("lora", "Lora[wght].ttf", 700, "Georgia", SKFontStyle.Bold);
        _semi = OcmPlanRenderer.Variable("lora", "Lora[wght].ttf", 600, "Georgia", SKFontStyle.Bold);

        Projection = Place(OcmPlanRenderer.GolfPoints(layers));
        _ground = TerrainReplay.Build(course, new Vec2(-PlotHalf, -PlotHalf), new Vec2(PlotHalf, PlotHalf), new TerrainModelOptions { CellMetres = GroundCell, LargeBrushHardness = 0.3 });
        (Landform, LandformLevel, _land) = FindLandform();
        Keep(_land);

        var on = new PageShapes(layers, Projection, Page);
        // A practice green has no hole ending at it, and stays off the plaque as on the original.
        var greens = on.MaskOf(layers.Greens.Where(g => layers.Holes.Count == 0 || layers.Holes.Any(h => Geometry.Contains(g, h.Route[^1]) || g.Any(p => Vec2.Distance(p, h.Route[^1]) < 15))));
        var mown = on.MaskOf(ShapeMerger.Merge(layers.Fairways.Where(f => on.Near(f, 40)).Select(f => (IReadOnlyList<Vec2>)f).ToList(), [], [], closeRadius: 0.3, smooth: 0.6, cell: 1), holes: true)
            .Grow(U(4)).Shrink(U(4)).Without(greens.Grow(U(3)));
        var sand = on.MaskOf(layers.MergedBunkers(options.MergeBunkers ? Math.Min(BunkerMergeMetres, options.BunkerMergeMetres) : 1).Where(r => on.Near(r, 60)))
            .Without(greens).Without(mown.Grow(U(1)));
        _mown = Keep(mown.Outline(Area(150), Area(250), 1.6));
        _greens = Keep(greens.Grow(U(1)).Outline(4, 4, 1.6));
        _sand = Keep(sand.Grow(U(1.2)).Outline(Area(25), 6, 1.4));
        Rose = PlaceRose();
        PlaceLettering();
    }

    public void Dispose()
    {
        foreach (var p in _paths) p.Dispose();
        _bold.Dispose(); _semi.Dispose(); _art?.Dispose();
    }

    SKPath Keep(SKPath path) { _paths.Add(path); return path; }
    double U(double metres) => metres * Projection.PointsPerMetre;
    double Area(double squareMetres) => squareMetres * Projection.PointsPerMetre * Projection.PointsPerMetre;

    // ---- fitting the course ---------------------------------------------------------------------------------------

    /// <summary>North up, with the smallest circle round the golf just inside the ring.</summary>
    static MapProjection Place(IReadOnlyList<Vec2> golf)
    {
        var (centre, radius) = CircleRound(golf);
        return MapProjection.Place(MapProjection.NorthUpRotation, centre, (float)Math.Min(LargestScale, Ring * 0.93 / Math.Max(1, radius)), new SKPoint(Middle, Middle));
    }

    /// <summary>The smallest circle holding every point (Welzl's method, taking the points in the order given).</summary>
    public static (Vec2 Centre, double Radius) CircleRound(IReadOnlyList<Vec2> p)
    {
        if (p.Count == 0) return (default, 0);
        Vec2 c = p[0]; double r = 0;
        bool Out(Vec2 q) => Vec2.Distance(q, c) > r + 1e-6;
        void Two(Vec2 a, Vec2 b) { c = (a + b) * 0.5; r = Vec2.Distance(a, b) / 2; }
        for (int i = 1; i < p.Count; i++)
        {
            if (!Out(p[i])) continue;
            (c, r) = (p[i], 0);
            for (int j = 0; j < i; j++)
            {
                if (!Out(p[j])) continue;
                Two(p[i], p[j]);
                for (int k = 0; k < j; k++)
                {
                    if (!Out(p[k])) continue;
                    Vec2 a = p[j] - p[i], b = p[k] - p[i]; double d = 2 * (a.X * b.Z - a.Z * b.X);
                    if (Math.Abs(d) < 1e-9) continue;
                    double aa = a.X * a.X + a.Z * a.Z, bb = b.X * b.X + b.Z * b.Z;
                    var o = new Vec2((b.Z * aa - a.Z * bb) / d, (a.X * bb - b.X * aa) / d);
                    (c, r) = (p[i] + o, Math.Sqrt(o.X * o.X + o.Z * o.Z));
                }
            }
        }
        return (c, r);
    }

    // ---- the landform ---------------------------------------------------------------------------------------------

    /// <summary>
    /// The land above the sea where the sea shows on the plaque; otherwise the plot's high ground, split from the low where the
    /// two part best (Otsu's method). Only the piece that covers most of the plaque is raised. A flat plot has none.
    /// </summary>
    (LandformKind, double, SKPath) FindLandform()
    {
        int w = _ground.Width, h = _ground.Height;
        var none = (LandformKind.None, 0.0, new SKPath());
        var centre = Projection.Unmap(new SKPoint(Middle, Middle)); double reach = (Ring - 7) / Projection.PointsPerMetre;
        var shown = new bool[w * h]; int on = 0;
        for (int i = 0; i < shown.Length; i++) if (shown[i] = Vec2.Distance(_ground.CellCentre(i % w, i / w), centre) <= reach) on++;
        if (on == 0) return none;

        double[] Eased(double metres) { var f = new Heightfield(_ground.Origin, _ground.Cell, w, h); _ground.Values.CopyTo(f.Values, 0); TerrainReplay.Smooth(f, metres); return f.Values; }
        double Share(double[] z, double over) => Enumerable.Range(0, z.Length).Count(i => shown[i] && z[i] > over) / (double)on;

        double sea = TerrainReplay.DetectSeaLevel(_course) + 0.05;
        var fine = Eased(10); double dry = Share(fine, sea);
        // An unshaped plot lies at the sea's own height, so mostly "sea" means there is no ground to go by there.
        var kind = dry is > 0.15 and < 0.99 ? LandformKind.AboveTheSea : LandformKind.HighGround;
        var heights = fine; double level = sea;
        if (kind == LandformKind.HighGround)
        {
            heights = Eased(20);
            (level, double rise) = Split(heights);
            if (rise < LeastRise || Share(heights, level) is < 0.01 or > 0.99) return none;
        }

        var high = heights.Select(z => z > level).ToArray();
        var pieces = Pieces(high, w, h, out int count);
        if (count == 0) return none;
        var seen = new int[count]; for (int i = 0; i < high.Length; i++) if (high[i] && shown[i]) seen[pieces[i]]++;
        int main = Array.IndexOf(seen, seen.Max());
        if (seen[main] == 0) return none;
        for (int i = 0; i < high.Length; i++) high[i] = high[i] && pieces[i] == main;
        // Hollows under about two acres are filled.
        var hollows = Pieces(high.Select(v => !v).ToArray(), w, h, out int dips);
        var size = new int[dips]; for (int i = 0; i < high.Length; i++) if (!high[i]) size[hollows[i]]++;
        for (int i = 0; i < high.Length; i++) if (!high[i] && size[hollows[i]] * GroundCell * GroundCell < 9000) high[i] = true;

        // Four times finer, so the edge is a curve and not steps. The border stays empty, which closes land that runs off the plot.
        const int finer = 4; int fw = w * finer + 2, fh = h * finer + 2; var f = new float[fw * fh];
        for (int y = 0; y < h * finer; y++) for (int x = 0; x < w * finer; x++) f[(y + 1) * fw + x + 1] = high[y / finer * w + x / finer] ? 1 : 0;
        ShapeMerger.Blur(f, fw, fh, 7);
        for (int x = 0; x < fw; x++) f[x] = f[(fh - 1) * fw + x] = 0;
        for (int y = 0; y < fh; y++) f[y * fw] = f[y * fw + fw - 1] = 0;
        double cell = _ground.Cell / finer;
        using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
        foreach (var loop in ShapeMerger.Contours(f, fw, fh, 0.5f).Where(l => l.Count > 40))
            Projection.AddPolyline(b, loop.Select(p => new Vec2(_ground.Origin.X + (p.X - 0.5) * cell, _ground.Origin.Z + (p.Y - 0.5) * cell)).ToList(), true);
        return (kind, level, b.Detach());
    }

    /// <summary>The height that best parts low ground from high, and how far apart (m) the two average.</summary>
    static (double Level, double Rise) Split(double[] z)
    {
        const int bins = 256; double lo = z.Min(), hi = z.Max(), step = (hi - lo) / bins;
        if (step < 1e-9) return (lo, 0);
        var n = new double[bins]; foreach (double v in z) n[Math.Min(bins - 1, (int)((v - lo) / step))]++;
        double all = z.Length, sum = 0; for (int i = 0; i < bins; i++) sum += n[i] * i;
        double below = 0, belowSum = 0, best = -1, rise = 0; int at = 0;
        for (int i = 0; i < bins - 1; i++)
        {
            below += n[i]; belowSum += n[i] * i;
            if (below == 0 || below == all) continue;
            double apart = (sum - belowSum) / (all - below) - belowSum / below, worth = below * (all - below) * apart * apart;
            if (worth > best) (best, at, rise) = (worth, i, apart * step);
        }
        return (lo + (at + 0.5) * step, rise);
    }

    /// <summary>Numbers the joined pieces (sides and corners) of the set cells from 0.</summary>
    static int[] Pieces(bool[] set, int w, int h, out int count)
    {
        var id = new int[set.Length]; Array.Fill(id, -1); count = 0; var todo = new Stack<int>();
        for (int s = 0; s < set.Length; s++)
        {
            if (!set[s] || id[s] >= 0) continue;
            id[s] = count; todo.Push(s);
            while (todo.TryPop(out int i))
                for (int y = Math.Max(0, i / w - 1); y <= Math.Min(h - 1, i / w + 1); y++)
                    for (int x = Math.Max(0, i % w - 1); x <= Math.Min(w - 1, i % w + 1); x++)
                        if (y * w + x is var o && set[o] && id[o] < 0) { id[o] = count; todo.Push(o); }
            count++;
        }
        return id;
    }

    // ---- the compass rose -----------------------------------------------------------------------------------------

    /// <summary>One entry a hole: its number, par and yards from the longest tees.</summary>
    public IReadOnlyList<(int Number, int Par, int Yards)> Card()
    {
        int longest = Math.Max(0, TeeSets.Count(_course) - 1);
        return _holes.Select(h => (h.Number, h.Par, (int)Math.Round(h.TeeSetLength(longest) / 0.9144))).ToList();
    }

    static readonly SKPoint Centre = new(Middle, Middle);
    static SKPoint Out(SKPoint way, float far) => new(Middle + way.X * far, Middle + way.Y * far);

    /// <summary>Every line runs through the middle and is as long as its hole. Numbers move out along it, or a little aside, to keep clear of each other.</summary>
    List<Ray> PlaceRose()
    {
        var yards = Card(); int most = Math.Max(1, yards.Select(c => c.Yards).DefaultIfEmpty(1).Max());
        var lines = _holes.Zip(yards, (h, c) =>
        {
            var tee = h.Tees.Count > 0 ? h.Tees[^1] : h.Route[0]; var to = h.Route[^1] - tee;
            double r = Math.Atan2(-to.X, -to.Z);   // the game's north is −Z and its east −X
            return (h.Number, Bearing: ((int)Math.Round(r * 180 / Math.PI) + 360) % 360, Way: new SKPoint((float)Math.Sin(r), -(float)Math.Cos(r)), Length: Math.Max(LongestLine * c.Yards / most, ShortestLine));
        }).OrderByDescending(l => l.Length).ToList();

        var heads = lines.Select(l => Out(l.Way, l.Length)).ToList(); var spots = new List<SKPoint>(); var rose = new List<Ray>();
        for (int j = 0; j < lines.Count; j++)
        {
            var l = lines[j]; float least = float.MaxValue; Ray? found = null;
            for (float e = 0; e < 150; e += 4)
                foreach (float aside in new[] { 0f, -8, 8, -14, 14, -20, 20 })
                {
                    var at = Out(l.Way, -(l.Length + NumberRadius + 4 + e - Math.Abs(aside) * 0.25f)); at = new SKPoint(at.X - l.Way.Y * aside, at.Y + l.Way.X * aside);
                    float cost = e * 1.1f + Math.Abs(aside) * 1.6f
                        + 50 * spots.Sum(s => Math.Max(0, 2 * NumberRadius + 5 - SKPoint.Distance(at, s)))
                        + 30 * heads.Sum(s => Math.Max(0, NumberRadius + 9 - SKPoint.Distance(at, s)))
                        + 8 * (Math.Max(0, NumberRadius + 3 - Math.Abs(at.X - Middle)) + Math.Max(0, NumberRadius + 3 - Math.Abs(at.Y - Middle)))
                        + 200 * Math.Max(0, SKPoint.Distance(at, Centre) - (Ring - NumberRadius - 8));
                    for (int i = 0; i < lines.Count && cost < least; i++) if (i != j) cost += 12 * Math.Max(0, NumberRadius + 3 - ToLine(at, Out(lines[i].Way, -lines[i].Length), heads[i]));
                    if (cost < least) (least, found) = (cost, new Ray(l.Number, l.Bearing, l.Way, l.Length, l.Length + e, at));
                }
            rose.Add(found!); spots.Add(found!.NumberAt);
        }
        return rose.OrderBy(r => r.Number).ToList();
    }

    static float ToLine(SKPoint p, SKPoint a, SKPoint b)
    {
        SKPoint d = b - a; float len2 = d.X * d.X + d.Y * d.Y, t = len2 < 1e-6f ? 0 : Math.Clamp(((p.X - a.X) * d.X + (p.Y - a.Y) * d.Y) / len2, 0, 1);
        return SKPoint.Distance(p, new SKPoint(a.X + d.X * t, a.Y + d.Y * t));
    }

    /// <summary>The build log's words for the landform.</summary>
    internal string LandformNote() => Landform switch
    {
        LandformKind.AboveTheSea => "the land above the sea raised",
        LandformKind.HighGround => string.Create(CultureInfo.InvariantCulture, $"the ground above {LandformLevel / 0.3048:0} ft raised"),
        _ => "no landform (the ground is flat)",
    };
}
