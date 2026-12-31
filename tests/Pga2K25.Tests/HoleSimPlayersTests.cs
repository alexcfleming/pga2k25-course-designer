using Pga2K25.CourseCard;
using Pga2K25.HoleSim;

namespace Pga2K25.Tests;

/// <summary>The two players: Normal's own bag, misses, roll and reach (a good amateur, 70 to 83), and Power Drive as the fitted golfer.</summary>
[Trait("Area", "HoleSim")]
public class HoleSimPlayersTests
{
    static readonly Lazy<(AssumptionSheet Sheet, ShotContext Fitted)> Calibration = new(() =>
    {
        var sheet = AssumptionSheet.Load(); var baseline = TableBaseline.LoadShipped(sheet.BaselineId);
        var putting = PuttingModel.Create(10.3, baseline, sheet.Putting()); var ground = sheet.GroundRules(putting.Friction);
        var fit = GolferCalibration.Fit(baseline, putting, ground, sheet.ShotRules(), sheet.Lies(), sheet.GolferStart());
        return (sheet, GolferCalibration.Synthetic(baseline, putting, ground, sheet.ShotRules(), sheet.Lies(), fit.Golfer));
    });

    static (double Greens, double MedianMiss) From(ShotContext c, double yards, HoleSim.Ground lie)
    {
        var pin = c.Hole.Pins[0].Frame;
        var r = ApproachSim.Run(c, new FramePoint(0, pin.Along - yards), pin, 1, 3000, lieOverride: lie);
        var miss = r.Shots.Select(s => s.Finish.DistanceTo(pin) / yards).Order().ToList();
        return (r.GreenHit, miss[miss.Count / 2]);
    }

    [Fact]
    public void Normal_hits_the_greens_golfers_who_score_70_to_83_hit()
    {
        var (sheet, fitted) = Calibration.Value;
        var normal = fitted.ForPlayer(sheet, "normal");
        // Broadie 2008, 100 to 150 yds: 63% of greens and a median miss of 8.7% from the fairway; 53% and 10.4% from the rough.
        var fairway = From(normal, 125, HoleSim.Ground.Fairway); var rough = From(normal, 125, HoleSim.Ground.Rough);
        Assert.InRange(fairway.Greens, 0.58, 0.69); Assert.InRange(fairway.MedianMiss, 0.07, 0.10);
        Assert.InRange(rough.Greens, 0.48, 0.59); Assert.InRange(rough.MedianMiss, 0.085, 0.12);
        // Tour players, whom Power Drive's golfer is fitted to: 85% from the fairway.
        Assert.InRange(From(fitted.ForPlayer(sheet, "power"), 125, HoleSim.Ground.Fairway).Greens, 0.8, 0.95);
        // 20 to 60 yds: 93% and 13.8%.
        var pitch = From(normal, 40, HoleSim.Ground.Fairway);
        Assert.InRange(pitch.Greens, 0.88, 1); Assert.InRange(pitch.MedianMiss, 0.10, 0.17);
    }

    [Fact]
    public void Each_players_context_is_built_once_and_the_fitted_golfer_is_always_within_reach()
    {
        var (sheet, fitted) = Calibration.Value;
        var normal = fitted.ForPlayer(sheet, "normal");
        Assert.Same(normal, fitted.ForPlayer(sheet, "normal"));
        Assert.Same(normal, normal.ForPlayer(sheet, "normal"));
        Assert.Same(fitted, normal.ForPlayer(sheet, "power"));
        Assert.Same(fitted.PuttingMaps, normal.PuttingMaps);      // both putt alike
        Assert.NotSame(fitted.HeatMaps, normal.HeatMaps);
        Assert.Equal(sheet.Reach("normal"), normal.Golfer.MaxCarry);
        Assert.Null(fitted.Golfer.Misses);

        // In a wind too, and an edited row makes a new golfer.
        var windy = normal.WithWind(new ShotWind(WindSetting.Fixed(90, 10), new CourseFormat.Vec2(0, 1), sheet.WindEffect()));
        Assert.NotNull(windy.Golfer.Misses);
        Assert.Null(windy.ForPlayer(sheet, "power").Golfer.Misses);
        Assert.False(windy.ForPlayer(sheet, "power").Wind.IsCalm);
        var edited = AssumptionSheet.Load();
        Assert.Null(edited["player.normal.bag.rough"].TrySet("1.5", DateTime.UtcNow));
        Assert.Equal(1.5, fitted.ForPlayer(edited, "normal").Golfer.RoughMult);
    }

