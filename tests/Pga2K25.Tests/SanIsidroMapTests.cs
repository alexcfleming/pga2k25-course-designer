using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>The San Isidro scorecard map, inspired by Dr. MacKenzie's 1930 plan.</summary>
[Trait("Area", "Products")]
public class SanIsidroMapTests
{
    static SanIsidroRenderer Plan(CourseModel course, CourseLayers? layers = null, ScorecardMapOptions? options = null) =>
        new(course, layers ?? CourseLayers.From(course), options ?? new ScorecardMapOptions());

    static CourseModel Fixture(string file) => CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", file)).ReadModel();

    static SKBitmap Render(SanIsidroRenderer r, float scale)
    {
        var bmp = new SKBitmap((int)(r.Page.Width * scale), (int)(r.Page.Height * scale));
        using var canvas = new SKCanvas(bmp);
        canvas.Scale(scale);
        r.Draw(canvas);
        return bmp;
    }

    /// <summary>The tones of a square patch, five units each way, on a page rendered at 2.</summary>
    static List<int> Patch(SKBitmap bmp, SKPoint p) =>
        Enumerable.Range(0, 441).Select(i => (int)bmp.GetPixel((int)(p.X * 2) + i % 21 - 10, (int)(p.Y * 2) + i / 21 - 10).Red).Order().ToList();
    static int Middle(SKBitmap bmp, SKPoint p) => Patch(bmp, p)[220];
    /// <summary>The share of the patch that is ink.</summary>
    static double Inked(SKBitmap bmp, SKPoint p) => Patch(bmp, p).Count(t => t < 128) / 441.0;

    static void Planted(CourseModel course, IEnumerable<PlacedObject> plants) => typeof(CourseModel).GetProperty(nameof(CourseModel.PlacedObjects))!.SetValue(course, plants.ToList());

