using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>5.5: the Field Guide scorecard map, inspired by GroundWorthKnowing.</summary>
[Trait("Area", "Products")]
public class FieldGuideMapTests
{
    [Fact]
    public void Field_Guide_is_a_style_with_its_credit()
    {
        Assert.Equal("Field Guide", MapTheme.For(MapThemeKind.FieldGuide).Name);
        Assert.Contains(MapThemeKind.FieldGuide, Enum.GetValues<MapThemeKind>());   // so Studio offers a tick for it
        Assert.Equal("Inspired by GroundWorthKnowing", FieldGuideRenderer.StyleCredit);
    }

    [Fact, Trait("Speed", "Slow")]
    public void The_map_is_an_18_by_24_portrait_with_contours_and_renders_the_same_twice()
    {
        var course = Samples.Course("cassimbo.course");
        using var r = new FieldGuideRenderer(course, CourseLayers.From(course), new ScorecardMapOptions { Credit = "A. DESIGNER" });
        Assert.Equal(new SKSize(1800, 2400), r.Page);

        byte[] Render(out int tan)
        {
            const float s = 0.15f;
            using var bmp = new SKBitmap((int)(r.Page.Width * s), (int)(r.Page.Height * s));
            using (var canvas = new SKCanvas(bmp)) { canvas.Scale(s); r.Draw(canvas); }
            tan = 0;
            for (int y = 0; y < bmp.Height; y += 2)
                for (int x = 0; x < bmp.Width; x += 2)
                    if (bmp.GetPixel(x, y) is var c && c.Red > c.Blue + 40 && c.Red < 225) tan++;
            return bmp.Bytes;
        }
        var first = Render(out int contours);
        Assert.True(contours > 200, $"only {contours} contour pixels");
        Assert.Equal(first, Render(out _));
    }
}
