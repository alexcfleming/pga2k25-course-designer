using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>The Strantz Style scorecard map, inspired by the routing plans of Michael Strantz Studios.</summary>
[Trait("Area", "Products")]
public class StrantzStyleMapTests
{
    static readonly DateOnly Date = new(2026, 12, 22);

    static StrantzPlanRenderer Plan(CourseModel course, CourseLayers? layers = null, string? credit = null) =>
        new(course, layers ?? CourseLayers.From(course), new ScorecardMapOptions { Credit = credit ?? "", PlanDate = Date });

    static CourseModel Fixture(string file) => CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", file)).ReadModel();

    static SKBitmap Render(StrantzPlanRenderer r, float scale)
    {
        var bmp = new SKBitmap((int)(r.Page.Width * scale), (int)(r.Page.Height * scale));
        using var canvas = new SKCanvas(bmp);
        canvas.Scale(scale);
        r.Draw(canvas);
        return bmp;
    }

    [Fact]
    public void Strantz_Style_is_a_style_with_its_credit()
    {
        Assert.Equal("Strantz Style", MapTheme.For(MapThemeKind.StrantzStyle).Name);
        Assert.Contains(MapThemeKind.StrantzStyle, Enum.GetValues<MapThemeKind>());   // so Studio offers a tick for it
        Assert.Equal("Inspired by Michael Strantz Studios", StrantzPlanRenderer.StyleCredit);
    }

