using System.Text.RegularExpressions;
using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;

namespace Pga2K25.Tests;

/// <summary>A pond marked "not water in game" is dry in every product, page and kept result (7.8).</summary>
[Trait("Area", "Water")]
public sealed class NotWaterEverywhereTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("dry-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void ReadModel_WithAProductFolder_TakesItsMarks()
    {
        var file = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "cassimbo.course"));
        NotWaterMarks.Save(_dir, [new NotWaterMark { X = 10, Z = -20 }]);
        Assert.Equal([new Vec2(10, -20)], file.ReadModel(_dir).NotWater);
        Assert.Empty(file.ReadModel().NotWater);
    }

    [Fact]
    public void AResultKeptForASave_IsNotUsedOnceAPondIsMarkedDry()
    {
        var stamp = new FileStamp("x.course", DateTime.UnixEpoch, 1, "abc");
        Vec2 a = new(1, 2), b = new(3.5, 4);
        Assert.Equal(stamp, stamp.With([]));
        Assert.NotEqual(stamp.Sha256, stamp.With([a]).Sha256);
        Assert.NotEqual(stamp.With([a]).Sha256, stamp.With([a, b]).Sha256);
        Assert.Equal(stamp.With([b, a]).Sha256, stamp.With([a, b]).Sha256);
    }

    /// <summary>
    /// The course file alone doesn't hold the marks, so a builder that reads it without its product folder draws the
    /// pond again. Only the places listed have no folder to read marks from, or nothing to do with water.
    /// </summary>
    [Fact]
    public void EveryBuilderReadsTheCourseWithItsMarks()
    {
        string src = Path.Combine(TestPaths.RepoRoot, "src");
        string[] fine = ["CourseFile.cs", "CourseLibrary.cs", "HoleModel.cs", "HoleSketches.cs", "Program.cs"];
        var bare = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !fine.Contains(Path.GetFileName(f)))
            .SelectMany(f => File.ReadLines(f).Where(l => Regex.IsMatch(l, @"\.ReadModel\(\)") && !l.Contains("outputDir is null ?")).Select(l => $"{Path.GetFileName(f)}: {l.Trim()}"));
        Assert.Empty(bare);
    }
}
