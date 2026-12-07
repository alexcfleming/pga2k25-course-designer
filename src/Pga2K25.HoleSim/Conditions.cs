namespace Pga2K25.HoleSim;

/// <summary>
/// How hard each ground bounces and how fast it rolls, from the course's firmness and speed sliders.
/// A slider runs 0 to 1, and the file stores −1 for "the game's default". Firmer ground hops further and keeps more of
/// the landing speed (and kicks the ball off line more); faster ground rolls with less friction.
/// The ground rows hold the middle of each slider: a slider at 0.5 (or left at the game's default) plays exactly as
/// the rows say, and the ends move it by the shares in the firmness and speed rows (PLACEHOLDER until measured).
/// </summary>
public sealed record ConditionEffect
{
    /// <summary>Share the hop grows by at the firmest setting (and shrinks by at the softest).</summary>
    public double HopShare { get; init; } = 0.4;

    /// <summary>Share the speed kept after the bounce grows by at the firmest setting (never above all of it).</summary>
    public double KeptShare { get; init; } = 0.15;

    /// <summary>Share the rolling friction falls by at the fastest setting (and rises by at the slowest).</summary>
    public double SpeedShare { get; init; } = 0.3;

    /// <summary>The first bounce's sideways kick on middle-firm ground (SD, degrees); firmer ground kicks more.</summary>
    public double KickDegrees { get; init; } = 3;

    /// <summary>A slider as −1 (softest or slowest) to +1 (firmest or fastest); the game's default reads as the middle.</summary>
    public static double Offset(double slider) => slider < 0 ? 0 : Math.Clamp((slider - 0.5) * 2, -1, 1);

    /// <summary>One ground's rules with its firmness and speed sliders applied (slider −1 = the game's default).</summary>
    public GroundParams Apply(GroundParams p, double firmness, double speed)
    {
        double f = Offset(firmness), s = Offset(speed);
        return new GroundParams(
            Friction: Math.Max(0.005, p.Friction * (1 - SpeedShare * s)),
            HopMetres: Math.Max(0, p.HopMetres * (1 + HopShare * f)),
            Kept: Math.Clamp(p.Kept * (1 + KeptShare * f), 0, 1),
            KickDegrees: Math.Max(0, KickDegrees * (1 + HopShare * f)));
    }
}

/// <summary>The course's firmness and speed slider for each of the simulator's grounds.</summary>
public static class CourseConditions
{
    /// <summary>
    /// The sliders that set a ground: (firmness key, speed key). The green's speed comes from the Stimp reading, so it
    /// has no speed key here; native ground follows the terrain firmness. Bunker, scrub and water stop the ball.
    /// </summary>
    public static (string? Firmness, string? Speed) Keys(Ground g) => g switch
    {
        Ground.Fairway => ("fairwayFirmness", "fairwaySpeed"),
        Ground.Rough => ("roughFirmness", "roughSpeed"),
        Ground.HeavyRough => ("heavyRoughFirmness", "heavyRoughSpeed"),
        Ground.Native => ("terrainFirmness", null),
        Ground.Green => ("greenFirmness", null),
        _ => (null, null),
    };

    /// <summary>A slider's value on this hole's course, or −1 (the game's default) when the file doesn't set it.</summary>
    public static double Slider(IReadOnlyList<CourseSetting> settings, string? key) =>
        key is null ? -1 : settings.FirstOrDefault(s => s.Key == key)?.Value ?? -1;

    /// <summary>The setting keys the ground model reads (the course-settings rows say so).</summary>
    public static bool IsUsed(string key) => Grounds.All.Any(g => Keys(g) is var (f, s) && (f == key || s == key));
}
