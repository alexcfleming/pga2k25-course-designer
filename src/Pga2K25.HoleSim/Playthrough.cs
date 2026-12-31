using System.Globalization;
using System.Text.Json;
using Pga2K25.CourseFormat;

namespace Pga2K25.HoleSim;

/// <summary>
/// How a shot climbs and falls: the drone playthrough's picture, and since 7.1 the height the simulator checks against
/// trees and high ground (<see cref="Flight"/>). The heights, times in the air and the
/// two flight curves come from a small drag-and-lift flight model fitted to tour launch-monitor averages (TrackMan PGA
/// Tour: every full club peaks within 3 yds of 30 yds). PLACEHOLDER until checked against the game's shot tracer.
/// </summary>
public static class FlightShape
{
    /// <summary>Peak height of a full shot, metres: about 30 yds for every full club (PLACEHOLDER).</summary>
    public const double FullApexMetres = 28;

    /// <summary>Longest time in the air, seconds: a full driver or long iron (PLACEHOLDER).</summary>
    public const double DriverHangSeconds = 6.2;

    /// <summary>Carry (yds) from which a shot flies the full-shot curve; at or below <see cref="PitchYards"/> it flies the pitch curve.</summary>
    public const double FullShotYards = 136, PitchYards = 60;

    // Carry (yds) against peak height (m) and time in the air (s), from the fitted model (PLACEHOLDER).
    static readonly double[] TableYards = [0, 20, 40, 60, 80, 100, 136, 172, 194];
    static readonly double[] TableApex = [1, 2.8, 6.0, 9.6, 13.8, 18.7, 27, FullApexMetres, FullApexMetres];
    static readonly double[] TableHang = [1, 1.6, 2.3, 3.0, 3.6, 4.3, 5.5, 6.1, DriverHangSeconds];

    /// <summary>
    /// A full shot's path at equal steps of time (21 points, start to landing): share of the carry, share of the peak
    /// height. It covers most of the ground early, peaks at about 63% of the carry half way through its time, and drops in
    /// steeply. Fitted to a tour 7-iron; the driver and wedge curves are within a couple of percent of it (PLACEHOLDER).
    /// </summary>
    public static readonly double[][] FullCurve =
    [
        [0, 0], [.095, .163], [.179, .323], [.255, .473], [.322, .608], [.383, .725], [.439, .822], [.491, .899], [.54, .955], [.586, .988],
        [.63, 1], [.672, .99], [.712, .958], [.751, .904], [.789, .83], [.825, .736], [.861, .623], [.897, .492], [.932, .343], [.966, .178], [1, 0],
    ];

    /// <summary>A 60-yd pitch's path, the same way: it peaks nearer half way, at about 55% of the carry (PLACEHOLDER).</summary>
    public static readonly double[][] PitchCurve =
    [
        [0, 0], [.063, .2], [.123, .375], [.182, .529], [.238, .659], [.294, .769], [.348, .858], [.4, .924], [.452, .97], [.502, .994],
        [.551, .999], [.6, .984], [.647, .949], [.693, .894], [.739, .822], [.784, .729], [.829, .617], [.872, .49], [.916, .342], [.958, .18], [1, 0],
    ];

    static double Lookup(double[] ys, double carryYards)
    {
        if (carryYards <= TableYards[0]) return ys[0];
        for (int i = 1; i < TableYards.Length; i++)
            if (carryYards <= TableYards[i])
                return ys[i - 1] + (ys[i] - ys[i - 1]) * (carryYards - TableYards[i - 1]) / (TableYards[i] - TableYards[i - 1]);
        return ys[^1];
    }

    public static double ApexMetres(double carryYards) => Lookup(TableApex, Math.Max(0, carryYards));

    /// <summary>
    /// The heights and flight curves for the 3D page's drawn shots: peak height (m) against carry (yds), and the pitch
    /// and full curves with the carries they hold at. The page then draws the same flight the tree check uses.
    /// </summary>
    public static string Json { get; } = JsonSerializer.Serialize(new
    {
        yards = TableYards, apex = TableApex, pitchYards = PitchYards, fullYards = FullShotYards,
        pitch = PitchCurve.SelectMany(p => p), full = FullCurve.SelectMany(p => p),
    });

