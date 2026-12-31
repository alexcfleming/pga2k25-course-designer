using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;

namespace Pga2K25.Tests;

/// <summary>4.5: wind in the hole simulator — the frame, the push, the golfer's allowance and the year's draws.</summary>
[Trait("Area", "HoleSim")]
public class HoleSimWindTests
{
    static readonly Lazy<TableBaseline> Anchors = new(() => TableBaseline.LoadShipped("pga-tour-anchors"));
    static readonly Lazy<AssumptionSheet> Sheet = new(() => AssumptionSheet.Load());
    static readonly Lazy<PuttingModel> Putter = new(() => PuttingModel.Create(10.3, Anchors.Value, Sheet.Value.Putting()));

    /// <summary>The calibration hole with the default golfer (no fit). It plays from world (0,0) toward +Z, which is due south.</summary>
    static ShotContext Hole(ShotWind? wind = null)
    {
        var c = GolferCalibration.Synthetic(Anchors.Value, Putter.Value, Sheet.Value.GroundRules(Putter.Value.Friction), Sheet.Value.ShotRules(), Sheet.Value.Lies(), new GolferParams());
        return wind is null ? c : c.WithWind(wind);
    }

    static ShotWind Wind(ShotContext c, WindSetting s, WindEffect? e = null) => new(s, c.Hole.Frame, e ?? new WindEffect());

    [Fact]
    public void A_wind_from_the_north_is_a_tail_wind_on_a_hole_playing_south()
    {
        var c = Hole();
        var tail = Wind(c, WindSetting.Fixed(0, 10)).For(0.1, 0.2);
        Assert.Equal(10, tail.Along, 6);
        Assert.Equal(0, tail.Lat, 6);
        // From the east (−X): on a hole playing south, east is on the golfer's left, so the wind pushes right.
        var cross = Wind(c, WindSetting.Fixed(90, 10)).For(0.1, 0.2);
        Assert.Equal(10, cross.Lat, 6);
        Assert.Equal(0, cross.Along, 6);
    }

    [Fact]
    public void Head_wind_costs_more_carry_than_tail_wind_gives()
    {
        var e = new WindEffect();
        var up = new FramePoint(0, 1);
        Assert.Equal(-28, e.Push(new FramePoint(0, -10), up, 280).Carry, 6);   // 1% per mph into it
        Assert.Equal(14, e.Push(new FramePoint(0, 10), up, 280).Carry, 6);     // 0.5% per mph with it
        Assert.Equal(14, e.Push(new FramePoint(10, 0), up, 280).Side, 6);      // 0.5% drift per mph across
    }

    [Fact]
    public void A_calm_wind_leaves_drives_and_runs_unchanged()
    {
        var c = Hole();
        var player = new PlayerProfile("power", "Power Drive", 300, 10, 15);
        var calm = GeometryRun.Run(c.Hole, player, 1, c.Ground, c.Lies, c.Baseline, new RunSettings { SamplesPerAim = 200, AimMin = -10, AimMax = 10 });
        var none = GeometryRun.Run(c.Hole, player, 1, c.Ground, c.Lies, c.Baseline, new RunSettings { SamplesPerAim = 200, AimMin = -10, AimMax = 10 }, wind: ShotWind.Calm);
        Assert.Equal(calm.Aims.Select(a => a.MeanSg), none.Aims.Select(a => a.MeanSg));
        Assert.Contains(none.Notes, n => n.Contains("no wind"));
    }

    [Fact]
    public void Drives_carry_the_wind_in_full_and_the_best_aim_moves_into_a_cross_wind()
    {
        var c = Hole();
        var player = new PlayerProfile("power", "Power Drive", 300, 10, 15);
        var head = Wind(c, WindSetting.Fixed(180, 10));
        var a = GeometryRun.Drive(c.Hole, c.Grid, c.Ground, player, 0, new Random(5));
        var b = GeometryRun.Drive(c.Hole, c.Grid, c.Ground, player, 0, new Random(5), wind: head);
        Assert.InRange(a.Landing.Along - b.Landing.Along, 25, 35);   // about 10% of a 300-yd carry

        // A 15 mph wind from the east pushes right on this hole: the best line is left of the marker.
        var run = GeometryRun.Run(c.Hole, player, 1, c.Ground, c.Lies, c.Baseline, new RunSettings { SamplesPerAim = 400, AimMin = -40, AimMax = 40 }, wind: Wind(c, WindSetting.Fixed(90, 15)));
        Assert.True(run.Best.Aim < 0, $"best aim {run.Best.Aim}");
        Assert.Contains(run.Notes, n => n.Contains("wind from E 15 mph"));
        Assert.Equal("from E 15 mph", run.Wind.Label);
    }

    [Fact]
    public void A_golfer_who_judges_the_wind_exactly_lands_where_planned()
    {
        var exact = new WindEffect { JudgeSd = 0 };
        var calm = Hole();
        var from = new FramePoint(0, calm.Hole.GreenFrame.Along - 160);
        var aim = calm.Hole.GreenFrame;
        foreach (var bearing in new[] { 0.0, 45, 90, 135, 180, 270 })
        {
            var windy = Hole(Wind(calm, WindSetting.Fixed(bearing, 15), exact));
            double maxOff = 0;
            for (int i = 0; i < 40; i++)
            {
                var r1 = new Random(i); var r2 = new Random(i);
                var a = ShotEngine.Shoot(calm, from, aim, 1, r1, value: false);
                var b = ShotEngine.Shoot(windy, from, aim, 1, r2, value: false);
                maxOff = Math.Max(maxOff, a.Landing.DistanceTo(b.Landing));
            }
            Assert.True(maxOff < 0.5, $"from {bearing}: landed {maxOff:0.00} yds off the plan");
        }
    }

