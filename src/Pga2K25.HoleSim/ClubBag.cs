namespace Pga2K25.HoleSim;

/// <summary>One club of a player's bag: its carry and its total (carry and roll) on flat ground, yards.</summary>
public sealed record BagClub(string Short, string Name, double Carry, int Total);

/// <summary>
/// The clubs each player carries, in one place: the Shot variety card's distances and the club names the playthrough
/// shows both come from here. Normal is a good amateur who scores 70 to 83, and its distances match the simulator's own
/// Normal rows. Power Drive's distances are PLACEHOLDER until read in the game.
/// </summary>
public static class ClubBag
{
    /// <summary>Normal, longest first. The 5-wood and 3-hybrid sit between the 3-wood and the 4-iron (estimates); the rest are the Normal rows' carry and roll.</summary>
    public static readonly IReadOnlyList<BagClub> Normal =
    [
        new("Dr", "Driver", 260, 281), new("3W", "3-wood", 234, 250), new("5W", "5-wood", 223, 235), new("3H", "3-hybrid", 212, 220),
        new("4i", "4-iron", 203, 215), new("5i", "5-iron", 192, 202), new("6i", "6-iron", 182, 191), new("7i", "7-iron", 172, 180),
        new("8i", "8-iron", 161, 168), new("9i", "9-iron", 151, 157), new("PW", "Pitching wedge", 135, 140), new("GW", "Gap wedge", 120, 124),
        new("SW", "Sand wedge", 104, 106), new("LW", "Lob wedge", 88, 89),
    ];

    /// <summary>Power Drive, longest first: the card's totals, with the carry taken as the total less the simulator's planned release.</summary>
    public static readonly IReadOnlyList<BagClub> Power = PowerBag();

    static IReadOnlyList<BagClub> PowerBag()
    {
        int[] totals = [345, 290, 270, 255, 240, 228, 214, 200, 186, 172, 158, 142, 122, 100];
        var rules = new ShotRules();
        return Normal.Zip(totals, (c, t) => new BagClub(c.Short, c.Name, c.Short == "Dr" ? 320 : t - rules.Release(t), t)).ToList();
    }

    public static IReadOnlyList<BagClub> For(string playerId) => playerId == "power" ? Power : Normal;

    /// <summary>The club whose carry is nearest a shot's, for a readout. Shorter than a lob wedge is still a lob wedge.</summary>
    public static string NameFor(double carryYards, string playerId) => For(playerId).MinBy(c => Math.Abs(c.Carry - carryYards))!.Name;
}

