using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>The Hodge Map scorecard map: a Victorian engraved plan with a title scroll, named greens and a table of distances.</summary>
[Trait("Area", "Products")]
public class HodgeMapTests
{
    static HodgeMapRenderer Print(CourseModel course, CourseLayers? layers = null, ScorecardMapOptions? options = null) =>
        new(course, layers ?? CourseLayers.From(course), options ?? new ScorecardMapOptions());

    static CourseModel Fixture(string file) => CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", file)).ReadModel();

    static SKBitmap Render(HodgeMapRenderer r, float scale)
    {
        var bmp = new SKBitmap((int)(r.Page.Width * scale), (int)(r.Page.Height * scale));
        using var canvas = new SKCanvas(bmp);
        canvas.Scale(scale);
        r.Draw(canvas, scale);
        return bmp;
    }

    /// <summary>How much greener than red a spot is; paper and sand are well below zero.</summary>
    static int Greener(SKBitmap bmp, SKPoint p) { var c = bmp.GetPixel((int)p.X, (int)p.Y); return c.Green - c.Red; }

    static ScorecardMapOptions Named(params string[] names) =>
        new() { Holes = new CourseHoles { TeeNames = ["Red", "White", "Blue", "Black"], Holes = names.Select((n, i) => new HoleEntry { Hole = i + 1, Name = n }).ToList() } };

