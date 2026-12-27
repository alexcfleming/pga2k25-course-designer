namespace Pga2K25.HoleSim;

/// <summary>How a candidate play rates against the best play from the same spot, by its cost in strokes.</summary>
public enum LineBand { Best, Good, Questionable, Costly, BigMistake }

/// <summary>
/// How tee lines are priced (5.3). <see cref="DriveOnly"/> values each drive finish on its distance to the pin and its
/// lie (the Lines tab before 5.3). <see cref="ThroughHole"/> values it by where it leaves the next shot, with the
/// putting, short-game and approach heat maps (<see cref="ShotValue.After"/>), so a line that earns a better angle is
/// credited for it.
/// </summary>
public enum LinePricing { DriveOnly, ThroughHole }

public static class LineBands
{
    /// <summary>Upper edges of the bands, in strokes over the best play: Best, Good (a real alternative), Questionable, Costly; beyond is a big mistake.</summary>
    public const double Best = 0.03, Good = 0.15, Questionable = 0.30, Costly = 0.60;

    /// <summary>A hole has a single ideal line when its one line leaves every other play at least this far behind.</summary>
    public const double SingleLineGap = 0.30;

    public static LineBand Of(double cost) => cost <= Best ? LineBand.Best : cost <= Good ? LineBand.Good
        : cost <= Questionable ? LineBand.Questionable : cost <= Costly ? LineBand.Costly : LineBand.BigMistake;

    public static string Name(LineBand b) => b switch
    {
        LineBand.Best => "Best", LineBand.Good => "Good", LineBand.Questionable => "Questionable", LineBand.Costly => "Costly", _ => "Big mistake",
    };
}

/// <summary>
/// One club at one aim. <see cref="Ci95"/> is the noise allowed on its cost: on approaches, the 95% range of its
/// paired difference from the best aim; on tee shots, the 95% range of its own mean (drive noise is small).
/// <see cref="Offset"/> is where it aims: for a tee shot (aim yds right of the aim-marker line, 0);
/// for an approach (yds right of the pin, yds beyond it) in the shot's own frame. <see cref="Target"/> is that aim on the hole.
/// </summary>
public sealed record LineCandidate(string Club, FramePoint Offset, FramePoint Target, double Expected, double Ci95, double[] ShareByGround, IReadOnlyList<FramePoint> Finishes)
{
    public double Share(Ground g) => ShareByGround[(int)g];

    /// <summary>The pricing <see cref="Expected"/> was made under.</summary>
    public LinePricing Pricing { get; init; } = LinePricing.DriveOnly;

    /// <summary>Under through-the-hole pricing, the same aim's drive-only E (from the same drives); null under drive-only.</summary>
    public double? DriveOnlyExpected { get; init; }

    /// <summary>
    /// E(through the hole) − E(drive only) for the same drives, in strokes: what the finishes are worth beyond their
    /// distance and lie. Negative when the line leaves better shots than its distance says (an earned angle). 0 under drive-only.
    /// </summary>
    public double AngleCredit => DriveOnlyExpected is { } d ? Expected - d : 0;

    /// <summary>Under through-the-hole pricing, the share of finishes valued by each map, indexed by <see cref="ValuedBy"/>.</summary>
    public double[]? ValuedShare { get; init; }

    /// <summary>The share of finishes valued by the approach heat map (0 under drive-only).</summary>
    public double HeatShare => ValuedShare?[(int)ValuedBy.HeatMap] ?? 0;

    /// <summary>
    /// The share of finishes the hole's own maps value: putting, short game, heat map, hazards, and heat spots within
    /// <see cref="ShotValue.NearbyYards"/>. The rest are estimates (far spots or the plain baseline); the Strategy tab's
    /// warning badge shows when this is under <c>strategy.heatCoverageMin</c>. 0 under drive-only.
    /// </summary>
    public double CoveredShare => ValuedShare is { } v ? Enum.GetValues<ValuedBy>().Where(ShotValue.Covered).Sum(b => v[(int)b]) : 0;
}

