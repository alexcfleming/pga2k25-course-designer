using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>The Coore &amp; Crenshaw scorecard map, inspired by their pencil routing plans.</summary>
[Trait("Area", "Products")]
public class CooreCrenshawMapTests
{
    static CooreCrenshawRenderer Plan(CourseModel course, CourseLayers? layers = null, ScorecardMapOptions? options = null) =>
        new(course, layers ?? CourseLayers.From(course), options ?? new ScorecardMapOptions());

    static CourseModel Fixture(string file) => CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", file)).ReadModel();

    static SKBitmap Render(CooreCrenshawRenderer r, float scale)
    {
        var bmp = new SKBitmap((int)(r.Page.Width * scale), (int)(r.Page.Height * scale));
        using var canvas = new SKCanvas(bmp);
        canvas.Scale(scale);
        r.Draw(canvas);
        return bmp;
    }

    /// <summary>The middle tone of a small patch on a page rendered at 2, so a ripple or a pencil stroke doesn't decide it: bare paper is 253.</summary>
    static int Tone(SKBitmap bmp, SKPoint p) =>
        Enumerable.Range(0, 81).Select(i => (int)bmp.GetPixel((int)(p.X * 2) + i % 9 - 4, (int)(p.Y * 2) + i / 9 - 4).Red).Order().ElementAt(40);

