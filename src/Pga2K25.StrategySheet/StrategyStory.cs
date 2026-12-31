using System.Globalization;
using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.Maps;
using Pga2K25.YardageBook;

namespace Pga2K25.StrategySheet;

/// <summary>
/// One way to play the hole, as the sheets draw it. A is the best plan and B the next, as on Alex's own sketches; N is
/// the Normal player's best. On a par 3, A is the shot at the green and B is where to miss.
/// </summary>
/// <param name="Lines">What the plan says, a line each: the club and aim, where it stops, what it finds, what it leaves.</param>
/// <param name="Ring">The landing shape holding 80% of the shots.</param>
/// <param name="Carry">Yards the shot flies; the rest of the way to <paramref name="End"/> is roll.</param>
public sealed record StoryPlan(string Letter, string Player, string Title, string Club, string Aim, Vec2 From, Vec2 End, IReadOnlyList<Vec2> Ring,
    double OutYards, double LeavesYards, double CarryYards, double Cost, double Sand, double Fairway, IReadOnlyList<string> Lines);

/// <summary>One row of the comparison: where a tee shot finishes, what it leaves and what it costs against that player's best.</summary>
public sealed record StoryRow(string Player, string Letter, string Label, IReadOnlyList<double> Shares, double? LeavesYards, double Cost);

/// <summary>A short note for the drawing: what it is about, its words (with the line break it was written with), and the point it speaks of.</summary>
public sealed record StoryNote(string Kind, string Text, Vec2 At, double Rank);

/// <summary>A small arrow showing which way the ground falls.</summary>
public sealed record StoryArrow(string Kind, Vec2 From, Vec2 To);

/// <summary>One pin's row of the "Coming in" strip: the cost of each direction, left to right, and where it wants the shot from (−1 left, 0 any or straight, 1 right).</summary>
public sealed record StoryPin(int Number, Vec2 At, IReadOnlyList<double> Costs, bool AngleMatters, int Side, double WorstCost);

/// <summary>Fairway where the shot in plays easier for some pins than from the rest of the fairway at the same distance: its squares, and its label.</summary>
public sealed record StoryZone(string Label, Vec2 At, IReadOnlyList<IReadOnlyList<Vec2>> Squares);

/// <summary>The second shot of a par 5 after plan A: go for the green, or lay up.</summary>
public sealed record StorySecond(bool Go, Vec2 From, Vec2 To, double Yards, IReadOnlyList<string> Lines)
{
    public string Title => Go ? "Then go for the green" : "Then lay up";
}

/// <summary>
/// What a hole asks, worked out once and drawn three ways: the Fried Egg sheet, the strategy card and the 3D picture set.
/// Every number comes from <see cref="StrategySheetData"/> or is measured on the hole; a note appears only when its rule
/// in <see cref="GroundReading"/> is met.
/// </summary>
public sealed class StrategyStory
{
    /// <summary>The kinds of ground in <see cref="StoryRow.Shares"/>, in order.</summary>
    public static readonly string[] Lies = ["Fairway", "Rough", "Native", "Scrub", "Water", "Sand"];
    /// <summary>The same places on a par 3, where the green is what a tee shot is hit at.</summary>
    public static readonly string[] ParThreeLies = ["Green", "Off the green", "Native", "Scrub", "Water", "Sand"];

    public required string Course { get; init; }
    public required int Hole { get; init; }
    public required int Par { get; init; }
    public required int Yards { get; init; }
    public required bool Calm { get; init; }
    public required string Wind { get; init; }
    /// <summary>The two players' tees: Power's, then Normal's, with their yards.</summary>
    public required string PowerTee { get; init; }
    public required string NormalTee { get; init; }
    public required int NormalYards { get; init; }
    /// <summary>Whether some of the settings behind the numbers are still estimates, and whether shots were played on flat ground outside the green.</summary>
    public required bool Estimates { get; init; }
    public required bool FlatGround { get; init; }
    public required IReadOnlyList<StoryZone> Zones { get; init; }
    public required IReadOnlyList<StoryPlan> Plans { get; init; }
    public required IReadOnlyList<StoryRow> Rows { get; init; }
    public required IReadOnlyList<StoryNote> Notes { get; init; }
    public required IReadOnlyList<StoryArrow> Arrows { get; init; }
    public required IReadOnlyList<StoryPin> Pins { get; init; }
    /// <summary>What the comparison comes down to, dearest first, in sentences.</summary>
    public required IReadOnlyList<string> Takeaways { get; init; }
    /// <summary>"35 deep, 326 to 361".</summary>
    public required string GreenSize { get; init; }
    /// <summary>What the pins want: "Pins 2 and 4: come from the right. The left costs up to 0.28 from 150 yds."</summary>
    public required IReadOnlyList<string> PinAdvice { get; init; }
    /// <summary>The best way in, when the pins that care agree on a side: from out in the fairway to the green's edge.</summary>
    public (Vec2 From, Vec2 To)? WayIn { get; init; }
    public string WayInPins { get; init; } = "";
    public StorySecond? Second { get; init; }
    /// <summary>Ground heights in feet from the back tee where the line of play crosses each distance straight out from it (as a yard grid measures).</summary>
    public required IReadOnlyList<(int Yards, double Ft)> Heights { get; init; }

    /// <summary>The run-off arrows round the green, less any the way-in arrow would run through.</summary>
    public IEnumerable<StoryArrow> GreenFalls => Arrows.Where(x => x.Kind == "green" && (WayIn is not { } w || Math.Min(Off(x.From, w), Off(x.To, w)) > 4 * HoleAnalysis.Yard));

    static double Off(Vec2 p, (Vec2 From, Vec2 To) line)
    {
        var v = line.To - line.From; double l = v.Length;
        return l < 1e-6 ? (p - line.From).Length : (p - (line.From + v * Math.Clamp(((p.X - line.From.X) * v.X + (p.Z - line.From.Z) * v.Z) / (l * l), 0, 1))).Length;
    }

    public StoryPlan? Plan(string letter) => Plans.FirstOrDefault(p => p.Letter == letter);

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static string Pct(double v) => v is > 0 and < 0.01 ? "under 1%" : (v * 100).ToString("0", Inv) + "%";
    static string C2(double v) => v.ToString("0.00", Inv);

