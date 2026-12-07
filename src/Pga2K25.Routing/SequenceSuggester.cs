using Pga2K25.CourseFormat;

namespace Pga2K25.Routing;

/// <summary>What the suggester must respect. Empty or null fields don't constrain.</summary>
public sealed record SuggestOptions
{
    public IReadOnlySet<int> MustPlay { get; init; } = new HashSet<int>();
    public IReadOnlySet<int> MustRest { get; init; } = new HashSet<int>();
    public int? ParTotal { get; init; }
    public int? ParOut { get; init; }
    public int? ParIn { get; init; }
    public int? FirstHole { get; init; }
    public int? LastHole { get; init; }
    /// <summary>The 9th green, 10th tee and 18th green all within this many yards of the clubhouse.</summary>
    public int? TurnWithinYards { get; init; }
    public int? MaxWalkYards { get; init; }
    /// <summary>The longest run of same-par slots allowed within a nine (2 forbids any run of three).</summary>
    public int? MaxParRun { get; init; }
    /// <summary>For the low-sun penalty: the Place card's latitude, else <see cref="RoutingExposure.DefaultLatitude"/>.</summary>
    public double Latitude { get; init; } = RoutingExposure.DefaultLatitude;
    public int Results { get; init; } = 5;
    public int BeamWidth { get; init; } = 400;
}

/// <summary>One suggested order, with its report.</summary>
public sealed record Suggestion(IReadOnlyList<int> Order, double Score, RoutingReport Report)
{
    public string ParString => string.Concat(Report.Slots.Select(s => s.Hole.Par.ToString()));
}

/// <summary>
/// Suggests orders of play for holes that already exist (it never places new holes). Only runs when asked. A
/// deterministic beam search over slot-by-slot extensions, scored on total straight-line walk plus penalties for long
/// walks, same-par runs, a first or last tee shot into a low sun and walks that cross a line of play; par, first and last hole, turn and finish distance, the longest walk and the longest run
/// are hard filters. The same inputs always give the same results.
/// </summary>
public static class SequenceSuggester
{
    const double LongWalkPenalty = 200, RunPenalty = 300, LowSunPenalty = 250, CrossingWalkPenalty = 250;

    sealed record State(int[] Seq, double Score, int Walk, int RunLen, int ParFront, int ParBack);

