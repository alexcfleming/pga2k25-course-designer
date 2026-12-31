namespace Pga2K25.HoleSim;

/// <summary>
/// The simulated golfer's shot skill. Spreads are shares of the plays-like distance (fairway lie), scaled by lie; the
/// values are fitted to the baseline's anchors by <see cref="GolferCalibration"/> (PLACEHOLDER defaults until then).
/// </summary>
public sealed record GolferParams
{
    public double SidePct { get; init; } = 0.035;
    public double DistPct { get; init; } = 0.045;
    public double RoughMult { get; init; } = 1.4;
    public double HeavyMult { get; init; } = 1.7;
    public double SandMult { get; init; } = 1.8;
    public double RecoveryMult { get; init; } = 2.5;
    public double TeeMult { get; init; } = 0.9;

    /// <summary>A spread (yds SD) every shot has on top of the share of its length: short chips aren't perfect.</summary>
    public double FloorYds { get; init; } = 1.5;

    /// <summary>Long shots spread more than their share: past 150 yds the share grows by this much per 100 yds.</summary>
    public double LongGrowth { get; init; } = 0.5;

    /// <summary>The longest shot from a fairway lie (carry plus release, yds); further away the golfer advances.</summary>
    public double MaxCarry { get; init; } = 250;

    /// <summary>The longest shot out of scrub (a recovery), yds.</summary>
    public double RecoveryCarry { get; init; } = 90;

    /// <summary>The Tour driver the tee anchors imply (only used to fit the anchors; Power Drive and Normal set real drives).</summary>
    public double TourDriveCarry { get; init; } = 280;
    public double TourDriveCarrySd { get; init; } = 12;
    public double TourDriveSideSd { get; init; } = 16;

    /// <summary>Multiplies every spread: 1 = the fitted golfer; above 1 tries the hole for a weaker player.</summary>
    public double Skill { get; init; } = 1.0;

    /// <summary>The player's own misses, club by club (the Normal player); null = the fitted golfer's even spreads (Power Drive).</summary>
    public MissPattern? Misses { get; init; }

    /// <summary>
    /// The spreads (yds SD) short of the target, past it and to the side for a shot of this plays-like length from this
    /// lie: the player's own pattern when there is one, otherwise the fitted golfer's, the same short and long.
    /// </summary>
    public (double Short, double Long, double Side) SpreadFrom(double playsLike, Ground lie, bool fromTee)
    {
        if (Misses is null) { var (d, s) = Spread(playsLike, Mult(lie, fromTee)); return (d, d, s); }
        double mult = fromTee ? 1 : Mult(lie, false);
        return Misses.Spread(playsLike, mult * Skill, fromTee, Spread(playsLike, mult));
    }

    /// <summary>Distance and side spread (yds SD) for a shot of this plays-like length with this lie multiplier.</summary>
    public (double Dist, double Side) Spread(double playsLike, double mult)
    {
        double grow = 1 + LongGrowth * Math.Max(0, playsLike - 150) / 100;
        double k = mult * Skill;
        return (k * Math.Sqrt(FloorYds * FloorYds + Math.Pow(DistPct * playsLike * grow, 2)),
                k * Math.Sqrt(0.64 * FloorYds * FloorYds + Math.Pow(SidePct * playsLike * grow, 2)));
    }

    /// <summary>How this golfer misses, in words: the player's own pattern at a wedge, a 7-iron and the longest club, or null for the fitted golfer.</summary>
    public string? MissText()
    {
        if (Misses is null) return null;
        var parts = new[] { 100.0, 150, 200 }.Select(y => { var (s, l, side) = SpreadFrom(y, Ground.Fairway, false); return FormattableString.Invariant($"{y:0} yds: {s:0} short, {l:0} long, {side:0} to the side"); });
        return FormattableString.Invariant($"Normal's own misses, wider than the fitted golfer's and mostly short. Spread (SD, yds) from the fairway at {string.Join("; ", parts)}. Rough ×{RoughMult:0.00}. Longest shot {MaxCarry:0} yds, out of scrub {RecoveryCarry:0}.");
    }

    public double Mult(Ground lie, bool fromTee) => fromTee ? TeeMult : lie switch
    {
        Ground.Fairway or Ground.Green => 1.0,
        Ground.Rough => RoughMult,
        Ground.Bunker => SandMult,
        Ground.Scrub => RecoveryMult,
        _ => HeavyMult,
    };