    public static double HangSeconds(double carryYards) => carryYards <= 0 ? 0 : Lookup(TableHang, carryYards);

    /// <summary>Height at a share of the carry, as a share of the peak: the same path as <see cref="Curve"/>.</summary>
    public static double ShareOfApex(double share, double carryYards)
    {
        if (share is <= 0 or >= 1) return 0;
        double w = Math.Clamp((carryYards - PitchYards) / (FullShotYards - PitchYards), 0, 1), x0 = 0, y0 = 0;
        for (int i = 1; i < FullCurve.Length; i++)
        {
            double x = PitchCurve[i][0] + (FullCurve[i][0] - PitchCurve[i][0]) * w, y = PitchCurve[i][1] + (FullCurve[i][1] - PitchCurve[i][1]) * w;
            if (share <= x) return y0 + (y - y0) * (share - x0) / (x - x0);
            (x0, y0) = (x, y);
        }
        return 0;
    }

    /// <summary>The path for a carry: the pitch curve up to 60 yds, the full curve from 136, blended between.</summary>
    public static double[][] Curve(double carryYards)
    {
        double w = Math.Clamp((carryYards - PitchYards) / (FullShotYards - PitchYards), 0, 1);
        return FullCurve.Select((f, i) => new[] { PitchCurve[i][0] + (f[0] - PitchCurve[i][0]) * w, PitchCurve[i][1] + (f[1] - PitchCurve[i][1]) * w }).ToArray();
    }
}

/// <summary>One full shot of the playthrough, in world metres (game X and Z).</summary>
public sealed record PlaythroughShot(string Kind, string Club, Vec2 From, Vec2 Land, Vec2 Finish, Ground LandsOn, Ground FinishesOn,
    double CarryYards, double TotalYards, double ApexMetres, double HangSeconds, double HopMetres, string Note)
{
    /// <summary>Where the same shot lands played many times, spreads and all; null when it can't be said.</summary>
    public WorldPattern? Pattern { get; init; }
}

/// <summary>One putt: the ball's position every <see cref="Step"/> seconds, from where it was struck to where it stopped.</summary>
public sealed record PlaythroughPutt(IReadOnlyList<Vec2> Path, double Step, bool Holed, double Feet);

/// <summary>
/// The hole played once along the Strategy tab's best plan, for the drone playthrough: the best tee line's middle
/// drive, then the next shot at its best aim (going for a par 5 green or laying up, as the second-shot plan says),
/// a chip when that misses the green, then two putts rolled over the green's slopes. Every shot is the simulator's own
/// (its carry, release, bounce and roll) with no spread drawn, so it is the plan's typical shot; each also carries where
/// it lands played many times (<see cref="LandingPattern"/>). The height of
/// flight is an estimate (<see cref="FlightShape"/>).
/// </summary>
public sealed record PlaythroughPlan(int Hole, int Par, string Tee, int TeeYards, int Pin, string Player, string Condition,
    IReadOnlyList<PlaythroughShot> Shots, IReadOnlyList<PlaythroughPutt> Putts, double Expected, IReadOnlyList<string> Notes)
{
    public int Strokes => Shots.Count + Putts.Count;

    public string ScoreName => (Strokes - Par) switch
    {
        <= -3 => "Albatross", -2 => "Eagle", -1 => "Birdie", 0 => "Par", 1 => "Bogey", 2 => "Double bogey", _ => $"{Strokes - Par:+0} over",
    };
}

public static class Playthrough
{
    const int MaxChips = 2;