    [Theory]
    [InlineData("clubmap", "Sancreek-Regular.ttf")]
    [InlineData("record", "Rye-Regular.ttf")]
    [InlineData("sketches", "OldStandard-Bold.ttf")]
    [InlineData("sketches", "Caveat[wght].ttf")]
    public void Its_fonts_ship_with_the_app(string family, string file) =>
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "fonts", family, file)));

    [Theory]
    [InlineData("Cassimbo", "Cassimbo")]
    [InlineData("Murray Estate", "Murray|Estate")]
    [InlineData("The Links at Long Point", "The Links at|Long Point")]
    [InlineData("Llanfairpwllgwyngyll", "Llanfairpwllgwyngyll")]
    public void A_long_name_breaks_into_two_even_lines(string name, string lines) =>
        Assert.Equal(lines, string.Join('|', StrantzPlanRenderer.TitleLines(name)));

    [Fact, Trait("Speed", "Slow")]
    public void A_lone_tree_is_drawn()
    {
        var course = Fixture("features.course"); var layers = CourseLayers.From(course);
        var at = course.Holes[0].Tees[0] + new Vec2(40, 0);
        int Inked(params PlacedObject[] trees)
        {
            typeof(CourseModel).GetProperty(nameof(CourseModel.PlacedObjects))!.SetValue(course, trees.ToList());
            using var r = Plan(course, layers); using var bmp = Render(r, 3);
            var p = r.Projection.Map(at); int dark = 0;
            for (int y = -15; y <= 15; y++) for (int x = -15; x <= 15; x++) if (bmp.GetPixel((int)(p.X * 3) + x, (int)(p.Y * 3) + y).Red < 140) dark++;
            return dark;
        }
        int without = Inked(), with = Inked(new PlacedObject("Assets/Foliage/SpeedTree/Trees/Birch_River/Prefabs/Birch", at, 1));
        Assert.True(with > without + 30, $"{without} dark pixels without the tree, {with} with it");
    }

    [Fact]
    public void A_few_holes_get_a_card_with_only_a_total()
    {
        using var r = Plan(Fixture("features.course"));   // par 4, 3 and 5
        var card = r.CardColumns();
        Assert.Equal(["1", "2", "3", "TOTAL"], card.Select(x => x.Hole));
        Assert.Equal(12, card[^1].Par);
        Assert.Equal(card.Take(3).Sum(x => x.Yards), card[^1].Yards);
    }

    [Fact]
    public void A_course_with_no_holes_still_draws_and_has_no_card()
    {
        using var none = Plan(Samples.Course("falcons-nest.course"));
        Assert.Empty(none.CardColumns());
        using var bmp = Render(none, 0.2f);
        Assert.Empty(none.NumberSpots);
    }

    /// <summary>No sample has a drawn pond with an island, so the water here is made up and laid over a fixture.</summary>
    [Fact]
    public void Ponds_creeks_and_walled_water_get_a_heavy_bank_round_bare_paper()
    {
        var course = Fixture("features.course");
        var layers = CourseLayers.From(course);
        var hole = course.Holes.Single(h => h.Number == 1);
        Vec2 tee = hole.Tees[0], pin = hole.Pins[0];
        double length = Math.Sqrt(Math.Pow(pin.X - tee.X, 2) + Math.Pow(pin.Z - tee.Z, 2));
        double ax = (pin.X - tee.X) / length, az = (pin.Z - tee.Z) / length;
        Vec2 Beside(double along, double off) => new(tee.X + ax * along - az * off, tee.Z + az * along + ax * off);
        List<Vec2> Ring(Vec2 c, double r) => Enumerable.Range(0, 48).Select(i => new Vec2(c.X + r * Math.Cos(i * Math.PI / 24), c.Z + r * Math.Sin(i * Math.PI / 24))).ToList();

        Vec2 On(Vec2 c, double radius, int i) => new(c.X + radius * Math.Cos(i * Math.PI / 6 + 0.2), c.Z + radius * Math.Sin(i * Math.PI / 6 + 0.2));
        Vec2 pond = Beside(60, 0), walled = Beside(210, -36);
        layers.WaterBodies.Add([Ring(pond, 22), Ring(pond, 7)]);
        layers.WaterWalls.Add(Ring(walled, 12));
        layers.WaterWallOver.Add([Ring(On(walled, 12, 3), 6)]);   // turf drawn later, over the pond's edge
        layers.WaterRibbons.Add(new Ribbon([Beside(95, -50), Beside(110, 0), Beside(105, 50)], 4));

        using var r = Plan(course, layers);
        using var bmp = Render(r, 2);
        int Dark(Vec2 at, float reach)
        {
            var p = r.Projection.Map(at);
            int n = 0;
            for (float y = p.Y - reach; y <= p.Y + reach; y += 0.5f)
                for (float x = p.X - reach; x <= p.X + reach; x += 0.5f)
                    if (bmp.GetPixel((int)(x * 2), (int)(y * 2)).Red < 60) n++;
            return n;
        }
        for (int i = 0; i < 12; i++)
        {
            Assert.True(Dark(On(pond, 22, i), 3) > 12, $"the pond's bank is missing at {i}");
            Assert.True(Dark(On(pond, 7, i), 3) > 12, $"the island's bank is missing at {i}");
            if (i == 3) Assert.Equal(0, Dark(On(walled, 12, i), 2));   // the turf hides the bank
            else if (i is < 2 or > 4) Assert.True(Dark(On(walled, 12, i), 3) > 12, $"the walled pond's bank is missing at {i}");
            Assert.True(Dark(On(walled, 6, i), 2) == 0, $"the walled pond is not bare paper at {i}");
        }
        Assert.True(Dark(Beside(107.5, 25), 6) > 40, "the creek's banks are missing");
    }

    [Fact, Trait("Speed", "Slow")]
    public void The_sea_is_drawn_on_a_coastal_course_and_not_inland()
    {
        using (var coast = Plan(Samples.Cassimbo)) Assert.NotEmpty(coast.Sea);
        using (var inland = Plan(Samples.Course("murray-estate.course"))) Assert.Empty(inland.Sea);
    }

    [Fact, Trait("Speed", "Slow")]
    public void Cassimbo_keeps_its_golf_clear_of_the_frame_adds_up_and_renders_the_same_twice()
    {
        var course = Samples.Cassimbo;
        using var r = Plan(course, credit: "A. DESIGNER");
        Assert.Equal(new SKSize(1400, 1100), r.Page);
        foreach (var hole in course.Holes)
            foreach (var p in hole.Tees.Append(hole.Pins[0]))
                Assert.True(StrantzPlanRenderer.IsOpen(r.Projection.Map(p)), $"hole {hole.Number} lies under the frame, plate, seal or lasso");

        var card = r.CardColumns();
        var holes = card.Where(x => !x.Total).ToList();
        Assert.Equal(18, holes.Count);
        Assert.Equal(holes.Take(9).Sum(x => x.Yards), card.Single(x => x.Hole == "OUT").Yards);
        Assert.Equal(holes.Skip(9).Sum(x => x.Yards), card.Single(x => x.Hole == "IN").Yards);
        Assert.Equal(holes.Sum(x => x.Yards), card.Single(x => x.Hole == "TOTAL").Yards);
        Assert.Equal(holes.Sum(x => x.Par), card.Single(x => x.Hole == "TOTAL").Par);

        using var first = Render(r, 0.25f);
        using var second = Render(r, 0.25f);
        Assert.Equal(first.Bytes, second.Bytes);

        // Every hole has its number, and no two touch.
        Assert.Equal(course.Holes.Select(h => h.Number).Order(), r.NumberSpots.Keys.Order());
        var spots = r.NumberSpots.Values.ToList();
        for (int i = 0; i < spots.Count; i++)
            for (int j = 0; j < i; j++) Assert.True(SKPoint.Distance(spots[i], spots[j]) > 20);

        // Black, white and grey only.
        Assert.All(first.Pixels, c => Assert.True(Math.Max(c.Red, Math.Max(c.Green, c.Blue)) - Math.Min(c.Red, Math.Min(c.Green, c.Blue)) < 26));
    }
}
