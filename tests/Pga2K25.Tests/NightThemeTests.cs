using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>4.5: the Night scorecard map — Modern's flat drawing on a dark ground.</summary>
[Trait("Area", "Products")]
public class NightThemeTests
{
    [Fact]
    public void Night_is_a_flat_dark_style_offered_with_the_others()
    {
        var night = MapTheme.For(MapThemeKind.Night);
        Assert.Equal("Night", night.Name);
        Assert.True(night.Flat);
        Assert.True(night.Dark);
        Assert.True(MapTheme.Modern.Flat);
        Assert.False(MapTheme.Modern.Dark);
        Assert.Contains(MapThemeKind.Night, Enum.GetValues<MapThemeKind>());   // so Studio offers a tick for it
        // Dark ground, light ink, and greens that stand out from the fairways.
        Assert.True(Luma(night.Background) < 0.2);
        Assert.True(Luma(night.Ink) > 0.8);
        Assert.True(Luma(night.GreenFill) - Luma(night.GrassFill) > 0.4);
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void A_night_map_is_drawn_on_the_dark_ground()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-night-" + Guid.NewGuid().ToString("N"));
        try
        {
            var result = ScorecardMapBuilder.Build(Path.Combine(TestPaths.SamplesDir, "cassimbo.course"), dir, new ScorecardMapOptions(), [MapThemeKind.Night], scale: 1);
            Assert.EndsWith("Scorecard Map (Night).png", result.Files[0]);
            using var bmp = SKBitmap.Decode(result.Files[0]);
            int dark = 0, n = 0;
            for (int y = 0; y < bmp.Height; y += 7)
                for (int x = 0; x < bmp.Width; x += 7) { n++; if (Luma(bmp.GetPixel(x, y)) < 0.2) dark++; }
            Assert.True(dark > n / 3, $"only {dark} of {n} samples are dark");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    static double Luma(SKColor c) => (0.2126 * c.Red + 0.7152 * c.Green + 0.0722 * c.Blue) / 255;
}
