using Pga2K25.HoleSim;

namespace Pga2K25.Tests;

/// <summary>4.6: line grading — bands, lines, the single-ideal-line flag, and the game's wind directions.</summary>
[Trait("Area", "HoleSim")]
public class HoleSimLineTests
{
    static readonly Lazy<TableBaseline> Anchors = new(() => TableBaseline.LoadShipped("pga-tour-anchors"));
    static readonly Lazy<AssumptionSheet> Sheet = new(() => AssumptionSheet.Load());
    static readonly Lazy<PuttingModel> Putter = new(() => PuttingModel.Create(10.3, Anchors.Value, Sheet.Value.Putting()));

    static ShotContext Hole() =>
        GolferCalibration.Synthetic(Anchors.Value, Putter.Value, Sheet.Value.GroundRules(Putter.Value.Friction), Sheet.Value.ShotRules(), Sheet.Value.Lies(), new GolferParams());

    static LineCandidate C(double aim, double expected, string club = "Driver", double ci = 0.005) =>
        new(club, new FramePoint(aim, 0), new FramePoint(aim, 300), expected, ci, new double[Grounds.All.Count], []);

    [Fact]
    public void Costs_fall_into_the_five_bands()
    {
        Assert.Equal(LineBand.Best, LineBands.Of(0.03));
        Assert.Equal(LineBand.Good, LineBands.Of(0.10));
        Assert.Equal(LineBand.Questionable, LineBands.Of(0.2));
        Assert.Equal(LineBand.Costly, LineBands.Of(0.45));
        Assert.Equal(LineBand.BigMistake, LineBands.Of(0.9));
        Assert.Equal("Big mistake", LineBands.Name(LineBand.BigMistake));
    }

    [Fact]
    public void One_line_with_everything_else_far_behind_is_a_single_ideal_line()
    {
        var best = C(0, 4.00);
        var g = new LineGrade("Tee shot", "calm", 1, [C(-10, 4.05), best, C(10, 4.40), C(20, 4.60)],
            [new GradedLine("A", "Driver", [best], best, 0)]);
        Assert.True(g.Viable(g.Candidates[0]));
        Assert.False(g.Viable(g.Candidates[2]));
        Assert.Equal(0.40, g.NextBestCost!.Value, 6);
        Assert.True(g.SingleIdealLine);

        // The next play only 0.2 behind: one line, but not a single ideal line.
        var close = g with { Candidates = [best, C(10, 4.20)] };
        Assert.False(close.SingleIdealLine);
        // Every aim viable: forgiving, not a single line.
        var forgiving = g with { Candidates = [best, C(10, 4.05)] };
        Assert.Null(forgiving.NextBestCost);
        Assert.False(forgiving.SingleIdealLine);
    }

    [Fact]
    public void A_cost_within_the_runs_own_noise_still_counts_as_viable()
    {
        var g = new LineGrade("Tee shot", "calm", 1, [C(0, 4.00), C(10, 4.17, ci: 0.03)], []);
        Assert.True(g.Viable(g.Candidates[1]));                       // 0.17 − 0.03 ≤ 0.15
        Assert.Equal(LineBand.Good, g.Band(g.Candidates[1]));
    }

    [Fact]
    public void Tee_lines_are_runs_of_neighbouring_viable_aims_per_club_lettered_from_the_cheapest()
    {
        var c = Hole();
        var clubs = new List<(string, PlayerProfile)> { ("Driver", new PlayerProfile("power", "Power Drive", 300, 10, 15)), ("5-iron", new PlayerProfile("power", "Power Drive", 220, 8, 10)) };
        var g = LineGrading.TeeShots(c.Hole, clubs, 1, c.Ground, c.Lies, c.Baseline, new RunSettings { SamplesPerAim = 400, AimMin = -40, AimMax = 40 }, null, null, "calm");
        Assert.Equal(34, g.Candidates.Count);
        Assert.NotEmpty(g.Lines);
        Assert.Equal("A", g.Lines[0].Letter);
        Assert.Equal(0, g.Lines[0].Cost, 9);
        Assert.True(g.Lines.Zip(g.Lines.Skip(1)).All(p => p.First.Cost <= p.Second.Cost));
        foreach (var line in g.Lines)
        {
            Assert.All(line.Members, m => Assert.Equal(line.Club, m.Club));
            Assert.All(line.Members, m => Assert.True(g.Viable(m)));
            var aims = line.Members.Select(m => m.Offset.Lat).OrderBy(a => a).ToList();
            Assert.True(aims.Zip(aims.Skip(1)).All(p => Math.Abs(p.Second - p.First - 5) < 1e-9), "a line's aims are neighbours");
        }
        // The calibration fairway is straight and centred: the driver's best line straddles the middle.
        var driver = g.Lines.First(l => l.Club == "Driver");
        Assert.InRange(driver.Best.Offset.Lat, -10, 10);
        Assert.Contains("Driver", LineGrading.Describe(driver, tee: true));
    }

    [Fact]
    public void Approach_lines_group_touching_aims_round_the_pin()
    {
        var c = Hole();
        var from = new FramePoint(0, c.Hole.GreenFrame.Along - 150);
        var g = LineGrading.Approach(c, from, 1, false, "calm", n: 120);
        Assert.Equal(81, g.Candidates.Count);                          // 9 × 9 aims, 5 yds apart
        var a = g.Lines[0];
        Assert.InRange(a.Best.Offset.Length, 0, 11);                  // round the pin on a round green
        Assert.Equal(0, a.Best.Ci95, 9);                              // the best aim's difference from itself
        Assert.All(g.Lines.SelectMany(l => l.Members), m => Assert.True(g.Viable(m)));
        Assert.Equal(g.Candidates.Count(g.Viable), g.Lines.Sum(l => l.Members.Count));
    }

    [Fact]
    public void The_game_wind_sweep_blows_toward_each_of_eight_directions()
    {
        var sweep = LineGrading.GameWindSweep(18, "H");
        Assert.Equal(8, sweep.Count);
        Assert.Equal("toward N, H (18 mph)", sweep[0].Label);
        Assert.Equal(180, sweep[0].FromDegrees, 6);
        Assert.Equal(90, sweep[2].TowardDegrees, 6);
        Assert.Equal(18, Sheet.Value.GameWindMph("H"), 6);
        Assert.Equal(["Driver", "3-wood", "5-iron"], Sheet.Value.TeeClubs("power").Select(t => t.Club));
        Assert.True(Sheet.Value["player.power.3wood"].IsPlaceholder);
        Assert.DoesNotContain(Sheet.Value.PlaceholdersFor("power", false), r => r.Id == "player.power.3wood");
    }
}