/// <summary>A line: neighbouring aims with one club that are all within reach of the best play.</summary>
public sealed record GradedLine(string Letter, string Club, IReadOnlyList<LineCandidate> Members, LineCandidate Best, double Cost)
{
    public LineBand Band => LineBands.Of(Cost);
}

/// <summary>
/// Every candidate play from one spot in one condition (pin and wind), each costed against the best, grouped into lines.
/// A candidate is viable when its cost, less its own noise, is no more than <see cref="LineBands.Good"/>: a cost that
/// small run-to-run noise could explain doesn't count against it.
/// </summary>
public sealed record LineGrade(string Shot, string Condition, int Pin, IReadOnlyList<LineCandidate> Candidates, IReadOnlyList<GradedLine> Lines)
{
    public double BestExpected => Candidates.Min(c => c.Expected);
    public double Cost(LineCandidate c) => c.Expected - BestExpected;
    public LineBand Band(LineCandidate c) => LineBands.Of(Math.Max(0, Cost(c) - c.Ci95));
    public bool Viable(LineCandidate c) => Cost(c) - c.Ci95 <= LineBands.Good;

    /// <summary>The cheapest play that isn't part of any line, or null when every candidate is viable.</summary>
    public double? NextBestCost => Candidates.Where(c => !Viable(c)).Select(Cost).DefaultIfEmpty(double.NaN).Min() is var m && double.IsNaN(m) ? null : m;

    /// <summary>True when the best play is at the edge of the aims tried: the true best may lie further out.</summary>
    public bool BestAtEdge
    {
        get
        {
            var best = Candidates.MinBy(c => c.Expected)!;
            var mates = Candidates.Where(c => c.Club == best.Club).ToList();
            return Math.Abs(best.Offset.Lat - mates.Min(c => c.Offset.Lat)) < 1e-9 || Math.Abs(best.Offset.Lat - mates.Max(c => c.Offset.Lat)) < 1e-9
                || (mates.Any(c => Math.Abs(c.Offset.Along) > 1e-9) && (Math.Abs(best.Offset.Along - mates.Min(c => c.Offset.Along)) < 1e-9 || Math.Abs(best.Offset.Along - mates.Max(c => c.Offset.Along)) < 1e-9));
        }
    }

    /// <summary>
    /// One line, and every other play costs <see cref="LineBands.SingleLineGap"/> or more. A spot where every aim is
    /// viable is forgiving, not a single line, so it isn't flagged.
    /// </summary>
    public bool SingleIdealLine => Lines.Count == 1 && NextBestCost is { } nb && nb >= LineBands.SingleLineGap;
}

