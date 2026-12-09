using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>5.3: the 1974 Print scorecard map, after James Paterson Izatt's 1974 architect's prints (via Ted's Vintage Art).</summary>
[Trait("Area", "Products")]
public class Print1974Tests
{
    [Fact]
    public void Print_1974_is_a_style_with_its_credit()
    {
        Assert.Equal("1974 Print", MapTheme.For(MapThemeKind.Print1974).Name);
        Assert.Contains(MapThemeKind.Print1974, Enum.GetValues<MapThemeKind>());   // so Studio offers a tick for it
        Assert.Equal("MAP STYLE INSPIRED BY JAMES PATERSON IZATT (1974), VIA TED'S VINTAGE ART", Print1974Renderer.StyleCredit);
    }

    [Fact]
    public void The_place_card_keeps_the_about_paragraph()
    {
        string dir = Path.Combine(Path.GetTempPath(), "print1974-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            CoursePlaces.Save(dir, new CoursePlace { About = "Opened in 2026 on the old estate." });
            Assert.Equal("Opened in 2026 on the old estate.", CoursePlaces.Load(dir).About);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact, Trait("Speed", "Slow")]
    public void The_map_keeps_the_panels_clear_describes_the_site_and_renders_the_same_twice()
    {
        var course = Samples.Course("cassimbo.course");
        var layers = CourseLayers.From(course);
        using var r = new Print1974Renderer(course, layers, new ScorecardMapOptions { Credit = "A. DESIGNER", About = "A short paragraph." });

        Assert.Contains((r.Page.Width, r.Page.Height), new[] { (2400f, 1800f), (1800f, 2400f), (2700f, 1800f) });

        // The land outline stays in the map area and off every panel.
        Assert.NotEmpty(r.Land);
        foreach (var q in r.Land.SelectMany(ring => ring).Select(r.Projection.Map))
        {
            Assert.True(r.MapArea.Contains(q), $"outline point {q} leaves the map area");
            Assert.DoesNotContain(r.Panels, p => p.Contains(q));
        }

        // Three site lines: where it is, its cover and lie, and its height.
        Assert.Equal(3, r.SiteLines.Count);
        Assert.Matches("^(SEASIDE|LAKESIDE|INLAND) COURSE$", r.SiteLines[0]);
        Assert.Matches("^(WOODLAND|PARKLAND|LINKSLAND|HEATHLAND) (FLAT|GENTLY ROLLING|UNDULATING|HILLY)$", r.SiteLines[1]);
        Assert.StartsWith("ALTITUDE : ", r.SiteLines[2]);

        byte[] Render()
        {
            float s = 0.15f;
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
