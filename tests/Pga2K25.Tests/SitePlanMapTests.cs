using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>RGD Style 3, the painted overall site plan after Renaissance Golf Design's.</summary>
[Trait("Area", "Products")]
public class SitePlanMapTests
{
    static SitePlanRenderer Plan(CourseModel course, CourseLayers? layers = null, ScorecardMapOptions? options = null) =>
        new(course, layers ?? CourseLayers.From(course), options ?? new ScorecardMapOptions());

    static CourseModel Fixture(string file) => CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", file)).ReadModel();

    static SKBitmap Render(SitePlanRenderer r, float scale)
    {
        var bmp = new SKBitmap((int)(r.Page.Width * scale), (int)(r.Page.Height * scale));
        using var canvas = new SKCanvas(bmp);
        canvas.Scale(scale);
        r.Draw(canvas);
        return bmp;
    }

    static void Plant(CourseModel course, IEnumerable<PlacedObject> objects) =>
        typeof(CourseModel).GetProperty(nameof(CourseModel.PlacedObjects))!.SetValue(course, objects.ToList());

    static bool Blue(SKColor c) => c.Blue > c.Red + 40 && c.Blue > c.Green + 15;
    static bool Green(SKColor c) => c.Green > c.Blue + 40 && c.Green > c.Red + 15;

    [Fact]
    public void Rgd_Style_3_is_a_style_with_its_credit()
    {
        Assert.Equal("RGD Style 3", MapTheme.For(MapThemeKind.SitePlan).Name);
        Assert.Contains(MapThemeKind.SitePlan, Enum.GetValues<MapThemeKind>());   // so Studio offers a tick for it
        Assert.Equal("Inspired by RGD", SitePlanRenderer.StyleCredit);
    }

    [Fact, Trait("Speed", "Slow")]
    public void A_few_holes_get_one_block_that_adds_up()
    {
        using var r = Plan(Fixture("features.course"));   // par 4, 3 and 5
        var rows = r.CardRows(back: false);
        Assert.Equal(["1", "2", "3", "total"], rows.Select(x => x.Hole));
        Assert.Equal(12, rows[^1].Par);
        for (int t = 0; t < r.CardTees().Count; t++) Assert.Equal(rows.Take(3).Sum(x => x.Yards[t]), rows[^1].Yards[t]);
        Assert.Empty(r.CardRows(back: true));
        Assert.StartsWith("par 12", r.Facts);
    }

    [Fact, Trait("Speed", "Slow")]
    public void A_course_with_no_holes_still_draws_and_has_no_card()
    {
        using var none = Plan(Samples.Course("falcons-nest.course"));
        Assert.Empty(none.CardRows(back: false));
        Assert.Empty(none.NumberSpots);
        Assert.DoesNotContain("par", none.Facts);
        using var bmp = Render(none, 0.2f);
        Assert.Contains(bmp.Pixels, Green);
    }

    [Fact, Trait("Speed", "Slow")]
    public void Trees_are_drawn_and_bushes_are_not_drawn_as_trees()
    {
        const string tree = "Assets/Foliage/SpeedTree/Trees/Birch_River/Prefabs/Birch", bush = "Assets/Foliage/SpeedTree/Bushes/AfghanBushes/Prefabs/AfghanBush03";
        int Trees(string asset)
        {
            var course = Fixture("features.course");
            var tee = course.Holes[0].Tees[0];
            Plant(course, Enumerable.Range(0, 100).Select(i => new PlacedObject(asset, new Vec2(tee.X + 25 + i % 10 * 6, tee.Z + 25 + i / 10 * 6), 1)));
            using var r = Plan(course);
            return r.TreeCount;
        }
        Assert.Equal(100, Trees(tree));
        Assert.Equal(0, Trees(bush));
    }

    [Fact, Trait("Speed", "Slow")]
    public void The_land_never_runs_off_the_paper()
    {
        foreach (var course in new[] { Fixture("features.course"), Samples.Cassimbo })
        {
            using var r = Plan(course);
            for (float x = 0; x <= r.Page.Width; x += 4) { Assert.False(r.IsLand(new SKPoint(x, 6))); Assert.False(r.IsLand(new SKPoint(x, r.Page.Height - 6))); }
            for (float y = 0; y <= r.Page.Height; y += 4) { Assert.False(r.IsLand(new SKPoint(6, y))); Assert.False(r.IsLand(new SKPoint(r.Page.Width - 6, y))); }
        }
    }

    [Fact, Trait("Speed", "Slow")]
    public void Trees_past_the_painted_land_are_left_out()
    {
        const string tree = "Assets/Foliage/SpeedTree/Trees/Birch_River/Prefabs/Birch";
        var course = Fixture("features.course"); var layers = CourseLayers.From(course);
        using var bare = Plan(course, layers);
        var spots = Enumerable.Range(0, 40000).Select(i => new Vec2(-1000 + i % 200 * 10, -1000 + i / 200 * 10))
            .Where(p => layers.DistanceToPlay(p) <= 119 && !bare.IsLand(bare.Projection.Map(p))).ToList();
        Assert.True(spots.Count > 40);
        Plant(course, spots.Select(p => new PlacedObject(tree, p, 1)));
        using var r = Plan(course);
        Assert.InRange(r.TreeCount, 0, spots.Count / 4);   // the painted edge is ragged, so a few just past the outline still stand on paint
    }