    /// <summary>
    /// Plays the plan of a graded strategy cell. <paramref name="h"/> is the hole at the cell's tee; the shot after the
    /// tee is graded again from where the middle drive finishes (the cell grades it from the middle of all finishes,
    /// a few yards away), so each shot starts where the one before it stopped.
    /// </summary>
    public static PlaythroughPlan Plan(StrategyHole h, StrategyCell cell, CancellationToken cancel = default)
    {
        var m = h.Model; var c = h.In(cell.Condition); var f = m.Frame;
        int pin = cell.Pin;
        var pinAt = m.Pins[Math.Clamp(pin - 1, 0, m.Pins.Count - 1)].Frame;
        string cond = cell.Condition.Wind.IsCalm ? "calm" : cell.Condition.Wind.Label;
        var shots = new List<PlaythroughShot>(); var notes = new List<string>();
        Vec2 W(FramePoint p) => f.ToWorld(p);
        double Yds(FramePoint a, FramePoint b) => a.DistanceTo(b);

        PlaythroughShot Full(string kind, string club, FramePoint from, FramePoint land, FramePoint fin, double hop, string note, FlightStop stop, LandingPattern? pattern)
        {
            double carry = Yds(from, land);
            if (stop != FlightStop.None)
            {
                hop = 0; note += stop == FlightStop.Tree ? "; a tree stops it" : "; high ground stops it";
                notes.Add($"{kind}: {(stop == FlightStop.Tree ? "a tree stops the ball in the air" : "the ball flies into high ground")} (PLACEHOLDER).");
            }
            return new PlaythroughShot(kind, club, W(from), W(land), W(fin), c.Grid.At(land), c.Grid.At(fin), carry, Yds(from, fin),
                FlightShape.ApexMetres(carry), FlightShape.HangSeconds(carry), hop, note) { Pattern = pattern?.InWorld(f) };
        }
        LandingPattern? Spread(FramePoint from, FramePoint aim, bool fromTee) => SpreadShot.Play(c, "", "", from, aim, pin, fromTee).Pattern;
        // A shot at an aim with no spread drawn: the plan's typical shot from here.
        (FramePoint Land, FramePoint Finish, FlightStop Stop) Aimed(FramePoint from, FramePoint aim, bool fromTee)
        {
            var s = ShotEngine.Shoot(c, from, aim, pin, 0, 0, fromTee, value: false);
            return (s.Landing, s.Finish, s.Stop);
        }
        string ClubFor(double carry) => ClubBag.NameFor(carry, cell.Condition.PlayerId);
        LineCandidate BestOf(LineGrade g) => g.Lines.Count > 0 ? g.Lines[0].Best : g.Candidates.MinBy(x => x.Expected)!;
        LineGrade ApproachFrom(FramePoint from) => LineGrading.Approach(c, from, pin, fromTee: false, cond, cancel: cancel);
        double GreenHop() => Math.Min(0.6, c.Ground.For(Ground.Green).HopMetres);

        FramePoint at;
        if (m.Par == 3)
        {
            var best = BestOf(cell.Tee);
            var (land, fin, stop) = Aimed(new FramePoint(0, 0), best.Target, fromTee: true);
            shots.Add(Full("Tee shot", ClubFor(Yds(new FramePoint(0, 0), land)), new FramePoint(0, 0), land, fin, GreenHop(),
                $"best aim {AimText(best.Offset)}", stop, Spread(new FramePoint(0, 0), best.Target, true)));
            at = fin;
        }
        else
        {
            var grade = cell.TeeGrade(LinePricing.ThroughHole);
            var best = BestOf(grade);
            var clubs = h.Sheet.TeeClubs(cell.Condition.PlayerId);
            var profile = clubs.FirstOrDefault(x => x.Club == best.Club).Profile ?? clubs[0].Profile;
            var wind = cell.Condition.Wind.IsCalm ? null : c.Wind;
            var (land, fin, stop) = GeometryRun.Fly(m, c.Grid, h.Ground, profile, best.Offset.Lat, 0, 0, h.Terrain, wind);
            var g = c.Grid.At(land);
            shots.Add(Full("Tee shot", best.Club, new FramePoint(0, 0), land, fin, h.Ground.For(g).HopMetres,
                $"{best.Club}, aim {best.Offset.Lat:+0;-0;0} yds {(best.Offset.Lat >= 0 ? "right" : "left")} of the aim marker", stop,
                LandingPattern.Of(ShotDraws.For(71, 600).Select(d => GeometryRun.Fly(m, c.Grid, h.Ground, profile, best.Offset.Lat, d.Distance, d.Side, h.Terrain, wind).Landing).ToList(), new FramePoint(0, 0))));
            at = fin;
            cancel.ThrowIfCancellationRequested();

            if (m.Par >= 5 && cell.Second is { } plan && plan.GoGain < 0 && plan.BestLayup is { } layup)
            {
                var (l2, f2, s2) = Aimed(at, layup.Target, fromTee: false);
                shots.Add(Full("Lay-up", ClubFor(Yds(at, l2)), at, l2, f2, h.Ground.For(c.Grid.At(l2)).HopMetres,
                    $"lay up to {layup.TargetYards:0} yds: {-plan.GoGain:0.00} better than going for the green", s2, Spread(at, layup.Target, false)));
                at = f2;
            }
            else if (m.Par >= 5 && cell.Second is { } go)
                notes.Add($"Going for the green: {go.GoGain:0.00} better than the best lay-up.");
            cancel.ThrowIfCancellationRequested();

            var next = BestOf(ApproachFrom(at));
            var (l3, f3, s3) = Aimed(at, next.Target, fromTee: false);
            string kind = m.Par >= 5 && shots.Count == 1 ? "Second shot" : "Approach";
            shots.Add(Full(kind, ClubFor(Yds(at, l3)), at, l3, f3, GreenHop(), $"best aim {AimText(next.Offset)}", s3, Spread(at, next.Target, false)));
            at = f3;
        }
        // Off the green: chip on, at the best aim from there.
        for (int k = 0; k < MaxChips && !(c.Grid.At(at) == Ground.Green && c.Green.OnGreen(at)); k++)
        {
            cancel.ThrowIfCancellationRequested();
            var best = BestOf(ApproachFrom(at));
            var (l, fin, stop) = Aimed(at, best.Target, fromTee: false);
            shots.Add(Full(Yds(at, pinAt) <= 40 ? "Chip" : "Approach", ClubFor(Yds(at, l)), at, l, fin, GreenHop(), $"best aim {AimText(best.Offset)}", stop, Spread(at, best.Target, false)));
            at = fin;
        }

        var putts = new List<PlaythroughPutt>();
        if (c.Green.OnGreen(at)) putts.AddRange(TwoPutts(c, at, pinAt, notes));
        else notes.Add("The plan doesn't reach the green, so no putts are shown.");

        double expected = cell.Par == 3 ? BestOf(cell.Tee).Expected : BestOf(cell.TeeGrade(LinePricing.ThroughHole)).Expected;
        return new PlaythroughPlan(m.Number, m.Par, m.Tee.Name, m.Tee.Yards, pin, cell.Condition.PlayerId == "power" ? "Power" : "Normal",
            cond, shots, putts, expected, notes);
    }

