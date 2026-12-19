namespace Pga2K25.HoleSim;

/// <summary>
/// Which map valued a finish: the green's putting map, the short-game map round it, the approach heat map, the baseline,
/// or a hazard (water or scrub, valued through the engine with its penalty). Through-the-hole tee pricing adds two:
/// <see cref="Nearby"/>, the baseline plus the heat map's difference from it at spots within
/// <see cref="ShotValue.NearbyYards"/>, and <see cref="Estimated"/>, the same from spots further away (beyond the
/// golfer's reach, or well off the line of play). <see cref="PlayedOn"/> (6.3) is a finish none of the maps value,
/// priced by the play-out's own golfer playing on from it (<see cref="PlayOnMap"/>).
/// </summary>
public enum ValuedBy { Putting, ShortGame, HeatMap, Baseline, Hazard, Nearby, Estimated, PlayedOn }

/// <summary>A finish's value: expected strokes still to play from it, penalties included, and how it was valued.</summary>
public readonly record struct FinishValue(double Strokes, ValuedBy By);

/// <summary>
/// The shared position-aware valuation of a finish (5.3, E1): the putting map on the green, water and scrub through the
/// engine (with their penalty), the short-game map round the green, the approach heat map beyond (only when the spot's
/// lie matches), and the baseline anywhere else. The par 5 second shot and the through-the-hole tee pricing both use it,
/// so a drive and a lay-up that finish in the same place are worth the same. The value is the whole cost of the finish:
/// the water and scrub branches, and the baseline's lie table, already add their penalty, so callers add only the
/// stroke just played.
/// </summary>
public static class ShotValue
{
    public static FinishValue After(ShotContext c, ApproachHeatMap heat, FramePoint finish, Ground lie, int pin)
    {
        if (lie == Ground.Green && c.Green.OnGreen(finish)) return new(c.PuttingMap(pin).At(finish, c.Putting), ValuedBy.Putting);
        if (lie is Ground.Water or Ground.Scrub) { var (a, p) = ShotEngine.After(c, finish, lie, pin); return new(a + p, ValuedBy.Hazard); }
        if (c.ShortMaps.TryGetValue(pin, out var sm) && sm.At(finish) is { } e) return new(e, ValuedBy.ShortGame);
        if (heat.At(finish) is { } spot && spot.Lie == lie) return new(spot.Expected, ValuedBy.HeatMap);
        return new(ShotEngine.BaselineAfter(c, finish, lie, pin), ValuedBy.Baseline);
    }

    /// <summary>A finish valued from spots this close (yds) counts as covered by the hole's maps.</summary>
    public const double NearbyYards = 15;

    /// <summary>How many of the nearest heat-map spots set the hole's difficulty at a finish.</summary>
    public const int NearestSpots = 6;

    /// <summary>
    /// Through-the-hole tee pricing (5.3): as <see cref="After"/>, except a finish the maps don't cover (no heat spot for
    /// its lie, off the line of play, or beyond reach) isn't valued at the plain baseline. It takes the baseline for its
    /// lie and distance plus how much harder or easier this hole plays than the baseline at the nearest heat-map spots,
    /// so a lay-up short of the heat map carries the same green-complex difficulty as a drive inside it.
    /// </summary>
    public static FinishValue ThroughHole(ShotContext c, ApproachHeatMap heat, FramePoint finish, Ground lie, int pin)
    {
        var v = After(c, heat, finish, lie, pin);
        if (v.By != ValuedBy.Baseline) return v;
        var near = heat.Spots.Where(s => s.Gain is not null).Select(s => (s, d: s.Where.DistanceTo(finish))).OrderBy(x => x.d).Take(NearestSpots).ToList();
        if (near.Count == 0) return v;
        double harder = -near.Average(x => x.s.Gain!.Value);
        return new(v.Strokes + harder, near[0].d <= NearbyYards ? ValuedBy.Nearby : ValuedBy.Estimated);
    }

    /// <summary>Valued by this hole's own maps or spots within <see cref="NearbyYards"/>: everything but the plain baseline and far estimates.</summary>
    public static bool Covered(ValuedBy by) => by is not (ValuedBy.Baseline or ValuedBy.Estimated);
}
