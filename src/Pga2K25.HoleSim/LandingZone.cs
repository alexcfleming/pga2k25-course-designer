using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;

namespace Pga2K25.HoleSim;

/// <summary>A landing zone's outline in hole-frame yards, and whether it's the ellipse fallback (too few finishes for a contour).</summary>
public sealed record LandingZoneShape(IReadOnlyList<FramePoint> Ring, bool Ellipse);

/// <summary>
/// Landing zones for the Strategy tab and the strategy sheet (5.3, D12), in one place so both draw the same shape: the
/// smallest smoothed-density region holding 80% of a line's finishes, traced and simplified; with fewer than
/// <see cref="MinSamples"/> finishes, the 10th–90th percentile ellipse instead.
/// </summary>
public static class LandingZone
{
    /// <summary>Finishes needed for a contour (the strategy sheet's <c>sheet.zoneMinSamples</c>, PLACEHOLDER).</summary>
    public const int MinSamples = 150;
    public const double Share = 0.80, SmoothYards = 4, CellYards = 1, SimplifyYards = 0.5;

    /// <summary>
    /// The middle of a set of finishes: the median across and the median along, taken separately. One finish picked by
    /// its distance (from the tee or to the pin) can lie anywhere across the landing area; this sits in the cluster.
    /// </summary>
    public static FramePoint Centre(IReadOnlyList<FramePoint> finishes)
    {
        static double Median(IEnumerable<double> v) { var l = v.OrderBy(x => x).ToList(); return l.Count % 2 == 1 ? l[l.Count / 2] : (l[l.Count / 2 - 1] + l[l.Count / 2]) / 2; }
        return new FramePoint(Median(finishes.Select(p => p.Lat)), Median(finishes.Select(p => p.Along)));
    }

    public static LandingZoneShape Contour(IReadOnlyList<FramePoint> finishes, int minSamples = MinSamples, double share = Share)
    {
        if (finishes.Count < 3) return new([], true);
        if (finishes.Count < minSamples) return new(Ellipse(finishes), true);
        double sigma = SmoothYards, reach = 3 * sigma;
        double latMin = finishes.Min(f => f.Lat) - reach - 2, alongMin = finishes.Min(f => f.Along) - reach - 2;
        int w = (int)Math.Ceiling((finishes.Max(f => f.Lat) + reach + 2 - latMin) / CellYards) + 1;
        int h = (int)Math.Ceiling((finishes.Max(f => f.Along) + reach + 2 - alongMin) / CellYards) + 1;
        var field = new Heightfield(new Vec2(latMin, alongMin), CellYards, w, h);
        var d = new double[w * h];
        int r = (int)Math.Ceiling(reach / CellYards);
        foreach (var f in finishes)
        {
            int cx = (int)Math.Round((f.Lat - latMin) / CellYards), cy = (int)Math.Round((f.Along - alongMin) / CellYards);
            for (int y = Math.Max(0, cy - r); y <= Math.Min(h - 1, cy + r); y++)
                for (int x = Math.Max(0, cx - r); x <= Math.Min(w - 1, cx + r); x++)
                {
                    double dx = latMin + x * CellYards - f.Lat, dy = alongMin + y * CellYards - f.Along;
                    double q = (dx * dx + dy * dy) / (2 * sigma * sigma);
                    if (q < 4.5) d[y * w + x] += Math.Exp(-q);
                }
        }
        // The level that 80% of the finishes sit at or above: the highest-density region holding them.
        double At(FramePoint f)
        {
            double fx = (f.Lat - latMin) / CellYards, fy = (f.Along - alongMin) / CellYards;
            int x0 = Math.Clamp((int)fx, 0, w - 2), y0 = Math.Clamp((int)fy, 0, h - 2);
            double tx = fx - x0, ty = fy - y0;
            return d[y0 * w + x0] * (1 - tx) * (1 - ty) + d[y0 * w + x0 + 1] * tx * (1 - ty) + d[(y0 + 1) * w + x0] * (1 - tx) * ty + d[(y0 + 1) * w + x0 + 1] * tx * ty;
        }
        var levels = finishes.Select(At).OrderBy(v => v).ToList();
        double level = levels[(int)Math.Floor((1 - share) * (levels.Count - 1))];
        var mask = Enumerable.Repeat(true, w * h).ToArray();
        var rings = MarchingSquares.Trace(field, d, mask, level).Where(l => l.Count >= 4).ToList();
        if (rings.Count == 0) return new(Ellipse(finishes), true);
        var biggest = rings.MaxBy(Area)!;
        var simple = PortraitParcel.SimplifyClosed(biggest, SimplifyYards);
        return new(simple.Select(v => new FramePoint(v.X, v.Z)).ToList(), false);
    }

    static double Area(List<Vec2> ring)
    {
        double a = 0;
        for (int i = 0; i < ring.Count; i++) { var p = ring[i]; var q = ring[(i + 1) % ring.Count]; a += p.X * q.Z - q.X * p.Z; }
        return Math.Abs(a / 2);
    }

    /// <summary>The 10th–90th percentile ellipse on the finishes' principal axes.</summary>
    public static IReadOnlyList<FramePoint> Ellipse(IReadOnlyList<FramePoint> finishes, int points = 48)
    {
        double mx = finishes.Average(f => f.Lat), my = finishes.Average(f => f.Along);
        double sxx = finishes.Average(f => (f.Lat - mx) * (f.Lat - mx)), syy = finishes.Average(f => (f.Along - my) * (f.Along - my));
        double sxy = finishes.Average(f => (f.Lat - mx) * (f.Along - my));
        double angle = 0.5 * Math.Atan2(2 * sxy, sxx - syy);
        var u = new FramePoint(Math.Cos(angle), Math.Sin(angle)); var v = new FramePoint(-u.Along, u.Lat);
        double Half(FramePoint axis)
        {
            var proj = finishes.Select(f => (f.Lat - mx) * axis.Lat + (f.Along - my) * axis.Along).OrderBy(x => x).ToList();
            return Math.Max(1, (proj[(int)(0.9 * (proj.Count - 1))] - proj[(int)(0.1 * (proj.Count - 1))]) / 2);
        }
        double a = Half(u), b = Half(v);
        var c = new FramePoint(mx, my);
        return Enumerable.Range(0, points).Select(i => { double t = 2 * Math.PI * i / points; return c + u * (a * Math.Cos(t)) + v * (b * Math.Sin(t)); }).ToList();
    }
}
