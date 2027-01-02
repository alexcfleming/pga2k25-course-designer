using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;

namespace Pga2K25.Tests;

/// <summary>
/// Where several flattens on untouched ground agree that the replay is the same distance out, the whole area is moved to
/// meet them (TerrainModelOptions.AreaLifts), so they don't leave a trench between their patches.
/// </summary>
[Trait("Area", "Core")]
public class AreaLiftTests
{
    // Ground modelled at 10 m; the flattens below land on it, none within another's reach.
    static CourseModel Ground(params (double X, double Z, double Value)[] flattens) => Ground([], flattens);

    static CourseModel Ground(HeightStamp[] before, (double X, double Z, double Value)[] flattens) => new()
    {
        Name = "Synthetic", Version = GameVersion.PGA2K25, SchemaVersion = 49, Holes = [],
        SurfaceSplines = [], SurfaceBrushes = [], PlacedObjects = [],
        HeightStamps =
        [
            new HeightStamp(0, 0, 72, new Vec2(0, 0), 250, 0, 10),
            .. before,
            .. flattens.Select((f, i) => new HeightStamp(before.Length + i + 1, 0, 54, new Vec2(f.X, f.Z), 10, 0, f.Value)),
        ],
    };

    static double At(CourseModel course, double x, double z, TerrainModelOptions? options = null) =>
        TerrainReplay.Build(course, new Vec2(x - 2, z - 2), new Vec2(x + 2, z + 2), options ?? new TerrainModelOptions()).Sample(new Vec2(x, z));

    static readonly (double, double, double)[] Agreeing = [(-20, 0, 13.4), (20, 0, 13.6), (0, 20, 13.5), (0, -20, 13.3)];

    [Fact]
    public void FlattensThatAgree_MoveTheWholeArea_NotJustTheirPatches()
    {
        var course = Ground(Agreeing);
        Assert.Equal(10, At(course, 0, 0, new TerrainModelOptions { AreaLifts = false }), 1);   // the trench
        Assert.Equal(13.45, At(course, 0, 0), 1);
        Assert.Equal(13.6, At(course, 20, 0), 1);                                               // a stroke still reaches its own height
        Assert.Equal(10, At(course, 150, 0), 1);                                                // the ground beyond is left alone
    }

    [Fact]
    public void TooFewFlattens_LeaveTheGroundAlone() => Assert.Equal(10, At(Ground(Agreeing[..3]), 0, 0), 1);

    [Fact]
    public void FlattensThatDisagree_LeaveTheGroundAlone()
    {
        Assert.Equal(10, At(Ground((-20, 0, 13.4), (20, 0, 8), (0, 20, 13.5), (0, -20, 13.3)), 0, 0), 1);    // one goes the other way
        Assert.Equal(10, At(Ground((-20, 0, 13.4), (20, 0, 18), (0, 20, 13.5), (0, -20, 13.3)), 0, 0), 1);   // one is far further out
    }

    [Fact]
    public void SmallGaps_AreNotAnArea() =>
        Assert.Equal(10, At(Ground((-20, 0, 10.6), (20, 0, 10.5), (0, 20, 10.5), (0, -20, 10.6)), 0, 0), 1);

    [Fact]
    public void FlattensOverEarlierFlattens_AreNotEvidence()
    {
        // The same four strokes over ground already levelled by a 40 m flatten: set heights, not the ground as it was.
        var course = Ground([new HeightStamp(1, 0, 54, new Vec2(0, 0), 40, 0, 10)], Agreeing);
        Assert.Equal(10, At(course, 0, 0), 1);
    }

    [Fact]
    public void TheShift_IsGivenPerStampInTheFile_WhateverIsLifted()
    {
        var course = Ground([.. Agreeing, (0, 0, 13.45)]);
        var shifts = TerrainReplay.FlattenShifts(course, new TerrainModelOptions());
        Assert.Equal(course.HeightStamps.Count, shifts.Length);
    }

    const string Pilolcura = Samples.Pilolcura;

    [Trait("Speed", "Slow")]
    [PrivateSampleFact(Pilolcura)]
    public void PilolcuraGreen7_IsFairlyLevel_WithADropBehind()
    {
        // Alex, 2 Jan 2027: "fairly level, or at least not as extreme as shown. There is a drop off behind the green."
        // Without the lift the green falls 12.7 ft.
        var course = Samples.PilolcuraCourse;
        var hole = course.Holes.Single(h => h.Number == 7);
        var green = GreenAnalyzer.Analyze(course, hole, new GreensBookOptions());
        var heights = new List<double>();
        for (double x = -45; x <= 45; x++)
            for (double z = -45; z <= 45; z++)
                if (hole.GreenAnchor + new Vec2(x, z) is var p && Geometry.Contains([.. green.Outline], p)) heights.Add(green.Field.Sample(p) / 0.3048);
        Assert.InRange(heights.Max() - heights.Min(), 0, 3);
        var line = hole.GreenAnchor - hole.Route[^2];
        var behind = hole.GreenAnchor + line * (45 / Vec2.Distance(default, line));
        Assert.True(heights.Min() - At(course, behind.X, behind.Z) / 0.3048 > 10);
    }
}
