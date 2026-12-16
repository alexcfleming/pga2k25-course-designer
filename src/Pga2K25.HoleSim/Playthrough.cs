using System.Globalization;
using System.Text.Json;
using Pga2K25.CourseFormat;

namespace Pga2K25.HoleSim;

/// <summary>
/// How a full shot climbs and falls, for the drone playthrough's picture only: the simulator works with where shots
/// land and finish, never with how high they fly, so nothing it prices depends on these. PLACEHOLDER until checked
/// against the game's shot tracer.
/// </summary>
public static class FlightShape
{
    /// <summary>Peak height of a full shot, metres: about 30 yds for every full club (PLACEHOLDER).</summary>
    public const double FullApexMetres = 27;

    /// <summary>Shots shorter than this (carry, yds) peak lower, in proportion (PLACEHOLDER).</summary>
    public const double FullShotYards = 120;

    /// <summary>Time in the air of a full driver, seconds (PLACEHOLDER).</summary>
    public const double DriverHangSeconds = 6.4;

    /// <summary>Share of the carry at which the ball peaks: it climbs for longer than it falls (PLACEHOLDER).</summary>
    public const double PeakAt = 0.57;

    public static double ApexMetres(double carryYards) => FullApexMetres * Math.Clamp(carryYards / FullShotYards, 0.12, 1);

    public static double HangSeconds(double carryYards) =>
        carryYards <= 0 ? 0 : Math.Clamp(1.2 + (DriverHangSeconds - 1.2) * Math.Sqrt(Math.Min(1, carryYards / 300)), 1.2, DriverHangSeconds);
}

/// <summary>One full shot of the playthrough, in world metres (game X and Z).</summary>
public sealed record PlaythroughShot(string Kind, string Club, Vec2 From, Vec2 Land, Vec2 Finish, Ground LandsOn, Ground FinishesOn,
    double CarryYards, double TotalYards, double ApexMetres, double HangSeconds, double HopMetres, string Note);

/// <summary>One putt: the ball's position every <see cref="Step"/> seconds, from where it was struck to where it stopped.</summary>
public sealed record PlaythroughPutt(IReadOnlyList<Vec2> Path, double Step, bool Holed, double Feet);

