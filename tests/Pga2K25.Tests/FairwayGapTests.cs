using Pga2K25.CourseCard;
using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>No bare gaps in the fairways: where outlines drawn opposite ways overlap, in open lines, and in slits; and none filled that the course means to keep.</summary>
[Trait("Area", "Products")]
public class FairwayGapTests
{
    static SurfaceSpline Box(int index, int surface, double x0, double z0, double x1, double z1, bool turned = false)
    {
        Vec2[] at = [new(x0, z0), new(x1, z0), new(x1, z1), new(x0, z1)];
        if (turned) Array.Reverse(at);
        return new(index, surface, true, 0, at.Select(p => new SplinePoint(p, p, p, 0)).ToList());
    }

    static CourseModel Course(params SurfaceSpline[] splines) => new()
    {
        Name = "Synthetic", Version = GameVersion.PGA2K25, SchemaVersion = 49,
        Holes = [new Hole(1, 4, [new(0, 0), new(0, 300)], [new(0, 0)], [new(0, 300)])],
        SurfaceSplines = splines, HeightStamps = [], SurfaceBrushes = [], PlacedObjects = [],
    };

    /// <summary>All the outlines filled as one shape, as most of the drawings do.</summary>
    static SKPath AsOne(IEnumerable<List<Vec2>> rings)
    {
        using var b = new SKPathBuilder { FillType = SKPathFillType.Winding };
        foreach (var r in rings) b.AddPoly(r.Select(p => new SKPoint((float)p.X, (float)p.Z)).ToArray(), close: true);
        return b.Detach();
    }

    [Theory]
    [InlineData(Surfaces.Fairway), InlineData(Surfaces.Rough), InlineData(Surfaces.HeavyRough), InlineData(Surfaces.Green), InlineData(Surfaces.Waste)]
    public void Overlapping_outlines_drawn_opposite_ways_leave_no_gap(int surface)
    {
        var layers = CourseLayers.From(Course(Box(0, surface, -20, 0, 20, 120), Box(1, surface, -20, 100, 20, 220, turned: true)));
        var rings = surface switch
        {
            Surfaces.Fairway => layers.Fairways, Surfaces.HeavyRough => layers.HeavyRough, Surfaces.Green => layers.Greens, Surfaces.Waste => layers.WasteAreas, _ => layers.Grass,
        };
        Assert.Equal(2, rings.Count);
        using var all = AsOne(rings);
        Assert.True(all.Contains(0, 110));
    }

    [Fact]
    public void The_yardage_book_and_hole_drawings_have_no_gap_either()
    {
        var course = Course(Box(0, Surfaces.Fairway, -20, 0, 20, 120), Box(1, Surfaces.Fairway, -20, 100, 20, 320, turned: true), Box(2, Surfaces.Green, -10, 290, 10, 310));
        using var all = AsOne(HoleAnalysis.Analyze(course, CourseLayers.From(course), course.Holes[0], new YardageOptions(), 0.4).Fairways);
        Assert.True(all.Contains(0, 110));
    }

    static SurfaceSpline Line(int index, int surface, double width, params Vec2[] at) => new(index, surface, false, width, at.Select(p => new SplinePoint(p, p, p, width)).ToList());

    static bool Covers(IEnumerable<List<Vec2>> rings, double x, double z) { using var all = AsOne(rings); return all.Contains((float)x, (float)z); }

    /// <summary>Four fairways round a bare middle of the given width, 20 m long.</summary>
    static SurfaceSpline[] Round(double width) =>
    [
        Box(0, Surfaces.Fairway, -60, 60, -width / 2, 180), Box(1, Surfaces.Fairway, width / 2, 60, 60, 180),
        Box(2, Surfaces.Fairway, -60, 60, 60, 110), Box(3, Surfaces.Fairway, -60, 130, 60, 180, turned: true),
    ];

    [Theory]
    [InlineData(20), InlineData(4), InlineData(2.6)]
    public void A_patch_the_fairway_is_drawn_round_stays_open(double width)
    {
        var course = Course(Round(width));
        Assert.Empty(TurfLines.For(course).Slits);
        Assert.False(Covers(CourseLayers.From(course).Fairways, 0, 120));
        // Each side of the patch is taken in by the metre the game's fairway runs past its outline.
        double left = width - 2, whole = 122 * 122 - (left < 0.3 ? 0 : left * 18);
        Assert.InRange(TurfAreas.From(course).FairwaySquareMetres, whole - 20, whole + 20);
    }

