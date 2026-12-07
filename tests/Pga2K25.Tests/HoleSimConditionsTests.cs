using Pga2K25.HoleSim;

namespace Pga2K25.Tests;

/// <summary>5.1: firmness and speed sliders, the first bounce's kick, sloped lies and the wind curve.</summary>
[Trait("Area", "HoleSim")]
public class HoleSimConditionsTests
{
    static readonly Lazy<TableBaseline> Anchors = new(() => TableBaseline.LoadShipped("pga-tour-anchors"));
    static readonly Lazy<AssumptionSheet> Sheet = new(() => AssumptionSheet.Load());
    static readonly Lazy<PuttingModel> Putter = new(() => PuttingModel.Create(10.3, Anchors.Value, Sheet.Value.Putting()));

    static ShotContext Hole(ITerrainModel? terrain = null) =>
        GolferCalibration.Synthetic(Anchors.Value, Putter.Value, Sheet.Value.GroundRules(Putter.Value.Friction), Sheet.Value.ShotRules(), Sheet.Value.Lies(), new GolferParams(), terrain);

    static List<CourseSetting> Course(params (string Key, double Value)[] s) => s.Select(x => new CourseSetting(x.Key, x.Value)).ToList();

    /// <summary>A plane: rise (fraction) to the right of the hole and along it.</summary>
    sealed class Plane(double right, double along) : ITerrainModel
    {
        public string Id => "plane";
        public string Name => "Plane";
        public double HeightFt(FramePoint p) => (right * p.Lat + along * p.Along) * 3;
        public FramePoint Slope(FramePoint p) => new(right, along);
    }

    [Fact]
    public void The_games_default_and_the_middle_of_a_slider_play_as_the_ground_rows()
    {
        var plain = Sheet.Value.GroundRules(0.06);
        foreach (var course in new[] { Course(), Course(("fairwayFirmness", 0.5), ("fairwaySpeed", 0.5), ("greenFirmness", -1)) })
        {
            var t = Sheet.Value.GroundRules(0.06, course);
            foreach (var (g, p) in plain.ByGround)
            {
                Assert.Equal(p.Friction, t.For(g).Friction, 9);
                Assert.Equal(p.HopMetres, t.For(g).HopMetres, 9);
                Assert.Equal(p.Kept, t.For(g).Kept, 9);
                Assert.Equal(Sheet.Value.ConditionEffect().KickDegrees, t.For(g).KickDegrees, 9);
            }
        }
        Assert.Equal(0, plain.For(Ground.Fairway).KickDegrees);   // the golfer fit's rules never kick
    }

    [Fact]
    public void Firm_ground_hops_further_and_fast_ground_rolls_with_less_friction()
    {
        var plain = Sheet.Value.GroundRules(0.06).For(Ground.Fairway);
        var firm = Sheet.Value.GroundRules(0.06, Course(("fairwayFirmness", 1), ("fairwaySpeed", 1))).For(Ground.Fairway);
        var soft = Sheet.Value.GroundRules(0.06, Course(("fairwayFirmness", 0), ("fairwaySpeed", 0))).For(Ground.Fairway);
        Assert.Equal(plain.HopMetres * 1.4, firm.HopMetres, 9);
        Assert.Equal(plain.HopMetres * 0.6, soft.HopMetres, 9);
        Assert.True(firm.Kept <= 1 && soft.Kept < plain.Kept);
        Assert.Equal(plain.Friction * 0.7, firm.Friction, 9);
        Assert.Equal(plain.Friction * 1.3, soft.Friction, 9);
        Assert.True(firm.KickDegrees > soft.KickDegrees);
        // The green's friction stays with the Stimp reading; only its bounce follows the firmness slider.
        var green = Sheet.Value.GroundRules(0.06, Course(("greenFirmness", 1))).For(Ground.Green);
        Assert.Equal(0.06, green.Friction, 9);
        Assert.True(green.HopMetres > Sheet.Value.GroundRules(0.06).For(Ground.Green).HopMetres);
    }