    /// <summary>
    /// The first putt with the golfer's read; one that would drop is nudged just off line (or, from close in, struck a
    /// touch short) so the hole is shown as two putts, as the plan expects. The second is read again from where the first stopped and rolled in.
    /// </summary>
    static IEnumerable<PlaythroughPutt> TwoPutts(ShotContext c, FramePoint start, FramePoint hole, List<string> notes)
    {
        var field = PuttingModel.Field(c.Green); var model = c.Putting; double step = model.Settings.StepSeconds;
        double ft = start.DistanceTo(hole) * 3;
        if (ft < 0.6) { notes.Add("The approach finishes beside the hole: one tap-in."); yield return Tap(c, start, hole, step); yield break; }
        var read = model.Expected(field, start, hole);
        List<FramePoint> trace = []; var first = (Holed: true, Stop: hole);
        // Just off line first, then a touch short on pace: the first miss that stops within 1.5 m of the hole.
        var tries = new[] { 0.0, 0.012, -0.012, 0.025, -0.025, 0.045, -0.045 }.Select(a => (Aim: a, Pace: 0.0))
            .Concat(new[] { -0.12, -0.2, -0.3, -0.45 }.Select(p => (Aim: 0.0, Pace: p)));
        foreach (var (miss, pace) in tries)
        {
            trace = [];
            first = model.Putt(field, start, hole, read.AimOffsetM, read.Pace, miss, pace, trace);
            if (!first.Holed && first.Stop.DistanceTo(hole) * HoleFrame.Yard <= 1.5 && first.Stop.DistanceTo(start) > 0.05) break;
        }
        yield return new PlaythroughPutt(trace.Select(c.Hole.Frame.ToWorld).ToList(), step, first.Holed, ft);
        if (first.Holed) { notes.Add("The first putt drops however it is nudged: shown as one putt."); yield break; }
        var second = model.Expected(field, first.Stop, hole);
        var t2 = new List<FramePoint>();
        var res = model.Putt(field, first.Stop, hole, second.AimOffsetM, second.Pace, 0, 0, t2);
        yield return res.Holed ? new PlaythroughPutt(t2.Select(c.Hole.Frame.ToWorld).ToList(), step, true, first.Stop.DistanceTo(hole) * 3)
            : Tap(c, first.Stop, hole, step);
    }