    /// <summary>"1", "1 and 3", "1, 2 and 4".</summary>
    public static string And(IEnumerable<int> numbers)
    {
        var n = numbers.OrderBy(x => x).Select(x => x.ToString(Inv)).ToList();
        return n.Count <= 1 ? string.Concat(n) : string.Join(", ", n.Take(n.Count - 1)) + " and " + n[^1];
    }

    static string PinsWord(IReadOnlyCollection<int> pins, int all) => pins.Count == all && all > 1 ? "Every pin" : $"Pin{(pins.Count == 1 ? "" : "s")} {And(pins)}";

    public static string AimWords(double lat) => Math.Abs(lat) < 0.5 ? "at the aim marker" : $"{Math.Abs(lat):0} {(lat < 0 ? "left" : "right")} of the aim marker";
    static string ShortAim(double lat) => Math.Abs(lat) < 0.5 ? "at the marker" : $"{Math.Abs(lat):0} {(lat < 0 ? "left" : "right")}";

    static double[] SharesOf(LineCandidate c) =>
    [
        c.Share(Ground.Fairway) + c.Share(Ground.Green), c.Share(Ground.Rough) + c.Share(Ground.HeavyRough), c.Share(Ground.Native), c.Share(Ground.Scrub), c.Share(Ground.Water), c.Share(Ground.Bunker),
    ];

    /// <summary>A second plan further behind the best than this isn't a choice worth drawing.</summary>
    public const double SecondPlanMax = 0.5;
    const double SmallCost = 0.15;
    /// <summary>A shorter or longer second plan finishes at least this far from the first (yds).</summary>
    const double OtherLength = 20;

    public static StrategyStory Build(StrategySheetData d, HoleAnalysis a)
    {
        var hole = new Reader(d, a);
        var plans = new List<StoryPlan>(); var rows = new List<StoryRow>(); var take = new List<string>();
        StorySecond? second = null;
        if (d.Par == 3) hole.ParThree(plans, rows, take);
        else
        {
            hole.TeePlans(plans, rows, take);
            if (d.Par >= 5) second = hole.SecondShot(plans);
        }
        var pins = hole.Pins();
        var (advice, wayIn, wayPins) = hole.Advice(pins);
        var (notes, arrows) = hole.Land(plans);
        take.InsertRange(0, d.Decisions.Where(x => x.Kind != DecisionKind.SideZone).Where(x => d.Par > 3 || x.Kind == DecisionKind.GreenGuard).Take(2).Select(x => x.Text));
        if (d.WindShift is { } shift) take.Add(shift);
        // The course's own names for its tees, where it has them.
        string TeeName(SheetPlayer p) { var at = p.World(new FramePoint(0, 0)); return a.TeeSets.Where(t => (t.Tee - at).Length < 3).Select(t => t.Name).FirstOrDefault() ?? p.TeeName; }

        return new StrategyStory
        {
            Course = d.CourseName, Hole = d.Hole, Yards = d.Yards, Calm = d.Calm, Wind = d.WindLabel, PowerTee = TeeName(d.Power), NormalTee = TeeName(d.Normal),
            NormalYards = d.Normal.Model.Tee.Yards, Estimates = d.Warnings.Count > 0, FlatGround = d.Warnings.Any(w => w.Contains("flat ground", StringComparison.OrdinalIgnoreCase)), Zones = hole.Zones(),
            Par = d.Par, Plans = plans, Rows = rows, Notes = notes, Arrows = arrows, Pins = pins, Takeaways = take, PinAdvice = advice, WayIn = wayIn, WayInPins = wayPins,
            Second = second, Heights = hole.Heights(50),
            GreenSize = $"{a.GreenDepthYards} deep, {a.GreenFrontYards} to {a.GreenBackYards}",
        };
    }

    /// <summary>The hole being read: its line of play as distances and offsets, its own fairway and the ground under it.</summary>
    sealed class Reader
    {
        readonly StrategySheetData d; readonly HoleAnalysis a; readonly HoleModel m; readonly OwnFairway own;
        readonly IReadOnlyList<FramePoint> route; readonly double length;
        readonly List<FramePoint> green;
        readonly FramePoint into, across;   // the last leg's direction and its right
        readonly FramePoint middle;         // the middle of the green itself: the course's own mark can sit well off it
        readonly double halfDepth, halfWidth;
        readonly double teeFt;

        public Reader(StrategySheetData d, HoleAnalysis a)
        {
            this.d = d; this.a = a; m = d.Power.Model; own = OwnFairway.Of(m); route = m.Route;
            for (int i = 1; i < route.Count; i++) length += route[i].DistanceTo(route[i - 1]);
            green = (a.GreenOutline ?? a.Greens.FirstOrDefault() ?? []).Select(m.Frame.ToFrame).ToList();
            var last = route[^1] - route[^2]; into = last * (1 / Math.Max(last.Length, 1e-9)); across = new FramePoint(into.Along, -into.Lat);
            if (green.Count < 3) green = Enumerable.Range(0, 24).Select(i => m.GreenFrame + new FramePoint(Math.Sin(i * Math.PI / 12), Math.Cos(i * Math.PI / 12)) * 12).ToList();
            middle = Centroid(green);
            halfDepth = green.Max(p => Math.Abs(Dot(p - middle, into))); halfWidth = green.Max(p => Math.Abs(Dot(p - middle, across)));
            teeFt = Ft(new FramePoint(0, 0)) ?? 0;
        }

        static FramePoint Centroid(IReadOnlyList<FramePoint> ring)
        {
            double area = 0, x = 0, y = 0; var o = ring[0];
            for (int i = 0; i < ring.Count; i++)
            {
                var (p, q) = (ring[i] - o, ring[(i + 1) % ring.Count] - o); double cross = p.Lat * q.Along - q.Lat * p.Along;
                area += cross; x += (p.Lat + q.Lat) * cross; y += (p.Along + q.Along) * cross;
            }
            return Math.Abs(area) < 1e-6 ? new(ring.Average(p => p.Lat), ring.Average(p => p.Along)) : o + new FramePoint(x / (3 * area), y / (3 * area));
        }

        static double Dot(FramePoint p, FramePoint q) => p.Lat * q.Lat + p.Along * q.Along;
        Vec2 W(FramePoint p) => m.Frame.ToWorld(p);
        double? Ft(FramePoint p) => a.Field?.Sample(W(p)) / HoleAnalysis.Foot;

