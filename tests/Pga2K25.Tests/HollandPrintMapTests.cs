using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>The Holland Print scorecard map: cream line work on dark green, with the lettering in the corners the course leaves free.</summary>
[Trait("Area", "Products")]
public class HollandPrintMapTests
{
    static HollandPrintRenderer Print(CourseModel course, CourseLayers? layers = null, ScorecardMapOptions? options = null) =>
        new(course, layers ?? CourseLayers.From(course), options ?? new ScorecardMapOptions());

    static CourseModel Fixture(string file) => CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", file)).ReadModel();

    static SKBitmap Render(HollandPrintRenderer r, float scale)
    {
        var bmp = new SKBitmap((int)(r.Page.Width * scale), (int)(r.Page.Height * scale));
        using var canvas = new SKCanvas(bmp);
        canvas.Scale(scale);
        r.Draw(canvas);
        return bmp;
    }

    static string At(SKBitmap bmp, SKPoint p) { var c = bmp.GetPixel((int)p.X, (int)p.Y); return $"{c.Red:X2}{c.Green:X2}{c.Blue:X2}"; }

    const string GroundTone = "223E27", CreamTone = "F6F8E0", CheckTone = "71836B";

    [Fact]
    public void Holland_Print_is_a_style_with_its_credit_and_fonts()
    {
        Assert.Equal("Holland Print", MapTheme.For(MapThemeKind.HollandPrint).Name);
        Assert.Equal("Inspired by a print of Holland Country Club, Michigan", HollandPrintRenderer.StyleCredit);
        foreach (string font in new[] { "PT_Serif-Web-Italic.ttf", "PT_Serif-Web-Regular.ttf" })
            Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "fonts", "ptserif", font)), font);
    }

    [Fact]
    public void The_page_is_the_way_up_that_draws_the_course_larger_unless_one_is_asked_for()
    {
        var course = Fixture("clean.course"); var layers = CourseLayers.From(course);
        HollandPrintRenderer On(PageOrientation way) => Print(course, layers, new ScorecardMapOptions { Orientation = way });
        using var auto = On(PageOrientation.Auto); using var wide = On(PageOrientation.Landscape); using var upright = On(PageOrientation.Portrait);
        Assert.Equal(new SKSize(1600, 1200), wide.Page);
        Assert.Equal(new SKSize(1200, 1600), upright.Page);
        var larger = upright.Projection.PointsPerMetre > wide.Projection.PointsPerMetre * 1.005f ? upright : wide;
        Assert.Equal(larger.Page, auto.Page);
        Assert.Equal(larger.Projection.PointsPerMetre, auto.Projection.PointsPerMetre, 4);
    }

    [Fact]
    public void North_up_looks_north_and_the_page_is_never_mirrored()
    {
        using var r = Print(Fixture("features.course"), options: new ScorecardMapOptions { AutoRotate = false });
        SKPoint o = r.Projection.Map(new Vec2(0, 0)), north = r.Projection.Map(new Vec2(0, -100)), east = r.Projection.Map(new Vec2(-100, 0));
        Assert.Equal(o.X, north.X, 2);
        Assert.True(north.Y < o.Y && east.X > o.X);
    }

    [Fact]
    public void The_scorecard_gives_the_longest_tees_and_one_line_for_the_shortest_by_name()
    {
        using var r = Print(Fixture("features.course"), options: new ScorecardMapOptions { Holes = new CourseHoles { TeeNames = ["Red", "White", "Blue", "Black"] } });
        var rows = r.TableRows(); var totals = r.Totals();
        Assert.Equal([(1, 4), (2, 3), (3, 5)], rows.Select(x => (x.Number, x.Par)));
        Assert.Equal(2, totals.Count);   // three holes: no out or in
        Assert.Equal(FormattableString.Invariant($"Total: {rows.Sum(x => x.Yards):N0} Yards Par 12"), totals[0]);
        Assert.StartsWith("Red Tees: ", totals[1]);
        Assert.NotEqual(totals[0].Split(' ')[1], totals[1].Split(' ')[2]);
    }

    [Fact]
    public void A_course_with_no_holes_still_draws_and_has_no_scorecard()
    {
        using var r = Print(Samples.Course("falcons-nest.course"));
        Assert.Empty(r.TableRows());
        Assert.Empty(r.Totals());
        Assert.Empty(r.NumberSpots);
        Assert.True(r.Lettering.Card.Width <= 0);
        using var bmp = Render(r, 0.3f);
        Assert.Contains(bmp.Pixels, p => p.Red > 200);
    }

    [Fact]
    public void Greens_are_solid_and_fairways_are_open_outlines()
    {
        var course = Fixture("features.course"); var layers = CourseLayers.From(course);
        using var r = Print(course, layers); using var bmp = Render(r, 1);
        var hole = course.Holes.Single(h => h.Number == 1); Vec2 tee = hole.Tees[^1], pin = hole.Pins[0], on = (pin - tee).Normalized(), aside = new(-on.Z, on.X);
        var fairway = tee + on * (Vec2.Distance(tee, pin) - 90) + aside * 9;
        Assert.Contains(layers.Fairways, f => Geometry.Contains(f, fairway));
        Assert.Equal(GroundTone, At(bmp, r.Projection.Map(fairway)));
        Assert.Equal(CreamTone, At(bmp, r.Projection.Map(pin + aside * 8)));
        Assert.Equal(GroundTone, At(bmp, new SKPoint(50, r.Page.Height / 2)));
        Assert.Equal(CreamTone, At(bmp, new SKPoint(20, r.Page.Height / 2)));
    }

    /// <summary>No sample has a drawn pond with an island, so the water here is made up and laid over a fixture.</summary>
    [Fact]
    public void Ponds_and_creeks_are_checked_round_their_islands()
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
        Assert.True(wet.HasWater);
        Assert.False(wet.HasSea);
        // Half the squares of a check are the ground's colour, so a patch is looked at rather than a spot.
        int Checked(Vec2 v) { var p = wet.Projection.Map(v); return Enumerable.Range(0, 64).Count(i => At(bmp, new SKPoint(p.X + i % 8 - 4, p.Y + i / 8 - 4)) == CheckTone); }
        Assert.InRange(Checked(pond + on * 23), 24, 40);
        Assert.InRange(Checked(Beside(120, 20)), 16, 40);
        Assert.Equal(0, Checked(pond));
    }

    [Fact]
    public void The_logo_stands_in_a_corner_and_the_course_keeps_off_it()
    {
        string dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            string png = Path.Combine(dir, "mine.png");
            using (var art = new SKBitmap(200, 100)) { art.Erase(SKColors.Red); using var data = art.Encode(SKEncodedImageFormat.Png, 100); File.WriteAllBytes(png, data.ToArray()); }
            CourseLogosFile.Import(dir, LogoKind.Lockup, LogoTone.Light, png);
            using var logos = GreensBook.CourseLogoArt.Load(dir); var course = Fixture("features.course");
            using var r = Print(course, options: new ScorecardMapOptions { Logos = logos }); using var bmp = Render(r, 1);
            var box = r.Lettering.Logo;
            Assert.Equal("FF0000", At(bmp, new SKPoint(box.MidX, box.Bottom - 30)));
            Assert.All(course.Holes.SelectMany(h => h.Tees.Append(h.Pins[0])), p => Assert.False(box.Contains(r.Projection.Map(p))));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact, Trait("Speed", "Slow")]
    public void The_sea_is_drawn_beside_a_coastal_course_and_not_inland()
    {
        using (var coast = Print(Samples.Course("sagan-khushun.course"))) Assert.True(coast.HasSea);
        using (var inland = Print(Samples.Course("murray-estate.course"))) Assert.False(inland.HasSea);
    }

    [Fact, Trait("Speed", "Slow")]
    public void Cassimbo_clears_the_lettering_keeps_its_numbers_apart_and_renders_the_same_twice()
    {
        var course = Samples.Cassimbo; var options = new ScorecardMapOptions { Credit = "A. Designer", PlaceLines = ["Somewhere", "Far Away"] };
        using var r = Print(course, options: options);
        foreach (var p in course.Holes.SelectMany(h => h.Tees.Append(h.Pins[0])))
        {
            var at = r.Projection.Map(p);
            Assert.True(at.X > 50 && at.X < r.Page.Width - 50 && at.Y > 50 && at.Y < r.Page.Height - 75, $"{at} is off the map");
            Assert.False(r.Lettering.Title.Contains(at) || r.Lettering.Card.Contains(at), $"{at} runs under the lettering");
        }
        Assert.Equal(4, r.Totals().Count);
        Assert.Equal(course.Holes.Select(h => h.Number).Order(), r.NumberSpots.Keys.Order());
        var spots = r.NumberSpots.Values.ToList();
        for (int i = 0; i < spots.Count; i++)
            for (int j = 0; j < i; j++) Assert.True(SKPoint.Distance(spots[i], spots[j]) > 2 * HollandPrintRenderer.RingRadius, "two numbers overlap");

        using var again = Print(course, options: options);
        using var first = Render(r, 0.5f); using var second = Render(again, 0.5f);
        Assert.Equal(first.Bytes, second.Bytes);
    }

    [Fact]
    public void Builds_a_png_and_a_small_pdf()
    {
        string dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            ScorecardMapBuilder.Build(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", "features.course"), dir, new ScorecardMapOptions(),
                [MapThemeKind.HollandPrint], pdf: true, scale: 1);
            var files = Directory.GetFiles(dir);
            Assert.Single(files, f => f.EndsWith("(Holland Print).png"));
            Assert.True(new FileInfo(Assert.Single(files, f => f.EndsWith("(Holland Print).pdf"))).Length < 3_000_000);
        }
        finally { Directory.Delete(dir, true); }
    }
}
