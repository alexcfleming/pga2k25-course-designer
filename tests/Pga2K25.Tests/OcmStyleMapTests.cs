using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>6.5: the OCM Style scorecard map, inspired by OCM Golf's course plans.</summary>
[Trait("Area", "Products")]
public class OcmStyleMapTests
{
    static readonly DateOnly Date = new(2026, 12, 22);

    static OcmPlanRenderer Plan(CourseModel course, string? credit = null) =>
        new(course, CourseLayers.From(course), new ScorecardMapOptions { Credit = credit, PlanDate = Date });

    static CourseModel Fixture(string file) => CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", file)).ReadModel();

    static SKBitmap Render(OcmPlanRenderer r, float scale)
    {
        var bmp = new SKBitmap((int)(r.Page.Width * scale), (int)(r.Page.Height * scale));
        using var canvas = new SKCanvas(bmp);
        canvas.Scale(scale);
        r.Draw(canvas);
        return bmp;
    }

    [Fact]
    public void Ocm_Style_is_a_style_with_its_credit()
    {
        Assert.Equal("OCM Style", MapTheme.For(MapThemeKind.OcmStyle).Name);
        Assert.Contains(MapThemeKind.OcmStyle, Enum.GetValues<MapThemeKind>());   // so Studio offers a tick for it
        Assert.Equal("Inspired by OCM Golf", OcmPlanRenderer.StyleCredit);
    }

    [Fact]
    public void Its_fonts_ship_with_the_app()
    {
        string fonts = Path.Combine(AppContext.BaseDirectory, "fonts", "ocm");
        Assert.True(File.Exists(Path.Combine(fonts, "BerkshireSwash-Regular.ttf")));
        Assert.True(File.Exists(Path.Combine(fonts, "Gelasio-Italic[wght].ttf")));
    }

    [Fact]
    public void A_few_holes_get_dotted_lines_and_one_column()
    {
        var course = Fixture("features.course");   // par 4, 3 and 5
        using var r = Plan(course);
        Assert.True(r.Dotted);
        Assert.Equal("3-Hole Course", r.CourseLine);
        var rows = r.CardRows();
        Assert.Equal(["1.", "2.", "3.", "total"], rows.Select(x => x.Hole));
        Assert.Equal(12, rows[^1].Par);
        Assert.Equal(rows.Take(3).Sum(x => x.Yards), rows[^1].Yards);
    }

    [Fact]
    public void A_course_with_no_holes_still_draws_and_prints_no_empty_card()
    {
        using var r = Plan(Samples.Course("falcons-nest.course"));
        Assert.Equal("Site Plan", r.CourseLine);
        Assert.Empty(r.CardRows());
        using var bmp = Render(r, 0.2f);
        Assert.NotEqual(bmp.GetPixel(bmp.Width / 2, bmp.Height / 2), SKColors.White);
    }

    [Fact, Trait("Speed", "Slow")]
    public void The_sea_is_drawn_on_a_coastal_course_and_not_inland()
    {
        using (var coast = Plan(Samples.Course("sagan-khushun.course"))) Assert.NotEmpty(coast.Sea);
        using (var inland = Plan(Samples.Course("murray-estate.course"))) Assert.Empty(inland.Sea);
    }

    [Fact, Trait("Speed", "Slow")]
    public void Cassimbo_keeps_its_golf_clear_of_the_boxes_adds_up_and_renders_the_same_twice()
    {
        var course = Samples.Cassimbo;
        using var r = Plan(course, "A. DESIGNER");
        Assert.Equal(new SKSize(1700, 1100), r.Page);
        Assert.Equal("Full Course", r.CourseLine);
        Assert.False(r.Dotted);
        Assert.False(r.CardBox.IntersectsWith(r.TitleBox));

        foreach (var hole in course.Holes)
            foreach (var p in hole.Tees.Append(hole.Pins[0]))
            {
                var at = r.Projection.Map(p);
                Assert.True(r.Frame.Contains(at), $"hole {hole.Number} runs off the page");
                Assert.False(r.CardBox.Contains(at) || r.TitleBox.Contains(at), $"hole {hole.Number} lies under a box");
            }

        var rows = r.CardRows();
        var holes = rows.Where(x => !x.Total).ToList();
        Assert.Equal(18, holes.Count);
        Assert.Equal(holes.Take(9).Sum(x => x.Yards), rows.Single(x => x.Hole == "out").Yards);
        Assert.Equal(holes.Skip(9).Sum(x => x.Yards), rows.Single(x => x.Hole == "in").Yards);
        Assert.Equal(holes.Sum(x => x.Yards), rows.Single(x => x.Hole == "total").Yards);
        Assert.Equal(holes.Sum(x => x.Par), rows.Single(x => x.Hole == "total").Par);

        // Contours step evenly and every fifth is heavy.
        Assert.All(r.Contours, c => Assert.Equal(0, c.Feet % r.IntervalFeet, 6));
        Assert.All(r.Contours.Where(c => c.Major), c => Assert.Equal(0, c.Feet % (5 * r.IntervalFeet), 6));

        using var first = Render(r, 0.25f);
        using var second = Render(r, 0.25f);
        Assert.Equal(first.Bytes, second.Bytes);
        int fairway = first.Pixels.Count(c => Math.Abs(c.Red - OcmPlanRenderer.Fairway.Red) + Math.Abs(c.Green - OcmPlanRenderer.Fairway.Green) + Math.Abs(c.Blue - OcmPlanRenderer.Fairway.Blue) < 12);
        Assert.True(fairway > 3000, $"only {fairway} fairway pixels");
    }
}
