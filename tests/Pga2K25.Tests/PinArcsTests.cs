using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>5.5: distance arcs from the pin, shared by the Field Guide plates and the yardage book's choice.</summary>
[Trait("Area", "Products")]
public class PinArcsTests
{
    static readonly string CassimboPath = Path.Combine(TestPaths.SamplesDir, "cassimbo.course");

    [Theory]
    [InlineData(497, new[] { 100, 150, 200, 250, 300 })]   // a par 4 stops at 300
    [InlineData(249, new[] { 100, 150, 200 })]             // a par 3 keeps 30 yds clear of the tee
    [InlineData(120, new int[0])]
    public void Radii_run_every_50_from_100_to_300_short_of_the_tee(double yards, int[] radii) =>
        Assert.Equal(radii, PinArcs.Radii(yards));

    [Fact]
    public void An_arc_reaches_62_yards_either_side_and_its_label_end_is_on_the_players_right()
    {
        // Play up the page: the pin above the tee, so the player's right is the page's right.
        var pin = new SKPoint(100, 100); var tee = new SKPoint(100, 900);
        var (end, outward) = PinArcs.LabelEnd(pin, tee, 1, 200);
        Assert.Equal(62, end.X - pin.X, 0.5);
        Assert.True(outward.X > 0, "the label moves out past the arc's right end");
        // Play left to right: the player's right is down the page.
        var (end2, _) = PinArcs.LabelEnd(new SKPoint(900, 100), new SKPoint(100, 100), 1, 200);
        Assert.Equal(62, end2.Y - 100, 0.5);
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Ticked_the_yardage_page_swaps_its_circles_for_pin_arcs()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-pinarcs-" + Guid.NewGuid().ToString("N"));
        try
        {
            var plain = YardageBookBuilder.Build(CassimboPath, Path.Combine(dir, "plain"), new YardageOptions(), new YardageBookOutputs { Pdf = false, Pngs = true, PngScale = 1 }, [3]);
            var arcs = YardageBookBuilder.Build(CassimboPath, Path.Combine(dir, "arcs"), new YardageOptions { PinArcs = true }, new YardageBookOutputs { Pdf = false, Pngs = true, PngScale = 1 }, [3]);
            using var before = SKBitmap.Decode(plain.PngPaths[0]);
            using var after = SKBitmap.Decode(arcs.PngPaths[0]);
            int changed = 0;
            for (int y = 0; y < before.Height; y += 2)
                for (int x = 0; x < before.Width; x += 2)
                    if (before.GetPixel(x, y) != after.GetPixel(x, y)) changed++;
            Assert.True(changed > 500, $"only {changed} pixels changed");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
