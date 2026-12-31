using System.Text.Json;
using Pga2K25.HoleSim;

namespace Pga2K25.Tests;

/// <summary>Where a shot lands played many times: the outlines the playthrough and the 3D view draw.</summary>
[Trait("Area", "HoleSim")]
public class LandingPatternTests
{
    static bool Inside(IReadOnlyList<FramePoint> ring, FramePoint p)
    {
        bool c = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            if ((ring[i].Along > p.Along) != (ring[j].Along > p.Along) && p.Lat < (ring[j].Lat - ring[i].Lat) * (p.Along - ring[i].Along) / (ring[j].Along - ring[i].Along) + ring[i].Lat) c = !c;
        return c;
    }

    [Fact]
    public void The_outlines_hold_half_and_49_in_50_of_the_landings()
    {
        var sheet = AssumptionSheet.Load();
        var c = StrategyFixtures.Open();
        foreach (var id in new[] { "power", "normal" })
        {
            var from = new FramePoint(0, 260); var aim = new FramePoint(0, 400);
            var shot = SpreadShot.Play(c.ForPlayer(sheet, id), "Approach", "", from, aim, 1, false);
            var z = shot.Pattern!;
            double Held(IReadOnlyList<FramePoint> ring) => shot.Balls.Count(b => Inside(ring, b.Landing)) / (double)shot.Balls.Count;
            Assert.InRange(Held(z.Half), 0.47, 0.53);
            Assert.InRange(Held(z.Edge), 0.965, 0.99);
            // Normal misses short: its outer edge runs further back toward the ball than past the middle.
            var mid = LandingZone.Centre(shot.Balls.Select(b => b.Landing).ToList());
            double back = mid.Along - z.Edge.Min(p => p.Along), past = z.Edge.Max(p => p.Along) - mid.Along;
            if (id == "normal") Assert.True(back > 1.3 * past, $"{back:0} short, {past:0} long"); else Assert.InRange(back / past, 0.8, 1.25);
        }
        Assert.Null(LandingPattern.Of(Enumerable.Repeat(new FramePoint(0, 100), 10).ToList(), new FramePoint(0, 0)));
    }

    [Fact]
    public void Balls_that_all_land_on_one_spot_still_give_a_small_outline()
    {
        var z = LandingPattern.Of(Enumerable.Repeat(new FramePoint(0, 100), 60).ToList(), new FramePoint(0, 0))!;
        Assert.All(z.Edge.Concat(z.Half), p => Assert.True(double.IsFinite(p.Lat) && double.IsFinite(p.Along)));
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void The_3D_view_gets_the_shot_in_and_a_pattern_for_each_shot()
    {
        var sheet = AssumptionSheet.Load();
        var c = StrategyFixtures.Open(); var m = c.Hole; var mine = c.ForPlayer(sheet, "normal");
        var run = GeometryRun.Run(m, sheet.Profile("normal"), 1, c.Ground, sheet.Lies(), c.Baseline, new RunSettings { SamplesPerAim = 120, AimMin = 0, AimMax = 0, AimStep = 10, KeepPoints = 120 });
        var next = SpreadShot.AfterDrive(mine, "normal", sheet.Reach("normal"), new FramePoint(0, 281), 1);
        Assert.Equal("Approach", Assert.Single(next).Kind);
        Assert.True(next[0].Share(Ground.Green) > 0.3);
        using var doc = JsonDocument.Parse(DriveShots3D.Json(m, run, next: next)); var root = doc.RootElement;
        Assert.Contains("the shot in", root.GetProperty("title").GetString());
        Assert.Contains("on the green", root.GetProperty("facts").GetString());
        Assert.Equal(2, root.GetProperty("zones").GetArrayLength());
        Assert.All(root.GetProperty("zones").EnumerateArray(), z => Assert.Equal(LandingPattern.Points * 2, z.GetProperty("edge").GetArrayLength()));
        Assert.Equal(DriveShots3D.NextShown * 5, root.GetProperty("next")[0].GetProperty("shots").GetArrayLength());
        // Drives alone: one pattern, nothing after it.
        using var alone = JsonDocument.Parse(DriveShots3D.Json(m, run));
        Assert.Equal(1, alone.RootElement.GetProperty("zones").GetArrayLength());
        Assert.Equal(0, alone.RootElement.GetProperty("next").GetArrayLength());
    }

    [Fact]
    public void Power_Drives_3_wood_goes_290_in_all()
    {
        var sheet = AssumptionSheet.Load();
        Assert.Equal(290, sheet.TeeClubs("power").First(x => x.Club == "3-wood").Profile.Carry + sheet["player.power.roll"].Numbers[1], 6);
        Assert.Equal(290, ClubBag.Power.First(x => x.Short == "3W").Total);
    }
}
