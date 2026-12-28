using System.Runtime.CompilerServices;
using Pga2K25.CourseFormat;

namespace Pga2K25.GreensBook;

/// <summary>
/// Plants as they show above the ground. Designers bury trees: they enlarge one and sink it until only the top is left,
/// as filler that reads as a bush. A plant's height is in the course file and the ground's is replayed, so how far it is
/// sunk can be worked out, but how tall it is can't: that is the plant list's estimate. So a buried plant always leaves
/// at least a bush's worth showing, and one that shows no more than a bush does counts as one everywhere.
/// </summary>
public static class BuriedPlants
{
    /// <summary>Sunk less than this (m) is not burying: the replayed ground is about that far out in places.</summary>
    public const double MinSunk = 0.9;

    /// <summary>What a buried plant leaves showing at the least (m), 5½ ft: nobody buries a plant to hide all of it.</summary>
    public const double LeastShowing = 1.7;

    /// <summary>A buried tree showing less than this (m), 10 ft, counts as a bush.</summary>
    public const double BushBelow = 3.05;

    /// <summary>The largest a buried top is drawn on the maps, as a bush's size.</summary>
    const double LargestTop = 1.3;

    static readonly ConditionalWeakTable<IReadOnlyList<PlacedObject>, IReadOnlyList<PlacedObject>> Known = new();

    /// <summary>
    /// The course's placed objects with every tree and bush as it shows: buried ones marked and cut down, and all of them
    /// at the plant list's size. Everything else is passed through. Worked out once per list of objects.
    /// </summary>
    public static IReadOnlyList<PlacedObject> AsPlanted(this CourseModel course) => Known.GetValue(course.PlacedObjects, _ => Build(course));

    static bool Woody(PlacedObject o) => o.Species is { Kind: PlantKind.Tree or PlantKind.Bush };

    static IReadOnlyList<PlacedObject> Build(CourseModel course)
    {
        var all = course.PlacedObjects.Select(o => Woody(o) && o.Species!.Size != 1 ? o with { Scale = o.Scale * o.Species.Size } : o).ToArray();
        // The ground under each plant that doesn't simply stand on it, replayed tile by tile as for rocks.
        var held = Enumerable.Range(0, all.Length).Where(i => all[i].Height is not null && Woody(all[i]));
        foreach (var tile in held.GroupBy(i => ((int)Math.Floor(all[i].Position.X / 300), (int)Math.Floor(all[i].Position.Z / 300))))
        {
            var min = new Vec2(tile.Min(i => all[i].Position.X) - 4, tile.Min(i => all[i].Position.Z) - 4);
            var max = new Vec2(tile.Max(i => all[i].Position.X) + 4, tile.Max(i => all[i].Position.Z) + 4);
            var ground = TerrainReplay.Build(course, min, max, new TerrainModelOptions { CellMetres = 1, LargeBrushHardness = 0.3 });
            foreach (int i in tile) all[i] = Sunk(all[i], ground.Sample(all[i].Position) - all[i].Height!.Value);
        }
        return all;
    }

    /// <summary><paramref name="plant"/> with its foot <paramref name="metres"/> below the ground.</summary>
    public static PlacedObject Sunk(PlacedObject plant, double metres)
    {
        if (metres < MinSunk || plant.Species is not { } s) return plant;
        double scale = PlantSpots.Drawn(plant.Scale), tall = PlantSpecies.StandardFeet(s.Look) * 0.3048 * 0.95 * scale;   // the very tip is too thin to see
        double sunk = Math.Min(metres, Math.Max(0, tall - LeastShowing));
        if (sunk <= 0) return plant;
        double shows = tall - sunk;
        bool top = s.Kind == PlantKind.Tree && shows < BushBelow;
        return plant with
        {
            Sunk = (sunk, scale), Scale = top || s.Kind == PlantKind.Bush ? Math.Min(scale, LargestTop) : scale,
            Species = top ? s with { Kind = PlantKind.Bush } : s,
        };
    }
}