    [Fact]
    public void Misjudging_the_wind_spreads_shots_without_a_bias()
    {
        var calm = Hole();
        var windy = Hole(Wind(calm, WindSetting.Fixed(45, 15)));
        var from = new FramePoint(0, calm.Hole.GreenFrame.Along - 160);
        var aim = calm.Hole.GreenFrame;
        var draws = ShotDraws.For(3, 2000);
        double sumLat = 0, sumAlong = 0, sqCalm = 0, sqWind = 0;
        foreach (var (d, s) in draws)
        {
            var a = ShotEngine.Shoot(calm, from, aim, 1, d, s, value: false).Landing;
            var b = ShotEngine.Shoot(windy, from, aim, 1, d, s, value: false).Landing;
            sumLat += b.Lat - a.Lat; sumAlong += b.Along - a.Along;
            sqCalm += a.DistanceTo(aim) * a.DistanceTo(aim); sqWind += b.DistanceTo(aim) * b.DistanceTo(aim);
        }
        Assert.InRange(sumLat / draws.Length, -0.3, 0.3);
        Assert.InRange(sumAlong / draws.Length, -0.3, 0.3);
        Assert.True(sqWind > sqCalm, "a misjudged wind adds spread");
    }

    [Fact]
    public void Into_a_strong_wind_a_long_shot_comes_up_short_when_the_club_runs_out()
    {
        var calm = Hole();
        var head = Hole(Wind(calm, WindSetting.Fixed(180, 25), new WindEffect { JudgeSd = 0 }));
        var from = new FramePoint(0, calm.Hole.GreenFrame.Along - (calm.Golfer.MaxCarry - 10));
        var a = ShotEngine.Shoot(calm, from, calm.Hole.GreenFrame, 1, 0, 0, value: false);
        var b = ShotEngine.Shoot(head, from, calm.Hole.GreenFrame, 1, 0, 0, value: false);
        Assert.True(a.Landing.Along - b.Landing.Along > 30, $"short by {a.Landing.Along - b.Landing.Along:0}");
    }

    static WindRose Rose()
    {
        var sectors = Enumerable.Range(0, 16).Select(_ => new List<double> { 0, 0, 0, 0, 0 }).ToList();
        sectors[4][1] = 0.6;    // E, 8–13 mph
        sectors[12][3] = 0.3;   // W, 19–25 mph
        return new WindRose { Calm = 0.1, Sectors = sectors };
    }

    [Fact]
    public void Across_the_year_each_shot_draws_a_wind_in_proportion_to_the_rose()
    {
        var c = Hole();
        var year = Wind(c, WindSetting.Year(Rose()));
        int calm = 0, east = 0, west = 0, n = 0;
        foreach (var (d, s) in ShotDraws.For(9, 4000))
        {
            var w = year.For(d, s); n++;
            if (w.Length < 1e-9) { calm++; continue; }
            // On this hole an east wind pushes right (+Lat), a west wind left.
            if (w.Lat > 0) { east++; Assert.InRange(w.Length, 8, 13); } else { west++; Assert.InRange(w.Length, 19, 25); }
        }
        Assert.InRange(calm / (double)n, 0.08, 0.12);
        Assert.InRange(east / (double)n, 0.57, 0.63);
        Assert.InRange(west / (double)n, 0.27, 0.33);
        // The same draws always get the same wind, so paired aims compare fairly.
        Assert.Equal(year.For(0.3, -1.2), year.For(0.3, -1.2));
    }

    [Fact]
    public void Prevailing_is_the_busiest_direction_at_its_usual_speed()
    {
        var p = WindSetting.Prevailing(Rose());
        Assert.Equal(WindMode.Fixed, p.Mode);
        Assert.Equal(90, p.FromDegrees, 6);
        Assert.Equal(10, p.Mph, 6);        // 8–13 band's middle, rounded
        Assert.Equal("from E 10 mph", p.Label);
        // Set the game's way: the game names where the wind blows TO.
        var game = WindSetting.Toward(0, 18, "H");
        Assert.Equal(180, game.FromDegrees, 6);
        Assert.Equal("toward N, H (18 mph)", game.Label);
        Assert.Equal("toward SE 12 mph", WindSetting.Toward(135, 12).Label);
        Assert.True(WindSetting.Fixed(200, 0).IsCalm);
    }

    [Fact]
    public void The_wind_rows_are_placeholders_read_as_percentages()
    {
        var sheet = AssumptionSheet.Load();
        var e = sheet.WindEffect();
        Assert.Equal(0.01, e.HeadPerMph, 9);
        Assert.Equal(0.005, e.TailPerMph, 9);
        Assert.Equal(0.0054, e.CrossPerMph, 9);        // the driver
        Assert.Equal(0.0085, e.ClubCrossPerMph!.Value, 9);
        Assert.Equal(0.25, e.JudgeSd, 9);
        Assert.All(sheet.Rows.Where(r => r.Group == "Wind"), r => Assert.True(r.IsPlaceholder));
        Assert.DoesNotContain(sheet.PlaceholdersFor("power", false), r => r.Group == "Wind");
        Assert.Contains(sheet.PlaceholdersFor("power", false, wind: true), r => r.Id == "wind.head");
    }
}
