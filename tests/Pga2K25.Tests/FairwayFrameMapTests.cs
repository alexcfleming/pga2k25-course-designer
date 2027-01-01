using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>The FairwayFrame scorecard map: shaded land fading into parchment, the golf over it and the scorecard below.</summary>
[Trait("Area", "Products")]
public class FairwayFrameMapTests
{
    static FairwayFrameRenderer Print(CourseModel course, CourseLayers? layers = null, ScorecardMapOptions? options = null) =>
        new(course, layers ?? CourseLayers.From(course), options ?? new ScorecardMapOptions());

    static CourseModel Fixture(string file) => CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", file)).ReadModel();

    static SKBitmap Render(FairwayFrameRenderer r, float scale)
    {
        var bmp = new SKBitmap((int)(r.Page.Width * scale), (int)(r.Page.Height * scale));
        using var canvas = new SKCanvas(bmp);
        canvas.Scale(scale);
        r.Draw(canvas, scale);
        return bmp;
    }

    /// <summary>How far a pixel is from a colour, on its worst channel.</summary>
    static int Off(SKBitmap bmp, SKPoint p, string colour)
    {
        SKColor c = bmp.GetPixel((int)p.X, (int)p.Y), w = SKColor.Parse(colour);
        return Math.Max(Math.Abs(c.Red - w.Red), Math.Max(Math.Abs(c.Green - w.Green), Math.Abs(c.Blue - w.Blue)));
    }

    const string GreenTone = "#5A6040", WaterTone = "#7D9192";

