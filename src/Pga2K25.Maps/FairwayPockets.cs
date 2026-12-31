using System.Runtime.CompilerServices;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// Small patches of bare ground shut in on every side by fairway (or fairway and green). The game shows fairway there
/// although no fairway outline covers them: Alex confirmed it on his own courses, short of Blackwolf Lenz Heights 5's green
/// and round Pilolcura 13's bunkers, the larger about 830 sq yd (30 Dec 2026).
/// Larger patches are left as the file has them (Cassimbo has three of 1,300 sq yd or more, not checked in the game), and
/// so is any patch mostly covered by another surface or with water in it.
/// </summary>
public static class FairwayPockets
{
    /// <summary>The largest patch filled, m² (1,000 sq yd): a little over the largest one seen as fairway in the game.</summary>
    public const double LargestSquareMetres = 836;
    const double SmallestSquareMetres = 2, StepMetres = 1;

    static readonly ConditionalWeakTable<CourseModel, List<List<Vec2>>> Known = new();

    /// <summary>The course's patches, each one closed outline. Worked out once a course.</summary>
    public static List<List<Vec2>> For(CourseModel course) => Known.GetValue(course, c =>
    {
        List<List<Vec2>> Of(params int[] surfaces) => c.SurfaceSplines.Where(s => s.Closed && s.Points.Count >= 3 && surfaces.Contains(s.Surface))
            .Select(s => Geometry.SampleSpline(s, 12)).Where(o => o.Count >= 3).ToList();
        return Find(Of(Surfaces.Fairway), Of(Surfaces.Green),
            Of(Surfaces.Rough, Surfaces.HeavyRough, Surfaces.Bunker, Surfaces.Path3, Surfaces.Waste), p => Wet(c, p));
    });

    static bool Wet(CourseModel course, Vec2 p) =>
        course.Water.Any(w => w.Local(p) is var q && Math.Abs(q.X) <= w.HalfX && Math.Abs(q.Z) <= w.HalfZ) ||
        course.WaterPaths.Any(w => Geometry.SampleSpline(w.Path, 4) is var line && (w.IsBody && Geometry.Contains(line, p) || line.Any(q => Vec2.Distance(p, q) <= Math.Max(2, w.Path.Width / 2))));

    /// <param name="covers">Closed outlines of every other surface.</param>
    /// <param name="wet">True for a spot with water on it; null for none anywhere.</param>
    public static List<List<Vec2>> Find(IReadOnlyList<List<Vec2>> fairways, IReadOnlyList<List<Vec2>> greens, IReadOnlyList<List<Vec2>> covers, Func<Vec2, bool>? wet = null)
    {
        if (fairways.Count == 0) return [];
        using var all = new SKPathBuilder { FillType = SKPathFillType.Winding };
        foreach (var r in fairways.Concat(greens).Where(r => r.Count >= 3))
            all.AddPoly(Geometry.OneWayRound(r).Select(p => new SKPoint((float)p.X, (float)p.Z)).ToArray(), close: true);
        using var path = all.Detach();
        using var union = path.Simplify();
        if (union is null) return [];
        var rings = SitePlanRenderer.RingsOf(union).Where(r => r.Count >= 3).Select(r => r.Select(p => new Vec2(p.X, p.Y)).ToList()).ToList();

        var found = new List<List<Vec2>>();
        foreach (var ring in rings)
        {
            double area = Geometry.Area(ring);
            if (area < SmallestSquareMetres || area > LargestSquareMetres) continue;
            int spots = 0, bare = 0; bool dry = true, open = true;
            double x0 = ring.Min(p => p.X), x1 = ring.Max(p => p.X), z0 = ring.Min(p => p.Z), z1 = ring.Max(p => p.Z);
            double step = Math.Min(StepMetres, Math.Sqrt(area) / 6);
            for (double x = x0 + step / 2; x < x1 && dry && open; x += step)
                for (double z = z0 + step / 2; z < z1; z += step)
                {
                    var p = new Vec2(x, z);
                    if (!Geometry.Contains(ring, p)) continue;
                    // A ring round turf is an island of fairway, not a patch of bare ground.
                    if (spots == 0 && path.Contains((float)x, (float)z)) { open = false; break; }
                    if (wet?.Invoke(p) == true) { dry = false; break; }
                    spots++;
                    if (!covers.Any(c => Geometry.Contains(c, p))) bare++;
                }
            if (open && dry && spots > 0 && bare * 2 >= spots) found.Add(Geometry.OneWayRound(ring));
        }
        return found;
    }
}