    public double MaxFrom(Ground lie, bool fromTee) => fromTee ? MaxCarry * 1.05 : lie switch
    {
        Ground.Scrub => RecoveryCarry,
        Ground.Bunker => MaxCarry * 0.75,
        Ground.Rough => MaxCarry * 0.92,
        Ground.Fairway or Ground.Green => MaxCarry,
        _ => MaxCarry * 0.8,
    };
}

/// <summary>Release and height rules for shots to the green (PLACEHOLDER: from playtest carry and total later).</summary>
public sealed record ShotRules
{
    /// <summary>Planned release (roll after landing) as a share of the plays-like distance on longer shots.</summary>
    public double ReleasePct { get; init; } = 0.05;
    public double ReleaseMin { get; init; } = 1;
    public double ReleaseMax { get; init; } = 14;

    /// <summary>Short shots release more: a chip of d yds plans to roll (ChipShare − d/100) of its length.</summary>
    public double ChipShare { get; init; } = 0.45;

    /// <summary>Plays-like distance changes this many yards per foot of rise to the target.</summary>
    public double YardsPerFootRise { get; init; } = 1 / 3.0;

    public double Release(double playsLike) =>
        Math.Clamp(Math.Max(ReleasePct * playsLike, (ChipShare - playsLike / 100) * playsLike), ReleaseMin, ReleaseMax);

    /// <summary>On a 10% slope under the ball, the shot's spreads grow by this share (any direction of slope). 0 = sloped lies play like flat ones.</summary>
    public double SlopeSpread { get; init; }

    /// <summary>On a 10% uphill lie the ball flies this share of its carry shorter (a downhill lie, longer).</summary>
    public double SlopeCarry { get; init; }

    /// <summary>
    /// With the ball 10% above the feet the shot pulls left by this share of its carry (below the feet, right), for a
    /// right-handed golfer standing on the left of the line.
    /// </summary>
    public double SlopePull { get; init; }

    /// <summary>The golfer allows for the carry and the pull, and gets them wrong by this share of the effect (SD).</summary>
    public double SlopeJudgeSd { get; init; }

    /// <summary>
    /// A sloped lie's effect: the spread multiplier, and the carry change and pull as shares of the carry. <paramref name="up"/>
    /// is the rise along the shot (+ uphill lie) and <paramref name="side"/> the rise to the right of it (+ ball above
    /// the feet), both rise over run.
    /// </summary>
    public (double SpreadMult, double Carry, double Pull) SlopeLie(double up, double side) =>
        (1 + SlopeSpread * (Math.Abs(up) + Math.Abs(side)) / 0.1, -SlopeCarry * up / 0.1, -SlopePull * side / 0.1);
}

/// <summary>Everything a shot to the green needs on one hole.</summary>
public sealed class ShotContext
{
    public required HoleModel Hole { get; init; }
    public required SurfaceGrid Grid { get; init; }
    public required GroundTable Ground { get; init; }

    /// <summary>Height and slope: the green model on and round the green, the fairway terrain (or flat) elsewhere.</summary>
    public required ITerrainModel Terrain { get; init; }
    public required GolferParams Golfer { get; init; }
    public required ShotRules Rules { get; init; }
    public required IBaseline Baseline { get; init; }
    public required LieMap Lies { get; init; }
    public required PuttingModel Putting { get; init; }
    public required GreenSurface Green { get; init; }

    /// <summary>The wind every shot flies in (calm unless a wind is chosen). Maps built with this context include it.</summary>
    public ShotWind Wind { get; init; } = ShotWind.Calm;
    // Maps are read from many threads at once and built under a lock, once each (another step may be building too).
    public System.Collections.Concurrent.ConcurrentDictionary<int, PuttingMap> PuttingMaps { get; private init; } = new();
    public System.Collections.Concurrent.ConcurrentDictionary<int, ShortGameMap> ShortMaps { get; } = new();
    public System.Collections.Concurrent.ConcurrentDictionary<int, ApproachHeatMap> HeatMaps { get; } = new();
    readonly object _building = new();
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, ShotContext> _players = new();
    readonly ShotContext? _fitted;

    /// <summary>The same hole with the golfer fitted to the baseline, who plays Power Drive's shots after the tee.</summary>
    public ShotContext Fitted => _fitted ?? this;

