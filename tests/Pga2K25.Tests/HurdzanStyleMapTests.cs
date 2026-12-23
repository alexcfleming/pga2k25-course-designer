using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>The Hurdzan Style scorecard map, inspired by Michael Hurdzan's routing plan for Erin Hills.</summary>
[Trait("Area", "Products")]
public class HurdzanStyleMapTests
{
    static HurdzanStyleRenderer Plan(CourseModel course, ScorecardMapOptions? options = null) =>
        new(course, CourseLayers.From(course), options ?? new ScorecardMapOptions());

    static CourseModel Fixture(string file) => CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", file)).ReadModel();

    static SKBitmap Render(HurdzanStyleRenderer r, float scale)
    {
        var bmp = new SKBitmap((int)(r.Page.Width * scale), (int)(r.Page.Height * scale));
        using var canvas = new SKCanvas(bmp);
        canvas.Scale(scale);
        r.Draw(canvas, scale);
        return bmp;
    }

    static int Difference(SKColor a, SKColor b) => Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue);

    [Fact]
    public void Hurdzan_Style_is_a_style_with_its_credit()
    {
        Assert.Equal("Hurdzan Style", MapTheme.For(MapThemeKind.HurdzanStyle).Name);
        Assert.Contains(MapThemeKind.HurdzanStyle, Enum.GetValues<MapThemeKind>());   // so Studio offers a tick for it
        Assert.Equal("Inspired by Michael Hurdzan's Erin Hills routing plan", HurdzanStyleRenderer.StyleCredit);
    }

    [Fact]
    public void Its_fonts_ship_with_the_app()
    {
        string fonts = Path.Combine(AppContext.BaseDirectory, "fonts");
        Assert.True(File.Exists(Path.Combine(fonts, "sketches", "Caveat[wght].ttf")));
        Assert.True(File.Exists(Path.Combine(fonts, "lora", "Lora[wght].ttf")));
    }

    [Fact]
    public void A_few_holes_get_a_short_card_with_no_out_or_in()
    {
        using var r = Plan(Fixture("features.course"));   // par 4, 3 and 5
        var card = r.CardColumns();
        Assert.Equal(["1", "2", "3", "Total"], card.Select(c => c.Hole));
        Assert.Equal(12, card[^1].Par);
        Assert.Equal(card.Take(3).Sum(c => c.Yards), card[^1].Yards);
    }

    [Fact]
    public void A_course_with_no_holes_still_draws_and_mist_never_covers_the_middle_of_a_wide_fairway()
    {
        var course = Samples.Course("falcons-nest.course");
        using var r = Plan(course);
        Assert.Empty(r.CardColumns());
        using var bmp = Render(r, 0.5f);
        Assert.Empty(r.NumberBoxes);
        // The middle of its one wide fairway, far from any outline, against the paper in the corner.
        Assert.True(Difference(bmp.GetPixel(400, 275), bmp.GetPixel(5, 5)) > 100, "the fairway faded into the paper");
    }

    [Fact]
    public void Trees_are_painted_as_woods_and_bushes_are_not_trees()
    {
        // Made-up planting on a fixture: the same grove once as trees and once as bushes.
        const string tree = "Assets/Foliage/SpeedTree/Trees/Birch_River/Prefabs/Birch", bush = "Assets/Foliage/SpeedTree/Bushes/AfghanBushes/Prefabs/AfghanBush03";
        var bare = Fixture("features.course");
        var tee = bare.Holes[0].Tees[0];
        CourseModel Planted(string asset)
        {
            var course = Fixture("features.course");
            var grove = Enumerable.Range(0, 100).Select(i => new PlacedObject(asset, new Vec2(tee.X + 25 + i % 10 * 6, tee.Z + 25 + i / 10 * 6), 1)).ToList();
            typeof(CourseModel).GetProperty(nameof(CourseModel.PlacedObjects))!.SetValue(course, grove);
            return course;
        }
        using var none = Plan(bare); using var woods = Plan(Planted(tree)); using var scrub = Plan(Planted(bush));
        Assert.Equal((100, 0), (woods.TreeCount, woods.BushCount));
        Assert.Equal((0, 100), (scrub.TreeCount, scrub.BushCount));

        using var a = Render(none, 1); using var b = Render(woods, 1); using var c = Render(scrub, 1);
        int Changed(SKBitmap planted) => a.Pixels.Zip(planted.Pixels).Count(p => Difference(p.First, p.Second) > 40);
        int trees = Changed(b), bushes = Changed(c);
        Assert.True(bushes > 50, $"bushes changed {bushes} pixels");
        Assert.True(trees > 3 * bushes, $"trees changed {trees} pixels, bushes {bushes}");
    }

    [Fact]
    public void North_up_looks_north()
    {
        using var r = Plan(Fixture("features.course"), new ScorecardMapOptions { AutoRotate = false });
        var o = r.View.Map(new Vec2(0, 0)); var north = r.View.Map(new Vec2(0, -100));
        Assert.Equal(o.X, north.X, 2);
        Assert.True(north.Y < o.Y);
    }

    [Fact, Trait("Speed", "Slow")]
    public void The_sea_is_drawn_on_a_coastal_course_and_not_inland()
    {
        using (var coast = Plan(Samples.Course("sagan-khushun.course"))) Assert.NotEmpty(coast.Sea);
        using (var inland = Plan(Samples.Course("murray-estate.course"))) Assert.Empty(inland.Sea);
    }

    [Fact, Trait("Speed", "Slow")]
    public void Cassimbo_has_no_trees_fits_the_page_adds_up_and_renders_the_same_twice()
    {
        var course = Samples.Cassimbo;
        using var r = Plan(course, new ScorecardMapOptions { Credit = "A. DESIGNER" });
        Assert.Equal(new SKSize(1700, 1100), r.Page);
        // In this style a bush is never drawn as a tree, even on a course with no trees.
        Assert.Equal(0, r.TreeCount);
        Assert.True(r.BushCount > 4000);

        foreach (var hole in course.Holes)
            foreach (var p in hole.Tees.Append(hole.Pins[0]))
            {
                var at = r.View.Map(p);
                Assert.True(at.X is > 100 and < 1600 && at.Y is > 100 and < 880, $"hole {hole.Number} runs into the foot or off the page");
            }

        var card = r.CardColumns();
        var holes = card.Where(c => !c.Total).ToList();
        Assert.Equal(18, holes.Count);
        Assert.Equal(holes.Take(9).Sum(c => c.Yards), card.Single(c => c.Hole == "Out").Yards);
        Assert.Equal(holes.Skip(9).Sum(c => c.Yards), card.Single(c => c.Hole == "In").Yards);
        Assert.Equal(holes.Sum(c => c.Yards), card.Single(c => c.Hole == "Total").Yards);
        Assert.Equal(holes.Sum(c => c.Par), card.Single(c => c.Hole == "Total").Par);

        using var first = Render(r, 1);
        Assert.Equal(Enumerable.Range(1, 18), r.NumberBoxes.Select(n => n.Hole));
        for (int i = 0; i < 18; i++)
            for (int j = i + 1; j < 18; j++)
                Assert.False(r.NumberBoxes[i].Box.IntersectsWith(r.NumberBoxes[j].Box), $"numbers {i + 1} and {j + 1} overlap");
        var greens = CourseLayers.From(course).Greens.SelectMany(g => g).Select(p => r.View.Map(p)).ToList();
        Assert.All(r.NumberBoxes, n => Assert.DoesNotContain(greens, p => n.Box.Contains(p)));

        using var again = Plan(course, new ScorecardMapOptions { Credit = "A. DESIGNER" });
        using var second = Render(again, 1);
        Assert.Equal(first.Bytes, second.Bytes);
    }

    [Fact, Trait("Speed", "Slow")]
    public void Builds_a_png_and_a_small_pdf()
    {
        string dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            ScorecardMapBuilder.Build(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", "features.course"), dir, new ScorecardMapOptions(),
                [MapThemeKind.HurdzanStyle], pdf: true, scale: 1);
            var files = Directory.GetFiles(dir);
            string pdf = Assert.Single(files, f => f.EndsWith("(Hurdzan Style).pdf"));
            Assert.Single(files, f => f.EndsWith("(Hurdzan Style).png"));
            Assert.True(new FileInfo(pdf).Length < 5_000_000);
        }
        finally { Directory.Delete(dir, true); }
    }
}
