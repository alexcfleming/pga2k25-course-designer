using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>5.8: the Artisan Plan scorecard map, inspired by Artisan Golf Design's master plans.</summary>
[Trait("Area", "Products")]
public class ArtisanPlanMapTests
{
    [Fact]
    public void Artisan_Plan_is_a_style_with_its_credit()
    {
        Assert.Equal("Artisan Plan", MapTheme.For(MapThemeKind.ArtisanPlan).Name);
        Assert.Contains(MapThemeKind.ArtisanPlan, Enum.GetValues<MapThemeKind>());   // so Studio offers a tick for it
        Assert.Equal("Inspired by Artisan Golf Design", ArtisanPlanRenderer.StyleCredit);
    }

    [Theory]
    [InlineData(0)] [InlineData(57)] [InlineData(141)] [InlineData(300)]
    public void The_oblique_view_is_never_mirrored_and_lifts_high_ground(double turn)
    {
        var pts = new[] { new Vec2(0, 0), new Vec2(100, 0), new Vec2(0, 100), new Vec2(100, 100) };
        var view = ObliqueView.Place(pts, _ => 0, new SKRect(0, 0, 1000, 1000), turn, 0.7);
        // North (-Z) then east (-X) must turn clockwise on the page, as on any map seen from above.
        var o = view.Map(new Vec2(50, 50)); var n = view.Map(new Vec2(50, 40)); var e = view.Map(new Vec2(40, 50));
        float cross = (n.X - o.X) * (e.Y - o.Y) - (n.Y - o.Y) * (e.X - o.X);
        Assert.True(cross > 0, $"mirrored at {turn}°");
        // Ground running away is squeezed, and higher ground sits higher on the page.
        Assert.True(view.Map(new Vec2(50, 50), 10).Y < o.Y);
        Assert.Equal(0.7, view.Foreshortening, 6);
    }

    [Fact]
    public void Fit_tilts_a_long_course_to_fill_a_wide_box()
    {
        // A course twice as long as it is wide, in a box three times wider than tall: turned to lie along the box.
        var pts = Enumerable.Range(0, 50).SelectMany(i => new[] { new Vec2(i * 4, 0), new Vec2(i * 4, 100) }).ToList();
        var view = ObliqueView.Fit(pts, _ => 0, new SKRect(0, 0, 3000, 1000));
        var a = view.Map(new Vec2(0, 50)); var b = view.Map(new Vec2(196, 50));
        Assert.True(Math.Abs(b.X - a.X) > 2 * Math.Abs(b.Y - a.Y), "the long side should run across the page");
        Assert.InRange(view.Foreshortening, 0.59, 0.87);
    }

    /// <summary>
    /// 6.3.0: the Artisan Plan draws the sea, from the same test as the other styles (replayed ground below the sea level).
    /// Sagan-Khushun runs down to the sea; Murray Estate is inland and gets none.
    /// </summary>
    [Fact, Trait("Speed", "Slow")]
    public void The_sea_is_drawn_on_a_coastal_course_and_not_inland()
    {
        ArtisanPlanRenderer Plan(string file)
        {
            var course = Samples.Course(file);
            return new ArtisanPlanRenderer(course, CourseLayers.From(course), new ScorecardMapOptions());
        }
        using (var coast = Plan("sagan-khushun.course"))
        {
            Assert.NotEmpty(coast.Sea);
            double area = coast.Sea.Sum(r => Math.Abs(Enumerable.Range(0, r.Count).Sum(i => r[i].X * r[(i + 1) % r.Count].Z - r[(i + 1) % r.Count].X * r[i].Z)) / 2);
            Assert.True(area > 20_000, $"Sagan-Khushun's sea is only {area:0} sq m");
            // The sea stays on the plot.
            Assert.All(coast.Sea.SelectMany(r => r), p => Assert.True(Math.Abs(p.X) <= 1010 && Math.Abs(p.Z) <= 1010));
        }
        using (var inland = Plan("murray-estate.course")) Assert.Empty(inland.Sea);
    }

    [Fact, Trait("Speed", "Slow")]
    public void Cassimbo_renders_a_wide_poster_with_scrub_totals_that_add_up_and_the_same_twice()
    {
        var course = Samples.Course("cassimbo.course");
        using var r = new ArtisanPlanRenderer(course, CourseLayers.From(course),
            new ScorecardMapOptions { Credit = "A. DESIGNER", PlanDate = new DateOnly(2026, 12, 14) });
        Assert.Equal(new SKSize(4000, 2400), r.Page);
        Assert.NotEmpty(r.ScrubMasses);   // Cassimbo has planting, so it has scrub

        var cols = r.ScorecardColumns();
        int Num(string s) => int.Parse(s, System.Globalization.NumberStyles.AllowThousands, System.Globalization.CultureInfo.InvariantCulture);
        var holes = cols.Where(c => !c.Total).ToList();
        Assert.Equal(18, holes.Count);
        Assert.Equal(holes.Take(9).Sum(c => Num(c.Yards)), Num(cols.Single(c => c.Hole == "OUT").Yards));
        Assert.Equal(holes.Skip(9).Sum(c => Num(c.Yards)), Num(cols.Single(c => c.Hole == "IN").Yards));
        Assert.Equal(holes.Sum(c => Num(c.Par)), Num(cols.Single(c => c.Hole == "TOTAL").Par));

        byte[] Render(out int olive, out int titleInk)
        {
            const float s = 0.1f;
            using var bmp = new SKBitmap((int)(r.Page.Width * s), (int)(r.Page.Height * s));
            using (var canvas = new SKCanvas(bmp)) { canvas.Scale(s); r.Draw(canvas); }
            olive = 0; titleInk = 0;
            for (int y = 0; y < bmp.Height; y++)
                for (int x = 0; x < bmp.Width; x++)
                {
                    var c = bmp.GetPixel(x, y);
                    if (c.Green > c.Red + 15 && c.Green > c.Blue + 40) olive++;
                    if (r.TitleBox.Contains(x / s, y / s) && c.Red < 80 && c.Green < 80 && c.Blue < 80) titleInk++;
                }
            return bmp.Bytes;
        }
        var first = Render(out int fairway, out int title);
        Assert.True(fairway > 2000, $"only {fairway} fairway pixels");
        Assert.True(title > 50, "no course name in the title block");
        Assert.Equal(first, Render(out _, out _));
    }
}