    /// <summary>
    /// This hole as a player plays it after the tee shot: Power Drive is the fitted golfer, Normal has its own bag, misses
    /// and reach (<see cref="AssumptionSheet.GolferFor"/>). Built once per player and set of rows, and kept with the fitted
    /// context, so its maps are still there when you switch back. Putting maps are shared: both putt alike.
    /// </summary>
    public ShotContext ForPlayer(AssumptionSheet sheet, string playerId)
    {
        var b = Fitted;
        return playerId == "power" ? b : b._players.GetOrAdd(sheet.GolferKey(playerId), _ => new ShotContext(b)
        {
            Hole = b.Hole, Grid = b.Grid, Ground = b.Ground, Terrain = b.Terrain, Golfer = sheet.GolferFor(playerId, b.Golfer), Rules = b.Rules,
            Baseline = b.Baseline, Lies = b.Lies, Putting = b.Putting, Green = b.Green, Wind = b.Wind, PuttingMaps = b.PuttingMaps,
        });
    }

    public ShotContext() { }
    ShotContext(ShotContext? fitted) => _fitted = fitted;

    /// <summary>
    /// The approach heat map to a pin over the hole's standard spots (every 5 yds out to the golfer's longest shot):
    /// what the whole-hole play-out aims by. Built once, however many players, sample counts or experiments use it.
    /// </summary>
    public ApproachHeatMap HeatMap(int pin, CancellationToken cancel = default)
    {
        if (HeatMaps.TryGetValue(pin, out var m)) return m;
        ShortMap(pin);
        lock (_building) return HeatMaps.TryGetValue(pin, out m) ? m : HeatMaps[pin] = ApproachMaps.Heat(this, pin, ApproachMaps.Spots(Hole, pin, Golfer.MaxCarry), cancel: cancel);
    }

    public PuttingMap PuttingMap(int pin)
    {
        if (PuttingMaps.TryGetValue(pin, out var m)) return m;
        lock (_building) return PuttingMaps.TryGetValue(pin, out m) ? m : PuttingMaps[pin] = HoleSim.PuttingMap.Build(Green, Putting, pin, Hole.Pins[pin - 1].Frame);
    }

    /// <summary>The same hole with another golfer: putting maps carry over (they don't depend on the golfer), short-game maps don't.</summary>
    public ShotContext WithGolfer(GolferParams golfer)
    {
        var c = new ShotContext(_fitted) { Hole = Hole, Grid = Grid, Ground = Ground, Terrain = Terrain, Golfer = golfer, Rules = Rules, Baseline = Baseline, Lies = Lies, Putting = Putting, Green = Green, Wind = Wind };
        foreach (var (k, v) in PuttingMaps) c.PuttingMaps[k] = v;
        return c;
    }

    /// <summary>The same hole in another wind: putting maps carry over (putts ignore the wind), the shot maps don't.</summary>
    public ShotContext WithWind(ShotWind wind)
    {
        var c = new ShotContext(_fitted?.WithWind(wind)) { Hole = Hole, Grid = Grid, Ground = Ground, Terrain = Terrain, Golfer = Golfer, Rules = Rules, Baseline = Baseline, Lies = Lies, Putting = Putting, Green = Green, Wind = wind };
        foreach (var (k, v) in PuttingMaps) c.PuttingMaps[k] = v;
        return c;
    }

    public ShortGameMap ShortMap(int pin)
    {
        if (ShortMaps.TryGetValue(pin, out var m)) return m;
        var putting = PuttingMap(pin);   // first, so the short game's workers find it without the lock
        lock (_building) return ShortMaps.TryGetValue(pin, out m) ? m : ShortMaps[pin] = ShortGameMap.Build(this, pin);
    }
}

/// <summary>Level ground everywhere (the calibration hole, and holes with no terrain allowed).</summary>
public sealed class FlatTerrain : ITerrainModel
{
    public static FlatTerrain Instance { get; } = new();
    public string Id => "flat";
    public string Name => "Flat";
    public bool HasRelief => false;
    public double HeightFt(FramePoint p) => 0;
    public FramePoint Slope(FramePoint p) => new(0, 0);
}

/// <summary>The green model inside the green's raster (green plus 15 yds), the fairway model (or flat ground) outside it.</summary>
/// <remarks>The green's raster holds heights relative to the green point; they are put back on the fairway model's datum.
/// With no fairway model, heights are relative to the green point, so plays-like distances see only the green's own contours.</remarks>
public sealed class CompositeTerrain(GreenSurface green, ITerrainModel? fairway) : ITerrainModel
{
    readonly double _datum = -(fairway?.HeightFt(green.GreenPoint) ?? 0);
    public string Id => $"{green.TerrainId}+{fairway?.Id ?? "flat"}";
    public string Name => fairway is null ? $"{green.TerrainName} on the green, flat elsewhere" : $"{green.TerrainName} on the green, {fairway.Name} elsewhere";
    /// <summary>With no fairway model the green's heights stand alone, so nothing can be said of a shot's way there.</summary>
    public bool HasRelief => fairway is { HasRelief: true };
    public double HeightFt(FramePoint p) => green.InRaster(p) ? green.HeightFt(p) - _datum : fairway?.HeightFt(p) ?? 0;
    public FramePoint Slope(FramePoint p) => green.InRaster(p) ? green.Slope(p) : fairway?.Slope(p) ?? new FramePoint(0, 0);
}

