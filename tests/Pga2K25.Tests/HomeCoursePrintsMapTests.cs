using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>The Home Course Prints scorecard map: a flat wall print with a scorecard, upright or wide.</summary>
[Trait("Area", "Products")]
public class HomeCoursePrintsMapTests
{
    static HomeCoursePrintsRenderer Print(CourseModel course, CourseLayers? layers = null, ScorecardMapOptions? options = null) =>
        new(course, layers ?? CourseLayers.From(course), options ?? new ScorecardMapOptions());

    static CourseModel Fixture(string file) => CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", file)).ReadModel();

    static SKBitmap Render(HomeCoursePrintsRenderer r, float scale)
    {
        var bmp = new SKBitmap((int)(r.Page.Width * scale), (int)(r.Page.Height * scale));
        using var canvas = new SKCanvas(bmp);
        canvas.Scale(scale);
        r.Draw(canvas);
        return bmp;
    }

    static string At(SKBitmap bmp, SKPoint p) { var c = bmp.GetPixel((int)p.X, (int)p.Y); return $"{c.Red:X2}{c.Green:X2}{c.Blue:X2}"; }

    const string PaperTone = "F3EFE4", LandTone = "DDE4CB", FairwayTone = "AEC68E", GreenTone = "83AE62", WaterTone = "A9C7D8", TreeTone = "B6C3A1", BushTone = "CDD6B6";

