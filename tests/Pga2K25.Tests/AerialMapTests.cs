using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>The Aerial scorecard map: the course seen from the air at a slant, over its card.</summary>
[Trait("Area", "Products")]
public class AerialMapTests
{
    static AerialRenderer Print(CourseModel course, CourseLayers? layers = null, ScorecardMapOptions? options = null) =>
        new(course, layers ?? CourseLayers.From(course), options ?? new ScorecardMapOptions());

    static CourseModel Fixture(string file) => CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", file)).ReadModel();

    static SKBitmap Render(AerialRenderer r, float scale)
    {
        var bmp = new SKBitmap((int)(r.Page.Width * scale), (int)(r.Page.Height * scale));
        using var canvas = new SKCanvas(bmp);
        canvas.Scale(scale);
        r.Draw(canvas, scale);
        return bmp;
    }

    static SKColor At(SKBitmap bmp, SKPoint p) => bmp.GetPixel((int)p.X, (int)p.Y);

    [Fact]
    public void Aerial_is_a_style_with_its_credits_and_font()
    {
        Assert.Equal("Aerial", MapTheme.For(MapThemeKind.Aerial).Name);
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "fonts", "aerial", "NationalPark[wght].ttf")));
        var course = Fixture("clean.course"); var layers = CourseLayers.From(course);
        using var blank = Print(course, layers); using var named = Print(course, layers, new ScorecardMapOptions { Credit = "A. Designer" });
        Assert.Equal(["Inspired by Dusenberry GC Design", "Created using Alex Fleming's Course Designer Studio"], blank.Credits());
        Assert.Equal("Designed by A. Designer", named.Credits()[0]);
        Assert.Equal(new SKSize(1700, 1100), blank.Page);
    }

    [Fact]
    public void North_up_looks_north_and_the_picture_is_never_mirrored()
    {
        var course = Fixture("features.course");
        using var r = Print(course, options: new ScorecardMapOptions { AutoRotate = false });
        var tee = course.Holes[0].Tees[0];
        SKPoint o = r.Map(tee), north = r.Map(tee + new Vec2(0, -60)), east = r.Map(tee + new Vec2(-60, 0));
        Assert.Equal(0, r.Bearing, 3);
        Assert.True(north.Y < o.Y && east.X > o.X);
    }

    [Fact]
    public void The_card_sums_the_holes_from_the_longest_tees()
    {
        using (var three = Print(Fixture("features.course")))
        {
            var cols = three.CardColumns();
            Assert.Equal([("1", 4), ("2", 3), ("3", 5), ("Total", 12)], cols.Select(c => (c.Hole, c.Par)));
            Assert.Equal(cols.Take(3).Sum(c => c.Yards), cols[3].Yards);
        }
        using var eighteen = Print(Samples.Course("murray-estate.course")); var all = eighteen.CardColumns();
        Assert.Equal(["Out", "In", "Total"], all.Where(c => c.Total).Select(c => c.Hole));
        Assert.Equal((all[9].Par + all[19].Par, all[9].Yards + all[19].Yards), (all[20].Par, all[20].Yards));
        Assert.False(eighteen.HasSea);
    }

    [Fact]
    public void A_course_with_no_holes_still_draws_and_has_no_card()
    {
        using var r = Print(Samples.Course("falcons-nest.course"));
        Assert.Empty(r.CardColumns());
        Assert.Empty(r.NumberSpots);
        using var bmp = Render(r, 0.25f);
        Assert.True(bmp.Pixels.Take(bmp.Width * bmp.Height * 4 / 5).Distinct().Count() > 500, "the picture is blank");
    }

    /// <summary>No sample has a drawn pond with an island, so the water here is made up and laid over a fixture.</summary>
    [Fact]
    public void Ponds_and_creeks_are_blue_round_their_islands()
    {
        var course = Fixture("features.course"); var layers = CourseLayers.From(course);
        var hole = course.Holes.Single(h => h.Number == 1);
        Vec2 tee = hole.Tees[0], pin = hole.Pins[0], on = (pin - tee).Normalized(), aside = new(-on.Z, on.X);
        Vec2 Beside(double along, double off) => tee + on * along + aside * off;
        List<Vec2> Ring(Vec2 c, double r) => Enumerable.Range(0, 48).Select(i => c + new Vec2(Math.Cos(i * Math.PI / 24), Math.Sin(i * Math.PI / 24)) * r).ToList();
        Vec2 pond = Beside(60, 50);
        layers.WaterBodies.Add([Ring(pond, 34), Ring(pond, 12)]);
        layers.WaterRibbons.Add(new Ribbon([Beside(120, -40), Beside(120, 0), Beside(120, 40)], 14));
        using var wet = Print(course, layers); using var bmp = Render(wet, 1);
        bool Blue(Vec2 v) { var c = At(bmp, wet.Map(v)); return c.Blue > c.Green; }
        Assert.False(wet.HasSea);
        Assert.True(Blue(pond + on * 23) && Blue(pond - on * 23) && Blue(Beside(120, 20)));
        Assert.False(Blue(pond) || Blue(tee));
    }

    [Fact, Trait("Speed", "Slow")]
    public void Cassimbo_fits_the_picture_keeps_its_numbers_apart_and_renders_the_same_twice()
    {
        var course = Samples.Cassimbo; var layers = CourseLayers.From(course);
        using var r = Print(course, layers); using var again = Print(course, layers);
        Assert.True(r.HasSea);
        Assert.All(course.Holes.SelectMany(h => h.Tees.Append(h.Pins[0])), p => { var at = r.Map(p); Assert.True(at.X > 0 && at.X < 1700 && at.Y > 0 && at.Y < 955, $"{at} is off the picture"); });
        Assert.Equal(course.Holes.Select(h => h.Number).Order(), r.NumberSpots.Select(n => n.Hole).Order());
        var spots = r.NumberSpots.Select(n => n.At).ToList();
        for (int i = 0; i < spots.Count; i++)
            for (int j = 0; j < i; j++) Assert.True(SKPoint.Distance(spots[i], spots[j]) > 27, "two numbers overlap");
        using var first = Render(r, 0.4f); using var second = Render(again, 0.4f);
        Assert.Equal(first.Bytes, second.Bytes);
    }

    [Fact]
    public void Builds_a_png_and_a_small_pdf()
    {
        string dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            ScorecardMapBuilder.Build(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", "features.course"), dir, new ScorecardMapOptions(),
                [MapThemeKind.Aerial], pdf: true, scale: 1);
            var files = Directory.GetFiles(dir);
            Assert.Single(files, f => f.EndsWith("(Aerial).png"));
            Assert.True(new FileInfo(Assert.Single(files, f => f.EndsWith("(Aerial).pdf"))).Length < 3_000_000);
        }
        finally { Directory.Delete(dir, true); }
    }
}