        /// <summary>A point's distance along the line of play and how far right (+) or left (−) of it, yds.</summary>
        (double S, double Off) Along(FramePoint p) { var (dist, side, s) = Polyline.Nearest(route, p); return (s, dist * (side == 0 ? 1 : side)); }

        /// <summary>The point <paramref name="s"/> yds down the line of play, <paramref name="off"/> right of it, and the line's direction there.</summary>
        (FramePoint At, FramePoint Dir) On(double s, double off = 0)
        {
            for (int i = 1; i < route.Count; i++)
            {
                var leg = route[i] - route[i - 1]; double l = leg.Length;
                if (s > l && i < route.Count - 1) { s -= l; continue; }
                var u = leg * (1 / Math.Max(l, 1e-9));
                return (route[i - 1] + u * s + new FramePoint(u.Along, -u.Lat) * off, u);
            }
            return (route[^1], into);
        }

        public IReadOnlyList<(int, double)> Heights(int step)
        {
            var list = new List<(int, double)>();
            for (int y = step; y <= m.GreenFrame.Along + 1; y += step)
                for (int i = 1; i < route.Count; i++)
                {
                    var (p, q) = (route[i - 1], route[i]);
                    if (y < p.Along || y > q.Along || q.Along - p.Along < 1e-6) continue;
                    if (Ft(p + (q - p) * ((y - p.Along) / (q.Along - p.Along))) is { } ft) list.Add((y, ft - teeFt));
                    break;
                }
            return list;
        }

        static FramePoint End(LineCandidate c) => c.Finishes.Count > 0 ? LandingZone.Centre(c.Finishes) : c.Target;

        // ───────── plans ─────────

        StoryPlan TeePlan(string letter, SheetPlayer p, string title, LineCandidate c, double cost)
        {
            var end = End(c); var world = p.World(end);
            double leaves = (world - W(middle)).Length / HoleFrame.Yard, sand = c.Share(Ground.Bunker), water = c.Share(Ground.Water), scrub = c.Share(Ground.Scrub);
            double fair = c.Share(Ground.Fairway) + c.Share(Ground.Green);
            var frame = m.Frame.ToFrame(world);
            string tail = m.Grid.At(frame) == Ground.Green ? ", on the green" : leaves <= halfDepth + 30 && own.ShortOfGreen(frame) ? ", just short of the green" : Bunkers(end, p, c);
            var finds = new List<string>();
            if (sand >= 0.03) finds.Add($"{Pct(sand)} find sand");
            if (water >= 0.01) finds.Add($"{Pct(water)} find water");
            if (scrub >= 0.03) finds.Add($"{Pct(scrub)} find scrub");
            string found = finds.Count > 0 ? string.Join(", ", finds.Take(2)) : $"{Pct(fair)} hold the fairway";
            if (p.Riskier is { } r && ReferenceEquals(c, p.Best) && finds.Count == 1) found += $" ({ShortAim(r.Offset.Lat)}: {Pct(StrategySheetBuilder.Trouble(r))}, same score)";
            else if (finds.Count == 1) found += $", {Pct(fair)} hold the fairway";
            return new StoryPlan(letter, p.Id, title, c.Club, AimWords(c.Offset.Lat), p.World(new(0, 0)), world, Ring(p, c), end.Length, leaves,
                Carry(c.Club, p, end.Length), cost, sand, fair,
                [$"{c.Club}, {AimWords(c.Offset.Lat)}", $"Stops near {end.Length:0}{tail}", found, $"Leaves about {leaves:0} yds"]);
        }

        /// <summary>How far the club flies on flat ground; the shot can't fly further than it finishes.</summary>
        static double Carry(string club, SheetPlayer p, double finish) =>
            p.Hole.Sheet.TeeClubs(p.Id).Where(x => x.Club == club).Select(x => Math.Min(x.Profile.Carry, finish)).DefaultIfEmpty(finish).First();

        IReadOnlyList<Vec2> Ring(SheetPlayer p, LineCandidate c) =>
            c.Finishes.Count == 0 ? [] : LandingZone.Contour(c.Finishes, d.Settings.ZoneMinSamples).Ring.Select(p.World).ToList();

        string Bunkers(FramePoint end, SheetPlayer p, LineCandidate c)
        {
            var mine = OwnBunkers().Select(b => b.Select(q => p.Model.Frame.ToFrame(W(q)).Along).ToList()).ToList();
            if (mine.Count == 0 || c.Share(Ground.Bunker) >= 0.02) return "";
            return mine.All(b => b.Min() > end.Along) ? ", short of every bunker" : mine.All(b => b.Max() < end.Along) ? ", past every bunker" : "";
        }

        List<List<FramePoint>>? _bunkers;
        List<List<FramePoint>> OwnBunkers() => _bunkers ??= a.Bunkers.Where(b => !a.Foreign.Contains(b) && b.Count >= 3).Select(b => b.Select(m.Frame.ToFrame).ToList())
            .Where(b => b.Min(p => middle.DistanceTo(p)) <= Math.Max(halfDepth, halfWidth) + 35 || b.Min(p => Math.Abs(Along(p).Off)) <= 40 && b.Any(p => Along(p).S is > 60 && own.ShortOfGreen(p))).ToList();

