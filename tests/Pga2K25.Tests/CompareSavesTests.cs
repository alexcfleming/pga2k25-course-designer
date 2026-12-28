using Pga2K25.CompareSaves;
using Pga2K25.CourseFormat;

namespace Pga2K25.Tests;

/// <summary>Two saves of one course side by side. The later save is the features fixture with changes made to a copy in memory; no course file is written.</summary>
[Trait("Area", "Products")]
public class CompareSavesTests
{
    static readonly Lazy<CourseModel> Course = new(() => CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", "features.course")).ReadModel());

    static CourseModel With(params (string Property, object Value)[] changes)
    {
        var copy = (CourseModel)typeof(object).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(Course.Value, null)!;
        foreach (var (p, v) in changes) typeof(CourseModel).GetProperty(p)!.SetValue(copy, v);
        return copy;
    }

    /// <summary>The middle of a hole's line of play, and a raise there of so many feet.</summary>
    static Vec2 MiddleOf(int hole) { var r = Course.Value.Holes.Single(h => h.Number == hole).Route; return (r[0] + r[1]) * 0.5; }
    static CourseModel Raised(int hole, double feet) => With((nameof(CourseModel.HeightStamps),
        Course.Value.HeightStamps.Append(new HeightStamp(9999, 1, 0, MiddleOf(hole), 30, 0, feet * 0.3048)).ToList()));

    static SaveComparison Compare(CourseModel after) => SaveComparison.Of(Course.Value, after);

    [Fact]
    public void TheSameSave_HasNoChanges()
    {
        var c = Compare(Course.Value);
        Assert.False(c.Any);
        Assert.Equal(["Nothing changed between these two saves."], c.Lines);
        Assert.All(c.Holes, h => Assert.Equal((0, 0, 0), (h.RaisedFeet, h.LoweredFeet, h.SquareYards)));
    }

    [Theory]
    [InlineData(6)]
    [InlineData(-6)]
    public void GroundRaisedOrLowered_ShowsOnItsHole_InFeet(double feet)
    {
        var c = Compare(Raised(1, feet));
        var one = c.Holes.Single(h => h.Number == 1);
        Assert.Equal(6, feet > 0 ? one.RaisedFeet : one.LoweredFeet, 0.7);
        Assert.Equal(0, feet > 0 ? one.LoweredFeet : one.RaisedFeet);
        Assert.InRange(one.SquareYards, 100, 1400);
        Assert.Contains(c.Lines, l => l.StartsWith("The ground changed on ") && l.Contains('1'));
        // Back to front, what was raised is lowered by the same.
        var back = SaveComparison.Of(Raised(1, feet), Course.Value).Holes.Single(h => h.Number == 1);
        Assert.Equal((one.RaisedFeet, one.LoweredFeet, one.SquareYards), (back.LoweredFeet, back.RaisedFeet, back.SquareYards));
    }

    [Fact]
    public void AChangeUnderHalfAFoot_IsLeftOut() => Assert.Equal(0, Compare(Raised(1, 0.4)).Holes.Single(h => h.Number == 1).SquareYards);

    [Fact]
    public void TheProfile_RunsFromTheBackTeeToTheGreen()
    {
        var p = Compare(Raised(1, 6)).Profile(1);
        var hole = Course.Value.Holes.Single(h => h.Number == 1);
        Assert.Equal(0, p[0].Yards);
        Assert.Equal(hole.TeeSetLength(hole.Tees.Count - 1) * 1.0936133, p[^1].Yards, 2.5);
        Assert.Equal(6, p.Max(q => q.AfterFeet - q.BeforeFeet), 1.0);
        Assert.Equal(0, p[0].AfterFeet - p[0].BeforeFeet, 3);
    }

    [Fact]
    public void AFairwayPieceAdded_OrReshaped_IsNamedWithItsHole()
    {
        var at = MiddleOf(1);
        SurfaceSpline Square(double half) => new(9999, Surfaces.Fairway, true, 1, new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }.Select(c => Corner(at + new Vec2(c.Item1 * half, c.Item2 * half))).ToList());
        CourseModel And(SurfaceSpline s) => With((nameof(CourseModel.SurfaceSplines), Course.Value.SurfaceSplines.Append(s).ToList()));
        var line = Assert.Single(Compare(And(Square(10))).Lines);
        Assert.Matches(@"^Fairway added on hole.* 1.*, \d+ sq yds$", line);
        Assert.Matches(@"^Fairway reshaped on hole.* 1.*, \d+ sq yds larger$", Assert.Single(SaveComparison.Of(And(Square(10)), And(Square(14))).Lines));
        Assert.Matches(@"^Fairway removed on hole.* 1.*, \d+ sq yds$", Assert.Single(SaveComparison.Of(And(Square(10)), Course.Value).Lines));

        static SplinePoint Corner(Vec2 p) => new(p, p, p, 1);
    }

    [Fact]
    public void TeesPinsParAndTrees_AreInTheList()
    {
        var holes = Course.Value.Holes.Select(h => h.Number != 1 ? h : h with { Par = h.Par + 1, Tees = [.. h.Tees.Take(h.Tees.Count - 1), h.Tees[^1] + new Vec2(0, 20)], Pins = [h.Pins[0] + new Vec2(3, 0), .. h.Pins.Skip(1)] }).ToList();
        var lines = Compare(With((nameof(CourseModel.Holes), holes))).Lines;
        Assert.Contains(lines, l => l.StartsWith("Hole 1: par "));
        Assert.Contains(lines, l => l.StartsWith("Hole 1: ") && l.Contains("back tee moved 22 yds"));
        Assert.Contains(lines, l => l.StartsWith("Hole 1: ") && l.Contains("pin 1 moved 3 yds"));
        var fewer = Compare(With((nameof(CourseModel.Holes), Course.Value.Holes.Skip(1).ToList())));
        Assert.Contains($"Hole {Course.Value.Holes[0].Number} is only in the earlier save", fewer.Lines);
    }

    [Fact]
    public void Pictures_AreDrawn_RaisedRedAndLoweredBlue()
    {
        int Count(double feet, Func<SkiaSharp.SKColor, bool> like)
        {
            using var map = SavePictures.Map(Compare(Raised(1, feet)), 900, 800);
            return map.Pixels.Count(like);
        }
        Assert.True(Count(9, p => p.Red > p.Blue + 80) > 40 && Count(9, p => p.Blue > p.Red + 80) < 20);
        Assert.True(Count(-9, p => p.Blue > p.Red + 80) > 40);
        var c = Compare(Raised(1, 9));
        using var above = SavePictures.FromAbove(c, 1, 752, 330);
        using var along = SavePictures.AlongTheLine(c, 1, 752, 330);
        Assert.Equal((752, 330, 752, 330), (above.Width, above.Height, along.Width, along.Height));
        Assert.True(above.Pixels.Count(p => p.Red > p.Blue + 80) > 300);
    }

    [Fact]
    public void Pictures_AreSaved_ForTheMapAndEachHoleAskedFor()
    {
        string dir = Directory.CreateTempSubdirectory("compare").FullName;
        try
        {
            var files = SavePictures.Write(Compare(Raised(1, 6)), dir, [1, 99]);   // there is no hole 99
            Assert.Equal(3, files.Count);
            Assert.All(files, f => Assert.True(new FileInfo(f).Length > 1000));
            Assert.EndsWith(", hole 1 along the line.png", files[2]);
        }
        finally { Directory.Delete(dir, true); }
    }
}
