using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>5.3: the yardage map as a layer (play up for the book, play right for strategy) and the shared landing zones.</summary>
[Trait("Area", "HoleSim")]
public class StrategyMapTests
{
    static HoleAnalysis Cassimbo(int hole, double aspect)
    {
        var course = Samples.Cassimbo;
        return HoleAnalysis.Analyze(course, CourseLayers.From(course), course.Holes.First(h => h.Number == hole), new YardageOptions(), aspect);
    }

    static SKBitmap Render(Action<SKCanvas> draw)
    {
        var bmp = new SKBitmap((int)YardagePageRenderer.PageWidth, (int)YardagePageRenderer.PageHeight);
        using var c = new SKCanvas(bmp);
        c.Clear(SKColors.White);
        draw(c);
        return bmp;
    }

    /// <summary>The yardage page's map is the layer drawn play up in the page's map box, pixel for pixel (Cassimbo hole 3).</summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void The_yardage_page_map_is_the_layer_played_up()
    {
        var o = new YardageOptions();
        var a = Cassimbo(3, YardagePageRenderer.MapRect.Width / YardagePageRenderer.MapRect.Height);
        using var page = Render(c => { using var r = new YardagePageRenderer(o); r.Draw(c, "Cassimbo", a); });
        using var layer = Render(c => YardageMapLayer.Draw(c, a, YardagePageRenderer.MapRect, MapOrientation.PlayUp, o));
        var box = SKRectI.Round(YardagePageRenderer.MapRect); box.Inflate(-2, -2);   // inside the page's frame line
        int differ = 0;
        for (int y = box.Top; y < box.Bottom; y++)
            for (int x = box.Left; x < box.Right; x++)
                if (page.GetPixel(x, y) != layer.GetPixel(x, y)) differ++;
        Assert.Equal(0, differ);
    }

    /// <summary>Turned play right: the tee is left of the green, and the north arrow follows the turn.</summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void Play_right_puts_the_tee_on_the_left()
    {
        var o = new YardageOptions();
        var rect = new SKRect(0, 0, 1400, 560);
        var a = Cassimbo(3, rect.Height / rect.Width);
        using var bmp = new SKBitmap(1400, 560);
        using var c = new SKCanvas(bmp);
        var up = MapProjection.Fit(a.Window, YardagePageRenderer.MapRect, a.RotationDegrees, padding: 1.0);
        var p = YardageMapLayer.Draw(c, a, rect, MapOrientation.PlayRight, o, new MapLayerOptions { NorthArrow = true, SpotHeights = false, TeeArcs = false });
        Assert.True(p.Map(a.BackTee).X < p.Map(a.Green).X);
        Assert.InRange(Math.Abs(p.Map(a.BackTee).Y - p.Map(a.Green).Y), 0, Math.Abs(p.Map(a.BackTee).X - p.Map(a.Green).X) * 0.5);
        // North turned 90° clockwise from the play-up page.
        var nu = up.MapDirection(MapProjection.North); var nr = p.MapDirection(MapProjection.North);
        double turn = (Math.Atan2(nr.Y, nr.X) - Math.Atan2(nu.Y, nu.X)) * 180 / Math.PI;
        turn = (turn % 360 + 360) % 360;
        Assert.InRange(Math.Min(Math.Abs(turn - 270), Math.Abs(turn - 90)), 0, 1);
    }

    [Fact]
    public void A_landing_zone_holds_about_eighty_percent_of_the_finishes()
    {
        var rng = new Random(5);
        var pts = Enumerable.Range(0, 400).Select(_ => new FramePoint(8 * ShotDrawsNormal(rng), 280 + 12 * ShotDrawsNormal(rng))).ToList();
        var z = LandingZone.Contour(pts);
        Assert.False(z.Ellipse);
        double inside = pts.Count(q => Inside(z.Ring, q)) / (double)pts.Count;
        Assert.InRange(inside, 0.74, 0.88);
        var few = LandingZone.Contour(pts.Take(100).ToList());
        Assert.True(few.Ellipse);
        Assert.Equal(48, few.Ring.Count);
    }

    /// <summary>The landing point and the next shot's spot sit in the middle of the finishes, whatever one stray drive does.</summary>
    [Fact]
    public void The_centre_of_the_finishes_ignores_a_stray_drive()
    {
        var pts = new List<FramePoint> { new(-4, 300), new(-2, 305), new(0, 310), new(2, 295), new(40, 310) };
        var c = LandingZone.Centre(pts);
        Assert.Equal(0, c.Lat, 6);
        Assert.Equal(305, c.Along, 6);
    }

    static double ShotDrawsNormal(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

    static bool Inside(IReadOnlyList<FramePoint> ring, FramePoint q)
    {
        bool c = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            if ((ring[i].Along > q.Along) != (ring[j].Along > q.Along) && q.Lat < (ring[j].Lat - ring[i].Lat) * (q.Along - ring[i].Along) / (ring[j].Along - ring[i].Along) + ring[i].Lat) c = !c;
        return c;
    }
}
