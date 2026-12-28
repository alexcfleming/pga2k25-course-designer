using System.Runtime.CompilerServices;
using Pga2K25.CourseFormat;

namespace Pga2K25.GreensBook;

/// <summary>One tree or bush standing on the course.</summary>
/// <param name="Placed">True for a plant placed singly, where the file puts it; false for one of a scatter group or a
/// planted area, whose spot is made up (the game scatters them from a seed the file doesn't hold).</param>
public sealed record PlantSpot(Vec2 At, double Scale, PlantSpecies Species, bool Placed)
{
    /// <summary>How far (m) a buried plant's foot is under the ground.</summary>
    public double SunkMetres { get; init; }
}

/// <summary>
/// Where every planted tree and bush stands: the ones placed singly, then the right number for each scatter group and
/// planted area at made-up spots. The spots are the same every time and depend only on the course, so the trees the 3D
/// view shows are the trees that stop a shot in the hole simulator. Spots in water are left in: only the caller knows
/// where its water lies.
/// </summary>
public static class PlantSpots
{
    /// <summary>The most plants, before the scattered ones are thinned evenly.</summary>
    public const int Limit = 60_000;

    static readonly ConditionalWeakTable<CourseModel, IReadOnlyList<PlantSpot>> Known = new();

    /// <summary>The course's plants at the usual <see cref="Limit"/>, worked out once per course.</summary>
    public static IReadOnlyList<PlantSpot> Of(CourseModel course) => Known.GetValue(course, c => Of(c, Limit));

    /// <summary>How many trees and bushes the file holds or implies, before thinning.</summary>
    public static int InFile(CourseModel course) =>
        course.PlacedObjects.Count(o => Woody(o.Species) is not null)
        + course.PlacedClusters.Where(c => Woody(c.Species) is not null).Sum(c => c.Count)
        + course.PlacedAreas.Where(a => Woody(a.Species) is not null).Sum(a => a.EstimatedCount);

    public static IReadOnlyList<PlantSpot> Of(CourseModel course, int limit)
    {
        var plants = new List<PlantSpot>();
        foreach (var o in course.AsPlanted())
            if (Woody(o.Species) is { } s) plants.Add(new PlantSpot(o.Position, o.Sunk?.Scale ?? Drawn(o.Scale), s, true) { SunkMetres = o.Sunk?.Metres ?? 0 });

        // Singles are kept whole; scatter is thinned evenly when the course holds more than the limit.
        int scattered = InFile(course) - plants.Count;
        double keep = scattered == 0 ? 1 : Math.Clamp((limit - plants.Count) / (double)scattered, 0, 1);
        var random = new Random(2025);
        foreach (var g in course.PlacedClusters)
        {
            if (Woody(g.Species) is not { } species) continue;
            int n = (int)Math.Round(g.Count * keep);
            for (int i = 0; i < n; i++)
            {
                double r = g.Radius * Math.Sqrt(random.NextDouble()), a = random.NextDouble() * Math.Tau;
                plants.Add(new PlantSpot(g.Centre + new Vec2(Math.Cos(a) * r, Math.Sin(a) * r), (0.8 + 0.4 * random.NextDouble()) * species.Size, species, false));
            }
        }
        foreach (var area in course.PlacedAreas)
        {
            var o = area.Outline;
            if (o.Count < 3 || Woody(area.Species) is not { } species) continue;
            double x0 = o.Min(p => p.X), x1 = o.Max(p => p.X), z0 = o.Min(p => p.Z), z1 = o.Max(p => p.Z);
            int n = (int)Math.Round(area.EstimatedCount * keep);
            for (int i = 0, tries = 0; i < n && tries < n * 20; tries++)
            {
                var at = new Vec2(x0 + random.NextDouble() * (x1 - x0), z0 + random.NextDouble() * (z1 - z0));
                if (!Geometry.Contains(o, at)) continue;
                i++;
                plants.Add(new PlantSpot(at, (0.8 + 0.4 * random.NextDouble()) * species.Size, species, false));
            }
        }
        return plants;
    }

    /// <summary>A plant's size as it is drawn: very small and very large ones are held in.</summary>
    public static double Drawn(double scale) => Math.Clamp(scale, 0.3, 4);

    static PlantSpecies? Woody(PlantSpecies? species) => species is { Kind: PlantKind.Tree or PlantKind.Bush } s ? s : null;
}