    [Fact]
    public void Home_Course_Prints_is_a_style_with_its_credit_and_fonts()
    {
        Assert.Equal("Home Course Prints", MapTheme.For(MapThemeKind.HomeCoursePrints).Name);
        Assert.Equal("Inspired by Home Course Prints", HomeCoursePrintsRenderer.StyleCredit);
        foreach (string font in new[] { "PlayfairDisplay[wght].ttf", "Inter[opsz,wght].ttf" })
            Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "fonts", "homeprint", font)), font);
    }

    [Fact]
    public void The_page_is_the_way_up_that_draws_the_course_larger_unless_one_is_asked_for()
    {
        var course = Fixture("clean.course"); var layers = CourseLayers.From(course);
        HomeCoursePrintsRenderer On(PageOrientation way) => Print(course, layers, new ScorecardMapOptions { Orientation = way });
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
    public void The_scorecard_lists_the_longest_and_shortest_tees_by_name()
    {
        using var r = Print(Fixture("features.course"), options: new ScorecardMapOptions { Holes = new CourseHoles { TeeNames = ["Red", "White", "Blue", "Black"] } });
        Assert.Equal(["Black", "Red"], r.TableTees());
        Assert.Equal([(1, 4), (2, 3), (3, 5)], r.TableRows().Select(x => (x.Number, x.Par)));
        Assert.All(r.TableRows(), x => Assert.True(x.Yards[0] > x.Yards[1]));
    }

    [Fact]
    public void A_course_with_no_holes_still_draws_and_has_no_scorecard()
    {
        using var r = Print(Samples.Course("falcons-nest.course"));
        Assert.Empty(r.TableRows());
        Assert.Empty(r.NumberSpots);
        Assert.NotEmpty(r.Land);
        using var bmp = Render(r, 0.3f);
        Assert.Contains(bmp.Pixels, p => p.Red < 100);
    }

    [Fact]
    public void Paper_land_fairway_and_green_are_flat_colours_and_every_tee_stands_on_the_land()
    {
        var course = Fixture("features.course"); var layers = CourseLayers.From(course);
        using var r = Print(course, layers); using var bmp = Render(r, 1);
        var hole = course.Holes.Single(h => h.Number == 1); Vec2 tee = hole.Tees[^1], pin = hole.Pins[0], on = (pin - tee).Normalized(), aside = new(-on.Z, on.X);
        var fairway = tee + on * (Vec2.Distance(tee, pin) - 90) + aside * 9;
        Assert.Contains(layers.Fairways, f => Geometry.Contains(f, fairway));
        Assert.Equal(FairwayTone, At(bmp, r.Projection.Map(fairway)));
        Assert.Equal(GreenTone, At(bmp, r.Projection.Map(pin + aside * 8)));
        Assert.Equal(LandTone, At(bmp, r.Projection.Map(tee + on * 80 + aside * 20)));
        Assert.Equal(PaperTone, At(bmp, new SKPoint(20, 20)));
        Assert.Equal(PaperTone, At(bmp, new SKPoint(60, 60)));
        foreach (var t in course.Holes.SelectMany(h => h.Tees)) Assert.Contains(r.Land, ring => Geometry.Contains(ring, t));
    }

    [Fact]
    public void Bushes_are_never_drawn_as_trees_and_both_keep_off_the_greens()
    {
        const string tree = "Assets/Foliage/SpeedTree/Trees/Birch_River/Prefabs/Birch", bush = "Assets/Foliage/SpeedTree/Bushes/AfghanBushes/Prefabs/AfghanBush03";
        (int Trees, int Bushes, string Tone) Drawn(string asset, bool onGreen)
        {
            var course = Fixture("features.course"); var from = onGreen ? course.Holes[0].Pins[0] : course.Holes[0].Tees[0] + new Vec2(20, 20); double apart = onGreen ? 0.6 : 3;
            typeof(CourseModel).GetProperty(nameof(CourseModel.PlacedObjects))!.SetValue(course,
                Enumerable.Range(0, 100).Select(i => new PlacedObject(asset, from + new Vec2(i % 10 * apart, i / 10 * apart), 1)).ToList());
            using var r = Print(course); using var bmp = Render(r, 1);
            return (r.TreeCount, r.BushCount, At(bmp, r.Projection.Map(from + new Vec2(4.5 * apart, onGreen ? 6 : 4.5 * apart))));
        }
        var wood = Drawn(tree, false); Assert.True(wood.Trees > 0); Assert.Equal((0, TreeTone), (wood.Bushes, wood.Tone));
        var brush = Drawn(bush, false); Assert.True(brush.Bushes > 0); Assert.Equal((0, BushTone), (brush.Trees, brush.Tone));
        Assert.Equal(GreenTone, Drawn(tree, true).Tone);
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
        Assert.True(wet.HasWater);
        Assert.False(wet.HasSea);
        Assert.Equal(WaterTone, At(bmp, wet.Projection.Map(pond + on * 23)));
        Assert.Equal(WaterTone, At(bmp, wet.Projection.Map(Beside(120, 20))));
        Assert.Equal(LandTone, At(bmp, wet.Projection.Map(pond)));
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
        var course = Samples.Cassimbo; var options = new ScorecardMapOptions { Credit = "A. Designer" };
        using var r = Print(course, options: options);
        Assert.Equal(0, r.TreeCount);   // it has bushes but no trees
        Assert.True(r.BushCount > 300);
        foreach (var p in course.Holes.SelectMany(h => h.Tees.Append(h.Pins[0])))
        {
            var at = r.Projection.Map(p);
            Assert.True(at.X > 50 && at.X < r.Page.Width - 50 && at.Y > 50 && at.Y < r.Page.Height * 0.76f, $"{at} is off the map");
            Assert.False(at.X > r.Page.Width - 122 && at.Y < 150, "a hole runs under the north arrow");
        }
        Assert.Equal(course.Holes.Select(h => h.Number).Order(), r.NumberSpots.Keys.Order());
        var spots = r.NumberSpots.Values.ToList();
        for (int i = 0; i < spots.Count; i++)
            for (int j = 0; j < i; j++) Assert.True(SKPoint.Distance(spots[i], spots[j]) > 23, "two numbers overlap");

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
                [MapThemeKind.HomeCoursePrints], pdf: true, scale: 1);
            var files = Directory.GetFiles(dir);
            Assert.Single(files, f => f.EndsWith("(Home Course Prints).png"));
            Assert.True(new FileInfo(Assert.Single(files, f => f.EndsWith("(Home Course Prints).pdf"))).Length < 3_000_000);
        }
        finally { Directory.Delete(dir, true); }
    }
}
