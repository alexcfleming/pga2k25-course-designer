using Pga2K25.CourseFormat;

namespace Pga2K25.Routing;

/// <summary>
/// One hole of the pool, as the course file has it. <see cref="Id"/> is the file's hole number (the "club number"),
/// <see cref="Yards"/> its length for each tee set, front to back, exactly as the game's own tee-set lengths.
/// </summary>
public sealed record PoolHole(int Id, int Par, IReadOnlyList<Vec2> Tees, IReadOnlyList<Vec2> Route, IReadOnlyList<int> Yards)
{
    /// <summary>The back tee (the last tee marker), else the route's start.</summary>
    public Vec2 BackTee => Tees.Count > 0 ? Tees[^1] : Route[0];

    /// <summary>The green anchor, the route's last point.</summary>
    public Vec2 Green => Route[^1];

    /// <summary>Yards from tee set <paramref name="set"/> (0 = front); holes with fewer tees use their last.</summary>
    public int YardsAt(int set) => Yards.Count == 0 ? 0 : Yards[Math.Clamp(set, 0, Yards.Count - 1)];
}

/// <summary>Every hole in the course file, the material routings are made from. A course with more than 18 holes has spares.</summary>
public sealed class HolePool
{
    public const double Yard = 0.9144;

    public IReadOnlyList<PoolHole> Holes { get; }

    /// <summary>The course's tee sets (the most tees any hole has).</summary>
    public int TeeSets { get; }

    /// <summary>How many holes a routing plays: 18, or every hole on a smaller course.</summary>
    public int Plays => Math.Min(18, Holes.Count);

    readonly Dictionary<int, PoolHole> _byId;

    public HolePool(IReadOnlyList<PoolHole> holes)
    {
        Holes = holes.OrderBy(h => h.Id).ToList();
        _byId = Holes.ToDictionary(h => h.Id);
        TeeSets = Holes.Count == 0 ? 0 : Holes.Max(h => Math.Max(1, h.Yards.Count));
    }

    public PoolHole this[int id] => _byId[id];
    public bool Contains(int id) => _byId.ContainsKey(id);

    /// <summary>The pool from a course: one entry per hole, lengths from <see cref="Hole.TeeSetLength"/> in whole yards.</summary>
    public static HolePool From(CourseModel course)
    {
        int sets = course.Holes.Count == 0 ? 0 : course.Holes.Max(h => Math.Max(1, h.Tees.Count));
        return new HolePool(course.Holes.Where(h => h.Route.Count >= 2).Select(h => new PoolHole(h.Number, h.Par, h.Tees, h.Route,
            Enumerable.Range(0, sets).Select(s => (int)Math.Round(h.TeeSetLength(s) / Yard)).ToList())).ToList());
    }

    /// <summary>Straight-line yards between two points.</summary>
    public static int YardsBetween(Vec2 a, Vec2 b) => (int)Math.Round(Vec2.Distance(a, b) / Yard);
}
