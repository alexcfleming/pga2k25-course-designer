using System.Text.Json.Nodes;
using Pga2K25.CourseFormat;
using Pga2K25.Maps;

namespace Pga2K25.Tests;

/// <summary>
/// Surface 10 is path slot 3 (mulch, pine straw), not water, and a closed spline left unfilled (state 1) is a ring of
/// its surface, not an area: a tester's mulch reference outlines showed as lakes in the 3D view.
/// </summary>
[Trait("Area", "Core")]
public class PathSurfaceTests
{
    static List<Vec2> Square(double cx, double size) =>
        [new(cx, 0), new(cx + size, 0), new(cx + size, size), new(cx, size)];

    /// <summary>A course with one spline per (surface, state, outline) given.</summary>
    static CourseModel Synthetic(params (int Surface, int State, List<Vec2> Points)[] splines)
    {
        static JsonObject Xz(Vec2 p) => new() { ["x"] = p.X, ["y"] = 0, ["z"] = p.Z };
        var desc = new JsonObject
        {
            ["name"] = "Synthetic",
            ["surfaceSplines2"] = new JsonArray(splines.Select(s => (JsonNode)new JsonObject
            {
                ["surface"] = s.Surface, ["state"] = s.State, ["width"] = 2.0,
                ["waypoints"] = new JsonArray(s.Points.Select(p => (JsonNode)new JsonObject
                {
                    ["pointOne"] = Xz(p), ["pointTwo"] = Xz(p), ["waypoint"] = Xz(p), ["width"] = 2.0,
                }).ToArray()),
            }).ToArray()),
            ["holes3"] = new JsonArray(),
            ["useV43AltSurfaceSplineScale"] = true,   // marks a PGA 2K25 course
        };
        return CourseModel.From(desc);
    }

    [Fact]
    public void StateFlags_ThreeFills_OneIsAnUnfilledRing_ZeroIsALine()
    {
        var course = Synthetic((Surfaces.Fairway, 3, Square(0, 40)), (Surfaces.Fairway, 1, Square(100, 40)), (Surfaces.Fairway, 0, Square(200, 40)));
        var (filled, ring, line) = (course.SurfaceSplines[0], course.SurfaceSplines[1], course.SurfaceSplines[2]);
        Assert.True(filled.Closed);
        Assert.False(filled.Outline);
        Assert.False(ring.Closed);
        Assert.True(ring.Outline);
        Assert.Equal(5, ring.Points.Count);                       // the first point again, so the ring closes
        Assert.Equal(ring.Points[0], ring.Points[^1]);
        Assert.False(line.Closed);
        Assert.False(line.Outline);
        Assert.Equal(4, line.Points.Count);
    }

    [Fact]
    public void Surface10_IsAPathMaterial_NeverWater()
    {
        // A filled mulch bed, an unfilled mulch outline and an open mulch path.
        var course = Synthetic((Surfaces.Path3, 3, Square(0, 40)), (Surfaces.Path3, 1, Square(100, 40)), (Surfaces.Path3, 0, Square(200, 40)));
        var layers = CourseLayers.From(course);
        Assert.Empty(layers.WaterAreas);
        Assert.Empty(layers.WaterRibbons);
        Assert.Single(layers.PathAreas);                          // the filled bed
        Assert.Equal(2, layers.Paths.Count);                       // the outline as a ring, and the open path
        Assert.False(course.HasWater);
    }

    /// <summary>An unfilled fairway loop is a line of fairway at its own width, like an unfilled path loop: its middle is never filled.</summary>
    [Fact]
    public void UnfilledFairwayOutline_IsALineWithItsMiddleOpen()
    {
        var layers = CourseLayers.From(Synthetic((Surfaces.Fairway, 1, Square(0, 40))));
        Assert.NotEmpty(layers.Fairways);
        double area = 0;                                           // the ring comes in pieces that hardly overlap, all the same way round
        foreach (var r in layers.Fairways)
            for (int i = 0; i < r.Count; i++) { var (a, b) = (r[i], r[(i + 1) % r.Count]); area += (a.X * b.Z - b.X * a.Z) / 2; }
        Assert.InRange(Math.Abs(area), 200, 400);                  // about 160 m round and 2 m wide; the filled square would be 1,600
    }

    /// <summary>
    /// The tester's course that showed the fault (Point Defiance, samples/private/point-defiance-2026-12-12.course): 33
    /// mulch reference outlines in path slot 3 (Mulch07), every one closed and unfilled, and no water but the sea.
    /// </summary>
    [PrivateSampleFact("point-defiance-2026-12-12.course")]
    public void PointDefiance_MulchOutlines_AreRingsNotWater()
    {
        var course = Samples.Course("point-defiance-2026-12-12.course", privateDir: true);
        var mulch = course.SurfaceSplines.Where(s => s.Surface == Surfaces.Path3).ToList();
        Assert.Equal(33, mulch.Count);
        Assert.All(mulch, s => { Assert.True(s.Outline); Assert.False(s.Closed); });
        var layers = CourseLayers.From(course);
        Assert.Empty(layers.WaterAreas);
        Assert.Empty(layers.WaterRibbons);
        Assert.Empty(layers.PathAreas);
    }
}