    [Fact]
    public void San_Isidro_is_a_style_with_its_credit()
    {
        Assert.Equal("San Isidro", MapTheme.For(MapThemeKind.SanIsidro).Name);
        Assert.Contains(MapThemeKind.SanIsidro, Enum.GetValues<MapThemeKind>());   // so Studio offers a tick for it
        Assert.Equal("Inspired by San Isidro, Dr. A. MacKenzie, 1930", SanIsidroRenderer.StyleCredit);
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "fonts", "plansheet", "JosefinSans[wght].ttf")));
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "fonts", "sketches", "OldStandard-Regular.ttf")));
    }

    [Fact]
    public void The_table_lists_the_longest_and_shortest_tees_by_name()
    {
        var course = Fixture("features.course");   // par 4, 3 and 5, four tee sets
        using var r = Plan(course, options: new ScorecardMapOptions { Holes = new CourseHoles { TeeNames = ["Red", "White", "Blue", "Black"] } });
        Assert.Equal(["Black", "Red"], r.TableTees());
        Assert.Equal([(1, 4), (2, 3), (3, 5)], r.TableRows().Select(x => (x.Number, x.Par)));
        Assert.All(r.TableRows(), x => Assert.True(x.Yards[0] > x.Yards[1]));
    }

    [Fact]
    public void A_course_with_no_holes_still_draws_and_has_no_table()
    {
        using var r = Plan(Samples.Course("falcons-nest.course"));
        Assert.Empty(r.TableRows());
        Assert.Empty(r.NumberSpots);
        using var bmp = Render(r, 0.3f);
        Assert.Contains(bmp.Pixels, p => p.Red < 100);
    }

    [Fact]
    public void North_up_looks_north_and_the_page_is_never_mirrored()
    {
        using var r = Plan(Fixture("features.course"), options: new ScorecardMapOptions { AutoRotate = false });
        SKPoint o = r.Projection.Map(new Vec2(0, 0)), north = r.Projection.Map(new Vec2(0, -100)), east = r.Projection.Map(new Vec2(-100, 0));
        Assert.Equal(o.X, north.X, 2);
        Assert.True(north.Y < o.Y && east.X > o.X);
    }

    [Fact]
    public void Fairways_are_pale_grey_with_no_outline_and_greens_are_bare_paper()
    {
        var course = Fixture("features.course"); var layers = CourseLayers.From(course);
        using var r = Plan(course, layers); using var bmp = Render(r, 2);
        var hole = course.Holes.Single(h => h.Number == 1); Vec2 tee = hole.Tees[^1], pin = hole.Pins[0], on = (pin - tee).Normalized(), aside = new(-on.Z, on.X);
        // On the fairway, off the line of play.
        var fairway = tee + on * (Vec2.Distance(tee, pin) - 90) + aside * 9;
        Assert.Contains(layers.Fairways, f => Geometry.Contains(f, fairway));
        Assert.InRange(Middle(bmp, r.Projection.Map(fairway)), 215, 238);
        Assert.True(Middle(bmp, r.Projection.Map(pin + aside * 8)) > 245);
        // Walking off the side of it there is never a line of ink, only the grey giving way to paper.
        var across = Enumerable.Range(0, 120).Select(i => r.Projection.Map(fairway + aside * (i * 0.25))).Select(p => (int)bmp.GetPixel((int)(p.X * 2), (int)(p.Y * 2)).Red).ToList();
        Assert.True(across[0] < 240 && across[^1] > 245);
        Assert.True(across.Count(t => t < 200) < 8, "only a stray dot may be dark");
    }

    [Fact]
    public void Trees_and_bushes_are_told_apart_and_keep_off_the_greens()
    {
        const string tree = "Assets/Foliage/SpeedTree/Trees/Birch_River/Prefabs/Birch", bush = "Assets/Foliage/SpeedTree/Bushes/AfghanBushes/Prefabs/AfghanBush03";
        (int, int) Drawn(string asset, bool onGreen)
        {
            var course = Fixture("features.course"); var from = onGreen ? course.Holes[0].Pins[0] : course.Holes[0].Tees[0] + new Vec2(25, 25); double apart = onGreen ? 0.6 : 7;
            Planted(course, Enumerable.Range(0, 100).Select(i => new PlacedObject(asset, from + new Vec2(i % 10 * apart, i / 10 * apart), 1)));
            using var r = Plan(course);
            return (r.TreeCount, r.BushCount);
        }
        var (trees, none) = Drawn(tree, false); Assert.InRange(trees, 50, 100); Assert.Equal(0, none);
        var (never, bushes) = Drawn(bush, false); Assert.Equal(0, never); Assert.InRange(bushes, 50, 100);
        Assert.Equal((0, 0), Drawn(tree, true));
    }

    /// <summary>No sample has a drawn pond with an island, so the water here is made up and laid over a fixture.</summary>
    [Fact]
    public void Ponds_creeks_and_walled_water_are_stippled_round_their_islands()
    {
        var course = Fixture("features.course"); var layers = CourseLayers.From(course);
        var hole = course.Holes.Single(h => h.Number == 1);
        Vec2 tee = hole.Tees[0], pin = hole.Pins[0], on = (pin - tee).Normalized(), aside = new(-on.Z, on.X);
        Vec2 Beside(double along, double off) => tee + on * along + aside * off;
        List<Vec2> Ring(Vec2 c, double r) => Enumerable.Range(0, 48).Select(i => c + new Vec2(Math.Cos(i * Math.PI / 24), Math.Sin(i * Math.PI / 24)) * r).ToList();
        Vec2 pond = Beside(60, 50), walled = Beside(230, 0);
        layers.WaterBodies.Add([Ring(pond, 34), Ring(pond, 12)]);
        layers.WaterWalls.Add(Ring(walled, 16));
        layers.WaterWallOver.Add([]);
        layers.WaterRibbons.Add(new Ribbon([Beside(110, -40), Beside(110, 0), Beside(110, 40)], 14));
        using var wet = Plan(course, layers); using var bmp = Render(wet, 2);
        Assert.True(wet.HasWater);
        Assert.False(wet.HasSea);
        foreach (var (at, name) in new[] { (pond + aside * 23, "pond"), (walled + aside * 9, "walled pond"), (Beside(110, 33), "creek") })
            Assert.InRange(Inked(bmp, wet.Projection.Map(at)), 0.04, 0.3);
        Assert.True(Inked(bmp, wet.Projection.Map(pond)) < 0.03, "the island is dry");
        // The walled pond lies over the fairway's grey.
        Assert.True(Middle(bmp, wet.Projection.Map(walled + aside * 9)) > 240);
    }

    [Fact, Trait("Speed", "Slow")]
    public void The_sea_is_drawn_on_a_coastal_course_and_not_inland()
    {
        using (var coast = Plan(Samples.Course("sagan-khushun.course"))) Assert.True(coast.HasSea);
        using (var inland = Plan(Samples.Course("murray-estate.course"))) Assert.False(inland.HasSea);
    }

    [Fact, Trait("Speed", "Slow")]
    public void Cassimbo_is_black_and_white_clears_the_lettering_and_renders_the_same_twice()
    {
        var course = Samples.Cassimbo;
        using var r = Plan(course, options: new ScorecardMapOptions { Credit = "A. Designer" });
        Assert.Equal(new SKSize(1400, 1100), r.Page);
        Assert.Equal(0, r.TreeCount);   // it has bushes but no trees
        Assert.True(r.BushCount > 300);
        Assert.True(r.BankStrokes > 300);
        foreach (var hole in course.Holes)
            foreach (var p in hole.Tees.Append(hole.Pins[0]))
            {
                var at = r.Projection.Map(p);
                Assert.True(at.X is > 50 and < 1350 && at.Y is > 50 and < 1050, $"hole {hole.Number} runs off the page");
                Assert.False(at.X < 395 && at.Y > 755, $"hole {hole.Number} runs under the table");
                Assert.False(at.X > 1205 && at.Y < 195, $"hole {hole.Number} runs under the compass");
            }

        Assert.Equal(course.Holes.Select(h => h.Number).Order(), r.NumberSpots.Keys.Order());
        var spots = r.NumberSpots.Values.ToList();
        for (int i = 0; i < spots.Count; i++)
            for (int j = 0; j < i; j++) Assert.True(SKPoint.Distance(spots[i], spots[j]) > 20);

        // A second renderer, so the drawing is laid out afresh too.
        using var again = Plan(course, options: new ScorecardMapOptions { Credit = "A. Designer" });
        using var first = Render(r, 0.5f); using var second = Render(again, 0.5f);
        Assert.Equal(first.Bytes, second.Bytes);
        // The paper and the ink are each 2 steps off a true grey; where soft edges stack, rounding adds a few more.
        Assert.All(first.Pixels, p => Assert.InRange(Math.Max(p.Red, Math.Max(p.Green, p.Blue)) - Math.Min(p.Red, Math.Min(p.Green, p.Blue)), 0, 6));
    }

    [Fact]
    public void Builds_a_png_and_a_small_pdf()
    {
        string dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            ScorecardMapBuilder.Build(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", "features.course"), dir, new ScorecardMapOptions(),
                [MapThemeKind.SanIsidro], pdf: true, scale: 1);
            var files = Directory.GetFiles(dir);
            Assert.Single(files, f => f.EndsWith("(San Isidro).png"));
            Assert.True(new FileInfo(Assert.Single(files, f => f.EndsWith("(San Isidro).pdf"))).Length < 5_000_000);
        }
        finally { Directory.Delete(dir, true); }
    }
}
