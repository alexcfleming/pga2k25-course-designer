using Pga2K25.CourseFormat;
using Pga2K25.Maps;

namespace Pga2K25.Routing;

/// <summary>
/// What the exposure checks read besides the course: the Place card's latitude and wind rose (both may be missing) and
/// the course file's own lighting.
/// </summary>
public sealed record ExposureInputs(double? Latitude, WindRose? Rose, Atmosphere? Atmosphere)
{
    public static readonly ExposureInputs None = new(null, null, null);

    /// <summary>The inputs from the course's Place card (Place.json in its products folder) and the course file.</summary>
    public static ExposureInputs For(CourseModel course, string? outputDir)
    {
        var place = outputDir is null ? new CoursePlace() : CoursePlaces.Load(outputDir);
        return new ExposureInputs(place.Latitude, place.Rose(OceanFinder.SeaBearing(place, course)), course.Atmosphere);
    }
}

/// <summary>A slot whose tee shot heads into a low sun: the rising sun, the setting sun, or the course file's own sun.</summary>
public sealed record SunHit(int Slot, int HoleId, int Bearing);

/// <summary>Three or more slots in a row (within one nine) that play the same way to the wind.</summary>
public sealed record WindRun(int FromSlot, int ToSlot, string Character);

/// <summary>Two playing holes whose lines of play cross, by slot.</summary>
public sealed record PlayCrossing(int SlotA, int SlotB, Vec2 At);

/// <summary>The walk after <paramref name="AfterSlot"/> (its green to the next back tee) crosses <paramref name="Slot"/>'s line of play.</summary>
public sealed record WalkCrossing(int AfterSlot, int Slot, Vec2 At);

/// <summary>Two playing holes whose lines of play come within <see cref="RoutingExposure.TightYards"/> of each other.</summary>
public sealed record CorridorBuffer(int SlotA, int SlotB, int Yards, Vec2 A, Vec2 B)
{
    public bool Overlap => Yards < RoutingExposure.CorridorYards;
}

/// <summary>Every exposure check of one routing.</summary>
/// <param name="LatitudeAssumed">No latitude on the Place card, so <see cref="RoutingExposure.DefaultLatitude"/> was used.</param>
/// <param name="GameSun">The course file's sun (bearing, height), or null when the file has no lighting.</param>
/// <param name="Wind">Each slot's wind exposure, in slot order, or null without a wind rose.</param>
/// <param name="WindFrom">The rose's breeziest sector (the bearing the wind most often blows from), or null.</param>
public sealed record ExposureReport(
    double Latitude, bool LatitudeAssumed, bool TwoTeeStart,
    IReadOnlyList<SunHit> MorningSun, IReadOnlyList<SunHit> EveningSun,
    (double Bearing, double Height)? GameSun, IReadOnlyList<SunHit> GameSunHits,
    IReadOnlyList<HoleWind>? Wind, int? WindFrom, IReadOnlyList<WindRun> WindRuns,
    IReadOnlyList<PlayCrossing> Crossings, IReadOnlyList<WalkCrossing> WalkCrossings, IReadOnlyList<CorridorBuffer> Buffers)
{
    public bool GameSunLow => GameSun is { Height: > 0 and < RoutingExposure.LowSunDegrees };
    public IReadOnlyList<CorridorBuffer> Overlaps => Buffers.Where(b => b.Overlap).ToList();
    public IReadOnlyList<CorridorBuffer> Tight => Buffers.Where(b => !b.Overlap).ToList();

    int Count(string character, bool front) => Wind?.Where(w => (w.Hole <= 9) == front && w.Character == character).Count() ?? 0;
    public (int Out, int In) Into => (Count("Into the wind", true), Count("Into the wind", false));
    public (int Out, int In) Down => (Count("Downwind", true), Count("Downwind", false));
}