    [Fact]
    public void Coore_and_Crenshaw_is_a_style_with_its_credit()
    {
        Assert.Equal("Coore & Crenshaw", MapTheme.For(MapThemeKind.CooreCrenshaw).Name);
        Assert.Contains(MapThemeKind.CooreCrenshaw, Enum.GetValues<MapThemeKind>());   // so Studio offers a tick for it
        Assert.Equal("Inspired by the routing plans of Coore & Crenshaw", CooreCrenshawRenderer.StyleCredit);
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "fonts", "sketches", "ArchitectsDaughter-Regular.ttf")));
    }

    [Fact]
    public void A_few_holes_get_a_short_card_with_a_row_for_each_tee_set()
    {
        var course = Fixture("features.course");   // par 4, 3 and 5, four tee sets
        using var r = Plan(course, options: new ScorecardMapOptions { Holes = new CourseHoles { TeeNames = ["Red", "White", "Blue", "Black"] } });
        Assert.Equal(["1", "2", "3", "TOTAL"], r.CardHeads());
        var rows = r.CardRows();
        Assert.Equal(["BLACK", "BLUE", "WHITE", "RED", "PAR"], rows.Select(x => x.Label));
        Assert.Equal([4, 3, 5, 12], rows[^1].Values);
        Assert.All(rows, x => Assert.Equal(x.Values.Take(3).Sum(), x.Values[^1]));
        Assert.True(rows[0].Values[^1] > rows[3].Values[^1]);
    }

    [Fact]
    public void A_course_with_no_holes_still_draws_and_has_no_card()
    {
        using var r = Plan(Samples.Course("falcons-nest.course"));
        Assert.Empty(r.CardHeads());
        Assert.Empty(r.CardRows());
        Assert.Empty(r.NumberSpots);
        using var bmp = Render(r, 0.3f);
        Assert.Contains(bmp.Pixels, p => p.Red < 160);
    }

    [Fact]
    public void North_up_looks_north_and_the_page_is_never_mirrored()
    {
        using var r = Plan(Fixture("features.course"), options: new ScorecardMapOptions { AutoRotate = false });
        SKPoint o = r.View.Map(new Vec2(0, 0), 0), north = r.View.Map(new Vec2(0, -100), 0), east = r.View.Map(new Vec2(-100, 0), 0);
        Assert.Equal(o.X, north.X, 2);
        Assert.True(north.Y < o.Y);
        Assert.True(east.X > o.X);
    }

    [Fact]
    public void Trees_stand_up_and_bushes_are_not_trees()
    {
        // Made-up planting on a fixture: the same grove once as trees and once as bushes.
        const string tree = "Assets/Foliage/SpeedTree/Trees/Birch_River/Prefabs/Birch", bush = "Assets/Foliage/SpeedTree/Bushes/AfghanBushes/Prefabs/AfghanBush03";
        (int, int) Planted(string asset, int across)
        {
            var course = Fixture("features.course");
            var tee = course.Holes[0].Tees[0];
            var grove = Enumerable.Range(0, across * across).Select(i => new PlacedObject(asset, new Vec2(tee.X + 25 + i % across * 6, tee.Z + 25 + i / across * 6), 1)).ToList();
            typeof(CourseModel).GetProperty(nameof(CourseModel.PlacedObjects))!.SetValue(course, grove);
            using var r = Plan(course);
            return (r.TreeCount, r.BushCount);
        }
        var (trees, none) = Planted(tree, 10);
        Assert.InRange(trees, 60, 100);
        Assert.Equal(0, none);
        var (never, bushes) = Planted(bush, 10);
        Assert.Equal(0, never);
        Assert.InRange(bushes, 30, 100);
        Assert.InRange(Planted(tree, 45).Item1, 100, 700);   // 2,025 trees are thinned until single ones show
    }

    [Fact]
    public void Tee_pads_that_overlap_stay_grey()
    {
        var course = Fixture("features.course");   // hole 2's back tees stand close enough for their pads to overlap
        var tees = course.Holes.Single(h => h.Number == 2).Tees;
        using var r = Plan(course); using var bmp = Render(r, 2);
        foreach (var (a, b) in new[] { (tees[1], tees[2]), (tees[2], tees[3]) })
        {
            Vec2 on = (b - a).Normalized();
            Assert.InRange((a - b).Length, 9, 10);
            Assert.InRange(Tone(bmp, r.View.Map((a + b) * 0.5 + new Vec2(-on.Z, on.X) * 1.5)), 150, 215);
        }
    }

    /// <summary>No sample has a drawn pond with an island, so the water here is made up and laid over a fixture.</summary>
    [Fact]
    public void Ponds_creeks_and_walled_water_are_bare_paper_round_their_islands()
    {
        var course = Fixture("features.course");
        var layers = CourseLayers.From(course);
        var hole = course.Holes.Single(h => h.Number == 1);
        Vec2 tee = hole.Tees[0], pin = hole.Pins[0], on = (pin - tee).Normalized(), aside = new(-on.Z, on.X);
        Vec2 Beside(double along, double off) => tee + on * along + aside * off;
        List<Vec2> Ring(Vec2 c, double r) => Enumerable.Range(0, 48).Select(i => c + new Vec2(Math.Cos(i * Math.PI / 24), Math.Sin(i * Math.PI / 24)) * r).ToList();
        Vec2 pond = Beside(60, 45), walled = Beside(230, 0);
        layers.WaterBodies.Add([Ring(pond, 24), Ring(pond, 10)]);
        layers.WaterWalls.Add(Ring(walled, 13));
        layers.WaterWallOver.Add([]);
        layers.WaterRibbons.Add(new Ribbon([Beside(110, -40), Beside(110, 0), Beside(110, 40)], 12));
        using var wet = Plan(course, layers); using var dry = Plan(Fixture("features.course"));
        using var a = Render(wet, 2); using var b = Render(dry, 2);

        // The walled pond is on the fairway: grey turf without it, paper with it. Looked at beside the line of play, which crosses it.
        Vec2 inWall = walled + aside * 8;
        Assert.True(Tone(b, dry.View.Map(inWall)) < 200);
        Assert.True(Tone(a, wet.View.Map(inWall)) > 235, $"no water in the walled pond: {Tone(a, wet.View.Map(inWall))}");
        // The land has a pencil tone; the pond and the creek lose it, and the island keeps it.
        int paper = Tone(a, new SKPoint(850, 962)), shore = Tone(a, wet.View.Map(pond + aside * 17)), island = Tone(a, wet.View.Map(pond));
        Assert.True(island < shore, $"island {island}, pond {shore}, paper {paper}");
        Assert.True(Tone(a, wet.View.Map(Beside(110, 33))) > Tone(b, dry.View.Map(Beside(110, 33))), "no water in the creek");
    }

    [Fact, Trait("Speed", "Slow")]
    public void The_sea_is_drawn_on_a_coastal_course_and_not_inland()
    {
        using (var coast = Plan(Samples.Course("sagan-khushun.course"))) Assert.NotEmpty(coast.Sea);
        using (var inland = Plan(Samples.Course("murray-estate.course"))) Assert.Empty(inland.Sea);
    }

    [Fact, Trait("Speed", "Slow")]
    public void Cassimbo_stays_grey_fits_the_page_adds_up_and_renders_the_same_twice()
    {
        var course = Samples.Cassimbo;
        using var r = Plan(course, options: new ScorecardMapOptions { Credit = "A. Designer" });
        Assert.Equal(new SKSize(1700, 1100), r.Page);
        Assert.Equal(0, r.TreeCount);   // it has bushes but no trees
        Assert.True(r.BushCount > 1000);
        Assert.True(r.StrokeCount > 1000);
        foreach (var hole in course.Holes)
            foreach (var p in hole.Tees.Append(hole.Pins[0]))
            {
                var at = r.View.Map(p);
                Assert.True(at.X is > 90 and < 1610 && at.Y is > 60 and < 912, $"hole {hole.Number} runs into the strip or off the page");
            }

        var heads = r.CardHeads();
        Assert.Equal([.. Enumerable.Range(1, 9).Select(i => $"{i}"), "OUT", .. Enumerable.Range(10, 9).Select(i => $"{i}"), "IN", "TOTAL"], heads);
        Assert.All(r.CardRows(), row =>
        {
            Assert.Equal(heads.Count, row.Values.Count);
            Assert.Equal(row.Values.Take(9).Sum(), row.Values[9]);
            Assert.Equal(row.Values.Skip(10).Take(9).Sum(), row.Values[19]);
            Assert.Equal(row.Values[9] + row.Values[19], row.Values[20]);
        });

        // Every hole has its number, clear of the others and of the greens.
        Assert.Equal(course.Holes.Select(h => h.Number).Order(), r.NumberSpots.Keys.Order());
        var spots = r.NumberSpots.Values.ToList();
        for (int i = 0; i < spots.Count; i++)
            for (int j = 0; j < i; j++) Assert.True(SKPoint.Distance(spots[i], spots[j]) > 2 * CooreCrenshawRenderer.NumberRadius);
        var greens = CourseLayers.From(course).Greens.SelectMany(g => g).Select(p => r.View.Map(p)).ToList();
        Assert.All(spots, s => Assert.DoesNotContain(greens, g => SKPoint.Distance(s, g) < CooreCrenshawRenderer.NumberRadius));

        // A second renderer, so the lines are laid out afresh too.
        using var again = Plan(course, options: new ScorecardMapOptions { Credit = "A. Designer" });
        using var first = Render(r, 0.5f); using var second = Render(again, 0.5f);
        Assert.Equal(first.Bytes, second.Bytes);
        Assert.All(first.Pixels, p => Assert.InRange(Math.Max(p.Red, Math.Max(p.Green, p.Blue)) - Math.Min(p.Red, Math.Min(p.Green, p.Blue)), 0, 3));
    }

    [Fact]
    public void Builds_a_png_and_a_small_pdf()
    {
        string dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            ScorecardMapBuilder.Build(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", "features.course"), dir, new ScorecardMapOptions(),
                [MapThemeKind.CooreCrenshaw], pdf: true, scale: 1);
            var files = Directory.GetFiles(dir);
            Assert.Single(files, f => f.EndsWith("(Coore & Crenshaw).png"));
            Assert.True(new FileInfo(Assert.Single(files, f => f.EndsWith("(Coore & Crenshaw).pdf"))).Length < 5_000_000);
        }
        finally { Directory.Delete(dir, true); }
    }
}
