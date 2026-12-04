using Pga2K25.HoleSim;

namespace Pga2K25.Tests;

/// <summary>Picking the approach spot on the map (4.7): map pixels back to the hole frame, and a spot's yards and side.</summary>
[Trait("Area", "HoleSim")]
public class HoleSimApproachPickTests
{
    static string Cassimbo => Path.Combine(TestPaths.SamplesDir, "cassimbo.course");
    static readonly Lazy<HoleModel> Hole3 = new(() => HoleModelBuilder.Build(Cassimbo, 3));

    [Fact]
    public void A_map_pixel_reads_back_as_the_frame_point_drawn_there()
    {
        var view = new MapView { PixelsPerYard = 2.5, LatFrom = -60, LatTo = 40, AlongFrom = 300, AlongTo = 560 };
        var p = new FramePoint(-12.4, 431.2);
        // The renderer draws a frame point at x = (lat − LatFrom)·s, y = (AlongTo − along)·s.
        double x = (p.Lat - -60) * 2.5, y = (560 - p.Along) * 2.5;
        var back = HoleMapRenderer.PixelToFrame(view, x, y);
        Assert.Equal(p.Lat, back.Lat, 9);
        Assert.Equal(p.Along, back.Along, 9);
        Assert.Throws<ArgumentException>(() => HoleMapRenderer.PixelToFrame(new MapView(), 1, 1));
    }

    [Fact]
    public void The_drawn_map_covers_exactly_the_views_bounds()
    {
        var m = Hole3.Value;
        var view = new MapView { PixelsPerYard = 2, LatFrom = -50, LatTo = 50, AlongFrom = 380, AlongTo = 560, ShowWidths = false };
        using var bmp = HoleMapRenderer.Render(m, view);
        var corner = HoleMapRenderer.PixelToFrame(view, bmp.Width, bmp.Height);
        Assert.Equal(50, corner.Lat, 0);
        Assert.Equal(380, corner.Along, 0);
    }

    [Theory]
    [InlineData(150, 0)] [InlineData(150, 12)] [InlineData(120, -8)] [InlineData(200, 20)]
    public void A_spot_on_the_route_reads_back_as_its_yards_and_side(double yards, double side)
    {
        var m = Hole3.Value;
        var spot = ApproachSetup.SpotOnRoute(m, 1, yards, side);
        var (y, s) = ApproachSetup.YardsAndSide(m, 1, spot);
        Assert.InRange(y, yards - 1.5, yards + Math.Abs(side) * 0.2 + 1.5);   // a step off the line adds a little to the distance
        Assert.Equal(side, s, 0);
    }

    [Fact]
    public void A_picked_spot_draws_on_the_heat_map_without_moving_its_bounds()
    {
        var m = Hole3.Value;
        var pinAt = m.Pins[0].Frame;
        var spots = new List<HeatSpot>();
        for (int i = 0; i < 12; i++)
            for (int j = -2; j <= 2; j++)
                spots.Add(new HeatSpot(ApproachSetup.SpotOnRoute(m, 1, 100 + i * 5, j * 5), Ground.Fairway, 100 + i * 5, 3 + i * 0.01 + Math.Abs(j) * 0.02, null, pinAt, 0.6));
        var heat = new ApproachHeatMap(1, 5, spots, 200);
        var green = GreenSurface.Build(m, FlatTerrain.Instance);
        var plain = HoleMapRenderer.HeatView(m, heat, green);
        var pick = new HoleMapRenderer.HeatPick(spots[20].Where, pinAt, "picked: 120 yds");
        var picked = HoleMapRenderer.HeatView(m, heat, green, pick: pick);
        Assert.Equal((plain.LatFrom, plain.AlongTo, plain.PixelsPerYard), (picked.LatFrom, picked.AlongTo, picked.PixelsPerYard));
        Assert.Contains(picked.Overlay!.Rings, r => r.Point == pick.From);
        Assert.Contains(picked.Overlay.Lines!, l => l.From == pick.From && l.To == pick.Aim);
        Assert.True(HoleMapRenderer.RenderHeatPng(m, heat, green, pick: pick).Length > 1000);
    }
}