    /// <summary>A fairway spot on the calibration hole with plenty of fairway ahead.</summary>
    static FramePoint FairwaySpot(ShotContext c)
    {
        for (double a = 20; a < 400; a += 2)
        {
            var p = new FramePoint(0, a);
            if (c.Grid.At(p) == Ground.Fairway && c.Grid.At(p + new FramePoint(0, 60)) == Ground.Fairway) return p;
        }
        throw new InvalidOperationException("no fairway on the calibration hole");
    }

    [Fact]
    public void A_drive_runs_further_on_a_firm_fast_fairway()
    {
        var c = Hole(); var land = FairwaySpot(c); var on = new FramePoint(0, 1);
        double Run(GroundTable t) => GeometryRun.Roll(c.Grid, t, land, on, t.LandingSpeed).Along - land.Along;
        double soft = Run(Sheet.Value.GroundRules(0.06, Course(("fairwayFirmness", 0), ("fairwaySpeed", 0))));
        double mid = Run(Sheet.Value.GroundRules(0.06, Course()));
        double firm = Run(Sheet.Value.GroundRules(0.06, Course(("fairwayFirmness", 1), ("fairwaySpeed", 1))));
        Assert.True(soft < mid && mid < firm, $"soft {soft:0.0}, middle {mid:0.0}, firm {firm:0.0}");
    }

    [Fact]
    public void The_first_bounce_kicks_off_line_the_same_way_every_time()
    {
        var c = Hole(); var land = FairwaySpot(c); var on = new FramePoint(0, 1);
        var kick = Sheet.Value.GroundRules(0.06, Course()); var straight = Sheet.Value.GroundRules(0.06);
        var sides = Enumerable.Range(0, 200).Select(i =>
        {
            var at = land + new FramePoint(i * 0.013, i * 0.071);
            var a = GeometryRun.Roll(c.Grid, kick, at, on, kick.LandingSpeed);
            Assert.Equal(a, GeometryRun.Roll(c.Grid, kick, at, on, kick.LandingSpeed));             // repeatable
            Assert.Equal(at.Lat, GeometryRun.Roll(c.Grid, straight, at, on, straight.LandingSpeed).Lat, 9);   // no kick: on line
            return a.Lat - at.Lat;
        }).ToList();
        double sd = Math.Sqrt(sides.Average(s => s * s));
        Assert.InRange(sd, 0.3, 5);   // 3° on a roll of some 20-40 yds is about 1-2 yds
        // A chip landing softly isn't kicked.
        var chip = GeometryRun.Roll(c.Grid, kick, land, on, 2);
        Assert.Equal(land.Lat, chip.Lat, 9);
    }

