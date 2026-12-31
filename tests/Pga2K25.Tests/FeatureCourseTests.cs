using Pga2K25.CourseCard;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;
using Pga2K25.YardageBook;

namespace Pga2K25.Tests;

/// <summary>
/// The feature fixture (samples/fixtures/features.course): three holes, par 4, 3 and 5, with four bunkers, a pond dug
/// short of the par 3 green under one water plane, a filled mulch bed and an unfilled mulch outline (path material
/// 3), on gently tilted ground. Small enough that whole products build in seconds, so these run in the fast tier and
/// check that the features reach each product; the real-course builds in the slow tier check the products in full.
/// </summary>
[Trait("Area", "Products")]
public class FeatureCourseTests
{
    internal static string FeaturesPath => System.IO.Path.Combine(FixtureTests.FixturesDir, "features.course");
    static readonly Lazy<CourseModel> Course = new(() => CourseFile.Load(FeaturesPath).ReadModel());
    sealed class TempDir : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "fx-features-" + Guid.NewGuid().ToString("N")[..8]);
        public TempDir() => Directory.CreateDirectory(Path);
        public void Dispose() { try { Directory.Delete(Path, true); } catch (IOException) { } }
    }

    static readonly Lazy<WaterMap> Water = new(() => WaterTracer.Trace(Course.Value, new TerrainModelOptions()));

    [Fact]
    public void Layers_HoldEachFeatureOnce()
    {
        var c = Course.Value;
        Assert.Equal([4, 3, 5], c.Holes.Select(h => h.Par));
        var layers = CourseLayers.From(c);
        Assert.Equal(3, layers.Greens.Count);
        var turf = TurfLines.For(c);
        Assert.Empty(turf.Fairway);
        Assert.All(turf.Slits, r => Assert.True(Geometry.Area(r) < 5));    // crumbs where a fairway meets its green or bends sharply
        Assert.Equal(2, layers.Fairways.Count - turf.Slits.Count);         // no fairway on the par 3
        Assert.Equal(4, layers.BunkerAreas.Count);
        Assert.Single(layers.PathAreas);                           // the mulch bed
        Assert.Contains(c.SurfaceSplines, s => s.Surface == Surfaces.Path3 && s.Outline);
        Assert.Empty(layers.WaterAreas);                           // mulch is never water
        Assert.Empty(layers.WaterRibbons);
    }

    [Fact]
    public void Water_IsOnePondShortOfTheParThreeGreen()
    {
        var pond = Assert.Single(Water.Value.Bodies);
        var green = Course.Value.Holes[1].Route[^1];
        Assert.InRange((pond.LabelPoint - green).Length, 15, 60);
        Assert.InRange(pond.AreaM2, 1_500, 5_000);                  // an 18 m flat floor easing out over 22 m, flooded part way up
    }

    [Fact]
    public void YardageBook_BuildsAPagePerHole_AndSeesThePondOnTheParThree()
    {
        using var dir = new TempDir();
        var book = YardageBookBuilder.Build(FeaturesPath, dir.Path, new YardageOptions(), new YardageBookOutputs { Pdf = true, Pngs = true });
        Assert.Equal(3, book.Holes.Count);
        Assert.Equal(3, book.PngPaths.Count);
        Assert.True(File.Exists(book.PdfPath));
        Assert.NotEmpty(book.Holes[1].WaterBodies);                // the pond short of the par 3 green
        Assert.Empty(book.Holes[1].Water);                         // and no water from the mulch
        Assert.NotEmpty(book.Holes[1].Bunkers);
    }

    [Fact]
    public void CourseBook_ListsEveryHole()
    {
        using var dir = new TempDir();
        var book = CourseBookBuilder.Build(FeaturesPath, dir.Path, new CourseBookOptions());
        Assert.Equal(3, book.Holes.Count);
        string md = File.ReadAllText(book.MarkdownPath);
        Assert.Contains("### 1", md);
        Assert.Contains("### 3", md);
    }

    [Fact]
    public void ScorecardMap_BuildsOnTheSmallCourse()
    {
        using var dir = new TempDir();
        var result = ScorecardMapBuilder.Build(FeaturesPath, dir.Path, new ScorecardMapOptions(), [MapThemeKind.Modern], scale: 0.5f);
        Assert.NotEmpty(result.Files);
        Assert.All(result.Files, f => Assert.True(new FileInfo(f).Length > 10_000, f));
    }
}