    [Fact]
    public void FairwayFrame_is_a_style_with_its_credit_and_fonts()
    {
        Assert.Equal("FairwayFrame", MapTheme.For(MapThemeKind.FairwayFrame).Name);
        Assert.Equal("Inspired by FairwayFrame", FairwayFrameRenderer.StyleCredit);
        foreach (string font in new[] { "lora/Lora[wght].ttf", "lora/Lora-Italic[wght].ttf", "homeprint/Inter[opsz,wght].ttf" })
            Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "fonts", font)), font);
    }

    [Fact]
    public void Only_the_styles_with_a_handicap_line_wait_for_the_play_out() =>
        Assert.Equal([MapThemeKind.ClubMap, MapThemeKind.FairwayFrame], Enum.GetValues<MapThemeKind>().Where(MapTheme.PrintsHandicaps));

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

    [Fact]
    public void The_scorecard_gives_par_the_longest_and_the_shortest_tees_by_name()
    {
        using var r = Print(Fixture("features.course"), options: new ScorecardMapOptions { Holes = new CourseHoles { TeeNames = ["Red", "White", "Blue", "Black"] } });
        var rows = r.Card();
        Assert.Equal(["PAR", "BLACK", "RED"], rows.Select(x => x.Name));   // no handicaps worked out: no line of dashes
        Assert.Equal(["4", "3", "5"], rows[0].Cells);
        Assert.True(rows[1].Sum!.Sum() > rows[2].Sum!.Sum());
        Assert.Equal(FormattableString.Invariant($"3 HOLES  ·  PAR 12  ·  BLACK TEES  ·  {rows[1].Sum!.Sum():N0} YARDS"), r.Totals());
    }

    [Fact]
    public void Handicaps_are_printed_by_hole_and_never_added_up()
    {
        using var r = Print(Fixture("features.course"), options: new ScorecardMapOptions { StrokeIndex = new Dictionary<int, int> { [1] = 3, [3] = 1 } });
        var row = r.Card()[^1];
        Assert.Equal("HCP", row.Name);
        Assert.Equal(["3", "–", "1"], row.Cells);
        Assert.Null(row.Sum);
    }

    [Fact]
    public void The_line_under_the_name_gives_the_place_and_the_designer_and_is_blank_with_neither()
    {
        var course = Fixture("clean.course"); var layers = CourseLayers.From(course);
        using var blank = Print(course, layers); using var said = Print(course, layers, new ScorecardMapOptions { Credit = "A. Designer", PlaceLines = ["Somewhere", "Far Away"] });
        Assert.Equal("", blank.Under());
        Assert.Equal("SOMEWHERE, FAR AWAY  ·  DESIGNED BY A. DESIGNER", said.Under());
    }

    [Fact]
    public void A_course_with_no_holes_still_draws_and_has_no_scorecard()
    {
        using var r = Print(Samples.Course("falcons-nest.course"));
        Assert.Empty(r.Card());
        Assert.Equal("", r.Totals());
        Assert.Empty(r.NumberSpots);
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
        Assert.InRange(Off(bmp, r.Projection.Map(pond + on * 23), WaterTone), 0, 3);
        Assert.InRange(Off(bmp, r.Projection.Map(pond), WaterTone), 20, 255);
        Assert.InRange(Off(bmp, r.Projection.Map(hole.Pins[0] + aside * 5), GreenTone), 0, 3);
    }

    [Fact]
    public void A_green_no_hole_plays_to_is_left_off()
    {
        var course = Fixture("features.course"); var layers = CourseLayers.From(course);
        var hole = course.Holes.Single(h => h.Number == 1);
        Vec2 tee = hole.Tees[0], pin = hole.Pins[0], on = (pin - tee).Normalized(), spare = tee + on * 60 + new Vec2(-on.Z, on.X) * 45;
        layers.Greens.Add(Enumerable.Range(0, 24).Select(i => spare + new Vec2(Math.Cos(i * Math.PI / 12), Math.Sin(i * Math.PI / 12)) * 12).ToList());
        using var r = Print(course, layers); using var bmp = Render(r, 1);
        Assert.InRange(Off(bmp, r.Projection.Map(spare), GreenTone), 20, 255);
    }

    [Fact, Trait("Speed", "Slow")]
    public void The_sea_is_drawn_beside_a_coastal_course_and_not_inland()
    {
        using (var coast = Print(Samples.Course("sagan-khushun.course"))) Assert.True(coast.HasSea);
        using (var inland = Print(Samples.Course("murray-estate.course"))) Assert.False(inland.HasSea);
    }

    [Fact, Trait("Speed", "Slow")]
    public void Cassimbo_stays_on_its_map_keeps_its_numbers_apart_and_renders_the_same_twice()
    {
        var course = Samples.Cassimbo; var options = new ScorecardMapOptions { Credit = "A. Designer", PlaceLines = ["Somewhere", "Far Away"] };
        using var r = Print(course, options: options);
        foreach (var p in course.Holes.SelectMany(h => h.Tees.Append(h.Pins[0])))
        {
            var at = r.Projection.Map(p);
            Assert.True(at.X > 100 && at.X < r.Page.Width - 100 && at.Y > 350 && at.Y < 1990, $"{at} is off the map");
        }
        Assert.Equal(course.Holes.Select(h => h.Number).Order(), r.NumberSpots.Keys.Order());
        var spots = r.NumberSpots.Values.ToList();
        for (int i = 0; i < spots.Count; i++)
        {
            for (int j = 0; j < i; j++) Assert.True(SKPoint.Distance(spots[i], spots[j]) > 2 * FairwayFrameRenderer.DiscRadius, "two numbers overlap");
            Assert.True(SKPoint.Distance(spots[i], r.CompassSpot) > 56 + FairwayFrameRenderer.DiscRadius, "a number runs under the compass");
        }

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
                [MapThemeKind.FairwayFrame], pdf: true, scale: 1);
            var files = Directory.GetFiles(dir);
            Assert.Single(files, f => f.EndsWith("(FairwayFrame).png"));
            Assert.True(new FileInfo(Assert.Single(files, f => f.EndsWith("(FairwayFrame).pdf"))).Length < 5_000_000);
        }
        finally { Directory.Delete(dir, true); }
    }
}