public readonly record struct ShotOutcome(FramePoint Landing, FramePoint Finish, Ground Lie, double After, int Penalty)
{
    /// <summary>What stopped the shot in the air, if anything did (<see cref="Flight"/>).</summary>
    public FlightStop Stop { get; init; }
}

/// <summary>
/// One shot at the green, and what it leaves. The golfer aims at a point, works out the plays-like distance (height
/// to the target counts), plans a release and carries the ball short by that much, with a spread by distance and lie.
/// The landing speed is set so the ball would roll the planned release on a flat green; on the real ground it bounces
/// and rolls with the slopes, so a ball landing into a slope holds and one on a downslope runs on.
/// </summary>
public static class ShotEngine
{
    const double HopOnGreen = 0.6;   // metres: the short-shot first bounce (40% of the green's 1.5 m hop)

    public static ShotOutcome Shoot(ShotContext c, FramePoint from, FramePoint aim, int pin, Random r, bool fromTee = false, bool value = true, Ground? lieOverride = null) =>
        Shoot(c, from, aim, pin, ShotDraws.Normal(r), ShotDraws.Normal(r), fromTee, value, lieOverride);

    /// <summary>The shot with its two draws given (standard normals): how far off in distance, then how far off to the side.</summary>
    public static ShotOutcome Shoot(ShotContext c, FramePoint from, FramePoint aim, int pin, double distanceDraw, double sideDraw, bool fromTee = false, bool value = true, Ground? lieOverride = null)
    {
        var lie = fromTee ? Ground.Fairway : lieOverride ?? c.Grid.At(from);
        var dv = aim - from; double d = Math.Max(dv.Length, 0.5);
        var dir = dv * (1 / d); var right = new FramePoint(dir.Along, -dir.Lat);
        double plays = Math.Max(1, d + (c.Terrain.HeightFt(aim) - c.Terrain.HeightFt(from)) * c.Rules.YardsPerFootRise);
        double release = c.Rules.Release(plays);
        double reach = c.Golfer.MaxFrom(lie, fromTee);
        double carryGround = Math.Min(d - release, reach - release);   // can't carry further than the club allows
        // The spread is the swing's: a shot to a target out of reach is the longest the lie allows, not a longer one.
        // (Spread by the target's distance grew with each shot of a play-out stranded off the heat map until the ball
        // left the course and its value was NaN: Strategy's "Grade every condition" crash in 6.3.2.)
        var (sdShort, sdLong, sdS) = c.Golfer.SpreadFrom(Math.Min(plays, reach), lie, fromTee);
        double slopeCarry = 0, slopeSide = 0;
        if (!fromTee && lie != Ground.Green)
        {
            // A sloped lie: the ball under or over the feet, or on an up- or downslope. It spreads the shot more, and
            // the golfer allows for the carry change and the pull but misjudges them by a share of their size.
            var s = c.Terrain.Slope(from);
            var (mult, carryShare, pullShare) = c.Rules.SlopeLie(s.Lat * dir.Lat + s.Along * dir.Along, s.Lat * right.Lat + s.Along * right.Along);
            sdShort *= mult; sdLong *= mult; sdS *= mult;
            if (carryShare != 0 || pullShare != 0)
            {
                double miss = ShotDraws.HashNormal(distanceDraw, sideDraw, 2) * c.Rules.SlopeJudgeSd;
                slopeCarry = carryShare * carryGround * miss; slopeSide = pullShare * carryGround * miss;
            }
        }
        double windCarry = 0, windSide = 0;
        if (!c.Wind.IsCalm)
        {
            // The golfer allows for the wind: clubs up or down so the carry lands where planned (as far as the club
            // reaches) and aims off by the drift, then misjudges the wind by a share of its effect.
            var w = c.Wind.For(distanceDraw, sideDraw);
            // The still-air carry the golfer swings for: club + its push = the planned carry (two passes settle it).
            double club = carryGround;
            for (int k = 0; k < 3; k++) club = carryGround - c.Wind.Effect.Push(w, dir, Math.Max(club, 1)).Carry;
            club = Math.Min(club, reach - release);
            var (ac, asd) = c.Wind.Effect.Push(w, dir, Math.Max(club, 1));
            double miss = 1 + ShotWind.JudgeDraw(distanceDraw, sideDraw) * c.Wind.Effect.JudgeSd;
            windCarry = club + ac * miss - carryGround;   // where it lands against the plan
            windSide = asd * (miss - 1);                  // the drift less the allowance aimed off for it
        }
        var land = from + dir * (carryGround + windCarry + slopeCarry + SplitMiss.Of(distanceDraw, sdShort, sdLong)) + right * (windSide + slopeSide + sideDraw * sdS);
        var (stopAt, stop) = Flight.End(c.Hole.Trees, c.Ground.Flight, c.Terrain, from, land, fromTee, distanceDraw, sideDraw);
        land = stopAt;
        double mu = c.Ground.For(Ground.Green).Friction;
        double speed = Math.Sqrt(2 * mu * GreenPhysics.Gravity * Math.Max(0.05, release * HoleFrame.Yard - HopOnGreen));
        // A ball stopped by a tree drops and stays; one that meets high ground bounces on from there.
        var fin = stop == FlightStop.Tree ? land : GeometryRun.Roll(c.Grid, c.Ground, land, dir, speed, c.Terrain);
        var g = c.Grid.At(fin);
        if (!value) return new ShotOutcome(land, fin, g, 0, 0) { Stop = stop };
        var (after, penalty) = After(c, fin, g, pin);
        return new ShotOutcome(land, fin, g, after, penalty) { Stop = stop };
    }

