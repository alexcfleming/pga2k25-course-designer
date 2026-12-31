using System.Globalization;

namespace Pga2K25.StrategySheet;

/// <summary>One station of the hole's own fairway: its left and right edges, yds right (+) or left (−) of the line of play.</summary>
public readonly record struct FairwayStation(double Along, double Left, double Right)
{
    public double Width => Right - Left;
}

/// <summary>Something that eats into the fairway from one side: where along the hole, from which side, and how far in.</summary>
public readonly record struct FairwayCut(bool FromLeft, double From, double To, double Depth, double At, double Edge);

/// <summary>
/// What the ground does, put into the few words a caddie would write beside it. Pure rules on measured numbers (heights
/// in feet, distances in yards), so each can be checked on its own; when a rule's threshold isn't met it says nothing.
/// </summary>
public static class GroundReading
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Smaller rises and falls than this (ft) aren't worth a note over a whole hole.</summary>
    public const double NoticeFt = 10;
    /// <summary>A fairway leans when its cross-slope is at least this (%).</summary>
    public const double LeanPercent = 2.5;
    /// <summary>A bite out of the fairway smaller than this (yds) is only its edge wandering.</summary>
    public const double CutYards = 10;
    /// <summary>Round the green: how far out a miss is followed (yds), and the fall or rise there worth a note (ft).</summary>
    public const double FallReach = 10, BankReach = 15, EdgeFt = 3;

    static string F(double v) => Math.Round(v).ToString("0", Inv);
    static double Near5(double v) => Math.Round(v / 5) * 5;

    /// <summary>
    /// How the ground runs from the tee to the green, heights in feet from the tee: a dip or a ridge on the way when there
    /// is one, else the climb or drop to the green. <c>At</c> is the distance the note points to. Null on level ground.
    /// </summary>
    public static (string Text, double At)? Profile(IReadOnlyList<(double Along, double Ft)> line)
    {
        if (line.Count < 3) return null;
        double green = line[^1].Ft;
        var low = line.MinBy(p => p.Ft); var high = line.MaxBy(p => p.Ft);
        double dip = Math.Min(0, green) - low.Ft, ridge = high.Ft - Math.Max(0, green);
        if (dip >= NoticeFt && dip >= ridge)
        {
            string rest = Math.Abs(green) < 4 ? "then climbs back to tee level" : $"then climbs {F(green - low.Ft)} ft to the green";
            return ($"Ground drops {F(-low.Ft)} ft by {F(low.Along)} yds,\n{rest}", low.Along);
        }
        if (ridge >= NoticeFt)
        {
            string rest = Math.Abs(green) < 4 ? "then drops back to tee level" : $"then falls {F(high.Ft - green)} ft to the green";
            return ($"Ground climbs {F(high.Ft)} ft by {F(high.Along)} yds,\n{rest}", high.Along);
        }
        if (Math.Abs(green) < NoticeFt) return null;
        double mid = line[^1].Along / 2;
        return green > 0 ? ($"Uphill: the green is\n{F(green)} ft above the tee", mid) : ($"Downhill: the green is\n{F(-green)} ft below the tee", mid);
    }

    /// <summary>
    /// Which way the fairway leans, from its cross-slope in slabs along the hole (% falling to the right +, to the left −).
    /// "Whole fairway" only when every slab leans the same way; otherwise the part that leans, named by its distances.
    /// </summary>
    public static (string Text, double At)? Lean(IReadOnlyList<(double Along, double Percent)> slabs)
    {
        if (slabs.Count == 0) return null;
        double mean = slabs.Average(s => s.Percent);
        string Way(double p) => p > 0 ? "left to right" : "right to left";
        string Hold(double p) => p > 0 ? "right to left" : "left to right";
        if (slabs.Count >= 3 && Math.Abs(mean) >= LeanPercent && slabs.All(s => Math.Sign(s.Percent) == Math.Sign(mean) && Math.Abs(s.Percent) >= 1))
            return ($"Whole fairway falls {Way(mean)}.\nShape it {Hold(mean)} to hold it.", slabs[slabs.Count / 2].Along);
        // The longest run of neighbours that lean the same way.
        (int From, int To) best = (0, -1);
        for (int i = 0; i < slabs.Count;)
        {
            if (Math.Abs(slabs[i].Percent) < LeanPercent) { i++; continue; }
            int j = i;
            while (j + 1 < slabs.Count && Math.Abs(slabs[j + 1].Percent) >= LeanPercent && Math.Sign(slabs[j + 1].Percent) == Math.Sign(slabs[i].Percent)) j++;
            if (j - i > best.To - best.From) best = (i, j);
            i = j + 1;
        }
        if (best.To - best.From < 1) return null;   // one slab alone isn't a lean
        var run = slabs.Skip(best.From).Take(best.To - best.From + 1).ToList();
        return ($"Fairway falls {Way(run[0].Percent)}\nfrom {F(Near5(run[0].Along))} to {F(Near5(run[^1].Along))} yds", run[run.Count / 2].Along);
    }

    /// <summary>
    /// Where the fairway's edge bites in and comes back out again, as a notch does: deeper than <see cref="CutYards"/>, with
    /// fairway reaching further out both before and after it. The deepest on either side, or null.
    /// </summary>
    public static FairwayCut? Cut(IReadOnlyList<FairwayStation> stations)
    {
        FairwayCut? best = null;
        foreach (bool left in new[] { true, false })
        {
            // Seen from this side, "out" is away from the fairway's middle: mirrored for the right edge.
            var edge = stations.Select(s => left ? s.Left : -s.Right).ToArray();
            var depth = new double[edge.Length];
            for (int i = 1; i < edge.Length - 1; i++)
                depth[i] = edge[i] - Math.Max(edge[..i].Min(), edge[(i + 1)..].Min());
            if (depth.Length == 0) continue;
            int at = Array.IndexOf(depth, depth.Max());
            if (depth[at] < CutYards || depth[at] <= (best?.Depth ?? 0)) continue;
            int a = at, b = at;
            while (a > 0 && depth[a - 1] >= depth[at] * 0.5) a--;
            while (b < depth.Length - 1 && depth[b + 1] >= depth[at] * 0.5) b++;
            best = new FairwayCut(left, stations[a].Along, stations[b].Along, depth[at], stations[at].Along, left ? stations[at].Left : stations[at].Right);
        }
        return best;
    }

    static readonly string[] SideNames = ["long", "right", "short", "left"];

    /// <summary>The side of the green a bearing is on: 0 long, 1 right, 2 short, 3 left (bearings clockwise from long, degrees).</summary>
    public static int SideOf(double bearing) => (int)Math.Floor((((bearing + 45) % 360 + 360) % 360) / 90);

    static string List(IReadOnlyList<string> words, string joiner) => words.Count switch
    {
        0 => "", 1 => words[0], 2 => $"{words[0]} {joiner} {words[1]}", _ => $"{string.Join(", ", words.Take(words.Count - 1))} {joiner} {words[^1]}",
    };

    static string Range(IEnumerable<double> values)
    {
        var v = values.OrderBy(x => x).ToList();
        string lo = F(v[(int)(v.Count * 0.2)]), hi = F(v[Math.Min(v.Count - 1, (int)(v.Count * 0.8))]);
        return lo == hi ? $"{lo} ft" : $"{lo} to {hi} ft";
    }

    /// <summary>
    /// Where a miss runs away from the green. <paramref name="round"/> is evenly spaced bearings (clockwise from long) with
    /// how far the ground falls (ft, +) over the first <see cref="FallReach"/> yds. A side counts when at least half its
    /// bearings fall <see cref="EdgeFt"/> or more. <c>At</c> is the bearing the note points to.
    /// </summary>
    public static (string Text, double At)? RunOff(IReadOnlyList<(double Bearing, double FallFt)> round)
    {
        var sides = round.GroupBy(r => SideOf(r.Bearing)).Where(g => g.Count(r => r.FallFt >= EdgeFt) * 2 >= g.Count()).OrderBy(g => g.Key).ToList();
        if (sides.Count == 0) return null;
        var falls = sides.SelectMany(g => g).Where(r => r.FallFt >= EdgeFt).ToList();
        string ft = Range(falls.Select(r => r.FallFt));
        double at = sides.SelectMany(g => g).Where(r => r.FallFt >= EdgeFt).MaxBy(r => r.FallFt).Bearing;
        if (sides.Count == 4) return ($"Green sits up: every side\nfalls away {ft}", at);
        string words = List(sides.Select(g => SideNames[g.Key]).ToList(), "or");
        return ($"{char.ToUpperInvariant(words[0])}{words[1..]} falls\naway {ft}", at);
    }

    /// <summary>The side of the green with a bank above it, as <see cref="RunOff"/> but rising over <see cref="BankReach"/> yds.</summary>
    public static (string Text, double At)? Bank(IReadOnlyList<(double Bearing, double RiseFt)> round)
    {
        var side = round.GroupBy(r => SideOf(r.Bearing)).Where(g => g.Count(r => r.RiseFt >= EdgeFt) * 2 >= g.Count())
            .MaxBy(g => g.Average(r => r.RiseFt));
        if (side is null) return null;
        var up = side.Where(r => r.RiseFt >= EdgeFt).OrderBy(r => r.RiseFt).ToList();
        string where = side.Key switch { 0 => "behind", 1 => "right", 2 => "short", _ => "left" };
        return ($"High bank {where}. Ground\nrises {F(up[up.Count / 2].RiseFt)} ft in {F(BankReach)} yds", up[^1].Bearing);
    }

    static readonly string[] Numbers = ["No", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve"];

    public static string Count(int n, string noun) => n == 1 ? char.ToUpperInvariant(noun[0]) + noun[1..] : $"{(n < Numbers.Length ? Numbers[n] : n.ToString(Inv))} {noun}s";

    /// <summary>Where something sits against the green: offsets in yds past (+) and right (+) of its middle, and the green's half depth and width.</summary>
    public static string BesideGreen(double past, double right, double halfDepth, double halfWidth)
    {
        string depth = past < -halfDepth * 0.7 ? "short" : past > halfDepth * 0.7 ? "long" : "", side = right < -halfWidth * 0.7 ? "left" : right > halfWidth * 0.7 ? "right" : "";
        if (depth == "" && side == "")   // tucked in close: the side it is nearest
            return Math.Abs(past) / Math.Max(halfDepth, 1) > Math.Abs(right) / Math.Max(halfWidth, 1) ? past < 0 ? "in front of the green" : "behind the green" : right < 0 ? "left of the green" : "right of the green";
        return side == "" ? (depth == "short" ? "in front of the green" : "behind the green") : depth == "" ? $"{side} of the green" : $"{depth} {side}";
    }
}
