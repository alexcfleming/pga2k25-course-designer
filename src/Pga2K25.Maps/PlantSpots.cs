using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>Where a course's plants stand on a page, for the styles that draw planting plant by plant or as masses.</summary>
static class PlantSpots
{
    /// <summary>The most plants or grasses spread out for one scatter group or planted area, which store no positions.</summary>
    const int MaxScatter = 4000;

    /// <summary>Every plant of some kinds, on the page. Scatter groups and planted areas store no positions: theirs are spread at random inside them.</summary>
    public static IEnumerable<(PlantKind Kind, SKPoint At, double Scale)> On(CourseModel course, MapProjection projection, int seed, params PlantKind[] kinds)
    {
        var rnd = new Random(seed);
        foreach (var o in course.PlacedObjects)
            if (PlantSpecies.Of(o.AssetPath) is { } s && kinds.Contains(s.Kind)) yield return (s.Kind, projection.Map(o.Position), o.Scale);
        foreach (var g in course.PlacedClusters)
        {
            if (PlantSpecies.Of(g.AssetPath) is not { } s || !kinds.Contains(s.Kind)) continue;
            for (int i = Math.Min(g.Count, MaxScatter); i > 0; i--)
            {
                double a = rnd.NextDouble() * Math.PI * 2, d = Math.Sqrt(rnd.NextDouble()) * g.Radius;
                yield return (s.Kind, projection.Map(g.Centre + new Vec2(Math.Cos(a) * d, Math.Sin(a) * d)), 1);
            }
        }
        foreach (var area in course.PlacedAreas)
        {
            if (PlantSpecies.Of(area.AssetPath) is not { } s || !kinds.Contains(s.Kind) || area.Outline.Count < 3) continue;
            double x0 = area.Outline.Min(p => p.X), x1 = area.Outline.Max(p => p.X), z0 = area.Outline.Min(p => p.Z), z1 = area.Outline.Max(p => p.Z);
            for (int want = Math.Min(area.EstimatedCount, MaxScatter), tries = want * 4; want > 0 && tries > 0; tries--)
            {
                var p = new Vec2(x0 + rnd.NextDouble() * (x1 - x0), z0 + rnd.NextDouble() * (z1 - z0));
                if (Geometry.Contains(area.Outline, p)) { yield return (s.Kind, projection.Map(p), 1); want--; }
            }
        }
    }
}