    [Fact]
    public void A_clubhouse_is_found_ready_made_or_built_from_pieces()
    {
        var course = Fixture("features.course");
        var layers = CourseLayers.From(course);
        var at = course.Holes[0].Tees[0] + new Vec2(30, 0);
        const string pack = "Assets/CourseProps/ModularPacks/Stone01/";
        PlacedObject Piece(string name, double x, double z) => new(pack + name, at + new Vec2(x, z), 1);

        Plant(course, []);
        Assert.Null(SitePlanRenderer.FindClubhouse(course, layers));
        Plant(course, [Piece("MP_Stone01_Railing_02Prefab", 0, 0), Piece("MP_Stone01_Stairs00_LeftPrefab", 9, 0)]);   // walls alone are no clubhouse
        Assert.Null(SitePlanRenderer.FindClubhouse(course, layers));

        Plant(course, [Piece("MP_Stone01_ClubhousePrefab", 0, 0), Piece("MP_Stone01_BuildingA_Entrance01Prefab", 20, 0), Piece("MP_Stone01_Railing_02Prefab", 20, 8), Piece("MP_Stone01_Railing_02Prefab", 400, 0)]);
        var built = SitePlanRenderer.FindClubhouse(course, layers)!;
        Assert.All(new[] { new Vec2(0, 0), new Vec2(20, 0), new Vec2(20, 8) }, p => Assert.True(Geometry.Contains(built.ToList(), at + p)));
        Assert.True(Geometry.Area(built.ToList()) < 700);   // the stray railing isn't part of it

        Plant(course, [new PlacedObject("Assets/CourseProps/Buildings/Clubhouses/ClubhousePrefab", at, 1)]);
        Assert.Equal(880, Geometry.Area(SitePlanRenderer.FindClubhouse(course, layers)!.ToList()), 1);
    }

    /// <summary>No sample has a drawn pond with an island, so the water here is made up and laid over a fixture.</summary>
    [Fact, Trait("Speed", "Slow")]
    public void Ponds_and_creeks_are_drawn_round_their_islands()
    {
        var course = Fixture("features.course");
        var layers = CourseLayers.From(course);
        var hole = course.Holes.Single(h => h.Number == 1);
        Vec2 tee = hole.Tees[0], pin = hole.Pins[0];
        double length = Vec2.Distance(tee, pin), ax = (pin.X - tee.X) / length, az = (pin.Z - tee.Z) / length;
        Vec2 Beside(double along, double off) => new(tee.X + ax * along - az * off, tee.Z + az * along + ax * off);
        Vec2 On(Vec2 c, double r, double turn) => new(c.X + r * Math.Cos(turn), c.Z + r * Math.Sin(turn));
        List<Vec2> Ring(Vec2 c, double r) => Enumerable.Range(0, 48).Select(i => On(c, r, i * Math.PI / 24)).ToList();
        Vec2 pond = Beside(80, 45);
        layers.WaterBodies.Add([Ring(pond, 24), Ring(pond, 9)]);
        layers.WaterRibbons.Add(new Ribbon([Beside(130, 12), Beside(130, 50)], 8));

        using var r = Plan(course, layers);
        Assert.True(r.HasWater);
        using var bmp = Render(r, 2);
        SKColor At(Vec2 v) { var p = r.Projection.Map(v); return bmp.GetPixel((int)(p.X * 2), (int)(p.Y * 2)); }
        for (int i = 0; i < 8; i++) Assert.True(Blue(At(On(pond, 16.5, i * Math.PI / 4 + 0.2))), $"no water in the pond at {i}");
        Assert.False(Blue(At(pond)), "the island is under water");
        Assert.True(Blue(At(Beside(130, 30))), "no water in the creek");
    }

    [Fact, Trait("Speed", "Slow")]
    public void The_sea_is_drawn_on_a_coastal_course()
    {
        using var coast = Plan(Samples.Course("sagan-khushun.course"));
        Assert.True(coast.HasSea);
    }

    [Fact, Trait("Speed", "Slow")]
    public void Cassimbo_keeps_its_land_clear_of_the_lettering_adds_up_and_renders_the_same_twice()
    {
        var course = Samples.Cassimbo;
        var options = new ScorecardMapOptions { Credit = "A. Designer", PlaceLines = ["Somewhere"], AutoRotate = false };
        using var r = Plan(course, options: options);
        Assert.Equal(new SKSize(1400, 1100), r.Page);
        var north = r.Projection.MapDirection(MapProjection.North);
        Assert.Equal(-1, north.Y, 3);
        foreach (var hole in course.Holes)
            foreach (var p in hole.Tees.Append(hole.Pins[0]))
            {
                Assert.True(r.IsOpen(r.Projection.Map(p)), $"hole {hole.Number} lies under the lettering");
                Assert.True(r.IsLand(r.Projection.Map(p)), $"hole {hole.Number} is off the land");
            }

        var tees = r.CardTees();
        Assert.Equal(2, tees.Count);   // four sets: the shortest and the longest
        var front = r.CardRows(back: false); var back = r.CardRows(back: true);
        Assert.Equal((10, 10), (front.Count, back.Count));
        Assert.Equal(("out", "in"), (front[^1].Hole, back[^1].Hole));
        foreach (var nine in new[] { front, back })
        {
            Assert.Equal(nine.Take(9).Sum(x => x.Par), nine[^1].Par);
            for (int t = 0; t < 2; t++) Assert.Equal(nine.Take(9).Sum(x => x.Yards[t]), nine[^1].Yards[t]);
        }

        // A second renderer, so the painting and shapes are made afresh too.
        using var again = Plan(course, options: options);
        using var first = Render(r, 0.25f);
        using var second = Render(again, 0.25f);
        Assert.Equal(first.Bytes, second.Bytes);

        Assert.Equal(course.Holes.Select(h => h.Number).Order(), r.NumberSpots.Keys.Order());
        var spots = r.NumberSpots.Values.ToList();
        for (int i = 0; i < spots.Count; i++)
            for (int j = 0; j < i; j++) Assert.True(SKPoint.Distance(spots[i], spots[j]) > 16);
    }
}