        public void TeePlans(List<StoryPlan> plans, List<StoryRow> rows, List<string> take)
        {
            foreach (var p in d.Players)
            {
                var (_, all) = StrategySheetBuilder.BestAveraged(p.Cells);
                double low = all.Min(x => x.Mean), best = all.First(x => ReferenceEquals(x.Candidate, p.Best)).Mean;
                var bestEnd = End(p.Best);
                var perClub = all.Where(x => x.Candidate.Club != p.Best.Club).GroupBy(x => x.Candidate.Club).Select(g =>
                {
                    var lowest = g.MinBy(x => x.Mean).Candidate; var pick = StrategySheetBuilder.Safest(lowest, g.ToList());
                    return g.First(x => ReferenceEquals(x.Candidate, pick));
                }).OrderBy(x => x.Mean).ToList();
                StoryRow Row(string letter, LineCandidate c, double mean) => new(p.Id, letter, $"{c.Club}, {ShortAim(c.Offset.Lat)}", SharesOf(c),
                    (p.World(End(c)) - W(middle)).Length / HoleFrame.Yard, Math.Max(0, mean - low));
                if (p.Id != d.Power.Id)
                {
                    plans.Add(TeePlan("N", p, "Normal", p.Best, 0));
                    rows.Add(Row("N", p.Best, best));
                    rows.AddRange(perClub.Take(2).Select(x => Row("", x.Candidate, x.Mean)));
                    continue;
                }
                var next = perClub.Where(x => Math.Abs(End(x.Candidate).Length - bestEnd.Length) >= OtherLength && x.Mean - low <= SecondPlanMax)
                    // It has to offer something: next to no cost, or fewer balls in trouble, or more on the fairway.
                    .Where(x => x.Mean - low <= SmallCost || StrategySheetBuilder.Trouble(p.Best) - StrategySheetBuilder.Trouble(x.Candidate) >= 0.03
                        || x.Candidate.Share(Ground.Fairway) - p.Best.Share(Ground.Fairway) >= 0.05).Select(x => ((LineCandidate Candidate, double Mean)?)x).FirstOrDefault();
                double leaves = (p.World(bestEnd) - W(middle)).Length / HoleFrame.Yard;
                bool shorter = next is { } n0 && End(n0.Candidate).Length < bestEnd.Length;
                string full = d.Par == 4 && (next is null || shorter ? leaves : (p.World(End(next.Value.Candidate)) - W(middle)).Length / HoleFrame.Yard) <= halfDepth + 35 ? "Go for it" : "Drive it long";
                plans.Add(TeePlan("A", p, next is null || shorter ? full : "Lay back", p.Best, 0));
                rows.Add(Row("A", p.Best, best));
                if (p.Riskier is { } risky)
                {
                    rows.Add(Row("", risky, low));
                    string what = Worst(risky);
                    take.Add($"{plans[0].Title}: {ShortAim(p.Best.Offset.Lat)} scores the same as {ShortAim(risky.Offset.Lat)}, and cuts {what} from {Pct(StrategySheetBuilder.Trouble(risky))} to {Pct(StrategySheetBuilder.Trouble(p.Best))}.");
                }
                if (next is { } n)
                {
                    plans.Add(TeePlan("B", p, shorter ? "Lay back" : full, n.Candidate, n.Mean - low));
                    rows.Add(Row("B", n.Candidate, n.Mean));
                }
                foreach (var x in perClub.Where(x => next is null || !ReferenceEquals(x.Candidate, next.Value.Candidate)).Take(p.Riskier is null ? 2 : 1)) rows.Add(Row("", x.Candidate, x.Mean));
                var costs = perClub.Select(x => (x.Candidate.Club, Cost: x.Mean - low)).ToList();
                if (costs.Count > 0)
                {
                    string first = costs[0].Cost < 0.1 ? $"only {C2(costs[0].Cost)}" : C2(costs[0].Cost);
                    take.Add($"{(shorter ? $"Laying back with {Article(costs[0].Club)}" : $"{Capital(Article(costs[0].Club))}")} costs Power {first} strokes." + (costs.Count > 1 ? $" {Capital(Article(costs[1].Club))} costs {C2(costs[1].Cost)}." : ""));
                }
            }
        }

        static string Worst(LineCandidate c) => new[] { ("sand", c.Share(Ground.Bunker)), ("water", c.Share(Ground.Water)), ("scrub", c.Share(Ground.Scrub)) }.MaxBy(x => x.Item2).Item1;
        static string Article(string club) => (club.StartsWith('8') || "aeiou".Contains(char.ToLowerInvariant(club[0])) ? "an " : "a ") + (club.Any(char.IsDigit) ? club : club.ToLowerInvariant());
        static string Capital(string s) => char.ToUpperInvariant(s[0]) + s[1..];

        // ───────── par 3 ─────────

        /// <summary>A par 3's plans: A is the shot at the green, B the side to miss on, priced by getting down from there.</summary>
        public void ParThree(List<StoryPlan> plans, List<StoryRow> rows, List<string> take)
        {
            foreach (var p in d.Players)
            {
                var shots = p.Cells.Select(c => (c.Pin, Best: c.Tee.Candidates.MinBy(x => x.Expected)!)).ToList();
                double easiest = shots.Min(s => s.Best.Expected);
                foreach (var s in shots)
                    rows.Add(new StoryRow(p.Id, "", $"Pin {s.Pin}, {OffPin(s.Best.Offset)}", [s.Best.Share(Ground.Green), .. new[] { s.Best.Share(Ground.Fairway) + s.Best.Share(Ground.Rough) + s.Best.Share(Ground.HeavyRough) }, .. SharesOf(s.Best)[2..]], null, s.Best.Expected - easiest));
                var finishes = shots.SelectMany(s => s.Best.Finishes).ToList();
                var end = finishes.Count > 0 ? LandingZone.Centre(finishes) : p.Model.GreenFrame;
                double hit = shots.Average(s => s.Best.Share(Ground.Green)), sand = shots.Average(s => s.Best.Share(Ground.Bunker)), water = shots.Average(s => s.Best.Share(Ground.Water));
                var hard = shots.MaxBy(s => s.Best.Expected);
                var lines = new List<string> { $"{Pct(hit)} hold the green, all pins" };
                double scrub = shots.Average(s => s.Best.Share(Ground.Scrub));
                var finds = new[] { (water, "water", 0.01), (sand, "sand", 0.03), (scrub, "scrub", 0.03) }.Where(x => x.Item1 >= x.Item3).Select(x => $"{Pct(x.Item1)} {x.Item2}").ToList();
                if (finds.Count > 0) lines.Add("Trouble: " + string.Join(", ", finds));
                if (shots.Count > 1 && hard.Best.Expected - easiest >= 0.05) lines.Add($"Pin {hard.Pin} is hardest, by {C2(hard.Best.Expected - easiest)}");
                var ring = finishes.Count == 0 ? [] : (IReadOnlyList<Vec2>)LandingZone.Contour(finishes, d.Settings.ZoneMinSamples).Ring.Select(p.World).ToList();
                plans.Add(new StoryPlan(p.Id == d.Power.Id ? "A" : "N", p.Id, p.Id == d.Power.Id ? "At the green" : "Normal", "Tee shot", "", p.World(new(0, 0)), p.World(end), ring,
                    end.Length, 0, end.Length, 0, sand, hit, lines));
                if (p.Id != d.Power.Id) continue;
                if (shots.Count > 1 && hard.Best.Expected - easiest >= 0.05) take.Add($"Pin {hard.Pin} is the hardest for Power, {C2(hard.Best.Expected - easiest)} strokes harder than pin {shots.MinBy(s => s.Best.Expected).Pin}.");
                if (BestMiss() is { } miss)
                {
                    plans.Add(new StoryPlan("B", p.Id, "Miss here", "", "", p.World(new(0, 0)), W(miss.At), [], miss.At.Length, 0, 0, 0, 0, 0,
                        [$"{Capital(miss.Where)}, about {miss.Best.ToString("0.0", Inv)} to get down", $"Worst: {miss.WorstWhere}, about {miss.Worst.ToString("0.0", Inv)}"]));
                    take.Add($"Miss {miss.Where}: about {miss.Best.ToString("0.0", Inv)} to get down. {Capital(miss.WorstWhere)} takes about {miss.Worst.ToString("0.0", Inv)}.");
                }
            }
        }