    /// <summary>Expected strokes left from a finish: putts on the green, the short-game map round it, the baseline beyond.</summary>
    public static (double After, int Penalty) After(ShotContext c, FramePoint fin, Ground g, int pin)
    {
        if (g == Ground.Green && c.Green.OnGreen(fin)) return (c.PuttingMap(pin).At(fin, c.Putting), 0);
        if (g != Ground.Water && g != Ground.Scrub && c.ShortMaps.TryGetValue(pin, out var sm) && sm.At(fin) is { } e) return (e, 0);
        return (BaselineAfter(c, fin, g, pin), g == Ground.Water ? c.Lies.WaterPenalty : 0);
    }

    /// <summary>Beyond the short game: the baseline's value for the lie at that distance (the nearest row if outside the table).</summary>
    public static double BaselineAfter(ShotContext c, FramePoint fin, Ground g, int pin)
    {
        var (lie, penalty) = c.Lies.For(g);
        if (lie == Lie.Green) lie = Lie.Fairway;      // the green next door, or the fringe: play it as a short fairway shot
        double yds = fin.DistanceTo(c.Hole.Pins[pin - 1].Frame);
        return penalty + c.Baseline.ExpectedStrokes(lie, yds).Value;
    }
}

/// <summary>
/// The simulator's random draws. Runs that compare aims or spots give shot i of a run the same two draws everywhere
/// (a generator seeded from the run's seed and i), so those are worked out once per seed and read from here, not
/// from a new generator for every shot.
/// </summary>
public static class ShotDraws
{
    /// <summary>A standard normal draw (Box–Muller, two uniforms from the generator): every draw in the simulator is one of these.</summary>
    internal static double Normal(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

    static readonly System.Collections.Concurrent.ConcurrentDictionary<int, (double Distance, double Side)[]> BySeed = new();

    /// <summary>The draws of shots 0 to <paramref name="n"/> − 1 of a run with this seed.</summary>
    public static (double Distance, double Side)[] For(int seed, int n)
    {
        if (BySeed.TryGetValue(seed, out var known) && known.Length >= n) return known;
        var draws = new (double, double)[n];
        for (int i = 0; i < n; i++)
        {
            var r = new Random(unchecked(seed * 1_000_003 + i));
            draws[i] = (Normal(r), Normal(r));
        }
        return BySeed.AddOrUpdate(seed, draws, (_, old) => old.Length >= draws.Length ? old : draws);
    }

    /// <summary>
    /// A standard normal worked out from two numbers and a salt (SplitMix64 hashing, then Box–Muller), for draws that
    /// must follow a shot without taking a draw of its own: the same inputs always give the same value.
    /// </summary>
    public static double HashNormal(double a, double b, int salt)
    {
        var (u1, u2) = Hash(a, b, salt);
        return Math.Sqrt(-2 * Math.Log(1 - u1)) * Math.Cos(2 * Math.PI * u2);
    }

    /// <summary>The same as an even draw from 0 to 1.</summary>
    public static double HashUniform(double a, double b, int salt) => Hash(a, b, salt).U1;

    static (double U1, double U2) Hash(double a, double b, int salt)
    {
        ulong h = unchecked((ulong)BitConverter.DoubleToInt64Bits(a) * 0x9E3779B97F4A7C15UL ^ (ulong)BitConverter.DoubleToInt64Bits(b) ^ (ulong)salt * 0xD1B54A32D192ED03UL);
        double Next()
        {
            h = unchecked(h + 0x9E3779B97F4A7C15UL);
            ulong z = h;
            z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
            z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
            z ^= z >> 31;
            return (z >> 11) * (1.0 / (1UL << 53));
        }
        double first = Next();
        return (first, Next());
    }
}

/// <summary>
/// Expected strokes from every chip-and-pitch spot within <see cref="Reach"/> yds of the green to one pin: a short
/// shot with the best of a few aims, then the putting map (or the baseline for a chip that misses the green).
/// </summary>
public sealed class ShortGameMap
{
    public const int Reach = 35;
    readonly Dictionary<(int, int), double> _cells;
    public int Pin { get; }
    public IReadOnlyDictionary<(int, int), double> Cells => _cells;