    [Fact]
    public void A_strategy_condition_plays_its_own_players_shots()
    {
        var (sheet, fitted) = Calibration.Value;
        var hole = new StrategyHole { Model = fitted.Hole, Context = fitted, Sheet = sheet, Ground = fitted.Ground };
        StrategyCondition Cond(string player, WindSetting wind) => new(player, player, player, 0, wind);
        foreach (var wind in new[] { WindSetting.Calm, WindSetting.Fixed(90, 10) })
        {
            Assert.Null(hole.In(Cond("power", wind)).Golfer.Misses);
            Assert.NotNull(hole.In(Cond("normal", wind)).Golfer.Misses);
            Assert.Equal(wind.IsCalm, hole.In(Cond("normal", wind)).Wind.IsCalm);
        }
    }

    [Fact]
    public void A_split_miss_keeps_its_order_and_its_two_sides()
    {
        Assert.Equal(1.3 * 9, SplitMiss.Of(1.3, 9, 9));
        double last = double.NegativeInfinity;
        for (double z = -4; z <= 4; z += 0.05) { double y = SplitMiss.Of(z, 20, 8); Assert.True(y > last); last = y; }
        var draws = ShotDraws.For(3, 40000).Select(d => SplitMiss.Of(d.Distance, 20, 8)).ToList();
        Assert.InRange(draws.Count(y => y < 0) / 40000.0, 20 / 28.0 - 0.01, 20 / 28.0 + 0.01);
        Assert.InRange(Math.Sqrt(draws.Where(y => y < 0).Average(y => y * y)), 19.5, 20.5);
        Assert.InRange(Math.Sqrt(draws.Where(y => y > 0).Average(y => y * y)), 7.8, 8.2);
        Assert.Equal(1.234, SplitMiss.Inverse(SplitMiss.Phi(1.234)), 4);
    }

    [Theory]
    [InlineData("power", 31, 24, 15)]
    [InlineData("normal", 21, 16, 10)]
    public void Tee_clubs_roll_their_own_distance_on_a_plain_fairway(string player, double driver, double wood, double iron)
    {
        var (sheet, c) = Calibration.Value;
        var rolls = sheet.TeeClubs(player).Select(t =>
        {
            var land = new FramePoint(0, 250);
            return GeometryRun.Roll(c.Grid, c.Ground, land, new FramePoint(0, 1), c.Ground.LandingSpeed, null, t.Profile.RollShare).Along - 250;
        }).ToList();
        Assert.Equal(driver, rolls[0], 0.8); Assert.Equal(wood, rolls[1], 0.8); Assert.Equal(iron, rolls[2], 0.8);
    }

    [Fact]
    public void Power_drives_driver_is_unchanged()
    {
        var p = AssumptionSheet.Load().Profile("power");
        Assert.Equal((320, 10, 15, 1, 0.5), (p.Carry, p.CarrySd, p.SideSd, p.RollShare, p.ShortShare));
        Assert.Equal(320 + 0.7 * 10, p.CarryFor(0.7), 9);
    }

