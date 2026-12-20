namespace Pga2K25.HoleSim;

public enum ShotType { Open, LayUp, Penal, Detour, Heroic }

/// <summary>One type a shot was judged to be, how far its rule cleared its threshold (in units of that threshold) and the numbers that fired it.</summary>
public sealed record ShotTypeLabel(ShotType Type, double Strength, IReadOnlyList<string> Evidence);

/// <summary>
/// What <see cref="ShotTypes.Classify"/> found. <see cref="Labels"/> are ordered by strength; empty means Unclassified,
/// with <see cref="NearestMiss"/> naming the rule that came closest. Not judged under drive-only pricing.
/// </summary>
public sealed record ShotTypeResult(bool Judged, IReadOnlyList<ShotTypeLabel> Labels, string? NearestMiss, string? Exception)
{
    public static ShotTypeResult NotJudged { get; } = new(false, [], null, null);

    public bool Has(ShotType t) => Labels.Any(l => l.Type == t);

    /// <summary>D5: at most two labels, joined as "Heroic + Detour", then "+N more".</summary>
    public string Text
    {
        get
        {
            if (!Judged) return "Not judged";
            if (Labels.Count == 0) return "Unclassified";
            var s = string.Join(" + ", Labels.Take(2).Select(l => ShotTypes.Name(l.Type)));
            return Labels.Count > 2 ? $"{s} +{Labels.Count - 2} more" : s;
        }
    }
}

/// <summary>A connected patch of bunker, water or scrub on the hole's grid (1-yd cells).</summary>
public sealed record HazardPatch(Ground Ground, IReadOnlyList<(int X, int Y)> Cells, FramePoint Centroid, double AlongMin, double AlongMax)
{
    public int Area => Cells.Count;

    readonly HashSet<(int, int)>? _set;
    internal bool Contains(int x, int y) => (_set ?? Cells.Select(c => (c.X, c.Y)).ToHashSet()).Contains((x, y));
    internal HazardPatch(Ground ground, HashSet<(int, int)> cells, FramePoint centroid, double alongMin, double alongMax)
        : this(ground, cells.OrderBy(c => c.Item2).ThenBy(c => c.Item1).Select(c => (X: c.Item1, Y: c.Item2)).ToList(), centroid, alongMin, alongMax) => _set = cells;
}

/// <summary>
/// The shot-type classifier (5.3, E4): Open, Lay-up, Penal, Detour and Heroic, from a line grade priced through the
/// hole. Thresholds are the Strategy assumption rows (all PLACEHOLDERs) and the Lines tab's bands. Several types can fire
/// (hybrids); none firing is Unclassified with the nearest miss stated.
/// </summary>
public static class ShotTypes
{
    public static string Name(ShotType t) => t switch
    {
        ShotType.Open => "Open", ShotType.LayUp => "Lay-up", ShotType.Penal => "Penal", ShotType.Detour => "Detour", _ => "Heroic",
    };

    /// <summary>Patches smaller than this (sq yd) are ignored, as the design experiments ignore them.</summary>
    public const int MinPatchArea = 20;

    /// <summary>A candidate's hazard share: bunker + water + scrub finishes.</summary>
    public static double HazardShare(LineCandidate c) => c.Share(Ground.Bunker) + c.Share(Ground.Water) + c.Share(Ground.Scrub);