    [Fact]
    public void Sloped_lies_follow_the_rows()
    {
        var r = Sheet.Value.ShotRules();
        Assert.Equal((1.0, 0.0, 0.0), r.SlopeLie(0, 0));
        var (spread, carry, pull) = r.SlopeLie(0.1, 0);
        Assert.Equal(1.25, spread, 9); Assert.True(carry < 0); Assert.Equal(0, pull, 9);   // uphill: shorter
        Assert.True(r.SlopeLie(-0.1, 0).Carry > 0);                                       // downhill: longer
        Assert.True(r.SlopeLie(0, 0.1).Pull < 0);                                         // ball above the feet: left
        Assert.True(r.SlopeLie(0, -0.1).Pull > 0);                                        // below: right
        Assert.Equal(new ShotRules().SlopeLie(0.2, 0.2), (1.0, 0.0, 0.0));                // the defaults leave lies flat
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void A_ball_above_the_feet_spreads_the_shot_but_the_golfer_allows_for_the_pull()
    {
        (double Mean, double Sd) Sides(ITerrainModel? t)
        {
            // The calibration hole tilts only its green; give the fairway the plane too.
            var h = Hole();
            var c = new ShotContext
            {
                Hole = h.Hole, Grid = h.Grid, Ground = h.Ground, Terrain = new CompositeTerrain(h.Green, t), Golfer = h.Golfer, Rules = h.Rules,
                Baseline = h.Baseline, Lies = h.Lies, Putting = h.Putting, Green = h.Green,
            };
            var pin = c.Hole.Pins[0].Frame; var from = new FramePoint(0, pin.Along - 150);
            var draws = ShotDraws.For(11, 800);
            var side = draws.Select(d => ShotEngine.Shoot(c, from, pin, 1, d.Distance, d.Side, value: false).Landing.Lat - pin.Lat).ToList();
            double m = side.Average();
            return (m, Math.Sqrt(side.Average(s => (s - m) * (s - m))));
        }
        var flat = Sides(null); var hanging = Sides(new Plane(0.1, 0));
        Assert.True(hanging.Sd > flat.Sd * 1.15, $"side SD flat {flat.Sd:0.0}, ball above the feet {hanging.Sd:0.0}");
        Assert.True(Math.Abs(hanging.Mean - flat.Mean) < 1.5, $"mean side flat {flat.Mean:0.0}, ball above the feet {hanging.Mean:0.0}");
    }

    [Fact]
    public void The_wind_curve_holds_the_rates_at_its_speed_and_grows_past_it()
    {
        var into = new FramePoint(0, 1); var line = new WindEffect(); var curve = new WindEffect { Exponent = 1.3, RefMph = 10 };
        Assert.Equal(line.Push(new FramePoint(0, -10), into, 200).Carry, curve.Push(new FramePoint(0, -10), into, 200).Carry, 9);
        Assert.Equal(2 * line.Push(new FramePoint(0, -10), into, 200).Carry, line.Push(new FramePoint(0, -20), into, 200).Carry, 9);
        Assert.True(curve.Push(new FramePoint(0, -20), into, 200).Carry < 2 * curve.Push(new FramePoint(0, -10), into, 200).Carry);   // more lost
        Assert.True(curve.Push(new FramePoint(0, -5), into, 200).Carry > 0.5 * curve.Push(new FramePoint(0, -10), into, 200).Carry);   // less lost
    }

    [Fact]
    public void Short_shots_feel_less_wind()
    {
        var e = new WindEffect { ShortYards = 100, ShortShare = 0.6 };
        Assert.Equal(1, e.Scale(10, 150), 9);
        Assert.Equal(1, e.Scale(10, 100), 9);
        Assert.Equal(0.8, e.Scale(10, 50), 9);
        Assert.Equal(0.6, e.Scale(10, 0), 9);
    }

    [Fact]
    public void Head_wind_readings_set_the_rate_and_the_curve()
    {
        // Readings made from a known curve: 1.2% per mph at 10 mph, power 1.4.
        double Lost(double mph) => 0.012 * mph * Math.Pow(mph / 10, 0.4);
        var fit = WindEffect.FitHead([(5, Lost(5)), (10, Lost(10)), (18, Lost(18)), (25, Lost(25))], 10)!.Value;
        Assert.Equal(0.012, fit.HeadPerMph, 6); Assert.Equal(1.4, fit.Exponent, 6);
        Assert.Equal((0.01, 1.0), WindEffect.FitHead([(10, 0.1)], 10));
        Assert.Null(WindEffect.FitHead([], 10));

        var sheet = AssumptionSheet.Load();
        Assert.Null(sheet.WindFit());                                           // shipped: not read yet
        var mph = sheet["wind.game"].Numbers;
        sheet["wind.readings"].Value = string.Join(", ", mph.Select(m => (Lost(m) * 100).ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
        var e = sheet.WindEffect();
        Assert.Equal(0.012, e.HeadPerMph, 6); Assert.Equal(1.4, e.Exponent, 6);
    }
}
