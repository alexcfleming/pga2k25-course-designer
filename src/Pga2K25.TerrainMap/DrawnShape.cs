using Pga2K25.CourseFormat;

namespace Pga2K25.TerrainMap;

/// <summary>A shape drawn by hand on the map, for a fairway (or anything else) the ink alone can't give.</summary>
public static class DrawnShape
{
    /// <summary>The nearest point on the sheets' lines to <paramref name="at"/>, when it is within <paramref name="within"/> metres; else the point itself.</summary>
    public static Vec2 Snap(IEnumerable<SketchLines> sheets, Vec2 at, double within)
    {
        var best = at;
        foreach (var line in sheets.SelectMany(s => s.Lines).Where(l => !l.Construction))
            for (int i = 2; i + 1 < line.Xz.Length; i += 2)
            {
                Vec2 a = new(line.Xz[i - 2], line.Xz[i - 1]), d = new Vec2(line.Xz[i], line.Xz[i + 1]) - a;
                double t = Math.Clamp(((at.X - a.X) * d.X + (at.Z - a.Z) * d.Z) / Math.Max(1e-9, d.X * d.X + d.Z * d.Z), 0, 1);
                if (Vec2.Distance(at, a + d * t) is var far && far <= within) { within = far; best = a + d * t; }
            }
        return best;
    }

    /// <summary>The shape round these points, a fairway until it is said otherwise; null when they go round nothing.</summary>
    public static SketchShape? Make(IReadOnlyList<Vec2> points)
    {
        double twice = 0;
        for (int i = 0; i < points.Count; i++)
        {
            Vec2 a = points[i], b = points[(i + 1) % points.Count];
            twice += a.X * b.Z - b.X * a.Z;
        }
        double yards = Math.Abs(twice) / 2 * TerrainSurvey.YardsPerMetre * TerrainSurvey.YardsPerMetre;
        return points.Count < 3 || yards < OpenShapes.Smallest ? null
            : new SketchShape(SketchKinds.Fairway, points.SelectMany(p => new[] { Math.Round(p.X, 2), Math.Round(p.Z, 2) }).ToArray(), Math.Round(yards), Added: true);
    }
}