    /// <param name="grade">The shot's grade; must be priced through the hole, or the result is "Not judged".</param>
    /// <param name="grid">The hole's surfaces, for the hazard patches.</param>
    /// <param name="from">Where the shot is played from (the tee is the frame's origin).</param>
    /// <param name="driver">The club that counts as the driver for Lay-up (tee shots); null on approaches.</param>
    /// <param name="second">Par 5 second shot: its go-or-lay-up plan, for Lay-up.</param>
    /// <param name="approach">An approach grade (<see cref="LineGrading.Approach"/>): already priced by where it finishes, so always judged.</param>
    public static ShotTypeResult Classify(LineGrade grade, SurfaceGrid grid, FramePoint from, StrategySettings t, string? driver = "Driver", SecondShotPlan? second = null,
        bool approach = false)
    {
        if (grade.Candidates.Count == 0 || !approach && grade.Candidates.Any(c => c.Pricing != LinePricing.ThroughHole)) return ShotTypeResult.NotJudged;
        if (approach) driver = null;
        var patches = Patches(grid, from, grade.Candidates);
        var rules = new List<(ShotType Type, double Margin, List<string> Evidence)>
        {
            Open(grade, t), LayUp(grade, driver, second), Penal(grade, grid, from, patches), Detour(grade, grid, from, patches, t),
        };
        var heroic = Heroic(grade, grid, from, patches, t);
        // Heroic with no safer viable alternative is Penal instead (when Penal didn't already fire on its own).
        if (heroic.Margin >= 0 && !heroic.Alternative)
        {
            heroic.Evidence.Add("No viable play with a lower hazard share: penal, not heroic.");
            int p = rules.FindIndex(r => r.Type == ShotType.Penal);
            if (rules[p].Margin < 0) rules[p] = (ShotType.Penal, heroic.Margin, heroic.Evidence);
            heroic = (-1, heroic.Evidence, false);
        }
        rules.Add((ShotType.Heroic, heroic.Margin, heroic.Evidence));

        var fired = rules.Where(r => r.Margin >= 0).OrderByDescending(r => r.Margin)
            .Select(r => new ShotTypeLabel(r.Type, r.Margin, r.Evidence)).ToList();
        string? miss = null;
        if (fired.Count == 0)
        {
            var near = rules.MaxBy(r => r.Margin);
            miss = $"Nearest: {Name(near.Type)}, {(-near.Margin).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} threshold units short. {near.Evidence.LastOrDefault()}";
        }
        // D1: a single ideal line is an allowed exception on a Penal or Open shot.
        string? exception = !grade.SingleIdealLine ? null
            : fired.Any(l => l.Type == ShotType.Penal) ? "penal (exception)"
            : fired.Any(l => l.Type == ShotType.Open) ? "open (exception)" : null;
        return new ShotTypeResult(true, fired, miss, exception);
    }

    static string F(double v, string f = "0.00") => v.ToString(f, System.Globalization.CultureInfo.InvariantCulture);
    static string P(double v) => (v * 100).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%";

    /// <summary>Open: every candidate viable, and every viable candidate's hazard share at most <c>strategy.open.hazardMax</c>.</summary>
    static (ShotType, double, List<string>) Open(LineGrade g, StrategySettings t)
    {
        int notViable = g.Candidates.Count(c => !g.Viable(c));
        var worst = g.Candidates.Where(g.Viable).MaxBy(HazardShare);
        double share = worst is null ? 0 : HazardShare(worst);
        var ev = new List<string> { $"{g.Candidates.Count - notViable} of {g.Candidates.Count} plays viable.", $"Highest hazard share on a viable play {P(share)} (allowed {P(t.OpenHazardMax)})." };
        if (notViable > 0) return (ShotType.Open, -(double)notViable / g.Candidates.Count, ev);
        return (ShotType.Open, (t.OpenHazardMax - share) / Math.Max(1e-9, t.OpenHazardMax), ev);
    }

    /// <summary>Lay-up: the best play isn't the driver and no driver play is viable; on a par 5 second, the plan lays up and going costs more than Good.</summary>
    static (ShotType, double, List<string>) LayUp(LineGrade g, string? driver, SecondShotPlan? second)
    {
        if (second is not null)
        {
            var lay = second.BestLayup;
            double extra = lay is null ? double.NaN : second.Go.Expected - lay.Expected;
            var ev = new List<string> { lay is null ? "No lay-up option." : $"Going costs {F(extra)} more than laying up to {F(lay.TargetYards, "0")} yds (Good is {F(LineBands.Good)})." };
            if (lay is null) return (ShotType.LayUp, -1, ev);
            return (ShotType.LayUp, second.ShouldGo ? Math.Min(-1e-9, extra / LineBands.Good - 1) : extra / LineBands.Good - 1, ev);
        }
        var best = g.Candidates.MinBy(c => c.Expected)!;
        var drives = g.Candidates.Where(c => c.Club == driver).ToList();
        if (driver is null || drives.Count == 0) return (ShotType.LayUp, -1, ["No driver plays to compare."]);
        double driverCost = drives.Min(c => g.Cost(c) - c.Ci95);
        var e = new List<string> { $"Best play: {best.Club}.", $"Cheapest driver play costs {F(driverCost)} beyond its noise (viable up to {F(LineBands.Good)})." };
        if (best.Club == driver) return (ShotType.LayUp, -1, e);
        return (ShotType.LayUp, driverCost / LineBands.Good - 1, e);
    }