    [Fact]
    public void A_cross_wind_moves_the_other_clubs_more_for_their_length_than_the_driver()
    {
        var e = AssumptionSheet.Load().WindEffect(); var across = new FramePoint(10, 0); var up = new FramePoint(0, 1);
        Assert.Equal(14, e.Push(across, up, 260, driver: true).Side, 0.1);
        Assert.Equal(14.6, e.Push(across, up, 172).Side, 0.1);
        Assert.Equal(20, e.Push(across, up, 234).Side, 0.2);
        Assert.Equal(e.Push(new FramePoint(0, -10), up, 200).Carry, e.Push(new FramePoint(0, -10), up, 200, driver: true).Carry);   // head wind alike
    }

    [Fact]
    public void One_bag_feeds_the_card_the_playthrough_and_the_simulator()
    {
        var sheet = AssumptionSheet.Load();
        Assert.Equal(VarietyGolfer.Clubs, ClubBag.Normal.Select(c => c.Short));
        Assert.Equal(VarietyGolfer.Clubs, ClubBag.Power.Select(c => c.Short));
        foreach (var (player, golfer) in new[] { ("power", VarietyGolfer.Power), ("normal", VarietyGolfer.Normal) })
        {
            Assert.Equal((int)sheet.Profile(player).Carry, golfer.CarryYards);
            Assert.Equal((int)sheet.Reach(player), golfer.ReachYards);
        }
        var tee = sheet.TeeClubs("normal"); var roll = sheet["player.normal.roll"].Numbers;
        foreach (var (club, at, k) in new[] { ("Dr", 0, 0), ("3W", 1, 1), ("5i", 2, 2) })
        {
            var own = ClubBag.Normal.First(c => c.Short == club);
            Assert.Equal(tee[at].Profile.Carry, own.Carry); Assert.Equal(own.Carry + roll[k], own.Total);
        }
        var carries = sheet["player.normal.bag.carry"].Numbers;
        foreach (var c in ClubBag.Normal.Where(c => c.Short is not ("Dr" or "5W" or "3H"))) Assert.Contains(c.Carry, carries);
        Assert.Equal("7-iron", ClubBag.NameFor(170, "normal")); Assert.Equal("9-iron", ClubBag.NameFor(163, "power"));
        Assert.Equal("Driver", ClubBag.NameFor(300, "power")); Assert.Equal("Lob wedge", ClubBag.NameFor(30, "normal"));
    }

    [Fact]
    public void A_default_confirmed_as_it_stood_gives_way_to_a_newer_default_but_your_own_number_stays()
    {
        var path = Path.Combine(Path.GetTempPath(), $"holesim-priors-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, """
                { "version": 1, "rows": {
                  "player.normal.carry": { "value": "270", "source": "PLACEHOLDER", "confirmedAt": "2026-12-01T09:00:00Z" },
                  "player.normal.sideSd": { "value": "17", "source": "ALEX", "confirmedAt": "2026-12-01T09:00:00Z" },
                  "player.normal.roll": { "value": "20, 12", "source": "ALEX", "confirmedAt": "2026-12-01T09:00:00Z" } } }
                """);
            var sheet = AssumptionSheet.Load(path);
            Assert.Equal("260", sheet["player.normal.carry"].Value);
            Assert.Equal(SourceTag.Placeholder, sheet["player.normal.carry"].Source);
            Assert.Equal(("17", SourceTag.Prior), (sheet["player.normal.sideSd"].Value, sheet["player.normal.sideSd"].Source));
            Assert.Equal("21, 16, 10", sheet["player.normal.roll"].Value);   // a list of another length isn't this row's
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void The_3d_page_gets_the_simulators_own_flight()
    {
        var root = System.Text.Json.JsonDocument.Parse(FlightShape.Json).RootElement;
        Assert.Equal(FlightShape.FullApexMetres, root.GetProperty("apex").EnumerateArray().Last().GetDouble());
        Assert.Equal(FlightShape.FullCurve.Length * 2, root.GetProperty("full").GetArrayLength());
        Assert.Equal(root.GetProperty("full").GetArrayLength(), root.GetProperty("pitch").GetArrayLength());
        Assert.Equal(root.GetProperty("yards").GetArrayLength(), root.GetProperty("apex").GetArrayLength());
    }
}
