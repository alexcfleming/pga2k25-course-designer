using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;

namespace Pga2K25.Tests;

/// <summary>7.1: trees and high ground stop shots in the simulator, at the drone clip's own flight height.</summary>
[Trait("Area", "HoleSim")]
public class HoleSimFlightTests
{
    static readonly FlightRule Solid = new(true, true, 0, 0.1);
    static readonly FramePoint Tee = new(0, 0), Far = new(0, 280);

    static TreeStand Stand(params SimTree[] trees) => TreeStand.Of(trees)!;
    static SimTree Broadleaf(double lat, double along, double scale = 1) => new(new FramePoint(lat, along), false, scale);
    static FlightEnd End(TreeStand? trees, FlightRule? rule = null, ITerrainModel? terrain = null, FramePoint? landing = null, bool fromTee = true, double a = 0.3, double b = -0.2) =>
        Flight.End(trees, rule ?? Solid, terrain, Tee, landing ?? Far, fromTee, a, b);

    /// <summary>Level ground with a wall of high ground across the hole.</summary>
    sealed class Ridge(double at, double heightFt) : ITerrainModel
    {
        public string Id => "ridge";
        public string Name => "Ridge";
        public double HeightFt(FramePoint p) => Math.Abs(p.Along - at) < 12 ? heightFt : 0;
        public FramePoint Slope(FramePoint p) => new(0, 0);
    }

    [Fact]
    public void Height_follows_the_drone_clips_curve()
    {
        foreach (double carry in new[] { 50.0, 100, 280 })
            foreach (var p in FlightShape.Curve(carry))
                Assert.Equal(p[1], FlightShape.ShareOfApex(p[0], carry), 6);
    }

    [Fact]
    public void A_crown_on_the_line_stops_the_ball_there_and_one_beside_or_below_it_does_not()
    {
        // A drive climbs through a crown's height about 35 to 55 yds out, and is far over it at 150.
        var hit = End(Stand(Broadleaf(0, 45)));
        Assert.Equal(FlightStop.Tree, hit.Stop);
        // It drops at the crown, a tenth of the way on to where it was going.
        Assert.InRange(hit.Landing.Along, 60, 72);
        Assert.Equal(0, hit.Landing.Lat, 9);
        Assert.Equal(new FlightEnd(Far, FlightStop.None), End(Stand(Broadleaf(6, 45))));
        Assert.Equal(new FlightEnd(Far, FlightStop.None), End(Stand(Broadleaf(0, 150))));
        // Dropping in, it meets a tree standing in front of its landing.
        Assert.Equal(FlightStop.Tree, End(Stand(Broadleaf(0, 272))).Stop);
        // The first tree met counts, whatever order they are listed in.
        Assert.Equal(hit.Landing, End(Stand(Broadleaf(0, 272), Broadleaf(0, 45))).Landing);
    }

    [Fact]
    public void Trees_beside_the_ball_and_under_short_shots_are_left_alone()
    {
        var landing = new FramePoint(0, 90);
        var beside = Stand(Broadleaf(0, 16, 1.2));
        Assert.Equal(FlightStop.None, End(beside, landing: landing, fromTee: false).Stop);
        Assert.Equal(FlightStop.Tree, End(Stand(Broadleaf(0, 24)), landing: landing, fromTee: false).Stop);
        Assert.Equal(FlightStop.None, End(Stand(Broadleaf(0, 22)), landing: new FramePoint(0, 28), fromTee: false).Stop);
    }

    [Fact]
    public void Some_balls_slip_through_a_crown_and_the_same_shot_always_does_the_same()
    {
        var stand = Stand(Broadleaf(0, 45)); var rule = Solid with { Through = 0.2 };
        var random = new Random(4);
        var draws = Enumerable.Range(0, 4000).Select(_ => (random.NextDouble(), random.NextDouble())).ToList();
        double through = draws.Count(d => End(stand, rule, a: d.Item1, b: d.Item2).Stop == FlightStop.None) / 4000.0;
        Assert.InRange(through, 0.17, 0.23);
        Assert.All(draws.Take(50), d => Assert.Equal(End(stand, rule, a: d.Item1, b: d.Item2), End(stand, rule, a: d.Item1, b: d.Item2)));
        // The plan's typical shot (no spread drawn) does what most shots do.
        Assert.Equal(FlightStop.Tree, End(stand, rule, a: 0, b: 0).Stop);
    }

    [Fact]
    public void High_ground_stops_a_shot_only_when_it_stands_above_the_flight()
    {
        var hit = End(null, terrain: new Ridge(60, 80));
        Assert.Equal(FlightStop.HighGround, hit.Stop);
        Assert.InRange(hit.Landing.Along, 48, 62);
        Assert.Equal(FlightStop.None, End(null, terrain: new Ridge(60, 20)).Stop);
        Assert.Equal(FlightStop.None, End(null, Solid with { HighGround = false }, new Ridge(60, 80)).Stop);
        Assert.Equal(FlightStop.None, End(null, terrain: FlatTerrain.Instance).Stop);
    }