    ShortGameMap(int pin, Dictionary<(int, int), double> cells) { Pin = pin; _cells = cells; }

    public double? At(FramePoint p)
    {
        var k = GreenSurface.Key(p);
        if (_cells.TryGetValue(k, out var v)) return v;
        for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) if (_cells.TryGetValue((k.Item1 + dx, k.Item2 + dy), out v)) return v;
        return null;
    }

    public static ShortGameMap Build(ShotContext c, int pin, int samples = 32, CancellationToken cancel = default)
    {
        var grid = c.Grid; var pinAt = c.Hole.Pins[pin - 1].Frame; var putting = c.PuttingMap(pin);
        // Off-green cells within reach of this green (chessboard distance on the grid), not scrub or water.
        int w = grid.Width, h = grid.Height;
        var greenCells = new List<int>();
        foreach (var cell in c.Green.Cells)
        {
            int x = (int)Math.Floor(cell.Lat - grid.LatMin), y = (int)Math.Floor(cell.Along - grid.AlongMin);
            if (x < 0 || y < 0 || x >= w || y >= h) continue;
            greenCells.Add(y * w + x);
        }
        var dist = grid.StepsFrom(greenCells, Reach);
        var spots = new List<FramePoint>();
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int k = y * w + x; if (dist[k] == 0 || dist[k] > Reach) continue;
            var g = grid[x, y]; if (g is Ground.Scrub or Ground.Water or Ground.Green) continue;
            spots.Add(grid.CellCentre(x, y));
        }
        var values = new double[spots.Count];
        Parallel.For(0, spots.Count, new ParallelOptions { CancellationToken = cancel }, i =>
        {
            var from = spots[i]; var dv = pinAt - from; double len = Math.Max(dv.Length, 0.5);
            var dir = dv * (1 / len); var right = new FramePoint(dir.Along, -dir.Lat);
            double best = double.MaxValue; FramePoint bestAim = pinAt;
            foreach (var off in new[] { new FramePoint(0, 0), new FramePoint(0, -2), new FramePoint(0, 2), new FramePoint(-2, 0), new FramePoint(2, 0) })
            {
                var aim = pinAt + right * off.Lat + dir * off.Along;
                double e = Mean(c, from, aim, pin, 12, i * 7 + 1);
                if (e < best) { best = e; bestAim = aim; }
            }
            values[i] = Mean(c, from, bestAim, pin, samples, i * 7 + 3);
        });
        var cells = new Dictionary<(int, int), double>();
        for (int i = 0; i < spots.Count; i++) cells[GreenSurface.Key(spots[i])] = values[i];
        return new ShortGameMap(pin, cells);

        static double Mean(ShotContext c, FramePoint from, FramePoint aim, int pin, int n, int seed)
        {
            var r = new Random(seed); double sum = 0; var putting = c.PuttingMap(pin);
            for (int k = 0; k < n; k++)
            {
                var o = ShotEngine.Shoot(c, from, aim, pin, r, value: false);
                double after = o.Lie == Ground.Green && c.Green.OnGreen(o.Finish) ? putting.At(o.Finish, c.Putting)
                    : ShotEngine.BaselineAfter(c, o.Finish, o.Lie, pin);
                sum += 1 + after;
            }
            return sum / n;
        }
    }
}

