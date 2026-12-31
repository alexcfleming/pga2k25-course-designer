using Pga2K25.CourseCard;
using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>No bare gaps in the fairways: where outlines drawn opposite ways overlap, and in small patches shut in by fairway.</summary>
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

    /// <summary>Four fairways round a bare middle of the given size.</summary>
    static SurfaceSpline[] Round(double side) =>
    [
        Box(0, Surfaces.Fairway, -60, 60, -side / 2, 180), Box(1, Surfaces.Fairway, side / 2, 60, 60, 180),
        Box(2, Surfaces.Fairway, -60, 60, 60, 120 - side / 2), Box(3, Surfaces.Fairway, -60, 120 + side / 2, 60, 180, turned: true),
    ];

    [Fact]
    public void A_small_bare_patch_shut_in_by_fairway_is_fairway()
    {
        var course = Course(Round(20)); var layers = CourseLayers.From(course);
        var pocket = Assert.Single(FairwayPockets.For(course));
        Assert.InRange(Geometry.Area(pocket), 390, 410);
        Assert.Contains(pocket, layers.Fairways); Assert.Contains(pocket, layers.Grass);
        // The four fairways cover 120 x 120 m less the patch; the patch makes it whole.
        Assert.InRange(TurfAreas.From(course).FairwaySquareMetres, 122 * 122 * 0.98, 122 * 122 * 1.02);
    }

    [Fact]
    public void Large_patches_open_ones_other_surfaces_and_water_are_left_alone()
    {
        Assert.Empty(FairwayPockets.For(Course(Round(34))));
        Assert.Empty(FairwayPockets.For(Course(Round(20)[..3])));
        Assert.Empty(FairwayPockets.For(Course([.. Round(20), Box(4, Surfaces.Rough, -12, 108, 12, 132)])));
        Assert.Empty(FairwayPockets.For(Course([.. Round(20), Box(4, Surfaces.Waste, -12, 108, 12, 132)])));
        var fairways = Round(20).Select(s => Geometry.SampleSpline(s, 12)).ToList();
        Assert.Single(FairwayPockets.Find(fairways, [], []));
        Assert.Empty(FairwayPockets.Find(fairways, [], [], p => Vec2.Distance(p, new Vec2(0, 120)) < 4));
        // A fairway standing on its own is not a patch.
        Assert.Empty(FairwayPockets.For(Course(Box(0, Surfaces.Fairway, 0, 0, 20, 20))));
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
