using Pga2K25.CourseFormat;

namespace Pga2K25.HoleSim;

/// <summary>How a run treats the wind.</summary>
public enum WindMode { Calm, Fixed, Year }

/// <summary>
/// How much the wind moves a shot, as shares of its carry per mph (PLACEHOLDER until measured in playtest). A head
/// wind costs more carry than a tail wind gives; a cross wind drifts the ball sideways. A golfer playing an approach
/// allows for the wind and misjudges it by <see cref="JudgeSd"/> of its effect.
/// </summary>
public sealed record WindEffect
{
    public double HeadPerMph { get; init; } = 0.010;
    public double TailPerMph { get; init; } = 0.005;
    public double CrossPerMph { get; init; } = 0.005;
    public double JudgeSd { get; init; } = 0.25;

    /// <summary>Yards of extra carry (+) or lost carry (−), and yards of drift right (+) or left (−), for a shot of
    /// <paramref name="carry"/> yds heading along <paramref name="dir"/> with the wind <paramref name="w"/> (mph, frame).</summary>
    public (double Carry, double Side) Push(FramePoint w, FramePoint dir, double carry)
    {
        double tail = w.Lat * dir.Lat + w.Along * dir.Along;
        double cross = w.Lat * dir.Along - w.Along * dir.Lat;   // right of dir is (dir.Along, −dir.Lat)
        double c = carry * (tail >= 0 ? TailPerMph * tail : HeadPerMph * tail);
        return (c, carry * CrossPerMph * cross);
    }
}

/// <summary>
/// The wind a run plays in: calm, one wind (from a bearing at a speed), or the course's wind rose, where every shot
/// draws its own wind in proportion to the hours each direction and speed blows ("across the year").
/// Bearings are degrees clockwise from north, the direction the wind blows FROM, as on the wind rose.
/// </summary>
public sealed record WindSetting
{
    public static WindSetting Calm { get; } = new();

    public WindMode Mode { get; init; } = WindMode.Calm;
    public double FromDegrees { get; init; }
    public double Mph { get; init; }
    public WindRose? Rose { get; init; }

    /// <summary>
    /// True when the wind was set the game's way: PGA 2K25 names the direction the wind blows TOWARD (N blows north).
    /// Only the label changes; <see cref="FromDegrees"/> always holds the FROM bearing.
    /// </summary>
    public bool GameStyle { get; init; }

    /// <summary>The game's strength name for this wind (L, M, H, VH), shown in the label; empty when set in mph.</summary>
    public string Strength { get; init; } = "";

    public static WindSetting Fixed(double fromDegrees, double mph) => mph <= 0 ? Calm : new() { Mode = WindMode.Fixed, FromDegrees = (fromDegrees % 360 + 360) % 360, Mph = mph };

    /// <summary>A wind set the game's way: blowing TOWARD <paramref name="towardDegrees"/> (the game's N = 0).</summary>
    public static WindSetting Toward(double towardDegrees, double mph, string strength = "") =>
        mph <= 0 ? Calm : Fixed(towardDegrees + 180, mph) with { GameStyle = true, Strength = strength };

    /// <summary>Degrees the wind blows toward (the game's direction).</summary>
    public double TowardDegrees => (FromDegrees + 180) % 360;
    public static WindSetting Year(WindRose rose) => new() { Mode = WindMode.Year, Rose = rose };

    /// <summary>The rose's busiest direction at its typical speed there (the share-weighted middle of its speed bands).</summary>
    public static WindSetting Prevailing(WindRose rose)
    {
        int s = Enumerable.Range(0, 16).MaxBy(rose.SectorTotal);
        var bands = rose.Sectors[s]; double total = bands.Sum();
        double mph = total <= 0 ? 0 : Enumerable.Range(0, bands.Count).Sum(b => bands[b] * BandMid[b]) / total;
        return Fixed(s * 22.5, Math.Round(mph));
    }

    /// <summary>The middle of each of the rose's speed bands, mph (25 and up taken as 25–32).</summary>
    static readonly double[] BandMid = [5.5, 10.5, 16, 22, 28.5];
    static readonly double[] BandLow = [3, 8, 13, 19, 25];
    static readonly double[] BandHigh = [8, 13, 19, 25, 32];

    public bool IsCalm => Mode == WindMode.Calm || (Mode == WindMode.Fixed && Mph <= 0);

    /// <summary>Short text for titles and notes: "from NW 14 mph" (a rose wind), "toward SE 14 mph" or "toward SE, H (18 mph)" (set the game's way), "across the year".</summary>
    public string Label => Mode switch
    {
        WindMode.Fixed when Mph > 0 && GameStyle => $"toward {WindRose.SectorNames[WindRose.SectorOf(TowardDegrees)]}" + (Strength.Length > 0 ? $", {Strength} ({Mph:0} mph)" : $" {Mph:0} mph"),
        WindMode.Fixed when Mph > 0 => $"from {WindRose.SectorNames[WindRose.SectorOf(FromDegrees)]} {Mph:0} mph",
        WindMode.Year => "across the year",
        _ => "calm",
    };

