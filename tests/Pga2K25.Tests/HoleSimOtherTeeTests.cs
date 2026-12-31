using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.Studio.ViewModels;

namespace Pga2K25.Tests;

/// <summary>A player on another tee than the chosen one is graded on the same ground (after 8.6.0: the green's slopes were read in the chosen tee's yards).</summary>
public class HoleSimOtherTeeTests
{
    [Fact]
    public void Another_tee_reads_the_same_green_slopes_and_ground()
    {
        var file = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "cassimbo.course")); var course = file.ReadModel();
        var sheet = AssumptionSheet.Load(); var baseline = TableBaseline.LoadShipped(sheet.BaselineId);
        HoleModel At(int? tee) => HoleModelBuilder.Build(course, file.Description, 3, new HoleModelOptions { TeeIndex = tee });
        var back = At(null); var forward = At(0);
        Assert.NotEqual(back.TeeIndex, forward.TeeIndex);
        var made = ReplayTerrain.Smoothed(course, back, 8); var own = ReplayTerrain.Smoothed(course, forward, 8);

        var hole = OtherTee.Build(back, forward, made, new TerrainUse(made, "test"), sheet, baseline, 10, null);
        var right = GreenSurface.Build(forward, own);
        var wrong = GreenSurface.Build(forward, made);
        double Off(GreenSurface g) => right.Cells.Average(c => (g.Slope(c) - right.Slope(c)).Length) * 100;
        // The replay is sampled on a grid of its own for each tee, so steep slopes differ a little however they are read
        // (about 3 points of slope on this green's 11); read in the wrong tee's yards they differ by more than the slope itself.
        Assert.True(Off(hole.Context.Green) < Off(wrong) / 4, $"off by {Off(hole.Context.Green):0.0}, by {Off(wrong):0.0} before");
        var seen = hole.Context.Green;
        Assert.InRange(right.Cells.Average(c => Math.Abs(hole.Context.Terrain.HeightFt(c) - own.HeightFt(c))), 0, 0.1);   // feet
        Assert.Equal(right.Cells.Count, seen.Cells.Count);

        // The fairway's ground too, in the same place and turned the same way.
        foreach (var p in new[] { new FramePoint(0, 150), new FramePoint(20, 220), new FramePoint(-25, 260) })
        {
            Assert.InRange(hole.Terrain!.Model.HeightFt(p) - own.HeightFt(p), -0.5, 0.5);
            Assert.InRange((hole.Terrain.Model.Slope(p) - own.Slope(p)).Length, 0, 0.03);
        }
    }
}