/// <summary>
/// The Routing Lab's exposure checks (5.0): tee shots into a low sun at the start and end of a round, how the holes
/// meet the prevailing wind, lines of play and walks that cross, and corridors that crowd each other. Every figure
/// comes from the course file and the Place card; nothing is written.
/// </summary>
public static class RoutingExposure
{
    /// <summary>Used when the Place card has no latitude (and said so).</summary>
    public const double DefaultLatitude = 40;
    /// <summary>A tee shot within this many degrees of where the sun rises or sets, at some time of year, plays into it.</summary>
    public const double SunPadDegrees = 15;
    /// <summary>The course file's sun counts as low below this height.</summary>
    public const double LowSunDegrees = 25;
    /// <summary>As the Routing test: corridors 70 yds wide, tight under 30 yds apart, and back-to-back holes' last and first 60 yds left out.</summary>
    public const int CorridorYards = 70, TightYards = 100, BackToBackYards = 60;
    const double Tilt = 23.44, StepYards = 10;

    /// <summary>
    /// Where the sun rises over a year at <paramref name="latitude"/>: the compass arc between the solstice sunrises
    /// (58°–122° at 40° N). Sunset is its mirror in the west. Latitudes past the polar circles are held at 66°.
    /// </summary>
    public static (double From, double To) SunriseArc(double latitude)
    {
        double phi = Math.Clamp(Math.Abs(latitude), 0, 66) * Math.PI / 180, s = Math.Sin(Tilt * Math.PI / 180) / Math.Cos(phi);
        double a = Math.Acos(Math.Clamp(s, -1, 1)) * 180 / Math.PI, b = Math.Acos(Math.Clamp(-s, -1, 1)) * 180 / Math.PI;
        return (a, b);
    }

    /// <summary>The slots played early in a round (1–3, and 10–12 too from a two-tee start).</summary>
    public static IEnumerable<int> MorningSlots(int plays, bool twoTee) =>
        Enumerable.Range(1, Math.Min(3, plays)).Concat(twoTee && plays > 9 ? Enumerable.Range(10, Math.Min(3, plays - 9)) : []);

    /// <summary>The slots played late (the last three, and 7–9 too from a two-tee start).</summary>
    public static IEnumerable<int> EveningSlots(int plays, bool twoTee) =>
        Enumerable.Range(Math.Max(1, plays - 2), Math.Min(3, plays)).Concat(twoTee && plays > 9 ? Enumerable.Range(7, 3) : []).Distinct().OrderBy(s => s);

    /// <summary>The tee shot's bearing: back tee to the first point of the line of play at least 30 m out (else the green).</summary>
    public static int TeeShotBearing(PoolHole h)
    {
        var aim = h.Route.Skip(1).FirstOrDefault(p => Vec2.Distance(p, h.BackTee) >= 30, h.Green);
        return WindExposure.Bearing(h.BackTee, aim);
    }

    static double Gap(double a, double b) => Math.Abs(((a - b) % 360 + 540) % 360 - 180);

    static bool InArc(double bearing, double from, double to) =>
        Gap(bearing, (from + to) / 2) <= (to - from) / 2 + SunPadDegrees;

    /// <summary>Whether a tee shot on <paramref name="bearing"/> heads into the rising (<paramref name="morning"/>) or setting sun at <paramref name="latitude"/>.</summary>
    public static bool IntoLowSun(int bearing, double latitude, bool morning)
    {
        var (a, b) = SunriseArc(latitude);
        return morning ? InArc(bearing, a, b) : InArc(bearing, 360 - b, 360 - a);
    }