    /// <summary>Penal: one line, its path to landing carries a hazard, and every play outside it (there must be one) costs at least the single-line gap.</summary>
    static (ShotType, double, List<string>) Penal(LineGrade g, SurfaceGrid grid, FramePoint from, IReadOnlyList<HazardPatch> patches)
    {
        var ev = new List<string> { $"{g.Lines.Count} line(s)." };
        if (g.Lines.Count != 1) return (ShotType.Penal, -Math.Abs(g.Lines.Count - 1), ev);
        var line = g.Lines[0];
        var carried = patches.Select(p => (p, Bite(grid, p, from, line.Best.Target))).Where(x => x.Item2 > 0).ToList();
        var outside = g.Candidates.Except(line.Members).ToList();
        double gap = outside.Count == 0 ? double.PositiveInfinity : outside.Min(g.Cost);
        ev.Add(carried.Count == 0 ? "Its path carries no hazard." : $"Its path carries {string.Join(", ", carried.Select(x => $"{Grounds.Name(x.p.Ground).ToLowerInvariant()} ({F(x.Item2, "0")} yds)"))}.");
        ev.Add(double.IsInfinity(gap) ? "No play outside the line." : $"Cheapest play outside it costs {F(gap)} (single-line gap {F(LineBands.SingleLineGap)}).");
        if (carried.Count == 0) return (ShotType.Penal, -0.5, ev);
        // Every play inside the one line is forgiving, not penal (as the Lines tab's single-line flag reads it).
        if (double.IsInfinity(gap)) { ev.Add("Every play is in the line: forgiving, not penal."); return (ShotType.Penal, -0.5, ev); }
        return (ShotType.Penal, gap / LineBands.SingleLineGap - 1, ev);
    }

    /// <summary>Detour: enough lines, two of them either side of the same hazard, or one carrying it and one going round.</summary>
    static (ShotType, double, List<string>) Detour(LineGrade g, SurfaceGrid grid, FramePoint from, IReadOnlyList<HazardPatch> patches, StrategySettings t)
    {
        var ev = new List<string> { $"{g.Lines.Count} line(s) (need {t.DetourMinLines})." };
        if (g.Lines.Count < t.DetourMinLines) return (ShotType.Detour, (double)g.Lines.Count / t.DetourMinLines - 1, ev);
        foreach (var p in patches)
            for (int i = 0; i < g.Lines.Count; i++)
                for (int j = i + 1; j < g.Lines.Count; j++)
                {
                    var a = g.Lines[i].Best.Target; var b = g.Lines[j].Best.Target;
                    // The hazard must be in play where these lines land (not a patch both fly over off the tee).
                    if (!InLanding(p, g.Lines[i].Best, g.Lines[j].Best)) continue;
                    bool reach = Math.Max(a.Along, b.Along) >= p.AlongMin;
                    bool sides = reach && (a.Lat - p.Centroid.Lat) * (b.Lat - p.Centroid.Lat) < 0;
                    double ba = Bite(grid, p, from, a), bb = Bite(grid, p, from, b);
                    bool carryRound = (ba > 0) != (bb > 0) && (ba > 0 ? b : a).Along >= p.AlongMin;
                    if (!sides && !carryRound) continue;
                    ev.Add(sides
                        ? $"Lines {g.Lines[i].Letter} and {g.Lines[j].Letter} pass either side of the {Grounds.Name(p.Ground).ToLowerInvariant()} centred {F(p.Centroid.Lat, "0")} yds across, {F(p.Centroid.Along, "0")} yds out."
                        : $"Line {(ba > 0 ? g.Lines[i] : g.Lines[j]).Letter} carries the {Grounds.Name(p.Ground).ToLowerInvariant()} ({F(Math.Max(ba, bb), "0")} yds) and line {(ba > 0 ? g.Lines[j] : g.Lines[i]).Letter} goes round it.");
                    return (ShotType.Detour, (double)g.Lines.Count / t.DetourMinLines - 1, ev);
                }
        ev.Add("No two lines split round or carry-and-skirt the same hazard where they land.");
        return (ShotType.Detour, -0.5, ev);
    }