        static string OffPin(FramePoint o)
        {
            string s = Math.Abs(o.Lat) < 0.5 ? "" : $"{Math.Abs(o.Lat):0} {(o.Lat < 0 ? "left" : "right")}", l = Math.Abs(o.Along) < 0.5 ? "" : $"{Math.Abs(o.Along):0} {(o.Along < 0 ? "short" : "long")}";
            return s == "" && l == "" ? "at the pin" : s == "" ? l : l == "" ? s : $"{s}, {l}";
        }

        /// <summary>Of eight directions round the green, 8 yds off its edge, where getting down takes fewest strokes and where most, averaged over the pins. Null when they are all alike.</summary>
        (FramePoint At, string Where, double Best, string WorstWhere, double Worst)? BestMiss()
        {
            var ctx = d.Power.Hole.In(d.Power.Condition);
            var maps = d.Pins.Select(p => ctx.ShortMap(p.Number)).ToList();
            string[] names = ["long", "long right", "right", "short right", "short", "short left", "left", "long left"];
            var spots = new List<(FramePoint At, string Where, double E)>();
            for (int i = 0; i < 8; i++)
            {
                double e = 0; int n = 0; FramePoint mid = default;
                foreach (double off in new[] { -12.0, 0, 12 })
                    foreach (double beyond in new[] { 5.0, 8, 11 })
                    {
                        var (edge, u) = Edge(i * 45 + off); var at = edge + u * beyond;
                        if (off == 0 && beyond == 8) mid = at;
                        var g = m.Grid.At(at);
                        for (int k = 0; k < maps.Count; k++)
                        {
                            double? v = maps[k].At(at);
                            if (g is Ground.Water or Ground.Scrub) { var (after, penalty) = ShotEngine.After(ctx, at, g, d.Pins[k].Number); v = after + penalty; }
                            if (v is { } cost) { e += cost; n++; }
                        }
                    }
                if (n > 0) spots.Add((mid, names[i], e / n));
            }
            if (spots.Count < 2) return null;
            var best = spots.MinBy(s => s.E); var worst = spots.MaxBy(s => s.E);
            return worst.E - best.E < 0.15 ? null : (best.At, best.Where, best.E, worst.Where, worst.E);
        }

        /// <summary>The green's edge in a direction (degrees clockwise from long, along the last leg of the line of play).</summary>
        (FramePoint At, FramePoint Dir) Edge(double bearing)
        {
            double t = bearing * Math.PI / 180;
            var u = into * Math.Cos(t) + across * Math.Sin(t);
            double r = 0;
            for (int i = 0; i < green.Count; i++)
            {
                // Where the ray from the middle crosses this side of the outline.
                var p = green[i] - middle; var q = green[(i + 1) % green.Count] - middle; var e = q - p;
                double det = u.Lat * e.Along - u.Along * e.Lat;
                if (Math.Abs(det) < 1e-9) continue;
                double along = (p.Lat * e.Along - p.Along * e.Lat) / det, share = (p.Lat * u.Along - p.Along * u.Lat) / det;
                if (along > 0 && share is >= 0 and <= 1) r = Math.Max(r, along);
            }
            return (middle + u * r, u);
        }

        // ───────── the second shot ─────────

        public StorySecond? SecondShot(List<StoryPlan> plans)
        {
            var seconds = d.Power.Cells.Where(c => c.Second is not null).Select(c => c.Second!).ToList();
            if (seconds.Count == 0) return null;
            double gain = seconds.Average(s => s.GoGain); bool go = gain > 0;
            var mid = seconds[seconds.Count / 2]; var from = d.Power.Landing;
            double yards = from.DistanceTo(middle);
            StorySecond result;
            if (go)
            {
                double hit = seconds.Average(s => s.Go.GreenHit);
                result = new StorySecond(true, W(from), W(middle), yards, [$"{yards:0} yds to the middle of the green", $"{Pct(hit)} hit the green", $"Beats laying up by {C2(gain)} strokes"]);
            }
            else
            {
                if (mid.BestLayup is not { } lay) return null;
                double left = lay.Target.DistanceTo(middle);
                result = new StorySecond(false, W(from), W(lay.Target), from.DistanceTo(lay.Target),
                    [$"Lay up to about {Math.Round(left / 5) * 5:0} yds from the middle", seconds.All(s => !s.Go.InReach) ? "The green is out of reach in two" : $"{Pct(seconds.Average(s => s.Go.GreenHit))} would hit the green", $"Going for it costs {C2(-gain)} strokes"]);
            }
            if (plans.FindIndex(p => p.Letter == "A") is >= 0 and var i)
                plans[i] = plans[i] with { Lines = [.. plans[i].Lines.Take(3), $"Leaves about {yards:0} yds: {(go ? $"go, it gains {C2(gain)}" : "lay up")}"] };
            return result;
        }

        public IReadOnlyList<StoryZone> Zones() => d.SideZones.Select(z =>
        {
            double h = z.Spacing / 2;
            return new StoryZone(z.Label, W(z.Centroid), z.Spots.Select(s => (IReadOnlyList<Vec2>)new[] { new FramePoint(-h, -h), new(h, -h), new(h, h), new(-h, h) }.Select(o => W(s + o)).ToList()).ToList());
        }).ToList();

