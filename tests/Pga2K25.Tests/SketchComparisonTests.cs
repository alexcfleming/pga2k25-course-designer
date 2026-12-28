using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.TeeView;
using Pga2K25.TerrainMap;

namespace Pga2K25.Tests;

/// <summary>A hole's sketch laid over the finished hole. Hole 1 of the features fixture gives the line of play; both the drawing and the ground are painted by the tests.</summary>
[Trait("Area", "Products")]
public class SketchComparisonTests
{
    static readonly Lazy<HoleModel> One = new(() =>
    {
        var file = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", "features.course"));
        return HoleModelBuilder.Build(file.ReadModel(), file.Description, 1);
    });

    /// <summary>A rectangle on the hole, in yards right of the line and from the tee.</summary>
    static Vec2[] Box(double left, double right, double near, double far) =>
        new[] { new FramePoint(left, near), new FramePoint(right, near), new FramePoint(right, far), new FramePoint(left, far) }.Select(One.Value.Frame.ToWorld).ToArray();

    static SketchShape Drawn(string kind, double left, double right, double near, double far) =>
        new(kind, Box(left, right, near, far).SelectMany(w => new[] { w.X, w.Z }).ToArray(), (right - left) * (far - near));

    static HoleModel Built(params (Ground Ground, Vec2[] Box)[] painted)
    {
        var g = One.Value.Grid;
        return One.Value.WithGrid(SurfaceGrid.Build(g.Frame, g.LatMin, g.LatMax, g.AlongMin, g.AlongMax, painted.Select(p => new PaintPolygon(p.Ground, p.Box))));
    }

    static readonly double Pin = One.Value.GreenFrame.Along;
    static (Ground, Vec2[]) BuiltGreen => (Ground.Green, Box(-15, 15, Pin - 15, Pin + 15));
    static SketchShape DrawnGreen => Drawn(SketchKinds.Green, -15, 15, Pin - 15, Pin + 15);
    static (Ground, Vec2[]) BuiltFairway => (Ground.Fairway, Box(-16, 16, 150, Pin - 20));
    static SketchShape DrawnFairway => Drawn(SketchKinds.Fairway, -16, 16, 150, Pin - 20);

    static SketchComparison Compare(HoleModel built, params SketchShape[] drawn) => SketchComparison.Of(built, drawn);

    [Fact]
    public void AHoleBuiltAsDrawn_HasNoDifferences()
    {
        var c = Compare(Built(BuiltGreen, BuiltFairway, (Ground.Bunker, Box(20, 30, 240, 255))), DrawnGreen, DrawnFairway, Drawn(SketchKinds.Bunker, 20, 30, 240, 255));
        Assert.True(c.IsBuilt);
        Assert.Empty(c.Differences);
        Assert.Equal("1 bunker matches to within a yard.", c.Matches);
    }

    [Fact]
    public void Bunkers_NotBuilt_NotDrawn_AndMoved()
    {
        var c = Compare(Built(BuiltGreen, BuiltFairway, (Ground.Bunker, Box(20, 30, 328, 356)), (Ground.Bunker, Box(-35, -25, 273, 293))),
            DrawnGreen, DrawnFairway, Drawn(SketchKinds.Bunker, 20, 30, 251, 273), Drawn(SketchKinds.Bunker, -35, -25, 287, 307));
        Assert.Equal(
        [
            ("Bunker not built", "220 sq yds", "nothing", "Right, 251 to 273 yds"),
            ("Bunker moved", "287 to 307 yds", "273 to 293 yds", "Left. Built 14 yds nearer the tee"),
            ("Bunker not on the sketch", "nothing", "280 sq yds", "Right, 328 to 356 yds"),
        ], c.Differences.Select(d => (d.Title, d.Drawn, d.Built, d.Where)));
    }

