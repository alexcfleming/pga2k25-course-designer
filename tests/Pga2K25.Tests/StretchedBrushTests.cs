using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;

namespace Pga2K25.Tests;

/// <summary>
/// A brush can be stretched in the designer's advanced settings: its scale.z differs from scale.x, and the replay
/// stretches the brush's image along its own axes before turning it. Read as round (scale.x only), a tester's long,
/// thin coastal flattens reached hundreds of metres inland and sank three holes below the sea in vertical-walled pits.
/// </summary>
[Trait("Area", "Core")]
public class StretchedBrushTests
{
    static CourseModel One(HeightStamp s) => new()
    {
        Name = "Synthetic", Version = GameVersion.PGA2K25, SchemaVersion = 49, Holes = [],
        SurfaceSplines = [], SurfaceBrushes = [], PlacedObjects = [], HeightStamps = [s],
    };

    static Heightfield Replay(HeightStamp s) =>
        TerrainReplay.Build(One(s), new Vec2(-120, -120), new Vec2(120, 120), new TerrainModelOptions { CellMetres = 1 });

    [Fact]
    public void AStretchedBrush_ReachesFurtherAlongItsLongSide()
    {
        // A big square raise of 5 m, 100 m along its own X and 30 m along its own Z.
        var flat = new HeightStamp(0, 1, BrushShape.BigSquare, new Vec2(0, 0), 100, 0, 5) { ScaleZ = 30 };
        var f = Replay(flat);
        Assert.True(f.Sample(new Vec2(70, 0)) > 4, "70 m out along the long side is inside the brush");
        Assert.True(f.Sample(new Vec2(0, 70)) < 0.1, "70 m out along the short side is past it");

        // Turned a quarter: the long side now runs along Z.
        var turned = Replay(flat with { RotationY = 90 });
        Assert.True(turned.Sample(new Vec2(0, 70)) > 4);
        Assert.True(turned.Sample(new Vec2(70, 0)) < 0.1);
    }

    [Fact]
    public void AnUnstretchedBrush_IsUnchanged()
    {
        var round = new HeightStamp(0, 1, BrushShape.SoftRound, new Vec2(0, 0), 60, 30, 4);
        Assert.Equal(round.Scale, round.ScaleZ);
        var a = Replay(round);
        var b = Replay(round with { ScaleZ = 60 });
        foreach (var p in new[] { new Vec2(0, 0), new Vec2(20, 5), new Vec2(-35, 40) })
            Assert.Equal(a.Sample(p), b.Sample(p), 9);
    }
}