        // ───────── the pins ─────────

        public IReadOnlyList<StoryPin> Pins() => d.Pins.Select(p =>
        {
            var spokes = d.Par == 3 ? p.Spokes.ToList() : p.Spokes.OrderBy(s => s.Degrees).ToList();
            var ideal = p.Spokes.First(s => s.Ideal);
            return new StoryPin(p.Number, p.World, spokes.Select(s => s.Cost).ToList(), p.AngleMatters, !p.AngleMatters || Math.Abs(ideal.Degrees) < 1 ? 0 : Math.Sign(ideal.Degrees), p.WrongSideCost ?? 0);
        }).ToList();

        public (IReadOnlyList<string>, (Vec2, Vec2)?, string) Advice(IReadOnlyList<StoryPin> pins)
        {
            var text = new List<string>();
            if (d.Par == 3)
            {
                // One tee, so no side to come in from: where to aim instead, against each pin.
                text.Add("Where to aim:");
                foreach (var c in d.Power.Cells)
                {
                    var o = c.Tee.Candidates.MinBy(x => x.Expected)!.Offset;
                    text.Add($"Pin {c.Pin}: " + OffPin(o));
                }
                return (text, null, "");
            }
            int all = pins.Count;
            foreach (int side in new[] { 1, -1 })
            {
                var mine = pins.Where(p => p.Side == side).ToList();
                if (mine.Count == 0) continue;
                string from = side > 0 ? "right" : "left", other = side > 0 ? "left" : "right"; double worst = mine.Max(p => p.WorstCost);
                text.Add($"{PinsWord(mine.Select(p => p.Number).ToList(), all)}: come from the {from}." + (worst >= 0.05 ? $" The {other} costs up to {C2(worst)} from 150 yds." : ""));
            }
            var straight = pins.Where(p => p.AngleMatters && p.Side == 0).Select(p => p.Number).ToList();
            if (straight.Count > 0) text.Add($"{PinsWord(straight, all)}: straight in is best.");
            var any = pins.Where(p => !p.AngleMatters).Select(p => p.Number).ToList();
            if (any.Count > 0) text.Add($"{PinsWord(any, all)}: any side.");

            var care = pins.Where(p => p.Side != 0).ToList();
            if (care.Count == 0 || care.Any(p => p.Side != care[0].Side)) return (text, null, "");
            var toward = care.Select(p => d.Pins.First(q => q.Number == p.Number).Spokes.First(s => s.Ideal).Toward).Aggregate(new FramePoint(0, 0), (s, v) => s + v);
            toward *= 1 / Math.Max(toward.Length, 1e-9);
            double bearing = Math.Atan2(Dot(toward, across), Dot(toward, into)) * 180 / Math.PI;
            var edge = Edge(bearing).At;
            return (text, (W(edge + toward * 30), W(edge + toward * 4)), PinsWord(care.Select(p => p.Number).ToList(), all));
        }

        // ───────── what the ground does ─────────

        public (IReadOnlyList<StoryNote>, IReadOnlyList<StoryArrow>) Land(IReadOnlyList<StoryPlan> plans)
        {
            var notes = new List<StoryNote>(); var arrows = new List<StoryArrow>();
            void Note(string kind, string text, FramePoint at, double rank) => notes.Add(new StoryNote(kind, text, W(at), rank));

            if (d.Par > 3) Fairway(Note, arrows);
            foreach (var z in d.SideZones) Note("zone", $"Best fairway for\n{PinsWord(z.Pins.ToList(), d.Pins.Count).ToLowerInvariant()}", z.Centroid, 72);
            BunkerNotes(Note, plans);
            Hazards(Note);
            Trees(Note);
            if (a.Field is null) return (Ranked(notes), arrows);

            var line = new List<(double, double)>();
            for (double s = 0; s <= length; s += 10) line.Add((s, (Ft(On(s).At) ?? teeFt) - teeFt));
            line.Add((length, (Ft(m.GreenFrame) ?? teeFt) - teeFt));
            if (GroundReading.Profile(line) is { } profile) Note("profile", profile.Text, On(profile.At).At, 40);

            var falls = new List<(double, double)>(); var rises = new List<(double, double)>();
            for (int b = 0; b < 360; b += 15)
            {
                var (edge, u) = Edge(b);
                double h = Ft(edge) ?? 0, fall = h - (Ft(edge + u * GroundReading.FallReach) ?? h);
                falls.Add((b, fall)); rises.Add((b, (Ft(edge + u * GroundReading.BankReach) ?? h) - h));
                if (fall >= GroundReading.EdgeFt && b % 30 == 0) arrows.Add(new StoryArrow("green", W(edge + u * 2), W(edge + u * 9)));
            }
            if (GroundReading.RunOff(falls) is { } off) { var (e, u) = Edge(off.At); Note("runoff", off.Text, e + u * 9, 80); }
            if (GroundReading.Bank(rises) is { } bank) { var (e, u) = Edge(bank.At); Note("bank", bank.Text, e + u * 9, 50); }
            return (Ranked(notes), arrows);
        }

        static IReadOnlyList<StoryNote> Ranked(List<StoryNote> notes) => notes.OrderByDescending(n => n.Rank).ToList();