/// <summary>
/// How a player's full shots miss, club by club: the outer edges of the pattern (almost every swing lands inside them)
/// at each carry, turned into spreads. Between two carries the edges are read off a straight line. Partial shots under
/// the shortest club blend into the fitted golfer's short game with wider misses. PLACEHOLDER until measured in the game;
/// checked against the greens hit and median miss of golfers who score 70 to 83 (Broadie 2008).
/// </summary>
/// <param name="Carry">Carries, shortest first (yds). The other three lists hold the edges at these carries.</param>
/// <param name="Side">Edge left and right of the target, yds.</param>
/// <param name="Short">Edge short of the target, yds.</param>
/// <param name="Long">Edge past the target, yds.</param>
/// <param name="EdgeNear">The edge is this many spreads (SD) out for shots up to <see cref="NearYards"/>.</param>
/// <param name="EdgeFar">The same at <see cref="FarYards"/>; it eases from one to the other between.</param>
/// <param name="TeeShare">Short and long edges off a tee peg, as a share of those off the fairway.</param>
/// <param name="ChipSpread">Chips and pitches spread this many times the fitted golfer's.</param>
/// <param name="ChipSide">And the side spread of those is this share of that.</param>
public sealed record MissPattern(double[] Carry, double[] Side, double[] Short, double[] Long,
    double EdgeNear, double EdgeFar, double TeeShare, double ChipSpread, double ChipSide)
{
    public const double NearYards = 135, FarYards = 260;

    /// <summary>Full shots end at the shortest club; from here down a shot is all short game.</summary>
    public const double ChipYards = 50;

    /// <summary>How many spreads out the edge lies for a shot of this length.</summary>
    public double EdgeSds(double yards) => EdgeNear - (EdgeNear - EdgeFar) * Math.Clamp((yards - NearYards) / (FarYards - NearYards), 0, 1);

    /// <summary>The spreads (yds SD) short, long and to the side for a shot of this plays-like length.</summary>
    /// <param name="fitted">The fitted golfer's spreads at this length and lie, which short shots scale from.</param>
    public (double Short, double Long, double Side) Spread(double yards, double mult, bool fromTee, (double Dist, double Side) fitted)
    {
        double k = mult / EdgeSds(yards), tee = fromTee ? TeeShare : 1;
        double s = At(Short, yards) * k * tee, l = At(Long, yards) * k * tee, side = At(Side, yards) * k;
        if (yards >= Carry[0]) return (s, l, side);
        double full = Math.Clamp((yards - ChipYards) / Math.Max(1, Carry[0] - ChipYards), 0, 1);
        double d = fitted.Dist * ChipSpread, across = fitted.Side * ChipSpread * ChipSide;
        return (d + (s - d) * full, d + (l - d) * full, across + (side - across) * full);
    }

    double At(double[] v, double yards)
    {
        if (yards <= Carry[0]) return v[0];
        for (int i = 1; i < Carry.Length; i++)
            if (yards <= Carry[i]) return v[i - 1] + (v[i] - v[i - 1]) * (yards - Carry[i - 1]) / (Carry[i] - Carry[i - 1]);
        return v[^1];
    }
}

/// <summary>
/// A miss that is longer one way than the other: two half bell curves that meet at the target. A standard normal draw
/// goes in and yards come out, in the same order, so paired runs stay paired. Equal spreads give back draw × spread.
/// </summary>
public static class SplitMiss
{
    public static double Of(double draw, double below, double above)
    {
        if (below == above) return draw * below;
        double share = below / (below + above), p = Phi(draw);
        return p < share ? below * Inverse(p / (2 * share)) : above * -Inverse((1 - p) / (2 * (1 - share)));
    }

    /// <summary>The share of a standard normal below z (Abramowitz and Stegun 26.2.17, good to 1e-7).</summary>
    public static double Phi(double z)
    {
        double t = 1 / (1 + 0.2316419 * Math.Abs(z));
        double tail = Math.Exp(-z * z / 2) / Math.Sqrt(2 * Math.PI) * t * (0.319381530 + t * (-0.356563782 + t * (1.781477937 + t * (-1.821255978 + t * 1.330274429))));
        return z > 0 ? 1 - tail : tail;
    }

    /// <summary>The draw with this share below it (Acklam's approximation, good to 1e-8 relative); shares are kept inside ±5 spreads.</summary>
    public static double Inverse(double p)
    {
        p = Math.Clamp(p, 3e-7, 1 - 3e-7);
        if (p > 0.5) return -Inverse(1 - p);
        if (p < 0.02425)
        {
            double q = Math.Sqrt(-2 * Math.Log(p));
            return (((((-7.784894002430293e-03 * q - 3.223964580411365e-01) * q - 2.400758277161838) * q - 2.549732539343734) * q + 4.374664141464968) * q + 2.938163982698783)
                / ((((7.784695709041462e-03 * q + 3.224671290700398e-01) * q + 2.445134137142996) * q + 3.754408661907416) * q + 1);
        }
        double c = p - 0.5, r = c * c;
        return (((((-3.969683028665376e+01 * r + 2.209460984245205e+02) * r - 2.759285104469687e+02) * r + 1.383577518672690e+02) * r - 3.066479806614716e+01) * r + 2.506628277459239) * c
            / (((((-5.447609879822406e+01 * r + 1.615858368580409e+02) * r - 1.556989798598866e+02) * r + 6.680131188771972e+01) * r - 1.328068155288572e+01) * r + 1);
    }
}
