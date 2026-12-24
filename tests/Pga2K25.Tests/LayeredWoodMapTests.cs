using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>The Layered Wood scorecard map, inspired by the laser-cut wall maps of @thegolfprojectco.</summary>
[Trait("Area", "Products")]
public class LayeredWoodMapTests
{
    static LayeredWoodRenderer Plan(CourseModel course, CourseLayers? layers = null, ScorecardMapOptions? options = null) =>
        new(course, layers ?? CourseLayers.From(course), options ?? new ScorecardMapOptions());

    static CourseModel Fixture(string file) => CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", file)).ReadModel();

    static SKBitmap Render(LayeredWoodRenderer r, float scale)
    {
        var bmp = new SKBitmap((int)(r.Page.Width * scale), (int)(r.Page.Height * scale));
        using var canvas = new SKCanvas(bmp);
        canvas.Scale(scale);
        r.Draw(canvas);
        return bmp;
    }

    static bool Blue(SKColor c) => c.Blue > c.Red + 40 && c.Blue > c.Green + 20;
    static bool Green(SKColor c) => c.Green > c.Blue + 30 && c.Green >= c.Red;

    [Fact]
    public void Layered_Wood_is_a_style_with_its_credit()
    {
        Assert.Equal("Layered Wood", MapTheme.For(MapThemeKind.LayeredWood).Name);
        Assert.Contains(MapThemeKind.LayeredWood, Enum.GetValues<MapThemeKind>());   // so Studio offers a tick for it
        Assert.Equal("Inspired by @thegolfprojectco", LayeredWoodRenderer.StyleCredit);
    }