        void Fairway(Action<string, string, FramePoint, double> note, List<StoryArrow> arrows)
        {
            var cells = own.Cells().Where(own.ShortOfGreen).Select(c => (At: c, Line: Along(c), Piece: own.Piece(c))).ToList();
            if (cells.Count < 50) return;
            static List<FairwayStation> Stations(IEnumerable<(FramePoint At, (double S, double Off) Line, int Piece)> of) => of.GroupBy(c => Math.Round(c.Line.S / 5) * 5).Where(g => g.Count() >= 15).OrderBy(g => g.Key)
                .Select(g => new FairwayStation(g.Key, g.Min(c => c.Line.Off), g.Max(c => c.Line.Off))).ToList();
            // Each separate piece of fairway has its own edges: the gap between two of them is not a bite out of one.
            var pieces = cells.GroupBy(c => c.Piece).Where(g => g.Count() >= 200).OrderByDescending(g => g.Count()).Select(g => Stations(g)).Where(x => x.Count > 0).ToList();
            var stations = Stations(cells);
            // The piece plan A plays to (or the largest, when A stops off it). Beside a bend in the line of play a second
            // fairway's distances bunch up, so only this piece's own width is told.
            int main = own.Piece(m.Frame.ToFrame(d.Power.World(d.Power.Landing)));
            if (main < 0 || cells.Count(c => c.Piece == main) < 1500) main = cells.GroupBy(c => c.Piece).MaxBy(g => g.Count())!.Key;
            var played = Stations(cells.Where(c => c.Piece == main));
            if (stations.Count == 0 || pieces.Count == 0) return;
            if (stations[0].Along >= 150) note("start", $"Fairway starts\n{stations[0].Along:0} yds out", On(stations[0].Along, (stations[0].Left + stations[0].Right) / 2).At, 10);

            // Two fairways side by side.
            var beside = pieces.Count < 2 ? [] : pieces[0].Join(pieces[1], x => x.Along, y => y.Along, (x, y) => (x.Along, Gap: Math.Max(x.Left, y.Left) - Math.Min(x.Right, y.Right), Mid: (Math.Max(x.Left, y.Left) + Math.Min(x.Right, y.Right)) / 2))
                .Where(x => x.Gap >= 8).OrderBy(x => x.Along).ToList();
            if (beside.Count >= 10) { var mid = beside[beside.Count / 2]; note("split", $"Two fairways,\n{GroundTo(beside[0].Along)} to {GroundTo(beside[^1].Along)} yds", On(mid.Along, mid.Mid).At, 82); }

            var cut = GroundReading.Cut(played);
            if (cut is { } both && beside.Count >= 10 && both.At >= beside[0].Along && both.At <= beside[^1].Along) cut = null; // the ground between two fairways is told once
            if (cut is { } bite)
            {
                // What bites in: the ground just off the edge at the deepest point.
                var at = On(bite.At, bite.Edge + (bite.FromLeft ? -4 : 4)).At;
                string what = m.Grid.At(at) switch { Ground.Bunker => "Sand", Ground.Water => "Water", Ground.Scrub => "Scrub", Ground.Rough or Ground.HeavyRough => "Rough", _ => "Rough ground" };
                note("cut", $"{what} cuts in from\nthe {(bite.FromLeft ? "left" : "right")}, {GroundTo(bite.From - 5)} to {GroundTo(bite.To + 5)} yds", at, 70 + Math.Min(15, bite.Depth / 2));
            }
            var ends = d.Players.Select(p => Along(m.Frame.ToFrame(p.World(p.Landing))).S).ToList();
            var tight = played.Where(s => s.Along <= length - halfDepth - 40).Where(s => ends.Any(e => Math.Abs(e - s.Along) <= 30)).Select(s => ((FairwayStation S, double)?)(s, s.Width)).MinBy(s => s!.Value.Item2);
            if (tight is { } t && t.S.Width <= 26 && !(cut is { } c0 && c0.From - 10 <= t.S.Along && c0.To + 10 >= t.S.Along)) note("tight", $"Fairway narrows to\n{t.S.Width:0} yds at {t.S.Along:0}", On(t.S.Along, (t.S.Left + t.S.Right) / 2).At, 65);

            if (a.Field is null) return;
            var slabs = new List<(double, double)>();
            // The lean is told of the fairway plan A plays to; every piece gets its small arrows.
            foreach (var g in cells.Where(c => c.Line.S >= 80).GroupBy(c => (c.Piece, Slab: Math.Floor(c.Line.S / 25) * 25)).Where(g => g.Count() >= 200).OrderBy(g => g.Key.Slab))
            {
                double mid = g.Average(c => c.Line.S); var dir = On(mid).Dir; var right = new FramePoint(dir.Along, -dir.Lat);
                double gx = 0, gz = 0; int n = 0;
                foreach (var c in g.Where((_, i) => i % 7 == 0)) { var grad = a.Field.Gradient(W(c.At)); gx += grad.X; gz += grad.Z; n++; }
                // The gradient points uphill; the fall is the other way.
                var fall = new FramePoint(-(gx * m.Frame.Right.X + gz * m.Frame.Right.Z) / n, -(gx * m.Frame.Forward.X + gz * m.Frame.Forward.Z) / n);
                if (g.Key.Piece == main) slabs.Add((mid, Dot(fall, right) * 100));
                double steep = fall.Length;
                if (steep < 0.025) continue;
                var centre = On(mid, g.Average(c => c.Line.Off)).At; var u = fall * (1 / steep);
                if (own.Contains(centre)) arrows.Add(new StoryArrow("fairway", W(centre - u * 5.5), W(centre + u * 5.5)));
            }
            if (GroundReading.Lean(slabs) is { } lean)
            {
                var s = Stations(cells.Where(c => c.Piece == main)).MinBy(x => Math.Abs(x.Along - lean.At));
                note("lean", lean.Text, On(lean.At, s.Left * 0.3 + s.Right * 0.7).At, 75);
            }
        }

        static string GroundTo(double yards) => (Math.Round(yards / 10) * 10).ToString("0", Inv);