    public static IReadOnlyList<Suggestion> Suggest(CourseModel course, HolePool pool, SuggestOptions o, CancellationToken cancel = default)
    {
        int n = pool.Plays;
        var candidates = pool.Holes.Where(h => !o.MustRest.Contains(h.Id)).Select(h => h.Id).OrderBy(i => i).ToList();
        if (candidates.Count < n) return [];
        // The clubhouse as the course order sees it (a building, else the course's 1st tee).
        var club = ClubhouseLocator.Locate(course, pool, CourseRouting.CourseOrder(pool)).At;
        int ToClub(Vec2 p) => HolePool.YardsBetween(p, club);
        int minPar = pool.Holes.Min(h => h.Par), maxPar = pool.Holes.Max(h => h.Par);

        var beam = new List<State> { new([], 0, 0, 0, 0, 0) };
        for (int slot = 1; slot <= n; slot++)
        {
            cancel.ThrowIfCancellationRequested();
            var next = new List<State>();
            foreach (var s in beam)
            {
                var used = s.Seq.ToHashSet();
                foreach (int id in candidates)
                {
                    if (used.Contains(id)) continue;
                    if (o.FirstHole is { } f && (slot == 1) != (id == f)) continue;
                    if (o.LastHole is { } l && (slot == n) != (id == l)) continue;
                    var h = pool[id];
                    bool front = slot <= 9;
                    int pf = s.ParFront + (front ? h.Par : 0), pb = s.ParBack + (front ? 0 : h.Par);
                    // Par per nine and in total stay reachable.
                    int leftFront = Math.Max(0, Math.Min(9, n) - Math.Min(slot, 9)), leftBack = Math.Max(0, n - Math.Max(slot, 9));
                    if (o.ParOut is { } po && (pf + leftFront * minPar > po || pf + leftFront * maxPar < po)) continue;
                    if (o.ParIn is { } pi && n > 9 && (pb + leftBack * minPar > pi || pb + leftBack * maxPar < pi)) continue;
                    int left = n - slot;
                    if (o.ParTotal is { } pt && (pf + pb + left * minPar > pt || pf + pb + left * maxPar < pt)) continue;
                    // Every must-play hole still fits.
                    int missing = o.MustPlay.Count(m => m != id && !used.Contains(m));
                    if (missing > left) continue;
                    // The walk in, and the same-par run.
                    int walk = 0; int run = 1;
                    if (s.Seq.Length > 0)
                    {
                        var prev = pool[s.Seq[^1]];
                        walk = HolePool.YardsBetween(prev.Green, h.BackTee);
                        if (o.MaxWalkYards is { } mw && walk > mw) continue;
                        run = slot == 10 ? 1 : prev.Par == h.Par ? s.RunLen + 1 : 1;
                    }
                    if (o.MaxParRun is { } mr && run > mr) continue;
                    // Turn and finish near the clubhouse.
                    if (o.TurnWithinYards is { } tw)
                    {
                        if (slot == 9 && n > 9 && ToClub(h.Green) > tw) continue;
                        if (slot == 10 && ToClub(h.BackTee) > tw) continue;
                        if (slot == n && ToClub(h.Green) > tw) continue;
                    }
                    double score = s.Score + walk + (walk > RoutingMetrics.LongWalkYards ? LongWalkPenalty : 0) + (run == 3 ? RunPenalty : 0);
                    // Exposure: the 1st tee shot into the rising sun, the last into the setting sun, and walks that
                    // cross a line of play among the holes placed so far (the new walk, and earlier walks over this hole).
                    if (slot == 1 && RoutingExposure.IntoLowSun(RoutingExposure.TeeShotBearing(h), o.Latitude, true)) score += LowSunPenalty;
                    if (slot == n && RoutingExposure.IntoLowSun(RoutingExposure.TeeShotBearing(h), o.Latitude, false)) score += LowSunPenalty;
                    if (s.Seq.Length > 0)
                    {
                        var prev = pool[s.Seq[^1]];
                        Vec2[] newWalk = [prev.Green, h.BackTee];
                        for (int k = 0; k + 1 < s.Seq.Length; k++)
                            if (RoutingExposure.Crossing(newWalk, pool[s.Seq[k]].Route) is not null) score += CrossingWalkPenalty;
                        for (int k = 0; k + 1 < s.Seq.Length; k++)
                            if (RoutingExposure.Crossing([pool[s.Seq[k]].Green, pool[s.Seq[k + 1]].BackTee], h.Route) is not null) score += CrossingWalkPenalty;
                    }
                    next.Add(new State([.. s.Seq, id], score, s.Walk + walk, run, pf, pb));
                }
            }
            // Keep the best, ties broken by the order itself, so the search is deterministic.
            beam = next.OrderBy(s => s.Score).ThenBy(s => string.Join(",", s.Seq.Select(x => x.ToString("D3"))), StringComparer.Ordinal).Take(o.BeamWidth).ToList();
            if (beam.Count == 0) return [];
        }
        return beam.Where(s => s.Seq.Length == n && o.MustPlay.All(s.Seq.Contains)).Take(Math.Max(1, o.Results))
            .Select((s, i) =>
            {
                var routing = new CourseRouting { Name = $"Suggestion {i + 1}", Tag = "Suggested", Order = [.. s.Seq] }.WithOutOfPlay(pool);
                return new Suggestion(s.Seq, s.Score, RoutingMetrics.Report(course, pool, routing));
            }).ToList();
    }
}
