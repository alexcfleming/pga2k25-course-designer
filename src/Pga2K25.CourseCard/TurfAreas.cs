using Pga2K25.CourseFormat;
using Pga2K25.Maps;

namespace Pga2K25.CourseCard;

/// <summary>
/// The course's fairway and putting-green totals, for the Course Details Card. Fairway is the ground that shows as
/// fairway: every fairway spline, filled or an open line, grown to the game's edge as the width figures are
/// (<see cref="FairwayArea.GameEdgeMetres"/>), overlaps counted once, less the greens, bunkers, waste and walled water
/// lying on it. Painted (brushed) fairway isn't counted, as no width or map measures it. Greens are the outlines the Green Size Card measures, a green shared by two holes counted once.
/// </summary>
/// <param name="FairwaySquareMetres">Fairway that shows.</param>
/// <param name="GreenSquareMetres">Drawn greens.</param>
/// <param name="DrawnGreens">Holes with a drawn green.</param>
/// <param name="Holes">Holes on the course.</param>
/// <param name="BunkerSquareMetres">Sand: drawn bunker outlines and lines, painted bunker dabs and pot bunkers, overlaps
/// counted once, less walled water (a bunker outline holding water planes is a stream or pond, not sand).</param>
/// <param name="PotBunkers">Pot bunkers placed as objects; their size is an estimate (<see cref="ObjectInventory.PotBunkerRadiusMetres"/>).</param>
/// <param name="PaintedSandSquareMetres">The part of the sand that only painted dabs make.</param>
public sealed record TurfAreas(double FairwaySquareMetres, double GreenSquareMetres, int DrawnGreens, int Holes,
    double BunkerSquareMetres = 0, int PotBunkers = 0, double PaintedSandSquareMetres = 0)
{
    /// <summary>Distance between the rows the areas are measured along (m); along each row the edges are exact.</summary>
    public const double RowMetres = 0.25;

    public double FairwaySquareFeet => FairwaySquareMetres * GreenSizes.SquareFeetPerSquareMetre;
    public double GreenSquareFeet => GreenSquareMetres * GreenSizes.SquareFeetPerSquareMetre;
    public double BunkerSquareFeet => BunkerSquareMetres * GreenSizes.SquareFeetPerSquareMetre;

    double Total => FairwaySquareMetres + GreenSquareMetres + BunkerSquareMetres;

    /// <summary>The fairways' share of all three together, 0–1; null when none is drawn.</summary>
    public double? FairwayShare => Total > 0 ? FairwaySquareMetres / Total : null;
    public double? GreenShare => Total > 0 ? GreenSquareMetres / Total : null;
    public double? BunkerShare => Total > 0 ? BunkerSquareMetres / Total : null;

    /// <summary>How many of the three have any area; shares and the bar need two.</summary>
    public int Kinds => (FairwaySquareMetres > 0 ? 1 : 0) + (GreenSquareMetres > 0 ? 1 : 0) + (BunkerSquareMetres > 0 ? 1 : 0);

    /// <summary>Greens as a share of the fairways; null without both.</summary>
    public double? GreensPerFairway => FairwaySquareMetres > 0 && GreenSquareMetres > 0 ? GreenSquareMetres / FairwaySquareMetres : null;

    public static TurfAreas From(CourseModel course)
    {
        var layers = CourseLayers.From(course);
        var greens = course.Holes.Select(h => GreenOutline.Resolve(course, h)).Where(g => !g.Estimated).Select(g => g.Points).ToList();
        var cuts = new List<IReadOnlyList<Vec2>>(greens);
        cuts.AddRange(layers.Greens);          // practice greens are no fairway either
        cuts.AddRange(layers.BunkerAreas);
        cuts.AddRange(layers.WasteAreas);
        cuts.AddRange(layers.WaterWalls);
        foreach (var r in layers.BunkerRibbons.Concat(layers.WasteRibbons)) cuts.AddRange(Pieces(r.Points, r.Width / 2));
        foreach (var d in layers.BunkerBrushes.Concat(layers.WasteBrushes)) cuts.Add(Circle(d.Centre, d.Radius));

        var drawnSand = new List<IReadOnlyList<Vec2>>(layers.BunkerAreas);
        foreach (var r in layers.BunkerRibbons) drawnSand.AddRange(Pieces(r.Points, r.Width / 2));
        var sand = new List<IReadOnlyList<Vec2>>(drawnSand);
        foreach (var d in layers.BunkerBrushes) sand.Add(Circle(d.Centre, d.Radius));   // painted dabs and pot bunkers
        double bunker = Measure(sand, layers.WaterWalls), drawn = Measure(drawnSand, layers.WaterWalls);
        var lines = course.SurfaceSplines.Where(s => !s.Closed && s.Surface == Surfaces.Fairway && s.Points.Count >= 2)
            .SelectMany(s => Pieces(Geometry.SampleSpline(s, 12), Math.Max(s.Width, 0.5) / 2 + FairwayArea.GameEdgeMetres));
        return new(Measure(FairwayArea.From(course).Outlines.Concat(lines).Concat(TurfLines.For(course).Slits), cuts), Measure(greens, []), greens.Count, course.Holes.Count,
            bunker, ObjectInventory.PotBunkers(course).Count(), bunker - drawn);
    }

    /// <summary>The area (m²) inside any of <paramref name="shapes"/> and none of <paramref name="cuts"/>.</summary>
    public static double Measure(IEnumerable<IReadOnlyList<Vec2>> shapes, IEnumerable<IReadOnlyList<Vec2>> cuts)
    {
        var rows = new Dictionary<int, (List<(double A, double B)> In, List<(double A, double B)> Out)>();
        foreach (var s in shapes) Spans(s, (row, a, b) =>
        {
            if (!rows.TryGetValue(row, out var r)) rows[row] = r = ([], []);
            r.In.Add((a, b));
        });
        foreach (var c in cuts) Spans(c, (row, a, b) => { if (rows.TryGetValue(row, out var r)) r.Out.Add((a, b)); });
        return rows.Values.Sum(r => Length([.. r.In, .. r.Out]) - Length(r.Out)) * RowMetres;
    }

    /// <summary>The spans of a polygon (even-odd) along each measuring row it crosses.</summary>
    static void Spans(IReadOnlyList<Vec2> poly, Action<int, double, double> span)
    {
        if (poly.Count < 3) return;
        var crossings = new SortedDictionary<int, List<double>>();
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            Vec2 a = poly[j], b = poly[i];
            if (a.Z > b.Z) (a, b) = (b, a);
            // Rows sit at (n + ½) × RowMetres; an edge covers the rows from its lower end up to, not including, its upper.
            int from = (int)Math.Ceiling(a.Z / RowMetres - 0.5), to = (int)Math.Ceiling(b.Z / RowMetres - 0.5);
            for (int n = from; n < to; n++)
            {
                if (!crossings.TryGetValue(n, out var xs)) crossings[n] = xs = [];
                xs.Add(a.X + (b.X - a.X) * ((n + 0.5) * RowMetres - a.Z) / (b.Z - a.Z));
            }
        }
        foreach (var (n, xs) in crossings)
        {
            xs.Sort();
            for (int k = 0; k + 1 < xs.Count; k += 2) span(n, xs[k], xs[k + 1]);
        }
    }

    /// <summary>The length the spans cover together, overlaps counted once.</summary>
    static double Length(List<(double A, double B)> spans)
    {
        double total = 0, end = double.NegativeInfinity;
        foreach (var (a, b) in spans.OrderBy(s => s.A))
        {
            if (b <= end) continue;
            total += b - Math.Max(a, end);
            end = b;
        }
        return total;
    }

    static List<Vec2> Circle(Vec2 c, double radius) => Geometry.Ellipse(c, new Vec2(0, 1), radius, radius, 32);

    /// <summary>A ribbon as a rectangle per segment and a disc per joint.</summary>
    static IEnumerable<IReadOnlyList<Vec2>> Pieces(IReadOnlyList<Vec2> line, double half)
    {
        foreach (var p in line) yield return Circle(p, half);
        for (int i = 1; i < line.Count; i++)
        {
            if (Vec2.Distance(line[i - 1], line[i]) < 1e-6) continue;
            var d = (line[i] - line[i - 1]).Normalized();
            var side = new Vec2(-d.Z, d.X) * half;
            yield return [line[i - 1] + side, line[i] + side, line[i] - side, line[i - 1] - side];
        }
    }
}