/// <summary>
/// Grades a hole's strategy in strokes, one spot and one condition at a time. Tee shots on par 4s and 5s try each club
/// across the aim sweep (the drive engine, so lay-ups roll like drives); approaches and par 3 tee shots try a grid of
/// aims round the pin with the approach engine. Every candidate uses the same random shots, so costs compare fairly.
/// </summary>
public static class LineGrading
{
    /// <summary>Tee shots: each club across the aim sweep. Lines are runs of neighbouring viable aims with one club.</summary>
    /// <param name="pricing">Drive only (the default, Lines before 5.3) or through the hole.</param>
    /// <param name="shots">Through the hole only: the shot context the finishes are valued with. Its wind and terrain should match <paramref name="wind"/> and <paramref name="terrain"/>.</param>
    /// <param name="reach">Through the hole only: the player's longest shot (yds), for finishes played on from (<see cref="PlayOnMap"/>); null uses the context golfer's.</param>
    public static LineGrade TeeShots(HoleModel hole, IReadOnlyList<(string Club, PlayerProfile Profile)> clubs, int pin, GroundTable ground, LieMap lies,
        IBaseline baseline, RunSettings settings, TerrainUse? terrain, ShotWind? wind, string condition,
        LinePricing pricing = LinePricing.DriveOnly, ShotContext? shots = null, CancellationToken cancel = default, double? reach = null)
    {
        if (pricing == LinePricing.ThroughHole && shots is null) throw new ArgumentException("Through-the-hole pricing needs a shot context.", nameof(shots));
        var heat = pricing == LinePricing.ThroughHole ? shots!.HeatMap(pin, cancel) : null;
        var playOn = heat is not null ? new PlayOnMap(shots!, pin, reach ?? shots!.Golfer.MaxCarry, cancel) : null;
        var all = new List<LineCandidate>();
        var byClub = new List<List<LineCandidate>>();
        foreach (var (club, profile) in clubs)
        {
            var run = GeometryRun.Run(hole, profile, pin, ground, lies, baseline, settings, terrain: terrain, wind: wind);
            var dir = hole.AimFrame.Length > 1e-6 ? hole.AimFrame * (1 / hole.AimFrame.Length) : new FramePoint(0, 1);
            var right = new FramePoint(dir.Along, -dir.Lat);
            var list = run.Aims.Select(a => new LineCandidate(club, new FramePoint(a.Aim, 0), dir * profile.Carry + right * a.Aim, a.ExpectedStrokes, a.SgCi95,
                a.ShareByGround, a.Samples.Select(s => s.Finish).ToList())).ToList();
            if (heat is not null)
                list = ThroughHole(hole, shots!, heat, playOn!, profile, pin, ground, settings, terrain, wind, list, cancel);
            byClub.Add(list); all.AddRange(list);
        }
        var shell = new LineGrade("Tee shot", condition, pin, all, []);
        var lines = new List<GradedLine>();
        foreach (var list in byClub)
        {
            List<LineCandidate>? run = null;
            foreach (var c in list.OrderBy(c => c.Offset.Lat))
            {
                if (shell.Viable(c)) { (run ??= []).Add(c); continue; }
                if (run is not null) { lines.Add(Line(shell, run)); run = null; }
            }
            if (run is not null) lines.Add(Line(shell, run));
        }
        return shell with { Lines = Letter(lines) };
    }