/// <summary>The result of shots from one spot to one aim.</summary>
public sealed record ApproachResult(
    FramePoint From, Ground Lie, FramePoint Aim, int Pin, double Yards, double PlaysLike, int Samples,
    double Expected, double SgCi95, double? StrokesGained, Coverage StartCoverage,
    double GreenHit, double ProximityFt, double[] ShareByGround, double Short, double Long, double Left, double Right,
    IReadOnlyList<ShotOutcome> Shots)
{
    public double Share(Ground g) => ShareByGround[(int)g];
}

public sealed record AimOption(FramePoint Offset, FramePoint Aim, double Expected, double GreenHit);

/// <summary>Approach shots (and par 3 tee shots) from a spot: one aim, or a sweep of aims round the pin to find the best.</summary>
public static class ApproachSim
{
    /// <summary>Shots from <paramref name="from"/> at <paramref name="aim"/>; the same draws for any aim with the same seed.</summary>
    public static ApproachResult Run(ShotContext c, FramePoint from, FramePoint aim, int pin, int n = 600, int seed = 7, bool fromTee = false, Ground? lieOverride = null)
    {
        c.ShortMap(pin);   // build the short game first so misses are valued by it
        var pinAt = c.Hole.Pins[pin - 1].Frame;
        var lie = fromTee ? Ground.Fairway : lieOverride ?? c.Grid.At(from);
        var shots = new ShotOutcome[n];
        var draws = ShotDraws.For(seed, n);
        for (int i = 0; i < n; i++) shots[i] = ShotEngine.Shoot(c, from, aim, pin, draws[i].Distance, draws[i].Side, fromTee, lieOverride: lieOverride);
        var values = shots.Select(s => 1 + s.After + s.Penalty).ToArray();
        double mean = values.Average(), sd = Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / Math.Max(1, n - 1));
        var counts = new double[Grounds.All.Count];
        foreach (var s in shots) counts[(int)s.Lie] += 1.0 / n;
        var on = shots.Where(s => s.Lie == Ground.Green && c.Green.OnGreen(s.Finish)).ToList();
        var dirToPin = (pinAt - from) * (1 / Math.Max((pinAt - from).Length, 0.5)); var right = new FramePoint(dirToPin.Along, -dirToPin.Lat);
        double shortS = 0, longS = 0, leftS = 0, rightS = 0;
        foreach (var s in shots.Where(s => !(s.Lie == Ground.Green && c.Green.OnGreen(s.Finish))))
        {
            var rel = s.Finish - pinAt; double along = rel.Lat * dirToPin.Lat + rel.Along * dirToPin.Along, side = rel.Lat * right.Lat + rel.Along * right.Along;
            if (Math.Abs(along) >= Math.Abs(side)) { if (along < 0) shortS++; else longS++; } else { if (side < 0) leftS++; else rightS++; }
        }
        double yards = from.DistanceTo(pinAt);
        double plays = yards + (c.Terrain.HeightFt(pinAt) - c.Terrain.HeightFt(from)) * c.Rules.YardsPerFootRise;
        // Strokes gained for the shot: E(start) − (1 + what it leaves), with E(start) from the baseline for the start lie.
        var (startLie, _) = fromTee ? (Lie.Tee, 0) : c.Lies.For(lie);
        var start = c.Baseline.ExpectedStrokes(startLie == Lie.Green ? Lie.Fairway : startLie, yards);
        double? sg = start.Covered ? start.Value - mean : null;
        return new ApproachResult(from, lie, aim, pin, yards, plays, n, mean, 1.96 * sd / Math.Sqrt(n), sg, start.Coverage,
            on.Count / (double)n, on.Count == 0 ? double.NaN : on.Average(s => s.Finish.DistanceTo(pinAt) * 3), counts,
            shortS / n, longS / n, leftS / n, rightS / n, shots);
    }

    /// <summary>
    /// Aims on a <paramref name="size"/> × <paramref name="size"/> grid round the pin, <paramref name="spacing"/> yds apart
    /// in the shot's own frame (right of and beyond the pin), each with the same draws; best first.
    /// </summary>
    public static IReadOnlyList<AimOption> Sweep(ShotContext c, FramePoint from, int pin, int n = 200, int seed = 11, int size = 5, double spacing = 3, bool fromTee = false, Ground? lieOverride = null, bool parallel = true)
    {
        c.ShortMap(pin);
        var pinAt = c.Hole.Pins[pin - 1].Frame;
        var dir = (pinAt - from) * (1 / Math.Max((pinAt - from).Length, 0.5)); var right = new FramePoint(dir.Along, -dir.Lat);
        int half = size / 2;
        var offsets = new List<FramePoint>();
        for (int i = -half; i <= half; i++) for (int j = -half; j <= half; j++) offsets.Add(new FramePoint(i * spacing, j * spacing));
        var options = new AimOption[offsets.Count];
        var draws = ShotDraws.For(seed, n);
        Parallel.For(0, offsets.Count, new ParallelOptions { MaxDegreeOfParallelism = parallel ? -1 : 1 }, k =>
        {
            var o = offsets[k]; var aim = pinAt + right * o.Lat + dir * o.Along;
            double sum = 0; int on = 0;
            for (int i = 0; i < n; i++)
            {
                var s = ShotEngine.Shoot(c, from, aim, pin, draws[i].Distance, draws[i].Side, fromTee, lieOverride: lieOverride);
                sum += 1 + s.After + s.Penalty; if (s.Lie == Ground.Green && c.Green.OnGreen(s.Finish)) on++;
            }
            options[k] = new AimOption(o, aim, sum / n, on / (double)n);
        });
        return options.OrderBy(o => o.Expected).ThenBy(o => o.Offset.Length).ToList();
    }
}