    [Fact]
    public void A_tree_on_a_hill_reaches_higher()
    {
        var stand = Stand(Broadleaf(0, 100));
        Assert.Equal(FlightStop.None, End(stand).Stop);
        Assert.Equal(FlightStop.Tree, End(stand, terrain: new Ridge(100, 40)).Stop);
    }

    [Fact]
    public void Drives_and_approaches_drop_at_the_tree_and_no_trees_changes_nothing()
    {
        var c = StrategyFixtures.Open(); var player = StrategyFixtures.Driver.Profile;
        var rule = c.Ground with { Flight = Solid };
        for (int i = 0; i < 100; i++)
        {
            var r = new Random(i); double a = 3 * r.NextDouble() - 1.5, b = 3 * r.NextDouble() - 1.5;
            Assert.Equal(GeometryRun.Drive(c.Hole, c.Grid, c.Ground, player, 0, a, b), GeometryRun.Drive(c.Hole, c.Grid, rule, player, 0, a, b));
        }
        var wood = Planted(c.Hole, Stand(Enumerable.Range(-40, 81).Select(k => Broadleaf(k * 3, 45)).ToArray()));
        var (land, finish, stop) = GeometryRun.Fly(wood, c.Grid, rule, player, 0, 0.2, 0.1);
        Assert.Equal(FlightStop.Tree, stop);
        Assert.Equal(land, finish);
        Assert.InRange(finish.Along, 55, 80);
        // Without the rule (the golfer fit) the same trees don't matter.
        Assert.Equal(FlightStop.None, GeometryRun.Fly(wood, c.Grid, c.Ground, player, 0, 0.2, 0.1).Stop);

        var baseline = TableBaseline.LoadShipped("pga-tour-anchors"); var lies = AssumptionSheet.Load().Lies();
        var settings = new RunSettings { SamplesPerAim = 200, AimMin = -10, AimMax = 10, AimStep = 10 };
        var open = GeometryRun.Run(c.Hole, player, 1, rule, lies, baseline, settings);
        var shut = GeometryRun.Run(wood, player, 1, rule, lies, baseline, settings);
        Assert.All(open.Aims, a => Assert.Equal(0, a.TreeShare));
        Assert.All(shut.Aims, a => Assert.True(a.TreeShare > 0.95));
        Assert.True(shut.Best.ExpectedStrokes > open.Best.ExpectedStrokes + 0.3);
        Assert.Contains(shut.Notes, n => n.StartsWith("Trees can stop a shot", StringComparison.Ordinal));
        Assert.DoesNotContain(open.Notes, n => n.StartsWith("Trees", StringComparison.Ordinal));
    }

    static HoleModel Planted(HoleModel m, TreeStand trees) => new()
    {
        CourseName = m.CourseName, Stamp = m.Stamp, Number = m.Number, Par = m.Par, Tees = m.Tees, TeeIndex = m.TeeIndex, Frame = m.Frame, Green = m.Green,
        GreenFrame = m.GreenFrame, Pins = m.Pins, AimMarker = m.AimMarker, AimFrame = m.AimFrame, HasAimMarker = m.HasAimMarker, Route = m.Route,
        Widths = m.Widths, GreenDepthYards = m.GreenDepthYards, GreenFrontYards = m.GreenFrontYards, GreenBackYards = m.GreenBackYards,
        Hazards = m.Hazards, UnknownSurfaces = m.UnknownSurfaces, Treatments = m.Treatments, Grid = m.Grid, Settings = m.Settings,
        GreenSpeed = m.GreenSpeed, HeightStamps = m.HeightStamps, SurfaceSignatures = m.SurfaceSignatures, Trees = trees,
    };

    [Fact]
    public void Edited_surfaces_keep_the_trees()
    {
        var c = StrategyFixtures.Open(); var stand = Stand(Broadleaf(0, 45));
        Assert.Same(stand, Planted(c.Hole, stand).WithGrid(c.Grid).Trees);
    }

    [Fact]
    public void The_sheet_turns_the_rule_on_for_a_course_and_off_for_the_golfer_fit()
    {
        var sheet = AssumptionSheet.Load();
        Assert.Null(sheet.GroundRules(0.06).Flight);
        Assert.Equal(new FlightRule(true, true, 0.2, 0.1), sheet.GroundRules(0.06, new List<CourseSetting>()).Flight);
        sheet["flight.trees"].Value = "No";
        Assert.False(sheet.GroundRules(0.06, new List<CourseSetting>()).Flight!.Trees);
        Assert.All(new[] { "flight.trees", "flight.crown", "flight.ground" }, id => Assert.Equal(SourceTag.Placeholder, sheet[id].Source));
    }
}
