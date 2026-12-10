using Pga2K25.CourseFormat;

namespace Pga2K25.Routing;

/// <summary>Where the clubhouse is taken to be, and why.</summary>
/// <param name="FromBuilding">True for a clubhouse building in the course; false for the routing's 1st tee.</param>
public sealed record Clubhouse(Vec2 At, bool FromBuilding, string Label, string? Asset);

public static class ClubhouseLocator
{
    /// <summary>
    /// A placed clubhouse building (any asset whose path contains "Clubhouse": the Buildings/Clubhouses models and the
    /// modular packs' clubhouses), the one nearest the course-order 1st tee when there are several. Without one, the
    /// back tee of the routing's 1st slot, labelled as such.
    /// </summary>
    public static Clubhouse Locate(CourseModel course, HolePool pool, CourseRouting routing) => Locate(course.PlacedObjects, pool, routing);

    public static Clubhouse Locate(IEnumerable<PlacedObject> objects, HolePool pool, CourseRouting routing)
    {
        var first = pool.Holes.Count > 0 ? pool.Holes[0].BackTee : new Vec2(0, 0);
        var building = objects
            .Where(o => o.AssetPath.Contains("Clubhouse", StringComparison.OrdinalIgnoreCase))
            .OrderBy(o => Vec2.Distance(o.Position, first)).FirstOrDefault();
        if (building is not null)
            return new Clubhouse(building.Position, true, "Clubhouse", building.AssetPath);
        var tee = routing.Order.Count > 0 && pool.Contains(routing.Order[0]) ? pool[routing.Order[0]].BackTee : first;
        return new Clubhouse(tee, false, "1st tee (no clubhouse in file)", null);
    }
}

/// <summary>One slot of a routing: the pool hole it plays and the walk from its green to the next tee.</summary>
/// <param name="Moved">True when the slot plays a hole other than its own number.</param>
/// <param name="WalkAfter">Straight-line yards from this green to the next slot's back tee; null after the last slot.</param>
public sealed record SlotInfo(int Slot, PoolHole Hole, bool Moved, int? WalkAfter);

/// <summary>Three or more consecutive slots of the same par within one nine, and their yardage spread at the shown tee.</summary>
public sealed record ParRun(int FromSlot, int ToSlot, int Par, int Count, int SpreadYards);

/// <summary>
/// A pool hole's tee-shot types from the hole simulator (D6), for the Power golfer from the back tee: a letter per pin
/// as on the Shot variety card, and the type names every pin has. The caller supplies them, so Routing needs no simulator.
/// </summary>
public sealed record HoleTypeTag(string Letters, IReadOnlyList<string> Shared);

/// <summary>Three or more slots in a row, within one nine, whose holes all share a tee-shot type on every pin.</summary>
/// <param name="Types">The shared type name, or names joined with " + " when several run over the same slots.</param>
public sealed record TypeRun(int FromSlot, int ToSlot, string Types, int Count);

/// <summary>Every check of one routing at one tee set.</summary>
public sealed record RoutingReport(
    CourseRouting Routing, int TeeSet, IReadOnlyList<SlotInfo> Slots,
    int ParOut, int ParIn, int[] YardsOut, int[] YardsIn,
    int Par3Out, int Par5Out, int Par3In, int Par5In,
    int? TurnWalk, int LongestWalk, int LongestWalkAfterSlot, int TotalWalk, IReadOnlyList<SlotInfo> LongWalks,
    IReadOnlyList<ParRun> Runs, Clubhouse Clubhouse, int? NinthGreenToClubhouse, int? LastGreenToClubhouse, int FirstTeeToClubhouse, int? TenthTeeToClubhouse)
{
    /// <summary>The exposure checks, when the report was asked for them.</summary>
    public ExposureReport? Exposure { get; init; }

    /// <summary>Each pool hole's tee-shot tag (null when not analysed), when the report was given them.</summary>
    public Func<int, HoleTypeTag?>? TeeTypes { get; init; }
    /// <summary>Same tee-shot type runs, from <see cref="TeeTypes"/>; empty without them.</summary>
    public IReadOnlyList<TypeRun> TypeRuns { get; init; } = [];
    /// <summary>How many slots' holes have a tee-shot tag.</summary>
    public int TypesAnalysed => TeeTypes is null ? 0 : Slots.Count(s => TeeTypes(s.Hole.Id) is not null);

    public int Par => ParOut + ParIn;
    public int[] YardsTotal => YardsOut.Zip(YardsIn, (a, b) => a + b).ToArray();
}

public static class RoutingMetrics
{
    /// <summary>A walk longer than this is flagged (straight line, green to next back tee). A starting value to tune.</summary>
    public const int LongWalkYards = 150;