    public static ExposureReport For(HolePool pool, CourseRouting routing, ExposureInputs inputs)
    {
        var holes = routing.Order.Where(pool.Contains).Select(id => pool[id]).ToList();
        int n = holes.Count;
        double lat = inputs.Latitude ?? DefaultLatitude;
        bool twoTee = routing.TwoTeeStart;
        var bearings = holes.Select(TeeShotBearing).ToList();

        List<SunHit> Hits(IEnumerable<int> slots, Func<int, bool> into) =>
            slots.Where(s => s <= n && into(bearings[s - 1])).Select(s => new SunHit(s, holes[s - 1].Id, bearings[s - 1])).ToList();
        var morning = Hits(MorningSlots(n, twoTee), b => IntoLowSun(b, lat, true));
        var evening = Hits(EveningSlots(n, twoTee), b => IntoLowSun(b, lat, false));

        (double Bearing, double Height)? gameSun = inputs.Atmosphere?.Sun();
        var gameHits = gameSun is { Height: > 0 and < LowSunDegrees } gs
            ? Hits(Enumerable.Range(1, n), b => Gap(b, gs.Bearing) <= SunPadDegrees) : [];

        IReadOnlyList<HoleWind>? wind = inputs.Rose is null ? null
            : holes.Select((h, i) => WindExposure.For(i + 1, h.Par, WindExposure.Bearing(h.BackTee, h.Green), inputs.Rose)).ToList();
        var runs = new List<WindRun>();
        if (wind is not null)
            foreach (var nine in new[] { wind.Take(9).ToList(), wind.Skip(9).ToList() })
                for (int i = 0; i < nine.Count;)
                {
                    int j = i;
                    while (j + 1 < nine.Count && nine[j + 1].Character == nine[i].Character) j++;
                    if (j - i >= 2 && nine[i].Character != "Mixed") runs.Add(new WindRun(nine[i].Hole, nine[j].Hole, nine[i].Character));
                    i = j + 1;
                }

        var crossings = new List<PlayCrossing>();
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
                if (Crossing(holes[i].Route, holes[j].Route) is { } at) crossings.Add(new PlayCrossing(i + 1, j + 1, at));

        var walks = new List<WalkCrossing>();
        for (int i = 0; i + 1 < n; i++)
        {
            Vec2[] walk = [holes[i].Green, holes[i + 1].BackTee];
            for (int k = 0; k < n; k++)
                if (k != i && k != i + 1 && Crossing(walk, holes[k].Route) is { } at) walks.Add(new WalkCrossing(i + 1, k + 1, at));
        }

        var crossed = crossings.Select(c => (c.SlotA, c.SlotB)).ToHashSet();
        var samples = holes.Select(Samples).ToList();
        var buffers = new List<CorridorBuffer>();
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
            {
                if (crossed.Contains((i + 1, j + 1))) continue;
                bool backToBack = j == i + 1;
                double end = samples[i][^1].Yards - BackToBackYards, best = double.MaxValue;
                Vec2 a = default, b = default;
                foreach (var p in samples[i])
                {
                    if (backToBack && p.Yards > end) continue;
                    foreach (var q in samples[j])
                    {
                        if (backToBack && q.Yards < BackToBackYards) continue;
                        double d = Vec2.Distance(p.At, q.At);
                        if (d < best) (best, a, b) = (d, p.At, q.At);
                    }
                }
                int yd = (int)Math.Round(best / HolePool.Yard);
                if (best < double.MaxValue && yd < TightYards) buffers.Add(new CorridorBuffer(i + 1, j + 1, yd, a, b));
            }

        int? windFrom = inputs.Rose is { Sectors.Count: 16 } rose
            ? (int)(Enumerable.Range(0, 16).MaxBy(i => rose.Sectors[i].Skip(1).Sum()) * 22.5) : null;
        return new ExposureReport(lat, inputs.Latitude is null, twoTee, morning, evening, gameSun, gameHits, wind, windFrom, runs,
            crossings, walks, buffers.OrderBy(b => b.Yards).ToList());
    }

    /// <summary>Points every 10 yds along a hole's line of play, with how far along each is.</summary>
    static List<(double Yards, Vec2 At)> Samples(PoolHole h)
    {
        var s = new List<(double, Vec2)>();
        double along = 0;
        for (int i = 0; i + 1 < h.Route.Count; i++)
        {
            double len = Vec2.Distance(h.Route[i], h.Route[i + 1]) / HolePool.Yard;
            for (double y = 0; y < len; y += StepYards)
                s.Add((along + y, h.Route[i] + (h.Route[i + 1] - h.Route[i]) * (y / len)));
            along += len;
        }
        s.Add((along, h.Route[^1]));
        return s;
    }