/// <summary>Puts together everything an approach run needs on a real hole, with the golfer fitted (or read from the cache).</summary>
public static class ApproachSetup
{
    public static (ShotContext Context, GolferFit Fit) Build(HoleModel hole, GreenSurface green, ITerrainModel? fairway, AssumptionSheet sheet, IBaseline baseline,
        double stimp, string? cacheFolder = null, IProgress<string>? progress = null, CancellationToken cancel = default, ShotWind? wind = null)
    {
        var putting = PuttingModel.Create(stimp, baseline, sheet.Putting());
        var ground = sheet.GroundRules(putting.Friction);
        var rules = sheet.ShotRules(); var lies = sheet.Lies();
        // The golfer is fitted on the plain ground rules; the hole is played with its course's firmness and speed.
        var fit = GolferCalibration.Fit(baseline, putting, ground, rules, lies, sheet.GolferStart(), cacheFolder, 300, progress, cancel);
        var c = new ShotContext
        {
            Hole = hole, Grid = hole.Grid, Ground = sheet.GroundRules(putting.Friction, hole), Terrain = new CompositeTerrain(green, fairway), Golfer = fit.Golfer, Rules = rules,
            Baseline = baseline, Lies = lies, Putting = putting, Green = green, Wind = wind ?? ShotWind.Calm,
        };
        return (c, fit);
    }

    /// <summary>
    /// A spot's yards to the pin and how far right (+) or left (−) of the line of play it lies: the words a picked spot
    /// is described in (the inverse of <see cref="SpotOnRoute"/> as far as a spot off the line allows).
    /// </summary>
    public static (double Yards, double Side) YardsAndSide(HoleModel hole, int pin, FramePoint spot)
    {
        var pinAt = hole.Pins[Math.Clamp(pin - 1, 0, hole.Pins.Count - 1)].Frame;
        var near = Polyline.Nearest(hole.Route, spot);
        return (spot.DistanceTo(pinAt), near.Distance * near.Side);
    }

    /// <summary>The spot on the line of play <paramref name="yards"/> from the pin, moved <paramref name="side"/> yds right (+) or left (−) of the line.</summary>
    public static FramePoint SpotOnRoute(HoleModel hole, int pin, double yards, double side = 0)
    {
        var pinAt = hole.Pins[Math.Clamp(pin - 1, 0, hole.Pins.Count - 1)].Frame;
        var route = hole.Route;
        // Walk back from the green: the first point at least that far from the pin.
        for (int i = route.Count - 1; i > 0; i--)
        {
            var a = route[i - 1]; var b = route[i]; double len = a.DistanceTo(b);
            for (double s = len; s >= 0; s -= 0.25)
            {
                var p = a + (b - a) * (s / Math.Max(len, 1e-9));
                if (p.DistanceTo(pinAt) < yards) continue;
                var dir = (b - a) * (1 / Math.Max(len, 1e-9));
                return p + new FramePoint(dir.Along, -dir.Lat) * side;
            }
        }
        return route[0];
    }
}
