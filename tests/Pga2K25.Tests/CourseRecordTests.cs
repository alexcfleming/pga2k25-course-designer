using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>4.6: the Course Record scorecard map — a sepia architect's record of the course.</summary>
[Trait("Area", "Products")]
public class CourseRecordTests
{
    [Fact]
    public void Course_record_is_a_style_with_its_credit_and_bundled_title_face()
    {
        Assert.Equal("Course Record", MapTheme.For(MapThemeKind.Record).Name);
        Assert.Contains(MapThemeKind.Record, Enum.GetValues<MapThemeKind>());   // so Studio offers a tick for it
        Assert.Equal("PLAN STYLE INSPIRED BY HOFFMAN GOLF DESIGN", CourseRecordRenderer.StyleCredit);
        Assert.Equal("A RECORD OF THE COURSE", CourseRecordRenderer.DefaultSubtitle);
        // Rye ships next to the app with its licence, like the other bundled faces.
        string fonts = Path.Combine(AppContext.BaseDirectory, "fonts", "record");
        Assert.True(File.Exists(Path.Combine(fonts, "Rye-Regular.ttf")));
        Assert.True(File.Exists(Path.Combine(fonts, "OFL-rye.txt")));
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void A_record_is_a_landscape_page_fitted_to_the_parcel_and_renders_the_same_twice()
    {
        var course = Samples.Course("cassimbo.course");
        var layers = CourseLayers.From(course);
        using var r = new CourseRecordRenderer(course, layers, new ScorecardMapOptions());
        Assert.Equal(new SKSize(1600, 1200), r.Page);
        Assert.True(r.Parcel.Count >= 3);
        // The map stays left of the right-hand column that holds the title, card and credit.
        var mapped = r.Parcel.Select(r.Projection.Map).ToList();
        Assert.True(mapped.Max(p => p.X) <= r.Column.Left + 2, "the parcel runs into the right-hand column");
        Assert.True(mapped.Min(p => p.X) >= 0 && mapped.Min(p => p.Y) >= 0 && mapped.Max(p => p.Y) <= r.Page.Height);

        byte[] Render()
        {
            using var surface = SKSurface.Create(new SKImageInfo(400, 300));
            surface.Canvas.Scale(0.25f);
            r.Draw(surface.Canvas);
            using var img = surface.Snapshot();
            return img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
        }
        var a = Render();
        Assert.Equal(a, Render());
        // The burned edge: corners darker than the middle of the map.
        using var bmp = SKBitmap.Decode(a);
        float L(SKColor c) => c.Red + c.Green + c.Blue;
        Assert.True(L(bmp.GetPixel(2, 2)) < L(bmp.GetPixel(200, 10)), "the corners aren't burned");
    }
}