    /// <summary>Where two polylines first cross (segments touching only at an end don't count), or null.</summary>
    public static Vec2? Crossing(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b)
    {
        for (int i = 0; i + 1 < a.Count; i++)
            for (int j = 0; j + 1 < b.Count; j++)
            {
                var (p, r) = (a[i], a[i + 1] - a[i]);
                var (q, s) = (b[j], b[j + 1] - b[j]);
                double den = r.X * s.Z - r.Z * s.X;
                if (Math.Abs(den) < 1e-9) continue;
                double t = ((q.X - p.X) * s.Z - (q.Z - p.Z) * s.X) / den, u = ((q.X - p.X) * r.Z - (q.Z - p.Z) * r.X) / den;
                if (t > 1e-6 && t < 1 - 1e-6 && u > 1e-6 && u < 1 - 1e-6) return p + r * t;
            }
        return null;
    }

    /// <summary>The exposure rows as label and value, the same rows Studio, the routing card and the CLI report show.</summary>
    public static IEnumerable<(string Label, string Value)> Rows(ExposureReport e)
    {
        static string Slots(IEnumerable<SunHit> h) => h.Any() ? (h.Count() == 1 ? "slot " : "slots ") + string.Join(", ", h.Select(x => x.Slot)) : "none";
        string early = e.TwoTeeStart ? "1–3, 10–12" : "1–3", late = e.TwoTeeStart ? "7–9, 16–18" : "16–18";
        yield return ($"Into the morning sun, slots {early}", Slots(e.MorningSun));
        yield return ($"Into the evening sun, slots {late}", Slots(e.EveningSun));
        yield return ("Into the course file's sun",
            e.GameSun is not { } g ? "no lighting in the file"
            : !e.GameSunLow ? $"sun {g.Height:0}° high: not low"
            : $"{Slots(e.GameSunHits)} (sun at {g.Bearing:0}°, {g.Height:0}° high)");
        if (e.Wind is null)
        {
            yield return ("Wind", "No wind rose on the Place card");
        }
        else
        {
            yield return ("Into the wind (out / in)", $"{e.Into.Out} / {e.Into.In}");
            yield return ("Downwind (out / in)", $"{e.Down.Out} / {e.Down.In}");
            yield return ("Same wind 3+ holes running", e.WindRuns.Count == 0 ? "none" : string.Join("; ", e.WindRuns.Select(r => $"{r.FromSlot}–{r.ToSlot} {r.Character.ToLowerInvariant()}")));
        }
        yield return ("Lines of play crossing", e.Crossings.Count == 0 ? "none" : string.Join(", ", e.Crossings.Select(c => $"{c.SlotA} × {c.SlotB}")));
        yield return ("Walks across a line of play", e.WalkCrossings.Count == 0 ? "none" : string.Join(", ", e.WalkCrossings.Select(c => $"after {c.AfterSlot} × {c.Slot}")));
        yield return ($"Corridors overlapping (under {CorridorYards} yds)", e.Overlaps.Count == 0 ? "none" : string.Join(", ", e.Overlaps.Select(b => $"{b.SlotA} & {b.SlotB} ({b.Yards})")));
        yield return ($"Corridors tight ({CorridorYards}–{TightYards} yds)", e.Tight.Count == 0 ? "none" : string.Join(", ", e.Tight.Select(b => $"{b.SlotA} & {b.SlotB} ({b.Yards})")));
    }

    /// <summary>One line on where the sun figures come from.</summary>
    public static string SunNote(ExposureReport e) => e.LatitudeAssumed
        ? $"No latitude on the Place card, so {DefaultLatitude:0}° N is assumed for sunrise and sunset."
        : $"Sunrise and sunset at {Math.Abs(e.Latitude):0.#}° {(e.Latitude >= 0 ? "N" : "S")}, from the Place card.";
}
