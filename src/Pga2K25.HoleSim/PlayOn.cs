namespace Pga2K25.HoleSim;

/// <summary>
/// What a finish off the green is worth when the play-out's own golfer plays on from it: strokes still to play from
/// scrub, native ground, heavy rough and spots beyond the heat map (6.3), and from the spots the short-game and heat
/// maps cover (7.7). Those maps look one shot ahead and price a miss at the baseline; on Cassimbo 3, with scrub round the
/// green, a chip plays 0.3 strokes harder than its map says, and every line's play-out came out 0.12 to 0.16 above its sweep. Water keeps its own value (the
/// penalty, then the baseline's rough at the spot): the play-out plays on from inside the water, which is no better a
/// guide to a drop than the baseline is. Through-the-hole tee pricing used the baseline there, which knows a lie and a distance but not the
/// hole: on Cassimbo 3 a 3-wood into the scrub 230 yds out was priced at the baseline's recovery (about 4.0 to go)
/// while the play-out, chopping out through the same scrub, took about 5.5. With this, the aim sweep and the line's
/// full play-out price a drive into the same place alike.
/// <para>
/// Values are kept per <see cref="CellYards"/> cell and lie, played from the cell's centre <see cref="Draws"/> times.
/// Each cell has its own fixed draws, so every aim that finishes in a cell reads the same value and aims still compare
/// fairly. Cells are played the first time a finish lands in them, from any thread.
/// </para>
/// </summary>
public sealed class PlayOnMap
{
    /// <summary>Cell size, yds.</summary>
    public const double CellYards = 5;

    /// <summary>Play-outs per cell.</summary>
    public const int Draws = 120;

    readonly ShotContext _hole, _shot;
    readonly ApproachHeatMap _heat;
    readonly ShortGameMap _short;
    readonly PuttingMap _putts;
    readonly System.Collections.Concurrent.ConcurrentDictionary<(int Lat, int Along, Ground Lie), double> _cells = new();

    public int Pin { get; }

    /// <param name="hole">The hole's shot context (its wind is played).</param>
    /// <param name="reach">The player's longest shot, yds, as <see cref="HolePlan.Reach"/>: the play-out's golfer reaches this far.</param>
    public PlayOnMap(ShotContext hole, int pin, double reach, CancellationToken cancel = default)
    {
        _hole = hole; Pin = pin;
        _heat = hole.HeatMap(pin, cancel);
        _short = hole.ShortMap(pin);
        _putts = hole.PuttingMap(pin);
        _shot = hole.WithGolfer(hole.Golfer with { MaxCarry = Math.Max(hole.Golfer.MaxCarry, reach) });
        foreach (var (k, v) in hole.ShortMaps) _shot.ShortMaps[k] = v;
    }

    /// <summary>How many cells have been played so far.</summary>
    public int CellsPlayed => _cells.Count;

    /// <summary>True for a finish the hole's own maps cover: the putting, short-game and heat maps.</summary>
    public static bool MapValued(ValuedBy by) => by is ValuedBy.Putting or ValuedBy.ShortGame or ValuedBy.HeatMap;

    /// <summary>
    /// True when a finish is played on from: everywhere but in water and on the green, where the play-out uses the putting
    /// map too (7.7; before, only finishes no map covered).
    /// </summary>
    public static bool PlaysOn(ValuedBy by, Ground lie) => by != ValuedBy.Putting && lie != Ground.Water;

    /// <summary>Expected strokes still to play from a finish with this lie, penalties included.</summary>
    public double At(FramePoint finish, Ground lie)
    {
        var key = ((int)Math.Floor(finish.Lat / CellYards), (int)Math.Floor(finish.Along / CellYards), lie);
        return _cells.GetOrAdd(key, Play);
    }

    double Play((int Lat, int Along, Ground Lie) k)
    {
        var from = new FramePoint((k.Lat + 0.5) * CellYards, (k.Along + 0.5) * CellYards);
        // A fixed seed per cell (not HashCode, which changes from run to run).
        int seed = unchecked(((k.Lat * 73_856_093) ^ (k.Along * 19_349_663) ^ ((int)k.Lie * 83_492_791)) + Pin * 2_654_435);
        double sum = 0;
        for (int i = 0; i < Draws; i++)
            sum += HolePlay.PlayOn(_hole, _shot, Pin, _heat, _short, _putts, from, k.Lie, new Random(unchecked(seed * 1_000_003 + i)));
        return sum / Draws;
    }
}
