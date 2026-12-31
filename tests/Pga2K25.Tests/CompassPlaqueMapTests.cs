using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>The Compass Plaque scorecard map: a bronze plaque with a rose of the holes over the course and its landform.</summary>
[Trait("Area", "Products")]
public class CompassPlaqueMapTests
{
    static CompassPlaqueRenderer Print(CourseModel course, ScorecardMapOptions? options = null) => new(course, CourseLayers.From(course), options ?? new ScorecardMapOptions());

    static CourseModel Fixture(string file) => CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", file)).ReadModel();

    static SKBitmap Render(CompassPlaqueRenderer r, float scale)
    {
        var bmp = new SKBitmap((int)(r.Page.Width * scale), (int)(r.Page.Height * scale));
        using var canvas = new SKCanvas(bmp);
        canvas.Scale(scale);
        r.Draw(canvas, scale);
        return bmp;
    }

    static float FromMiddle(SKPoint p) => SKPoint.Distance(p, new SKPoint(CompassPlaqueRenderer.Middle, CompassPlaqueRenderer.Middle));

    [Fact]
    public void Compass_Plaque_is_a_style_with_its_credit_and_font()
    {
        Assert.Equal("Compass Plaque", MapTheme.For(MapThemeKind.CompassPlaque).Name);
        Assert.Equal("Inspired by gradegolf", CompassPlaqueRenderer.StyleCredit);
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "fonts", "lora", "Lora[wght].ttf")));
    }

    [Fact]
    public void The_designer_and_year_are_printed_only_with_a_credit()
    {
        var course = Fixture("clean.course");
        using var blank = Print(course); using var named = Print(course, new ScorecardMapOptions { Credit = "A. Designer", Year = 2020 });
        Assert.Null(blank.Maker);
        Assert.Equal(["A. Designer", "2020"], named.Maker!.Lines);
        Assert.False(named.Maker.Box.IntersectsWith(named.Title!.Box));
    }

    [Fact]
    public void Each_line_points_from_the_back_tee_to_the_green_with_north_up()
    {
        var course = Fixture("features.course");
        using var r = Print(course);
        Assert.Equal(course.Holes.Count, r.Rose.Count);
        foreach (var hole in course.Holes)
        {
            var ray = r.Rose.Single(x => x.Number == hole.Number);
            SKPoint tee = r.Projection.Map(hole.Tees[^1]), green = r.Projection.Map(hole.Route[^1]), on = green - tee;
            Assert.Equal(on.X / on.Length, ray.Way.X, 3); Assert.Equal(on.Y / on.Length, ray.Way.Y, 3);
            Assert.InRange(Math.Abs((Math.Atan2(on.X, -on.Y) * 180 / Math.PI - ray.Bearing + 540) % 360 - 180), 0, 0.6);
        }
        // The game's north is −Z and its east −X.
        SKPoint o = r.Projection.Map(default), north = r.Projection.Map(new Vec2(0, -50)), east = r.Projection.Map(new Vec2(-50, 0));
        Assert.True(north.Y < o.Y && east.X > o.X);
    }

    [Fact]
    public void The_smallest_circle_holds_every_point()
    {
        var (c, r) = CompassPlaqueRenderer.CircleRound([new(0, 0), new(10, 0), new(5, 5), new(5, -5), new(6, 1)]);
        Assert.Equal((5.0, 0.0, 5.0), (Math.Round(c.X, 6), Math.Round(c.Z, 6), Math.Round(r, 6)));
        var random = new Random(4); var some = Enumerable.Range(0, 300).Select(_ => new Vec2(random.NextDouble() * 900, random.NextDouble() * 400)).ToList();
        var (centre, radius) = CompassPlaqueRenderer.CircleRound(some);
        Assert.All(some, p => Assert.True(Vec2.Distance(p, centre) <= radius + 1e-3));
        Assert.True(some.Count(p => Vec2.Distance(p, centre) > radius - 1e-3) >= 2);
        Assert.Equal(0, CompassPlaqueRenderer.CircleRound([]).Radius);
    }

    [Fact]
    public void An_unshaped_plot_has_no_landform_and_a_coast_raises_the_land()
    {
        using var flat = Print(new CourseModel { Name = "Flat", Version = GameVersion.PGA2K25, SchemaVersion = 49, SurfaceSplines = [], SurfaceBrushes = [], PlacedObjects = [], HeightStamps = [], Holes = Fixture("features.course").Holes });
        Assert.Equal(CompassPlaqueRenderer.LandformKind.None, flat.Landform);
        using var coast = Print(Samples.Cassimbo);
        Assert.Equal(CompassPlaqueRenderer.LandformKind.AboveTheSea, coast.Landform);
    }

    [Fact]
    public void A_course_with_no_holes_still_draws_with_no_card_or_rose()
    {
        using var r = Print(Samples.Course("falcons-nest.course"));
        Assert.Empty(r.Card()); Assert.Empty(r.Rose); Assert.Equal("", r.Totals());
        using var bmp = Render(r, 0.25f);
        Assert.True(bmp.Pixels.Distinct().Count() > 500, "the picture is blank");
    }

    /// <summary>Seventeen holes, a hole with no tee or no green, one short hole: each lays out and draws.</summary>
    [Fact]
    public void Odd_courses_still_draw()
    {
        foreach (string file in new[] { "seventeen.course", "no-tee.course", "no-green.course", "par3-pair.course", "near-edge.course" })
        {
            using var r = Print(Fixture(file), new ScorecardMapOptions { Credit = "A Designer With a Very Long Name Indeed, and Partners", Title = "The Exceptionally Long Name of a Golf and Country Club" });
            Assert.True(r.Title!.Box.Width < 2 * CompassPlaqueRenderer.Ring && r.Maker!.Box.Width < 2 * CompassPlaqueRenderer.Ring);
            Assert.All(r.Rose, x => Assert.True(float.IsFinite(x.NumberAt.X) && float.IsFinite(x.NumberAt.Y)));
            using var bmp = Render(r, 0.25f);
            Assert.True(bmp.Pixels.Distinct().Count() > 500, $"{file} is blank");
        }
    }

    [Fact, Trait("Speed", "Slow")]
    public void Cassimbo_fits_the_ring_keeps_its_lettering_clear_and_renders_the_same_twice()
    {
        var course = Samples.Cassimbo;
        using var r = Print(course, new ScorecardMapOptions { Credit = "A. Designer" }); using var again = Print(course, new ScorecardMapOptions { Credit = "A. Designer" });
        var card = r.Card();
        Assert.Equal(18, card.Count);
        Assert.Equal(FormattableString.Invariant($"PAR {card.Sum(c => c.Par)}  ·  {card.Sum(c => c.Yards):N0} YARDS"), r.Totals());
        Assert.All(course.Holes.SelectMany(h => h.Tees.Append(h.Route[^1])), p => Assert.True(FromMiddle(r.Projection.Map(p)) < CompassPlaqueRenderer.Ring));
        var spots = r.Rose.Select(x => x.NumberAt).ToList();
        for (int i = 0; i < spots.Count; i++)
        {
            Assert.True(FromMiddle(spots[i]) < CompassPlaqueRenderer.Ring - CompassPlaqueRenderer.NumberRadius);
            for (int j = 0; j < i; j++) Assert.True(SKPoint.Distance(spots[i], spots[j]) > 2 * CompassPlaqueRenderer.NumberRadius, "two numbers overlap");
            Assert.All(new[] { r.Title!, r.Maker! }, b => Assert.False(SKRect.Inflate(b.Box, CompassPlaqueRenderer.NumberRadius, CompassPlaqueRenderer.NumberRadius).Contains(spots[i])));
        }
        Assert.All(new[] { r.Title!.Box, r.Maker!.Box }, b => Assert.All(new SKPoint[] { new(b.Left, b.Top), new(b.Right, b.Top), new(b.Left, b.Bottom), new(b.Right, b.Bottom) }, p => Assert.True(FromMiddle(p) < CompassPlaqueRenderer.Ring)));
        using var first = Render(r, 0.4f); using var second = Render(again, 0.4f);
        Assert.Equal(first.Bytes, second.Bytes);
    }

    [Fact]
    public void Builds_a_png_and_a_small_pdf()
    {
        string dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            ScorecardMapBuilder.Build(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", "features.course"), dir, new ScorecardMapOptions(),
                [MapThemeKind.CompassPlaque], pdf: true, scale: 1);
            var files = Directory.GetFiles(dir);
            Assert.Single(files, f => f.EndsWith("(Compass Plaque).png"));
            Assert.True(new FileInfo(Assert.Single(files, f => f.EndsWith("(Compass Plaque).pdf"))).Length < 3_000_000);
        }
        finally { Directory.Delete(dir, true); }
    }
}
