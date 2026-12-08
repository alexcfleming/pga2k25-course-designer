using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>5.2: the Club Map scorecard map — a watercolour club map, inspired by Maintenance Monday.</summary>
[Trait("Area", "Products")]
public class ClubMapTests
{
    [Fact]
    public void Club_map_is_a_style_with_its_credit_and_bundled_title_face()
    {
        Assert.Equal("Club Map", MapTheme.For(MapThemeKind.ClubMap).Name);
        Assert.Contains(MapThemeKind.ClubMap, Enum.GetValues<MapThemeKind>());   // so Studio offers a tick for it
        Assert.Equal("MAP STYLE INSPIRED BY MAINTENANCE MONDAY", ClubMapRenderer.StyleCredit);
        // Sancreek ships next to the app with its licence, like the other bundled faces.
        string fonts = Path.Combine(AppContext.BaseDirectory, "fonts", "clubmap");
        Assert.True(File.Exists(Path.Combine(fonts, "Sancreek-Regular.ttf")));
        Assert.True(File.Exists(Path.Combine(fonts, "OFL-sancreek.txt")));
    }

    [Fact]
    public void The_page_fits_the_course_keeps_the_panels_clear_and_renders_the_same_twice()
    {
        var course = Samples.Course("cassimbo.course");
        var layers = CourseLayers.From(course);
        var index = Enumerable.Range(1, 18).ToDictionary(h => h, h => 19 - h);
        using var r = new ClubMapRenderer(course, layers, new ScorecardMapOptions { StrokeIndex = index });

        // 18 in on the short side; the long side one of the allowed shapes. Cassimbo is a wide course.
        Assert.Equal(ClubMapRenderer.Side, Math.Min(r.Page.Width, r.Page.Height));
        Assert.Contains(Math.Max(r.Page.Width, r.Page.Height), new[] { 1800f, 2400f, 2700f });
        Assert.True(r.Page.Width > r.Page.Height, $"Cassimbo should lie on a landscape page, got {r.Page}");

        // The land outline stays in the map area and off all four corner panels.
        Assert.NotEmpty(r.Land);
        foreach (var q in r.Land.SelectMany(ring => ring).Select(r.Projection.Map))
        {
            Assert.True(r.MapArea.Contains(q), $"outline point {q} leaves the map area");
            Assert.DoesNotContain(r.Panels, p => p.Contains(q));
        }

        byte[] Render()
        {
            float s = 0.2f;
            using var surface = SKSurface.Create(new SKImageInfo((int)(r.Page.Width * s), (int)(r.Page.Height * s)));
            surface.Canvas.Scale(s);
            r.Draw(surface.Canvas, s);
            using var img = surface.Snapshot();
            return img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
        }
        var a = Render();
        Assert.Equal(a, Render());
    }
}
