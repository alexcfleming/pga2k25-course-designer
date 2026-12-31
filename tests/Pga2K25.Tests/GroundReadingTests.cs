using Pga2K25.StrategySheet;
using Xunit;

namespace Pga2K25.Tests;

/// <summary>The rules that turn measured ground into the sheets' handwritten notes.</summary>
[Trait("Area", "HoleSim")]
public class GroundReadingTests
{
    static List<(double, double)> Line(params double[] ft) => ft.Select((v, i) => (i * 50.0, v)).ToList();

    [Fact]
    public void A_dip_on_the_way_is_told_before_the_climb_out_of_it()
        => Assert.Equal(("Ground drops 29 ft by 100 yds,\nthen climbs back to tee level", 100.0), GroundReading.Profile(Line(0, -21, -29, -24, -20, -4, -1)));

    [Fact]
    public void A_ridge_an_uphill_a_downhill_and_level_ground()
    {
        Assert.Equal("Ground climbs 25 ft by 100 yds,\nthen falls 40 ft to the green", GroundReading.Profile(Line(0, 10, 25, 5, -15))!.Value.Text);
        Assert.Equal("Uphill: the green is\n18 ft above the tee", GroundReading.Profile(Line(0, 4, 9, 18))!.Value.Text);
        Assert.Equal("Downhill: the green is\n31 ft below the tee", GroundReading.Profile(Line(0, -4, -19, -31))!.Value.Text);
        Assert.Null(GroundReading.Profile(Line(0, 4, -4, 6, 2)));
    }

    [Fact]
    public void The_whole_fairway_leans_only_when_all_of_it_does()
    {
        Assert.Equal("Whole fairway falls left to right.\nShape it right to left to hold it.", GroundReading.Lean([(180, 5), (200, 6), (220, 8)])!.Value.Text);
        Assert.Equal("Fairway falls right to left\nfrom 200 to 240 yds", GroundReading.Lean([(180, 5), (200, -4), (220, -6), (240, -3), (260, 0)])!.Value.Text);
        Assert.Null(GroundReading.Lean([(180, 1), (200, -1), (220, 2)]));
        Assert.Null(GroundReading.Lean([(180, 5), (200, -4), (220, 5)]));   // rolls about, one slab at a time
    }

    [Fact]
    public void A_notch_in_one_edge_is_a_cut_and_a_fairway_that_only_moves_over_is_not()
    {
        FairwayStation S(double along, double l, double r) => new(along, l, r);
        var cut = GroundReading.Cut([S(180, -15, 20), S(200, -14, 25), S(220, 2, 30), S(240, 14, 45), S(260, 12, 48), S(280, 0, 45), S(290, 1, 40)])!.Value;
        Assert.True(cut.FromLeft);
        Assert.Equal((240.0, 260.0, 240.0), (cut.From, cut.To, cut.At));
        Assert.Null(GroundReading.Cut([S(180, -20, 20), S(200, -10, 30), S(220, 0, 40), S(240, 10, 50)]));
        Assert.False(GroundReading.Cut([S(180, -20, 20), S(200, -20, 20), S(220, -20, 2), S(240, -20, 20)])!.Value.FromLeft);
    }

    static List<(double, double)> Round(double lng, double right, double shrt, double left) =>
        Enumerable.Range(0, 24).Select(i => i * 15.0).Select(b => (b, new[] { lng, right, shrt, left }[GroundReading.SideOf(b)])).ToList();

    [Fact]
    public void Misses_run_off_the_sides_that_fall_and_a_bank_stands_on_the_side_that_rises()
    {
        Assert.Equal("Long or right falls\naway 4 to 6 ft", GroundReading.RunOff(Round(4, 6, 1, -2))!.Value.Text);
        Assert.Equal("Green sits up: every side\nfalls away 5 ft", GroundReading.RunOff(Round(5, 5, 5, 5))!.Value.Text);
        Assert.Null(GroundReading.RunOff(Round(2, 1, 0, 2.9)));
        var bank = GroundReading.Bank(Round(0, -4, 1, 3.4))!.Value;
        Assert.Equal("High bank left. Ground\nrises 3 ft in 15 yds", bank.Text);
        Assert.Equal(3, GroundReading.SideOf(bank.At));
        Assert.Null(GroundReading.Bank(Round(1, 1, 1, 1)));
    }

    [Theory]
    [InlineData(-20, 25, "short right")]
    [InlineData(0, -22, "left of the green")]
    [InlineData(-22, 0, "in front of the green")]
    [InlineData(22, 3, "behind the green")]
    [InlineData(4, 10, "right of the green")]
    public void Hazards_are_placed_against_the_green(double past, double right, string where) => Assert.Equal(where, GroundReading.BesideGreen(past, right, 17, 15));
}