    /// <summary>
    /// One wind for a shot: <paramref name="u1"/>, <paramref name="u2"/> and <paramref name="u3"/> are uniforms in [0, 1)
    /// (taken from the shot's own draws, so paired shots get the same wind). Returns (from degrees, mph).
    /// </summary>
    public (double From, double Mph) Draw(double u1, double u2, double u3)
    {
        if (Mode == WindMode.Fixed) return (FromDegrees, Mph);
        if (Mode != WindMode.Year || Rose is null) return (0, 0);
        double acc = Rose.Calm;
        if (u1 < acc) return (0, 0);
        for (int s = 0; s < Rose.Sectors.Count; s++)
            for (int b = 0; b < Rose.Sectors[s].Count; b++)
            {
                acc += Rose.Sectors[s][b];
                if (u1 < acc) return (s * 22.5 + (u2 - 0.5) * 22.5, BandLow[b] + u3 * (BandHigh[b] - BandLow[b]));
            }
        return (0, 0);   // shares that add up to a little under 1: the rest is calm
    }
}

/// <summary>A wind setting on one hole: turns each shot's wind into the hole's frame (mph, right and toward the green).</summary>
public sealed class ShotWind
{
    public static ShotWind Calm { get; } = new(WindSetting.Calm, new Vec2(0, 1), new WindEffect());

    public WindSetting Setting { get; }
    public WindEffect Effect { get; }
    readonly Vec2 _forward, _right;
    readonly FramePoint _fixed;

    /// <param name="forward">The hole frame's forward direction in world coordinates (<see cref="HoleFrame.Forward"/>).</param>
    public ShotWind(WindSetting setting, Vec2 forward, WindEffect effect)
    {
        Setting = setting; Effect = effect;
        _forward = forward; _right = new Vec2(forward.Z, -forward.X);
        if (setting.Mode == WindMode.Fixed) _fixed = ToFrame(setting.FromDegrees, setting.Mph);
    }

    public ShotWind(WindSetting setting, HoleFrame frame, WindEffect effect) : this(setting, frame.Forward, effect) { }

    public bool IsCalm => Setting.IsCalm;

    /// <summary>
    /// The wind blowing FROM <paramref name="fromDegrees"/>, as a frame vector pointing where it blows (mph). World north
    /// is −Z and east is −X, so a wind from bearing B blows toward world (sin B, cos B).
    /// </summary>
    public FramePoint ToFrame(double fromDegrees, double mph)
    {
        double b = fromDegrees * Math.PI / 180;
        double x = Math.Sin(b) * mph, z = Math.Cos(b) * mph;
        return new FramePoint(x * _right.X + z * _right.Z, x * _forward.X + z * _forward.Z);
    }

    /// <summary>The wind for a shot whose two standard-normal draws are given: the same draws always get the same wind.</summary>
    public FramePoint For(double draw1, double draw2)
    {
        if (Setting.Mode == WindMode.Fixed) return _fixed;
        if (Setting.Mode != WindMode.Year) return default;
        var (u1, u2, u3, _) = Uniforms(draw1, draw2);
        var (from, mph) = Setting.Draw(u1, u2, u3);
        return mph <= 0 ? default : ToFrame(from, mph);
    }

    /// <summary>A standard normal for how much the golfer misjudges the wind, from the shot's own draws.</summary>
    public static double JudgeDraw(double draw1, double draw2)
    {
        var (_, _, _, u4) = Uniforms(draw1, draw2);
        var (_, _, _, u5) = Uniforms(draw2, draw1);
        return Math.Sqrt(-2 * Math.Log(1 - u4)) * Math.Cos(2 * Math.PI * u5);
    }

    /// <summary>Four uniforms hashed from two doubles (SplitMix64), so the wind needs no draws of its own and calm runs are unchanged.</summary>
    static (double, double, double, double) Uniforms(double a, double b)
    {
        ulong h = unchecked((ulong)BitConverter.DoubleToInt64Bits(a) * 0x9E3779B97F4A7C15UL ^ (ulong)BitConverter.DoubleToInt64Bits(b));
        double Next()
        {
            h = unchecked(h + 0x9E3779B97F4A7C15UL);
            ulong z = h;
            z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
            z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
            z ^= z >> 31;
            return (z >> 11) * (1.0 / (1UL << 53));
        }
        return (Next(), Next(), Next(), Next());
    }
}