    [Fact]
    public void A_slit_between_fairways_closes_but_not_by_sand_on_a_path_or_beside_a_lone_green()
    {
        var slit = Course(Round(1.6)); var layers = CourseLayers.From(slit);
        Assert.Single(TurfLines.For(slit).Slits);
        Assert.True(Covers(layers.Fairways, 0, 120) && Covers(layers.Grass, 0, 120));
        Assert.False(Covers(layers.Fairways, 61, 120));   // the outer edge doesn't move

        // A strip of rough is kept for 3 m round sand and closed past that.
        var sand = CourseLayers.From(Course([.. Round(1.6), Box(4, Surfaces.Bunker, -0.4, 111, 0.4, 114)]));
        Assert.False(Covers(sand.Fairways, 0, 116));
        Assert.True(Covers(sand.Fairways, 0, 124));

        Assert.Empty(TurfLines.For(Course([.. Round(1.6), Line(4, Surfaces.CartPath, 1.6, new(0, 105), new(0, 135))])).Slits);
        Assert.Empty(TurfLines.For(Course(Box(0, Surfaces.Fairway, 200, 0, 240, 40), Box(1, Surfaces.Green, 0, 0, 10, 20), Box(2, Surfaces.Green, 11.6, 0, 20, 20))).Slits);
    }

    [Fact]
    public void Open_fairway_and_rough_lines_are_drawn_at_their_own_width()
    {
        var course = Course(Box(0, Surfaces.Fairway, -20, 100, 20, 200), Line(1, Surfaces.Fairway, 4, new(-40, 50), new(40, 50)),
            Line(2, Surfaces.Rough, 6, new(0, 20), new(0, 120)), Line(3, Surfaces.HeavyRough, 5, new(60, 0), new(60, 80)));
        var layers = CourseLayers.From(course);
        Assert.True(Covers(layers.Fairways, 30, 51.8) && !Covers(layers.Fairways, 30, 52.2));
        Assert.True(Covers(layers.Grass, 2.8, 80) && !Covers(layers.Grass, 3.2, 80));
        Assert.False(Covers(layers.Fairways, 0, 80));
        Assert.True(Covers(layers.HeavyRough, 62, 40) && !Covers(layers.HeavyRough, 0, 80));
        // Rough comes first, so views that draw the list in order show fairway over it.
        Assert.True(layers.Grass.FindIndex(g => Geometry.Contains(g, new Vec2(0, 80))) < layers.Grass.FindIndex(g => Geometry.Contains(g, new Vec2(0, 150))));

        var page = HoleAnalysis.Analyze(course, layers, course.Holes[0], new YardageOptions(), 0.4);
        Assert.True(Covers(page.Fairways, 30, 51.8) && Covers(page.Rough, 2.8, 80));
        // 42 x 102 m of filled fairway, and an 80 x 6 m line with round ends.
        Assert.InRange(TurfAreas.From(course).FairwaySquareMetres, 42 * 102 + 80 * 6 + Math.PI * 9 - 15, 42 * 102 + 80 * 6 + Math.PI * 9 + 15);
    }

    [Fact]
    public void A_line_that_loops_leaves_its_middle_open()
    {
        var loop = Enumerable.Range(0, 41).Select(i => new Vec2(20 * Math.Cos(i * Math.PI / 20), 20 * Math.Sin(i * Math.PI / 20))).ToList();
        var rings = TurfLines.Outlines(loop, 4);
        Assert.True(Covers(rings, 20, 0) && Covers(rings, 0, -20) && Covers(rings, -21.5, 0));
        Assert.False(Covers(rings, 0, 0) || Covers(rings, 23, 0));
    }

    [Fact]
    public void Cassimbo_draws_all_the_ground_its_fairways_cover()
    {
        var layers = CourseLayers.From(Samples.Cassimbo);
        using var all = AsOne(layers.Fairways);
        foreach (var f in layers.Fairways)
        {
            double x0 = f.Min(p => p.X), x1 = f.Max(p => p.X), z0 = f.Min(p => p.Z), z1 = f.Max(p => p.Z);
            for (double x = x0; x < x1; x += 4)
                for (double z = z0; z < z1; z += 4)
                    if (Geometry.Contains(f, new Vec2(x, z))) Assert.True(all.Contains((float)x, (float)z) || f.Any(q => Vec2.Distance(q, new Vec2(x, z)) < 0.5), $"gap at {x:0},{z:0}");
        }
    }
}
