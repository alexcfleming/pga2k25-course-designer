using Pga2K25.CourseFormat;
using Pga2K25.Readiness;

namespace Pga2K25.Tests;

/// <summary>The course on C.B. Macdonald's ideal course table: his weights, Studio's measures, Info only.</summary>
[Trait("Area", "Readiness")]
public class MacdonaldScoreTests
{
    [Theory]
    [InlineData(0.5, 0)]     // flat ground earns nothing
    [InlineData(1, 0)]
    [InlineData(2.5, 0.5)]   // rising evenly to full marks at 4 ft
    [InlineData(4, 1)]
    [InlineData(7, 1)]
    [InlineData(10, 1)]
    [InlineData(15, 0.75)]   // bold ground eases off gently
    [InlineData(20, 0.5)]
    [InlineData(40, 0.5)]    // and never below half
    public void Undulation_FullMarksFrom4To10Feet(double feet, double share) =>
        Assert.Equal(share, ReadinessChecker.UndulationShare(feet), 6);

    [Fact]
    public void Score_ScalesTheMeasuredPointsTo100_AndNamesTheWeakest()
    {
        var s = new MacdonaldScore(
        [
            new("1", "Soil", 23, null, "", ""),
            new("1", "Undulation", 22, 11, "", ""),
            new("2", "Width", 3, 3, "", ""),
            new("2", "Tees", 2, 0.5, "", ""),
        ]);
        Assert.Equal(27, s.MeasurableWeight);
        Assert.Equal(14.5, s.Measured);
        Assert.Equal(14.5 / 27 * 100, s.Score, 6);
        Assert.Equal(["Tees", "Undulation", "Width"], s.Weakest.Select(l => l.Name));
        Assert.Null(s.Lines[0].Share);
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Cassimbo_ScoresEveryMeasurableLine_AsInfo()
    {
        var course = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "cassimbo.course")).ReadModel();
        var report = ReadinessChecker.Run(course);
        var s = Assert.IsType<MacdonaldScore>(report.Macdonald);
        Assert.Equal(12, s.Lines.Count);
        Assert.Equal(3, s.Lines.Count(l => !l.Scored));                       // soil and the two turf lines
        Assert.Equal(61, s.MeasurableWeight);
        Assert.Equal(100, s.Lines.Sum(l => l.Weight));
        Assert.All(s.Lines.Where(l => l.Scored), l => Assert.InRange(l.Points!.Value, 0, l.Weight));
        Assert.InRange(s.Score, 50, 95);
        var check = report.Check("macdonald")!;
        Assert.Equal(Severity.Info, check.Severity);                          // never a gate
        Assert.True(check.Passed);
        Assert.Contains("Golf Illustrated, 1907", check.Rule);
    }
}