    /// <summary>A short putt straight in, slowing as it goes.</summary>
    static PlaythroughPutt Tap(ShotContext c, FramePoint from, FramePoint hole, double step)
    {
        int n = Math.Max(8, (int)Math.Ceiling(from.DistanceTo(hole) * HoleFrame.Yard / 0.9 / step));
        var path = Enumerable.Range(0, n + 1).Select(i => { double u = 1 - Math.Pow(1 - i / (double)n, 2); return c.Hole.Frame.ToWorld(from + (hole - from) * u); }).ToList();
        return new PlaythroughPutt(path, step, true, from.DistanceTo(hole) * 3);
    }

    static string AimText(FramePoint o) =>
        o.Lat == 0 && o.Along == 0 ? "at the pin"
        : string.Join(", ", new[] { o.Lat == 0 ? null : $"{Math.Abs(o.Lat):0} yds {(o.Lat > 0 ? "right" : "left")}", o.Along == 0 ? null : $"{Math.Abs(o.Along):0} yds {(o.Along > 0 ? "long" : "short")}" }.OfType<string>()) + " of the pin";

    /// <summary>The plan for the 3D page, in world metres (game X and Z), with the ground names the page shows.</summary>
    public static string Json(PlaythroughPlan p, string course)
    {
        static double R(double v) => Math.Round(v, 2);
        static double[] P(Vec2 v) => [Math.Round(v.X, 2), Math.Round(v.Z, 2)];
        var data = new
        {
            course, hole = p.Hole, par = p.Par, tee = p.Tee, yards = p.TeeYards, pin = p.Pin, player = p.Player, condition = p.Condition,
            expected = R(p.Expected), strokes = p.Strokes, score = p.ScoreName,
            shots = p.Shots.Select(s => new
            {
                kind = s.Kind, club = s.Club, from = P(s.From), land = P(s.Land), finish = P(s.Finish),
                landsOn = Grounds.Name(s.LandsOn), finishesOn = Grounds.Name(s.FinishesOn),
                carry = R(s.CarryYards), total = R(s.TotalYards), apex = R(s.ApexMetres), hang = R(s.HangSeconds), hop = R(s.HopMetres), note = s.Note,
                curve = FlightShape.Curve(s.CarryYards).SelectMany(q => q).Select(v => Math.Round(v, 3)),
                pattern = s.Pattern is { } z ? new { half = z.Half, edge = z.Edge } : null,
            }),
            putts = p.Putts.Select(t => new { path = t.Path.SelectMany(P), step = t.Step, holed = t.Holed, feet = R(t.Feet) }),
            notes = p.Notes,
            placeholders = "Flight height, time in the air and flight curve are PLACEHOLDER, from tour averages until read off the game's tracer; carry, bounce, roll and putts are the simulator's.",
        };
        return JsonSerializer.Serialize(data, new JsonSerializerOptions { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict });
    }
}