    /// <summary>
    /// Heroic: inside one club's viable aims, more bite on a hazard costs fewer strokes (ρ(bite, E) ≤ −rho) and risks
    /// more (ρ(bite, hazard share) ≥ rho), over at least the minimum aim span; a safer viable play must exist.
    /// </summary>
    static (double Margin, List<string> Evidence, bool Alternative) Heroic(LineGrade g, SurfaceGrid grid, FramePoint from, IReadOnlyList<HazardPatch> patches, StrategySettings t)
    {
        (double Margin, List<string> Evidence, bool Alternative) best = (double.NegativeInfinity, ["No club has a hazard gradient across its viable aims."], true);
        foreach (var club in g.Candidates.Select(c => c.Club).Distinct())
        {
            var viable = g.Candidates.Where(c => c.Club == club && g.Viable(c)).ToList();
            if (viable.Count < 3) continue;
            double span = viable.Max(c => c.Offset.Lat) - viable.Min(c => c.Offset.Lat);
            foreach (var p in patches)
            {
                var bite = viable.Select(c => Bite(grid, p, from, c.Target)).ToArray();
                if (bite.Max() - bite.Min() < 1) continue;
                double rE = Spearman(bite, viable.Select(c => c.Expected).ToArray());
                double rH = Spearman(bite, viable.Select(HazardShare).ToArray());
                double m = Math.Min(Math.Min((-rE - t.HeroicRho) / t.HeroicRho, (rH - t.HeroicRho) / t.HeroicRho), span / t.HeroicMinSpan - 1);
                if (m <= best.Margin) continue;
                var boldest = viable[Array.IndexOf(bite, bite.Max())];
                bool alt = g.Candidates.Any(c => g.Viable(c) && HazardShare(c) < HazardShare(boldest));
                best = (m, [
                    $"{club} over the {Grounds.Name(p.Ground).ToLowerInvariant()} centred {F(p.Centroid.Lat, "0")} yds across, {F(p.Centroid.Along, "0")} yds out: bite {F(bite.Min(), "0")}–{F(bite.Max(), "0")} yds across {viable.Count} viable aims spanning {F(span, "0")} yds (need {F(t.HeroicMinSpan, "0")}).",
                    $"ρ(bite, E) {F(rE)} (need ≤ −{F(t.HeroicRho)}); ρ(bite, hazard share) {F(rH)} (need ≥ {F(t.HeroicRho)}).",
                ], alt);
            }
        }
        if (double.IsNegativeInfinity(best.Margin)) best.Margin = -1;
        return best;
    }

    /// <summary>Yards short of the landing area a hazard can start and still be in play for Detour (a carry onto the landing area).</summary>
    public const double LandingShort = 60;

    /// <summary>
    /// Whether a patch is in play where two lines land: it overlaps, along the hole, the span from <see cref="LandingShort"/>
    /// yds short of the nearer line's 10th-percentile finish to 10 yds past the further line's 90th-percentile finish.
    /// </summary>
    public static bool InLanding(HazardPatch p, LineCandidate a, LineCandidate b)
    {
        static (double Lo, double Hi) Span(LineCandidate c)
        {
            if (c.Finishes.Count == 0) return (c.Target.Along, c.Target.Along);
            var al = c.Finishes.Select(f => f.Along).OrderBy(x => x).ToList();
            return (al[(int)(0.1 * (al.Count - 1))], al[(int)(0.9 * (al.Count - 1))]);
        }
        var (alo, ahi) = Span(a); var (blo, bhi) = Span(b);
        double lo = Math.Min(alo, blo) - LandingShort, hi = Math.Max(ahi, bhi) + 10;
        return p.AlongMax >= lo && p.AlongMin <= hi;
    }

    /// <summary>Yards of the straight flight line from <paramref name="from"/> to <paramref name="to"/> that run over the patch.</summary>
    public static double Bite(SurfaceGrid grid, HazardPatch p, FramePoint from, FramePoint to)
    {
        double len = from.DistanceTo(to);
        if (len < 1e-9 || to.Along < p.AlongMin - 1 && from.Along < p.AlongMin - 1) return 0;
        int n = (int)Math.Ceiling(len * 2), over = 0;
        for (int k = 0; k < n; k++)
        {
            var q = from + (to - from) * ((k + 0.5) / n);
            int x = (int)Math.Floor(q.Lat - grid.LatMin), y = (int)Math.Floor(q.Along - grid.AlongMin);
            if (p.Contains(x, y)) over++;
        }
        return over * len / n;
    }