    [Fact]
    public void AFairwayBuiltNarrower_SaysWhere_AndOnWhichSide()
    {
        var d = Assert.Single(Compare(Built(BuiltGreen, BuiltFairway), DrawnGreen, DrawnFairway, Drawn(SketchKinds.Fairway, 0, 24, 290, 310)).Differences);
        Assert.Equal(("Fairway narrower", "40 yds", "32 yds"), (d.Title, d.Drawn, d.Built));
        Assert.Matches("^At (29|30)\\d yds, on the right side$", d.Where);
        var wider = Assert.Single(Compare(Built(BuiltGreen, BuiltFairway, (Ground.Fairway, Box(-26, 26, 220, 260))), DrawnGreen, DrawnFairway).Differences);
        Assert.Equal("Fairway wider", wider.Title);
        Assert.EndsWith("on both sides", wider.Where);
    }

    [Fact]
    public void ABunkerInTheFairway_IsNotAlsoAChangeOfItsWidth()
    {
        var notBuilt = Assert.Single(Compare(Built(BuiltGreen, BuiltFairway), DrawnGreen, DrawnFairway, Drawn(SketchKinds.Bunker, 4, 16, 251, 273)).Differences);
        Assert.Equal("Bunker not built", notBuilt.Title);
        var notDrawn = Assert.Single(Compare(Built(BuiltGreen, BuiltFairway, (Ground.Bunker, Box(4, 16, 251, 273))), DrawnGreen, DrawnFairway).Differences);
        Assert.Equal("Bunker not on the sketch", notDrawn.Title);
    }

    [Fact]
    public void AStretchOfFairwayNotBuilt_IsOneDifference()
    {
        var d = Assert.Single(Compare(Built(BuiltGreen, (Ground.Fairway, Box(-16, 16, 230, Pin - 20))), DrawnGreen, DrawnFairway).Differences);
        Assert.Equal(("Fairway not built", "150 to 230 yds"), (d.Title, d.Where));
    }

    [Fact]
    public void AGreenBuiltSmaller_SaysByHowMuch()
    {
        var d = Assert.Single(Compare(Built((Ground.Green, Box(-12, 12, Pin - 12, Pin + 12)), BuiltFairway), DrawnGreen, DrawnFairway).Differences);
        Assert.Equal(("Green smaller", "8,100 sq ft", "5,180 sq ft", "36% smaller"), (d.Title, d.Drawn, d.Built, d.Where));
    }

    [Fact]
    public void AnotherHolesBunker_IsNotThisHoles()
    {
        // A hole beside this one, 60 yards to its right: the bunker by its line belongs to it.
        IReadOnlyList<Vec2> beside = [One.Value.Frame.ToWorld(new(60, 0)), One.Value.Frame.ToWorld(new(60, Pin))];
        var built = Built(BuiltGreen, BuiltFairway, (Ground.Bunker, Box(45, 55, 250, 270)));
        Assert.Single(SketchComparison.Of(built, [DrawnGreen, DrawnFairway]).Differences);
        Assert.Empty(SketchComparison.Of(built, [DrawnGreen, DrawnFairway], [beside]).Differences);
    }

    [Fact]
    public void WhatIsKeptAsBuilt_LeavesTheList_UntilItChanges()
    {
        SketchShape[] drawn = [DrawnGreen, DrawnFairway, Drawn(SketchKinds.Bunker, 20, 30, 251, 273)];
        var built = Built(BuiltGreen, BuiltFairway);
        var d = Assert.Single(SketchComparison.Of(built, drawn).Differences);
        var kept = d.Keep(1);
        var after = SketchComparison.Of(built, drawn, kept: [kept]);
        Assert.Empty(after.Differences);
        Assert.Equal(1, after.Kept);
        // Another bunker drawn, away from that one, is asked about.
        Assert.Single(SketchComparison.Of(built, [.. drawn, Drawn(SketchKinds.Bunker, -40, -30, 200, 220)], kept: [kept]).Differences);
    }

    [Fact]
    public void AHoleWithNothingBuilt_SaysSo()
    {
        var c = Compare(Built(), DrawnGreen, DrawnFairway);
        Assert.False(c.IsBuilt);
        Assert.Empty(c.Differences);
    }
}