    /// <summary>
    /// The routing's scorecard, walks, same-par runs and clubhouse distances, and its exposure checks when
    /// <paramref name="exposure"/> is given. Walks run from each green to the next
    /// slot's back tee in a straight line. Same-par runs never cross the turn; the code only flags them for review.
    /// </summary>
    public static RoutingReport Report(CourseModel course, HolePool pool, CourseRouting routing, int? teeSet = null, ExposureInputs? exposure = null,
        Func<int, HoleTypeTag?>? teeTypes = null)
    {
        int set = teeSet ?? Math.Max(0, pool.TeeSets - 1);
        var holes = routing.Order.Where(pool.Contains).Select(id => pool[id]).ToList();
        var slots = holes.Select((h, i) => new SlotInfo(i + 1, h, h.Id != i + 1,
            i + 1 < holes.Count ? HolePool.YardsBetween(h.Green, holes[i + 1].BackTee) : null)).ToList();
        var front = slots.Take(9).ToList(); var back = slots.Skip(9).ToList();
        int[] Yards(List<SlotInfo> s) => Enumerable.Range(0, pool.TeeSets).Select(t => s.Sum(x => x.Hole.YardsAt(t))).ToArray();

        var walks = slots.Where(s => s.WalkAfter is not null).ToList();
        var longest = walks.MaxBy(s => s.WalkAfter!.Value);
        var club = ClubhouseLocator.Locate(course, pool, routing);
        int? To(Vec2? p) => p is { } q ? HolePool.YardsBetween(q, club.At) : null;

        return new RoutingReport(routing, set, slots,
            front.Sum(s => s.Hole.Par), back.Sum(s => s.Hole.Par), Yards(front), Yards(back),
            front.Count(s => s.Hole.Par == 3), front.Count(s => s.Hole.Par >= 5), back.Count(s => s.Hole.Par == 3), back.Count(s => s.Hole.Par >= 5),
            slots.Count > 9 ? slots[8].WalkAfter : null, longest?.WalkAfter ?? 0, longest?.Slot ?? 0, walks.Sum(s => s.WalkAfter!.Value),
            walks.Where(s => s.WalkAfter > LongWalkYards).ToList(), Runs(slots, set), club,
            slots.Count >= 9 ? To(slots[8].Hole.Green) : null, slots.Count > 0 ? To(slots[^1].Hole.Green) : null,
            slots.Count > 0 ? To(slots[0].Hole.BackTee)!.Value : 0, slots.Count > 9 ? To(slots[9].Hole.BackTee) : null)
        {
            Exposure = exposure is null ? null : RoutingExposure.For(pool, routing, exposure),
            TeeTypes = teeTypes,
            TypeRuns = teeTypes is null ? [] : TypeRuns(slots, teeTypes),
        };
    }

    /// <summary>Runs of 3 or more same-par slots, never across the turn, each with its yardage spread at <paramref name="set"/>.</summary>
    public static List<ParRun> Runs(IReadOnlyList<SlotInfo> slots, int set)
    {
        var runs = new List<ParRun>();
        foreach (var nine in new[] { slots.Take(9).ToList(), slots.Skip(9).ToList() })
        {
            int i = 0;
            while (i < nine.Count)
            {
                int j = i;
                while (j + 1 < nine.Count && nine[j + 1].Hole.Par == nine[i].Hole.Par) j++;
                if (j - i + 1 >= 3)
                {
                    var yds = nine.Skip(i).Take(j - i + 1).Select(s => s.Hole.YardsAt(set)).ToList();
                    runs.Add(new ParRun(nine[i].Slot, nine[j].Slot, nine[i].Hole.Par, j - i + 1, yds.Max() - yds.Min()));
                }
                i = j + 1;
            }
        }
        return runs;
    }

    /// <summary>
    /// Runs of 3 or more slots, never across the turn, whose holes all share a tee-shot type on every pin. A hole that
    /// isn't analysed, or whose pins share no type, breaks every run. Each type is followed on its own, so Heroic +
    /// Detour, Detour, Detour is a detour run of three; types running over the same slots are reported together.
    /// </summary>
    public static List<TypeRun> TypeRuns(IReadOnlyList<SlotInfo> slots, Func<int, HoleTypeTag?> types)
    {
        var found = new List<(int From, int To, string Type)>();
        foreach (var nine in new[] { slots.Take(9).ToList(), slots.Skip(9).ToList() })
        {
            var shared = nine.Select(s => types(s.Hole.Id)?.Shared ?? []).ToList();
            foreach (string type in shared.SelectMany(t => t).Distinct())
            {
                int i = 0;
                while (i < nine.Count)
                {
                    if (!shared[i].Contains(type)) { i++; continue; }
                    int j = i;
                    while (j + 1 < nine.Count && shared[j + 1].Contains(type)) j++;
                    if (j - i + 1 >= 3) found.Add((nine[i].Slot, nine[j].Slot, type));
                    i = j + 1;
                }
            }
        }
        return found.GroupBy(f => (f.From, f.To)).OrderBy(g => g.Key.From).ThenBy(g => g.Key.To)
            .Select(g => new TypeRun(g.Key.From, g.Key.To, string.Join(" + ", g.Select(f => f.Type).Order(StringComparer.Ordinal)), g.Key.To - g.Key.From + 1))
            .ToList();
    }
}