        void BunkerNotes(Action<string, string, FramePoint, double> note, IReadOnlyList<StoryPlan> plans)
        {
            // Bunkers a few yards apart are one hazard to a golfer.
            var groups = new List<List<List<FramePoint>>>();
            foreach (var b in OwnBunkers())
            {
                var near = groups.Where(g => g.Any(o => o.Any(p => b.Any(q => q.DistanceTo(p) <= 12)))).ToList();
                var joined = new List<List<FramePoint>> { b };
                foreach (var g in near) { joined.AddRange(g); groups.Remove(g); }
                groups.Add(joined);
            }
            var power = d.Power;
            foreach (var g in groups)
            {
                var pts = g.SelectMany(b => b).ToList();
                double toGreen = pts.Min(p => green.Min(q => q.DistanceTo(p)));
                var where = pts.Select(Along).ToList(); double from = where.Min(w => w.S), to = where.Max(w => w.S);
                string count = GroundReading.Count(g.Count, "bunker"), text; double rank;
                double Hit(LineCandidate c) => groups.Count == 1 ? c.Share(Ground.Bunker) : c.Finishes.Count == 0 ? 0 : c.Finishes.Count(f => g.Any(b => Inside(b, m.Frame.ToFrame(power.World(f))))) / (double)c.Finishes.Count;
                var aim = power.Best; double share = d.Par == 3 ? 0 : Hit(aim), risky = power.Riskier is { } r ? Hit(r) : 0;
                if (toGreen <= 40)
                {
                    var mid = new FramePoint(pts.Average(p => p.Lat), pts.Average(p => p.Along)) - middle;
                    var lat = pts.Select(p => Dot(p - middle, across)).ToList();
                    bool both = g.Count > 1 && lat.Min() < -halfWidth * 0.7 && lat.Max() > halfWidth * 0.7;
                    string at = both ? (Dot(mid, into) < 0 ? "across the front" : "round the back") : GroundReading.BesideGreen(Dot(mid, into), Dot(mid, across), halfDepth, halfWidth);
                    text = $"{count} {at}"; rank = 45 + Math.Min(10, 3 * g.Count);
                }
                else
                {
                    if (from < 80 || from > length) continue;
                    var off = where.Average(w => w.Off);
                    string side = where.Min(w => w.Off) < -5 && where.Max(w => w.Off) > 5 ? "on the line" : off < 0 ? "left" : "right";
                    text = $"{count} {side},\n{GroundTo(from)} to {GroundTo(to)} yds"; rank = 35 + Math.Min(5, g.Count);
                }
                if (risky >= share + 0.05 && aim.Offset.Lat != power.Riskier!.Offset.Lat) { text += $".\nAim {(power.Riskier.Offset.Lat > aim.Offset.Lat ? "right" : "left")} and {(g.Count == 1 ? "it catches" : "they catch")} {Pct(risky)}."; rank += 40; }
                else if (share >= 0.04) { text += $".\nA finds {(g.Count == 1 ? "it" : "them")} {Pct(share)} of the time."; rank += 30 + 100 * share; }
                // The bunker nearest the middle of play carries the arrow.
                var pick = g.MinBy(b => Math.Abs(Along(Centre(b)).Off))!;
                note("bunkers", text, Centre(pick), rank);
            }
        }

        static FramePoint Centre(List<FramePoint> b) => new(b.Average(p => p.Lat), b.Average(p => p.Along));

        static bool Inside(List<FramePoint> poly, FramePoint p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if (poly[i].Along > p.Along != poly[j].Along > p.Along && p.Lat < (poly[j].Lat - poly[i].Lat) * (p.Along - poly[i].Along) / (poly[j].Along - poly[i].Along) + poly[i].Lat) inside = !inside;
            return inside;
        }

        void Hazards(Action<string, string, FramePoint, double> note)
        {
            foreach (var (ground, name, min) in new[] { (Ground.Water, "Water", 60), (Ground.Scrub, "Scrub", 400) })
                foreach (var h in m.Hazards.Where(h => h.Ground == ground && h.AreaSqYd >= min).OrderByDescending(h => h.AreaSqYd).Take(2))
                {
                    int sign = h.Side == "Left" ? -1 : h.Side == "Right" ? 1 : 0;
                    // The nearest edge to the line, near the middle of its length.
                    FramePoint? at = null; double best = double.MaxValue;
                    for (double al = h.FromYards; al <= h.ToYards; al += 3)
                        for (double lat = m.Grid.LatMin; lat < m.Grid.LatMax; lat += 3)
                        {
                            var p = new FramePoint(lat, al);
                            if (m.Grid.At(p) != ground) continue;
                            var (s, off) = Along(p);
                            if (sign != 0 && Math.Sign(off) != sign) continue;
                            double score = Math.Abs(off) + 0.3 * Math.Abs(al - (h.FromYards + h.ToYards) / 2.0);
                            if (score < best) { best = score; at = p; }
                        }
                    if (at is not { } spot) continue;
                    string side = sign == 0 ? "across the line" : h.Side.ToLowerInvariant();
                    note(name.ToLowerInvariant(), $"{name} {side},\n{GroundTo(h.FromYards)} to {GroundTo(h.ToYards)} yds", spot, ground == Ground.Water ? 85 : 42);
                }
        }

        void Trees(Action<string, string, FramePoint, double> note)
        {
            if (d.Par == 3) return;
            var spots = a.Trees.Select(t => m.Frame.ToFrame(t.Position)).Concat(a.Woods.SelectMany(w => w).Select(m.Frame.ToFrame)).Select(p => (At: p, Line: Along(p))).Where(t => Math.Abs(t.Line.Off) <= 70).ToList();
            if (spots.Count < 10) return;
            var edges = own.Cells().Select(Along).GroupBy(c => Math.Round(c.S / 20) * 20).ToDictionary(g => g.Key, g => (L: g.Min(c => c.Off), R: g.Max(c => c.Off)));
            foreach (int side in new[] { -1, 1 })
            {
                // 20-yd stretches where a tree stands within 12 yds of this edge of the fairway.
                var close = edges.Where(e => e.Key >= 80).Where(e => spots.Any(t => Math.Abs(t.Line.S - e.Key) <= 10 && (side < 0 ? t.Line.Off < e.Value.L + 3 && t.Line.Off > e.Value.L - 12 : t.Line.Off > e.Value.R - 3 && t.Line.Off < e.Value.R + 12)))
                    .Select(e => e.Key).OrderBy(k => k).ToList();
                (double From, double To) run = (0, -1);
                for (int i = 0; i < close.Count;) { int j = i; while (j + 1 < close.Count && close[j + 1] - close[j] <= 20) j++; if (close[j] - close[i] > run.To - run.From) run = (close[i], close[j]); i = j + 1; }
                if (run.To - run.From < 60) continue;
                double mid = Math.Round((run.From + run.To) / 40) * 20;
                if (!edges.TryGetValue(mid, out var edge)) continue;
                var at = spots.Where(t => Math.Sign(t.Line.Off - (edge.L + edge.R) / 2) == side).MinBy(t => Math.Abs(t.Line.S - mid) + Math.Abs(t.Line.Off - (side < 0 ? edge.L : edge.R)));
                note("trees", $"Trees tight {(side < 0 ? "left" : "right")},\n{run.From - 10:0} to {run.To + 10:0} yds", at.At, 38);
            }
        }
    }
}
