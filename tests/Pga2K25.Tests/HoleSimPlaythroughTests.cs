using System.Text.Json;
using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;

namespace Pga2K25.Tests;

/// <summary>6.0: the drone playthrough's plan (the Strategy tab's best plan played once with the simulator's own shots).</summary>
[Trait("Area", "HoleSim")]
public class HoleSimPlaythroughTests
{
    static readonly Lazy<AssumptionSheet> Sheet = new(() => AssumptionSheet.Load());

    /// <summary>The Open fixture (a wide par 4 of 400 yds) graded for pin 1, Power, calm, and played.</summary>
    static readonly Lazy<(PlaythroughPlan Plan, StrategyHole Hole)> Played = new(() =>
    {
        var c = StrategyFixtures.Open();
        var h = new StrategyHole { Model = c.Hole, Context = c, Sheet = Sheet.Value, Ground = c.Ground };
        var cond = new StrategyCondition("bar", "Power · calm", "power", 0, WindSetting.Calm);
        var cell = StrategyAnalysis.Grade(h, 1, cond, new RunSettings { SamplesPerAim = 300, AimMin = -30, AimMax = 30, AimStep = 10 });
        return (Playthrough.Plan(h, cell), h);
    });

    [Trait("Speed", "Slow")]
    [Fact]
    public void Plan_plays_tee_to_cup_each_shot_starting_where_the_last_stopped()
    {
        var (plan, h) = Played.Value;
        var f = h.Model.Frame;
        Assert.Equal("Tee shot", plan.Shots[0].Kind);
        Assert.Equal(f.ToWorld(new FramePoint(0, 0)), plan.Shots[0].From);
        for (int i = 1; i < plan.Shots.Count; i++) Assert.Equal(plan.Shots[i - 1].Finish, plan.Shots[i].From);
        // The drive is the line's middle drive: the player's carry exactly (calm, flat, no spread drawn).
        var club = Sheet.Value.TeeClubs("power").First(x => x.Club == plan.Shots[0].Club).Profile;
        Assert.Equal(club.Carry, plan.Shots[0].CarryYards, 0);
        Assert.True(plan.Shots[0].TotalYards >= plan.Shots[0].CarryYards);
        // It reaches the green and is shown as two putts, the last one holed at the pin.
        var last = f.ToFrame(plan.Shots[^1].Finish);
        Assert.True(h.Context.Green.OnGreen(last));
        // Two putts, the last holed; a middle approach that stops beside the hole (as here, flat ground at the pin) is one tap-in.
        Assert.InRange(plan.Putts.Count, 1, 2);
        Assert.Equal(plan.Shots[^1].Finish, plan.Putts[0].Path[0]);
        for (int i = 1; i < plan.Putts.Count; i++) { Assert.Equal(plan.Putts[i - 1].Path[^1], plan.Putts[i].Path[0]); Assert.False(plan.Putts[i - 1].Holed); }
        if (plan.Putts.Count == 1) Assert.Contains(plan.Notes, n => n.Contains("tap-in"));
        Assert.True(plan.Putts[^1].Holed);
        Assert.True(f.ToFrame(plan.Putts[^1].Path[^1]).DistanceTo(h.Model.Pins[0].Frame) < 0.01);
        Assert.Equal(plan.Shots.Count + plan.Putts.Count, plan.Strokes);
        Assert.Equal(plan.Strokes switch { 2 => "Eagle", 3 => "Birdie", 4 => "Par", _ => plan.ScoreName }, plan.ScoreName);
        Assert.All(plan.Shots, s => { Assert.InRange(s.ApexMetres, 1, FlightShape.FullApexMetres); Assert.InRange(s.HangSeconds, 1, FlightShape.DriverHangSeconds); });
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Json_carries_every_shot_and_putt_for_the_page()
    {
        var (plan, _) = Played.Value;
        using var doc = JsonDocument.Parse(Playthrough.Json(plan, "Fixture"));
        var root = doc.RootElement;
        Assert.Equal("Fixture", root.GetProperty("course").GetString());
        Assert.Equal(plan.Strokes, root.GetProperty("strokes").GetInt32());
        var shots = root.GetProperty("shots");
        Assert.Equal(FlightShape.FullCurve.Length * 2, shots[0].GetProperty("curve").GetArrayLength());
        Assert.Equal(plan.Shots.Count, shots.GetArrayLength());
        foreach (var name in new[] { "from", "land", "finish" }) Assert.Equal(2, shots[0].GetProperty(name).GetArrayLength());
        Assert.Equal("Fairway", shots[0].GetProperty("landsOn").GetString());
        foreach (var s in shots.EnumerateArray()) Assert.Equal(LandingPattern.Points * 2, s.GetProperty("pattern").GetProperty("half").GetArrayLength());
        var putts = root.GetProperty("putts");
        Assert.Equal(plan.Putts[0].Path.Count * 2, putts[0].GetProperty("path").GetArrayLength());
        Assert.Contains("PLACEHOLDER", root.GetProperty("placeholders").GetString());
    }

    [Fact]
    public void Drive_with_given_draws_is_the_drive_with_those_draws()
    {
        var c = StrategyFixtures.Open();
        var player = StrategyFixtures.Driver.Profile;
        var settings = new RunSettings();
        for (int i = 0; i < 20; i++)
        {
            var a = GeometryRun.Drive(c.Hole, c.Grid, c.Ground, player, 5, GeometryRun.SampleRandom(settings, i));
            var r = GeometryRun.SampleRandom(settings, i);
            double carry = ShotDrawsNormal(r), side = ShotDrawsNormal(r);
            Assert.Equal(a, GeometryRun.Drive(c.Hole, c.Grid, c.Ground, player, 5, carry, side));
        }
        // No spread: the carry is the player's, along the aim line.
        var (land, _) = GeometryRun.Drive(c.Hole, c.Grid, c.Ground, player, 0, 0, 0);
        Assert.Equal(player.Carry, land.Length, 6);
    }

    // The simulator's normal draw (internal to it): Box–Muller from two uniforms, as ShotDraws.Normal.
    static double ShotDrawsNormal(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

    [Fact]
    public void A_traced_putt_records_its_roll_from_start_to_stop()
    {
        var c = StrategyFixtures.Open();
        var field = PuttingModel.Field(c.Green);
        var pin = c.Hole.Pins[0].Frame; var start = pin + new FramePoint(2, -5);
        var trace = new List<FramePoint>();
        var traced = c.Putting.Putt(field, start, pin, 0, 1, 0, 0, trace);
        Assert.Equal(c.Putting.Putt(field, start, pin, 0, 1, 0, 0), traced);
        Assert.Equal(start, trace[0]);
        Assert.Equal(traced.Stop, trace[^1]);
        Assert.True(trace.Count > 20);
        // Steps are one StepSeconds apart, so none is longer than the starting speed allows.
        double vmax = Math.Sqrt(2 * c.Putting.Friction * GreenPhysics.Gravity * (start.DistanceTo(pin) * HoleFrame.Yard + 0.5)) * 1.01;
        for (int i = 1; i < trace.Count - 1; i++) Assert.True(trace[i].DistanceTo(trace[i - 1]) * HoleFrame.Yard <= vmax * c.Putting.Settings.StepSeconds);
    }

    [Fact]
    public void Flight_shape_is_full_for_full_shots_and_lower_and_shorter_for_short_ones()
    {
        Assert.Equal(FlightShape.FullApexMetres, FlightShape.ApexMetres(300));
        Assert.Equal(FlightShape.FullApexMetres, FlightShape.ApexMetres(172));
        Assert.True(FlightShape.ApexMetres(40) < FlightShape.ApexMetres(90));
        Assert.InRange(FlightShape.ApexMetres(60), 9, 10.5);
        Assert.Equal(FlightShape.DriverHangSeconds, FlightShape.HangSeconds(320));
        Assert.InRange(FlightShape.HangSeconds(150), 5.5, 6.1);
        Assert.True(FlightShape.HangSeconds(60) < FlightShape.HangSeconds(150));
        Assert.Equal(0, FlightShape.HangSeconds(0));
        Assert.Equal("Driver", ClubBag.NameFor(300, "power"));
        Assert.Equal("9-iron", ClubBag.NameFor(160, "power"));
        Assert.Equal("Lob wedge", ClubBag.NameFor(30, "power"));
    }

    [Theory]
    [InlineData(20)]
    [InlineData(100)]
    [InlineData(250)]
    public void Flight_curve_runs_from_the_ball_to_the_landing_and_peaks_past_half_way(double carry)
    {
        var c = FlightShape.Curve(carry);
        Assert.Equal([0.0, 0.0], c[0]);
        Assert.Equal([1.0, 0.0], c[^1]);
        for (int i = 1; i < c.Length; i++) Assert.True(c[i][0] > c[i - 1][0]);
        var peak = c.MaxBy(p => p[1])!;
        Assert.InRange(peak[1], 0.99, 1.0);
        Assert.InRange(peak[0], 0.5, 0.65);
        // The ball covers more ground in the first half of its time than the second.
        Assert.True(c[c.Length / 2][0] > 0.5);
    }

    [Fact]
    public void Flight_curve_is_the_pitch_curve_for_short_shots_and_the_full_curve_for_full_ones()
    {
        Assert.Equal(FlightShape.PitchCurve, FlightShape.Curve(40));
        Assert.Equal(FlightShape.FullCurve, FlightShape.Curve(200));
        var mid = FlightShape.Curve(98);
        Assert.InRange(mid[10][0], FlightShape.PitchCurve[10][0], FlightShape.FullCurve[10][0]);
    }
}