    /// <summary>
    /// Approach shots (or a par 3 tee shot) from <paramref name="from"/>: a <paramref name="size"/> × <paramref name="size"/>
    /// grid of aims <paramref name="spacing"/> yds apart round the pin, in the shot's own frame. Lines are groups of
    /// touching viable aims (side by side or one behind the other).
    /// </summary>
    public static LineGrade Approach(ShotContext c, FramePoint from, int pin, bool fromTee, string condition, int n = 300, int size = 9, double spacing = 5, int seed = 23,
        CancellationToken cancel = default)
    {
        c.ShortMap(pin);
        var pinAt = c.Hole.Pins[pin - 1].Frame;
        var dir = (pinAt - from) * (1 / Math.Max((pinAt - from).Length, 0.5)); var right = new FramePoint(dir.Along, -dir.Lat);
        int half = size / 2;
        var offsets = new List<FramePoint>();
        for (int i = -half; i <= half; i++) for (int j = -half; j <= half; j++) offsets.Add(new FramePoint(i * spacing, j * spacing));
        var draws = ShotDraws.For(seed, n);
        var cands = new LineCandidate[offsets.Count];
        var perShot = new double[offsets.Count][];
        string club = fromTee ? "Tee shot" : "Approach";
        // A par 3's tee shots are set beside their full play-outs, so a miss is played on from here as it is there (7.7).
        var playOn = fromTee ? new PlayOnMap(c, pin, c.Golfer.MaxCarry, cancel) : null;
        Parallel.For(0, offsets.Count, new ParallelOptions { CancellationToken = cancel }, k =>
        {
            var o = offsets[k]; var aim = pinAt + right * o.Lat + dir * o.Along;
            var values = new double[n]; var counts = new double[Grounds.All.Count]; var fins = new List<FramePoint>();
            for (int i = 0; i < n; i++)
            {
                var s = ShotEngine.Shoot(c, from, aim, pin, draws[i].Distance, draws[i].Side, fromTee);
                bool onGreen = s.Lie == Ground.Green && c.Green.OnGreen(s.Finish);
                values[i] = 1 + (playOn is not null && !onGreen && s.Lie != Ground.Water ? playOn.At(s.Finish, s.Lie) : s.After + s.Penalty);
                counts[(int)s.Lie] += 1.0 / n;
                if (fins.Count < 150) fins.Add(s.Finish);
            }
            perShot[k] = values;
            cands[k] = new LineCandidate(club, o, aim, values.Average(), 0, counts, fins);
        });
        // Every aim plays the same shots, so the noise that matters is in each aim's difference from the best aim.
        int bestK = Array.IndexOf(cands, cands.MinBy(x => x.Expected));
        for (int k = 0; k < cands.Length; k++)
        {
            var d = perShot[k].Select((v, i) => v - perShot[bestK][i]).ToArray();
            double md = d.Average(), sd = Math.Sqrt(d.Sum(x => (x - md) * (x - md)) / Math.Max(1, n - 1));
            cands[k] = cands[k] with { Ci95 = 1.96 * sd / Math.Sqrt(n) };
        }
        var shell = new LineGrade(fromTee ? "Tee shot" : "Approach", condition, pin, cands, []);
        // Touching viable aims form one line (flood fill on the grid).
        var viable = cands.Where(shell.Viable).ToHashSet();
        var key = cands.ToDictionary(x => ((int)Math.Round(x.Offset.Lat / spacing), (int)Math.Round(x.Offset.Along / spacing)));
        var seen = new HashSet<LineCandidate>(); var lines = new List<GradedLine>();
        foreach (var start in cands.Where(viable.Contains).OrderBy(x => x.Expected))
        {
            if (!seen.Add(start)) continue;
            var group = new List<LineCandidate> { start }; var queue = new Queue<LineCandidate>([start]);
            while (queue.Count > 0)
            {
                var x = queue.Dequeue();
                var (gi, gj) = ((int)Math.Round(x.Offset.Lat / spacing), (int)Math.Round(x.Offset.Along / spacing));
                foreach (var (di, dj) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    if (key.TryGetValue((gi + di, gj + dj), out var nb) && viable.Contains(nb) && seen.Add(nb)) { group.Add(nb); queue.Enqueue(nb); }
            }
            lines.Add(Line(shell, group));
        }
        return shell with { Lines = Letter(lines) };
    }

    /// <summary>
    /// Reprices each aim's drives through the hole: the same drives as the drive-only run (same generator per drive),
    /// each worth 1 + <see cref="ShotValue.After"/> for its finish. That value is the finish's whole cost, penalties
    /// included, so no penalty is added on top (unlike the drive-only formula, where the lie table carries it).
    /// A finish off the green, other than water, is played on from (<see cref="PlayOnMap"/>), so the sweep prices it as the
    /// line's full play-out does: since 6.3 where no map values it, and since 7.7 where the short-game and heat maps do too.
    /// Those maps look one shot ahead and take the baseline for a miss, which is too kind round a green set in scrub.
    /// </summary>
    static List<LineCandidate> ThroughHole(HoleModel hole, ShotContext shots, ApproachHeatMap heat, PlayOnMap playOn, PlayerProfile profile, int pin, GroundTable ground,
        RunSettings settings, TerrainUse? terrain, ShotWind? wind, List<LineCandidate> driveOnly, CancellationToken cancel)
    {
        if (wind is { IsCalm: true }) wind = null;
        int n = settings.SamplesPerAim;
        var priced = new LineCandidate[driveOnly.Count];
        Parallel.For(0, driveOnly.Count, new ParallelOptions { CancellationToken = cancel }, k =>
        {
            var d = driveOnly[k];
            var values = new double[n]; var by = new double[Enum.GetValues<ValuedBy>().Length];
            for (int i = 0; i < n; i++)
            {
                var (_, finish) = GeometryRun.Drive(hole, hole.Grid, ground, profile, d.Offset.Lat, GeometryRun.SampleRandom(settings, i), terrain, wind);
                var lie = hole.Grid.At(finish);
                var v = ShotValue.ThroughHole(shots, heat, finish, lie, pin);
                // What the maps cover is still counted as covered by them; only its price is the play-out's.
                if (PlayOnMap.PlaysOn(v.By, lie)) v = new FinishValue(playOn.At(finish, lie), PlayOnMap.MapValued(v.By) ? v.By : ValuedBy.PlayedOn);
                values[i] = 1 + v.Strokes; by[(int)v.By] += 1.0 / n;
            }
            double mean = values.Average(), sd = Math.Sqrt(values.Sum(x => (x - mean) * (x - mean)) / Math.Max(1, n - 1));
            priced[k] = d with
            {
                Expected = mean, Ci95 = 1.96 * sd / Math.Sqrt(n),
                Pricing = LinePricing.ThroughHole, DriveOnlyExpected = d.Expected, ValuedShare = by,
            };
        });
        return priced.ToList();
    }

    /// <summary>The value of one drive finish through the hole: the stroke played plus everything left, penalties included.</summary>
    public static double ThroughHoleValue(ShotContext shots, ApproachHeatMap heat, FramePoint finish, int pin) =>
        1 + ShotValue.ThroughHole(shots, heat, finish, shots.Grid.At(finish), pin).Strokes;

    static GradedLine Line(LineGrade g, List<LineCandidate> members)
    {
        var best = members.MinBy(m => m.Expected)!;
        return new GradedLine("", best.Club, members, best, g.Cost(best));
    }

    /// <summary>Lines lettered A, B, C… from the cheapest.</summary>
    static List<GradedLine> Letter(List<GradedLine> lines) =>
        lines.OrderBy(l => l.Cost).Select((l, i) => l with { Letter = i < 26 ? ((char)('A' + i)).ToString() : $"L{i + 1}" }).ToList();

    /// <summary>The game's eight wind directions (the wind blows toward each), at one of its strengths.</summary>
    public static IReadOnlyList<WindSetting> GameWindSweep(double mph, string strength) =>
        Enumerable.Range(0, 8).Select(i => WindSetting.Toward(i * 45, mph, strength)).ToList();

    /// <summary>Plain words for a line's aims, e.g. "driver, 40 yds left to the aim marker" or "approach, 4 yds left of the pin to 4 short".</summary>
    public static string Describe(GradedLine line, bool tee)
    {
        if (tee)
        {
            double lo = line.Members.Min(m => m.Offset.Lat), hi = line.Members.Max(m => m.Offset.Lat);
            return lo == hi ? $"{line.Club}, {Aim(lo)}" : $"{line.Club}, {Aim(lo)} to {Aim(hi)}";
        }
        var b = line.Best.Offset;
        string side = Math.Abs(b.Lat) < 0.5 ? "on line with the pin" : $"{Math.Abs(b.Lat):0} yds {(b.Lat < 0 ? "left" : "right")} of the pin";
        string depth = Math.Abs(b.Along) < 0.5 ? "" : $", {Math.Abs(b.Along):0} {(b.Along < 0 ? "short" : "long")}";
        return $"{line.Members.Count} aim{(line.Members.Count == 1 ? "" : "s")} round {side}{depth}";
        static string Aim(double a) => Math.Abs(a) < 0.5 ? "the aim marker" : $"{Math.Abs(a):0} {(a < 0 ? "left" : "right")}";
    }
}