    [Fact]
    public void Its_font_ships_with_the_app()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "fonts", "wood");
        Assert.True(File.Exists(Path.Combine(folder, "Quicksand[wght].ttf")));
        Assert.True(File.Exists(Path.Combine(folder, "OFL-quicksand.txt")));
    }

    [Fact, Trait("Speed", "Slow")]
    public void A_few_holes_get_a_short_card_and_the_designer_only_when_there_is_one()
    {
        var course = Fixture("features.course");   // par 4, 3 and 5
        using var plain = Plan(course);
        var card = plain.CardColumns();
        Assert.Equal(["1", "2", "3", "TOTAL"], card.Select(x => x.Hole));
        Assert.Equal(card.Take(3).Sum(x => x.Yards), card[^1].Yards);
        Assert.Equal([$"LENGTH: {card[^1].Yards:N0}", "PAR: 12"], plain.Facts());

        using var credited = Plan(course, options: new ScorecardMapOptions { Credit = "A. Designer" });
        Assert.Equal("DESIGNER: A. DESIGNER", credited.Facts()[^1]);
    }

    [Fact, Trait("Speed", "Slow")]
    public void A_course_with_no_holes_still_draws_and_has_no_card()
    {
        using var none = Plan(Samples.Course("falcons-nest.course"));
        Assert.Empty(none.CardColumns());
        Assert.Empty(none.Facts());
        Assert.Empty(none.NumberSpots);
        using var bmp = Render(none, 0.2f);
        Assert.Contains(bmp.Pixels, Green);
    }

    [Fact, Trait("Speed", "Slow")]
    public void North_up_looks_north()
    {
        using var r = Plan(Fixture("features.course"), options: new ScorecardMapOptions { AutoRotate = false });
        var o = r.Projection.Map(new Vec2(0, 0)); var north = r.Projection.Map(new Vec2(0, -100));
        Assert.Equal(o.X, north.X, 2);
        Assert.True(north.Y < o.Y);
    }

    [Fact, Trait("Speed", "Slow")]
    public void Trees_make_the_tree_sheet_and_bushes_do_not()
    {
        // Made-up planting on a fixture: the same grove once as trees and once as bushes.
        const string tree = "Assets/Foliage/SpeedTree/Trees/Birch_River/Prefabs/Birch", bush = "Assets/Foliage/SpeedTree/Bushes/AfghanBushes/Prefabs/AfghanBush03";
        int Crowns(string asset)
        {
            var course = Fixture("features.course");
            var tee = course.Holes[0].Tees[0];
            var grove = Enumerable.Range(0, 100).Select(i => new PlacedObject(asset, new Vec2(tee.X + 25 + i % 10 * 6, tee.Z + 25 + i / 10 * 6), 1)).ToList();
            typeof(CourseModel).GetProperty(nameof(CourseModel.PlacedObjects))!.SetValue(course, grove);
            using var r = Plan(course);
            return r.CrownCount;
        }
        Assert.InRange(Crowns(tree), 10, 100);
        Assert.Equal(0, Crowns(bush));
    }

    /// <summary>No sample has a drawn pond with an island, so the water here is made up and laid over a fixture.</summary>
    [Fact, Trait("Speed", "Slow")]
    public void Ponds_creeks_and_walled_water_are_cut_into_the_board_round_their_islands()
    {
        var course = Fixture("features.course");
        var layers = CourseLayers.From(course);
        var hole = course.Holes.Single(h => h.Number == 1);
        Vec2 tee = hole.Tees[0], pin = hole.Pins[0];
        double length = Vec2.Distance(tee, pin), ax = (pin.X - tee.X) / length, az = (pin.Z - tee.Z) / length;
        Vec2 Beside(double along, double off) => new(tee.X + ax * along - az * off, tee.Z + az * along + ax * off);
        Vec2 On(Vec2 c, double r, double turn) => new(c.X + r * Math.Cos(turn), c.Z + r * Math.Sin(turn));
        List<Vec2> Ring(Vec2 c, double r) => Enumerable.Range(0, 48).Select(i => On(c, r, i * Math.PI / 24)).ToList();

        Vec2 pond = Beside(60, 0), walled = Beside(210, -36);
        layers.WaterBodies.Add([Ring(pond, 24), Ring(pond, 9)]);
        layers.WaterWalls.Add(Ring(walled, 14));
        layers.WaterWallOver.Add([Ring(On(walled, 14, 0), 9)]);   // turf drawn later, over the pond's edge
        layers.WaterRibbons.Add(new Ribbon([Beside(110, -40), Beside(110, 0), Beside(110, 40)], 6));

        using var r = Plan(course, layers);
        using var bmp = Render(r, 2);
        SKColor At(Vec2 v) { var p = r.Projection.Map(v); return bmp.GetPixel((int)(p.X * 2), (int)(p.Y * 2)); }
        for (int i = 0; i < 8; i++) Assert.True(Blue(At(On(pond, 16.5, i * Math.PI / 4 + 0.2))), $"no water in the pond at {i}");
        Assert.False(Blue(At(pond)), "the island is under water");
        Assert.True(Blue(At(On(walled, 5, Math.PI))), "no water in the walled pond");
        Assert.False(Blue(At(On(walled, 11, 0))), "the turf over the walled pond is under water");
        Assert.True(Blue(At(Beside(110, 12))), "no water in the creek");
    }

    [Fact, Trait("Speed", "Slow")]
    public void The_sea_is_drawn_on_a_coastal_course_and_not_inland()
    {
        using (var coast = Plan(Samples.Course("sagan-khushun.course"))) Assert.True(coast.HasSea);
        using (var inland = Plan(Samples.Course("murray-estate.course"))) Assert.False(inland.HasSea);
    }

    [Fact, Trait("Speed", "Slow")]
    public void Cassimbo_keeps_its_golf_clear_of_the_lettering_adds_up_and_renders_the_same_twice()
    {
        var course = Samples.Cassimbo;
        using var r = Plan(course, options: new ScorecardMapOptions { Credit = "A. DESIGNER" });
        Assert.Equal(new SKSize(1400, 1100), r.Page);
        Assert.Equal(0, r.CrownCount);   // it has bushes but no trees
        foreach (var hole in course.Holes)
            foreach (var p in hole.Tees.Append(hole.Pins[0]))
                Assert.True(r.IsOpen(r.Projection.Map(p)), $"hole {hole.Number} lies under the frame or the lettering");

        var card = r.CardColumns();
        var holes = card.Where(x => !x.Total).ToList();
        Assert.Equal(18, holes.Count);
        Assert.Equal(holes.Take(9).Sum(x => x.Yards), card.Single(x => x.Hole == "OUT").Yards);
        Assert.Equal(holes.Skip(9).Sum(x => x.Yards), card.Single(x => x.Hole == "IN").Yards);
        Assert.Equal(holes.Sum(x => x.Yards), card.Single(x => x.Hole == "TOTAL").Yards);
        Assert.Equal(holes.Sum(x => x.Par), card.Single(x => x.Hole == "TOTAL").Par);

        // A second renderer, so the boards and shapes are made afresh too.
        using var again = Plan(course, options: new ScorecardMapOptions { Credit = "A. DESIGNER" });
        using var first = Render(r, 0.25f);
        using var second = Render(again, 0.25f);
        Assert.Equal(first.Bytes, second.Bytes);

        // Every hole has its number, and no two touch.
        Assert.Equal(course.Holes.Select(h => h.Number).Order(), r.NumberSpots.Keys.Order());
        var spots = r.NumberSpots.Values.ToList();
        for (int i = 0; i < spots.Count; i++)
            for (int j = 0; j < i; j++) Assert.True(SKPoint.Distance(spots[i], spots[j]) > 21);
    }
}