    /// <summary>Hazard patches near play: connected bunker, water and scrub cells of at least <see cref="MinPatchArea"/> sq yd, out as far as the longest target plus 30 yds and overlapping the targets' width plus 40 yds each side.</summary>
    public static IReadOnlyList<HazardPatch> Patches(SurfaceGrid grid, FramePoint from, IReadOnlyList<LineCandidate> candidates)
    {
        double reach = candidates.Count == 0 ? double.PositiveInfinity : candidates.Max(c => c.Target.Along) + 30;
        double latLo = candidates.Count == 0 ? double.NegativeInfinity : candidates.Min(c => c.Target.Lat) - 40;
        double latHi = candidates.Count == 0 ? double.PositiveInfinity : candidates.Max(c => c.Target.Lat) + 40;
        var seen = new bool[grid.Width * grid.Height];
        var list = new List<HazardPatch>();
        var stack = new Stack<(int, int)>();
        for (int y = 0; y < grid.Height; y++)
            for (int x = 0; x < grid.Width; x++)
            {
                var g = grid[x, y];
                if (seen[y * grid.Width + x] || !Grounds.IsHazard(g)) continue;
                var cells = new HashSet<(int, int)>();
                stack.Push((x, y)); seen[y * grid.Width + x] = true;
                while (stack.Count > 0)
                {
                    var (cx, cy) = stack.Pop(); cells.Add((cx, cy));
                    foreach (var (nx, ny) in new[] { (cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1) })
                        if (nx >= 0 && ny >= 0 && nx < grid.Width && ny < grid.Height && !seen[ny * grid.Width + nx] && grid[nx, ny] == g)
                        { seen[ny * grid.Width + nx] = true; stack.Push((nx, ny)); }
                }
                if (cells.Count < MinPatchArea) continue;
                double lat = cells.Average(c => grid.CellCentre(c.Item1, c.Item2).Lat), along = cells.Average(c => grid.CellCentre(c.Item1, c.Item2).Along);
                double aMin = cells.Min(c => c.Item2) + grid.AlongMin, aMax = cells.Max(c => c.Item2) + grid.AlongMin + 1;
                double lMin = cells.Min(c => c.Item1) + grid.LatMin, lMax = cells.Max(c => c.Item1) + grid.LatMin + 1;
                if (aMax < from.Along || aMin > reach || lMax < latLo || lMin > latHi) continue;
                list.Add(new HazardPatch(g, cells, new FramePoint(lat, along), aMin, aMax));
            }
        return list;
    }

    /// <summary>Spearman rank correlation (average ranks for ties); 0 when either side is constant.</summary>
    public static double Spearman(double[] a, double[] b)
    {
        var ra = Ranks(a); var rb = Ranks(b);
        double ma = ra.Average(), mb = rb.Average(), sab = 0, saa = 0, sbb = 0;
        for (int i = 0; i < a.Length; i++) { sab += (ra[i] - ma) * (rb[i] - mb); saa += (ra[i] - ma) * (ra[i] - ma); sbb += (rb[i] - mb) * (rb[i] - mb); }
        return saa < 1e-12 || sbb < 1e-12 ? 0 : sab / Math.Sqrt(saa * sbb);
    }

    static double[] Ranks(double[] v)
    {
        var order = Enumerable.Range(0, v.Length).OrderBy(i => v[i]).ToArray();
        var r = new double[v.Length];
        for (int i = 0; i < order.Length;)
        {
            int j = i;
            while (j + 1 < order.Length && v[order[j + 1]] == v[order[i]]) j++;
            for (int k = i; k <= j; k++) r[order[k]] = (i + j) / 2.0;
            i = j + 1;
        }
        return r;
    }
}

/// <summary>
/// Which tee each simulator player plays in the strategy sweep (5.3, Q1): Power Drive the back tee, Normal one tee
/// forward, the Shot variety convention. The simulator keeps its own copy; a test holds it to the card's.
/// </summary>
public static class StrategyTees
{
    public static int TeesForward(string playerId) => playerId == "power" ? 0 : 1;

    /// <summary>The tee index (0 = front) for a player on a hole with <paramref name="teeCount"/> tees; a one-tee hole plays its only tee.</summary>
    public static int TeeIndex(int teeCount, string playerId) => Math.Max(0, teeCount - 1 - TeesForward(playerId));
}