/// <summary>
/// The hole played once along the Strategy tab's best plan, for the drone playthrough: the best tee line's middle
/// drive, then the next shot at its best aim (going for a par 5 green or laying up, as the second-shot plan says),
/// a chip when that misses the green, then two putts rolled over the green's slopes. Every shot is the simulator's own
/// (its carry, release, bounce and roll) with no spread drawn, so it is the plan's typical shot; only the height of
/// flight is a picture (<see cref="FlightShape"/>).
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

        PlaythroughShot Full(string kind, string club, FramePoint from, FramePoint land, FramePoint fin, double hop, string note)
        {
            double carry = Yds(from, land);
            return new PlaythroughShot(kind, club, W(from), W(land), W(fin), c.Grid.At(land), c.Grid.At(fin), carry, Yds(from, fin),
                FlightShape.ApexMetres(carry), FlightShape.HangSeconds(carry), hop, note);
        }
        // A shot at an aim with no spread drawn: the plan's typical shot from here.
        (FramePoint Land, FramePoint Finish) Aimed(FramePoint from, FramePoint aim, bool fromTee)
        {
            var s = ShotEngine.Shoot(c, from, aim, pin, 0, 0, fromTee, value: false);
            return (s.Landing, s.Finish);
        }
        LineCandidate BestOf(LineGrade g) => g.Lines.Count > 0 ? g.Lines[0].Best : g.Candidates.MinBy(x => x.Expected)!;
        LineGrade ApproachFrom(FramePoint from) => LineGrading.Approach(c, from, pin, fromTee: false, cond, cancel: cancel);
        double GreenHop() => Math.Min(0.6, c.Ground.For(Ground.Green).HopMetres);

        FramePoint at;
        if (m.Par == 3)
        {
            var best = BestOf(cell.Tee);
            var (land, fin) = Aimed(new FramePoint(0, 0), best.Target, fromTee: true);
            shots.Add(Full("Tee shot", ClubFor(Yds(new FramePoint(0, 0), land)), new FramePoint(0, 0), land, fin, GreenHop(),
                $"best aim {AimText(best.Offset)}"));
            at = fin;
        }
        else
        {
            var grade = cell.TeeGrade(LinePricing.ThroughHole);
            var best = BestOf(grade);
            var clubs = h.Sheet.TeeClubs(cell.Condition.PlayerId);
            var profile = clubs.FirstOrDefault(x => x.Club == best.Club).Profile ?? clubs[0].Profile;
            var wind = cell.Condition.Wind.IsCalm ? null : c.Wind;
            var (land, fin) = GeometryRun.Drive(m, c.Grid, h.Ground, profile, best.Offset.Lat, 0, 0, h.Terrain, wind);
            var g = c.Grid.At(land);
            shots.Add(Full("Tee shot", best.Club, new FramePoint(0, 0), land, fin, h.Ground.For(g).HopMetres,
                $"{best.Club}, aim {best.Offset.Lat:+0;-0;0} yds {(best.Offset.Lat >= 0 ? "right" : "left")} of the aim marker"));
            at = fin;
            cancel.ThrowIfCancellationRequested();

            if (m.Par >= 5 && cell.Second is { } plan && plan.GoGain < 0 && plan.BestLayup is { } layup)
            {
                var (l2, f2) = Aimed(at, layup.Target, fromTee: false);
                shots.Add(Full("Lay-up", ClubFor(Yds(at, l2)), at, l2, f2, h.Ground.For(c.Grid.At(l2)).HopMetres,
                    $"lay up to {layup.TargetYards:0} yds: {-plan.GoGain:0.00} better than going for the green"));
                at = f2;
            }
            else if (m.Par >= 5 && cell.Second is { } go)
                notes.Add($"Going for the green: {go.GoGain:0.00} better than the best lay-up.");
            cancel.ThrowIfCancellationRequested();

            var next = BestOf(ApproachFrom(at));
            var (l3, f3) = Aimed(at, next.Target, fromTee: false);
            string kind = m.Par >= 5 && shots.Count == 1 ? "Second shot" : "Approach";
            shots.Add(Full(kind, ClubFor(Yds(at, l3)), at, l3, f3, GreenHop(), $"best aim {AimText(next.Offset)}"));
            at = f3;
        }
        // Off the green: chip on, at the best aim from there.
        for (int k = 0; k < MaxChips && !(c.Grid.At(at) == Ground.Green && c.Green.OnGreen(at)); k++)
        {
            cancel.ThrowIfCancellationRequested();
            var best = BestOf(ApproachFrom(at));
            var (l, fin) = Aimed(at, best.Target, fromTee: false);
            shots.Add(Full(Yds(at, pinAt) <= 40 ? "Chip" : "Approach", ClubFor(Yds(at, l)), at, l, fin, GreenHop(), $"best aim {AimText(best.Offset)}"));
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

    /// <summary>A club name for a carry, for the picture's readout only (the approach model has no clubs; PLACEHOLDER gaps).</summary>
    public static string ClubFor(double carryYards) => carryYards switch
    {
        >= 250 => "Driver", >= 225 => "3-wood", >= 205 => "5-wood", >= 190 => "4-iron", >= 178 => "5-iron", >= 166 => "6-iron",
        >= 154 => "7-iron", >= 142 => "8-iron", >= 130 => "9-iron", >= 115 => "Pitching wedge", >= 95 => "Gap wedge", >= 60 => "Sand wedge", _ => "Lob wedge",
    };

    /// <summary>The plan for the 3D page, in world metres (game X and Z), with the ground names the page shows.</summary>
    public static string Json(PlaythroughPlan p, string course)
    {
        static double R(double v) => Math.Round(v, 2);
        static double[] P(Vec2 v) => [Math.Round(v.X, 2), Math.Round(v.Z, 2)];
        var data = new
        {
            course, hole = p.Hole, par = p.Par, tee = p.Tee, yards = p.TeeYards, pin = p.Pin, player = p.Player, condition = p.Condition,
            expected = R(p.Expected), strokes = p.Strokes, score = p.ScoreName, peakAt = FlightShape.PeakAt,
            shots = p.Shots.Select(s => new
            {
                kind = s.Kind, club = s.Club, from = P(s.From), land = P(s.Land), finish = P(s.Finish),
                landsOn = Grounds.Name(s.LandsOn), finishesOn = Grounds.Name(s.FinishesOn),
                carry = R(s.CarryYards), total = R(s.TotalYards), apex = R(s.ApexMetres), hang = R(s.HangSeconds), hop = R(s.HopMetres), note = s.Note,
            }),
            putts = p.Putts.Select(t => new { path = t.Path.SelectMany(P), step = t.Step, holed = t.Holed, feet = R(t.Feet) }),
            notes = p.Notes,
            placeholders = "Flight height and time in the air are PLACEHOLDER shapes; carry, bounce, roll and putts are the simulator's.",
        };
        return JsonSerializer.Serialize(data, new JsonSerializerOptions { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict });
    }
}