    [Fact]
    public void The_Hodge_Map_is_a_style_with_its_credit_and_fonts()
    {
        Assert.Equal("Hodge Map", MapTheme.For(MapThemeKind.HodgeMap).Name);
        Assert.Equal("After the Hodge Map of St Andrews Links, W. & A. K. Johnston, Edinburgh, 1875", HodgeMapRenderer.StyleCredit);
        foreach (string font in new[] { "hodge/ManufacturingConsent-Regular.ttf", "hodge/BowlbyOneSC-Regular.ttf", "sketches/OldStandard-Regular.ttf", "sketches/OldStandard-Italic.ttf", "sketches/OldStandard-Bold.ttf" })
            Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "fonts", font)), font);
    }

    [Fact]
    public void The_page_is_never_mirrored_and_north_stays_in_the_upper_half()
    {
        var course = Fixture("features.course"); var layers = CourseLayers.From(course);
        using (var up = Print(course, layers, new ScorecardMapOptions { AutoRotate = false }))
        {
            SKPoint o = up.Projection.Map(new Vec2(0, 0)), north = up.Projection.Map(new Vec2(0, -100)), east = up.Projection.Map(new Vec2(-100, 0));
            Assert.Equal(o.X, north.X, 2);
            Assert.True(north.Y < o.Y && east.X > o.X);
        }
        using var turned = Print(course, layers);
        SKPoint at = turned.Projection.Map(new Vec2(0, 0)), n = turned.Projection.Map(new Vec2(0, -100)) - at, e = turned.Projection.Map(new Vec2(-100, 0)) - at;
        Assert.True(n.Y <= 0.01f);
        Assert.True(n.X * e.Y - n.Y * e.X > 0, "east is clockwise from north");
    }

    [Theory]
    [InlineData(5, "5 yards"), InlineData(1, "1 yard"), InlineData(1760, "1 mile"), InlineData(1761, "1 mile 1 yard"), InlineData(7673, "4 miles 633 yards")]
    public void Distances_are_said_in_miles_and_yards(int yards, string said) => Assert.Equal(said, HodgeMapRenderer.Miles(yards));

    [Fact]
    public void The_table_gives_each_named_hole_its_par_and_longest_yards()
    {
        var course = Fixture("features.course");
        using var r = Print(course, options: Named("Alpha", "", "Gamma"));
        var rows = r.Table();
        Assert.Equal(["Alpha", "Second Hole", "Gamma"], rows.Select(x => x.Name));   // a hole with no name is called by its number
        Assert.Equal([4, 3, 5], rows.Select(x => x.Par));
        Assert.Equal(course.Holes.OrderBy(h => h.Number).Select(h => (int)Math.Round(h.TeeSetLength(3) / 0.9144)), rows.Select(x => x.Yards));
        Assert.Contains("from the Black tees", r.DistancesNote());
        Assert.Equal($"which, taken together, gives a round of {HodgeMapRenderer.Miles(rows.Sum(x => x.Yards))}, par 12.", r.Closing());
    }

    [Fact]
    public void The_scroll_gives_the_designer_and_place_only_when_there_are_any()
    {
        var course = Fixture("clean.course"); var layers = CourseLayers.From(course);
        using var blank = Print(course, layers); using var said = Print(course, layers, new ScorecardMapOptions { Credit = "A. Designer", PlaceLines = ["Somewhere", "Far Away"] });
        Assert.Empty(blank.SmallTitles());
        Assert.Equal(["Laid out by A. Designer", "Somewhere, Far Away"], said.SmallTitles());
    }

    [Fact]
    public void A_course_with_no_holes_still_draws_and_has_no_table()
    {
        using var r = Print(Samples.Course("falcons-nest.course"));
        Assert.Empty(r.Table());
        Assert.Empty(r.NameBoxes);
        Assert.Equal("", r.Closing());
        using var bmp = Render(r, 0.3f);
        Assert.Contains(bmp.Pixels, p => p.Red < 120);
    }

    /// <summary>No sample has a drawn pond with an island, so the water here is made up and laid over a fixture.</summary>
    [Fact]
    public void Greens_ponds_and_islands_are_drawn_where_they_are()
    {
        var course = Fixture("features.course"); var layers = CourseLayers.From(course);
        var hole = course.Holes.Single(h => h.Number == 1);
        Vec2 tee = hole.Tees[0], pin = hole.Pins[0], on = (pin - tee).Normalized(), aside = new(-on.Z, on.X);
        List<Vec2> Ring(Vec2 c, double r) => Enumerable.Range(0, 48).Select(i => c + new Vec2(Math.Cos(i * Math.PI / 24), Math.Sin(i * Math.PI / 24)) * r).ToList();
        using (var dry = Print(course, layers)) Assert.False(dry.HasWater);
        Vec2 pond = tee + on * 60 + aside * 50;
        layers.WaterBodies.Add([Ring(pond, 34), Ring(pond, 12)]);
        using var r = Print(course, layers); using var bmp = Render(r, 1);
        Assert.True(r.HasWater);
        Assert.False(r.HasSea);
        SKPoint wet = r.Projection.Map(pond + on * 23), island = r.Projection.Map(pond);
        Assert.True(bmp.GetPixel((int)wet.X, (int)wet.Y).Red + 15 < bmp.GetPixel((int)island.X, (int)island.Y).Red, "the pond is darker than its island");
        Assert.True(Greener(bmp, r.Projection.Map(hole.Pins[0] + aside * 5)) > Greener(bmp, island) + 8, "the green is green");
    }

    [Fact, Trait("Speed", "Slow")]
    public void The_sea_is_drawn_beside_a_coastal_course_and_not_inland()
    {
        using (var coast = Print(Samples.Course("sagan-khushun.course"))) Assert.True(coast.HasSea);
        using (var inland = Print(Samples.Course("murray-estate.course"))) Assert.False(inland.HasSea);
    }

    [Fact, Trait("Speed", "Slow")]
    public void Cassimbo_keeps_clear_of_the_scroll_and_table_names_its_own_greens_and_renders_the_same_twice()
    {
        var course = Samples.Cassimbo; var options = new ScorecardMapOptions { Credit = "A. Designer" };
        using var r = Print(course, options: options);
        foreach (var p in course.Holes.SelectMany(h => h.Tees.Append(h.Pins[0])).Select(r.Projection.Map))
        {
            Assert.True(r.NeatLine.Contains(p.X, p.Y), $"{p} is off the map");
            Assert.False(r.ScrollBox.Contains(p.X, p.Y) || r.TableBox.Contains(p.X, p.Y), $"{p} runs under the lettering");
        }
        Assert.False(r.ScrollBox.IntersectsWith(r.TableBox));
        Assert.Equal(course.Holes.Select(h => h.Number).Order(), r.NameBoxes.Keys.Order());
        Assert.Equal(course.Holes.Select(h => h.Number).Order(), r.NumberBoxes.Keys.Order());
        var boxes = r.NameBoxes.Values.Concat(r.NumberBoxes.Values).Append(r.ScrollBox).Append(r.TableBox).ToList();
        for (int i = 0; i < boxes.Count; i++)
            for (int j = 0; j < i; j++) Assert.False(boxes[i].IntersectsWith(boxes[j]), $"{boxes[i]} overlaps {boxes[j]}");
        // A name stands nearer its own green than any other.
        static float To(SKRect b, SKPoint p) => new SKPoint(Math.Max(0, Math.Max(b.Left - p.X, p.X - b.Right)), Math.Max(0, Math.Max(b.Top - p.Y, p.Y - b.Bottom))).Length;
        foreach (var (number, box) in r.NameBoxes)
            Assert.Equal(number, course.Holes.MinBy(h => h.Pins.Min(p => To(box, r.Projection.Map(p))))!.Number);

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
                [MapThemeKind.HodgeMap], pdf: true, scale: 1);
            var files = Directory.GetFiles(dir);
            Assert.Single(files, f => f.EndsWith("(Hodge Map).png"));
            Assert.True(new FileInfo(Assert.Single(files, f => f.EndsWith("(Hodge Map).pdf"))).Length < 6_000_000);
        }
        finally { Directory.Delete(dir, true); }
    }
}
