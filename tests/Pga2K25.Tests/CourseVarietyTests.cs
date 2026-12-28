using Pga2K25.CourseCard;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>Holes that feel alike: which pairs are named, on what measures, and the page they are drawn on.</summary>
[Trait("Area", "Products")]
public class CourseVarietyTests
{
    static readonly string FixturePath = Path.Combine(TestPaths.SamplesDir, "..", "fixtures", "features.course");
    static VarietyHole Hole(int n, int par = 4, int yards = 450, int bend = 0, int bearing = 90, double? green = 6000, double? rise = 0) => new(n, "", par, yards, bend, bearing, green, rise);

    [Fact]
    public void TwoHolesTheSame_AreAlikeOnAllFive()
    {
        var pair = Assert.Single(CourseVariety.Pairs([Hole(1), Hole(2)]));
        Assert.Equal((1, 2, 5), (pair.A.Number, pair.B.Number, pair.Alike));
        Assert.Equal(["Back tee", "Bend", "Direction", "Green", "Tee to green"], pair.Measures.Select(m => m.Name));
    }

    [Fact] public void HolesOfDifferentPar_AreNeverCompared() => Assert.Empty(CourseVariety.Pairs([Hole(1), Hole(2, par: 5)]));

    // Each measure at its limit and just past it.
    [Theory]
    [InlineData("Back tee", 475, 0, 90, 6000, 0, true)]
    [InlineData("Back tee", 476, 0, 90, 6000, 0, false)]
    [InlineData("Bend", 450, 9, 90, 6000, 0, true)]
    [InlineData("Bend", 450, 10, 90, 6000, 0, false)]
    [InlineData("Direction", 450, 0, 45, 6000, 0, true)]
    [InlineData("Direction", 450, 0, 44, 6000, 0, false)]
    [InlineData("Green", 450, 0, 90, 5280, 0, true)]
    [InlineData("Green", 450, 0, 90, 5270, 0, false)]
    [InlineData("Tee to green", 450, 0, 90, 6000, -12, true)]
    [InlineData("Tee to green", 450, 0, 90, 6000, -12.6, false)]
    public void OneMeasure_ChangesAtItsLimit(string name, int yards, int bend, int bearing, double green, double rise, bool alike)
    {
        var pair = Assert.Single(CourseVariety.Pairs([Hole(1), Hole(2, 4, yards, bend, bearing, green, rise)]));   // four of five is still a pair
        Assert.Equal(alike, pair.Measures.Single(m => m.Name == name).Alike);
        Assert.Equal(alike ? 5 : 4, pair.Alike);
    }

    [Fact]
    public void ThreeOfFive_IsNotAPair_AndBendsLeftAndRightDiffer()
    {
        Assert.Empty(CourseVariety.Pairs([Hole(1), Hole(2, yards: 500, green: 4000)]));
        Assert.Equal(4, Assert.Single(CourseVariety.Pairs([Hole(1, bend: 20), Hole(2, bend: -20)])).Alike);
        Assert.Equal(5, Assert.Single(CourseVariety.Pairs([Hole(1, bend: 20), Hole(2, bend: 40)])).Alike);
        Assert.Equal(5, Assert.Single(CourseVariety.Pairs([Hole(1, bearing: 350), Hole(2, bearing: 10)])).Alike);   // across north
    }

    [Fact]
    public void AGreenNotBuilt_CountsForNeitherSide()
    {
        var pair = Assert.Single(CourseVariety.Pairs([Hole(1, green: null), Hole(2)]));
        Assert.Equal(4, pair.Alike);
        Assert.Equal(("not built", false), (pair.Measures[3].A, pair.Measures[3].Alike));
    }

    [Fact]
    public void TheMostAlike_ComeFirst()
    {
        var pairs = CourseVariety.Pairs([Hole(1), Hole(2, yards: 500), Hole(3)]);
        Assert.Equal([(1, 3), (1, 2), (2, 3)], pairs.Select(p => (p.A.Number, p.B.Number)));
    }

    static VarietyCourse Course(string name, params VarietyHole[] holes) => new(name, holes);

    [Fact]
    public void Bends_AreCountedForTheCourse()
    {
        var c = Course("A", Hole(1), Hole(2, bend: 30), Hole(3, bend: -30), Hole(4, bend: -10));
        Assert.Equal("1 straight, 2 left, 1 right", c.Bends);
        Assert.Equal(6, c.SamePar);
    }

    [Fact]
    public void MeasuredFromAFile_WithItsYardsAndGreens()
    {
        var c = CourseVariety.Measure(FixturePath, Path.GetTempPath());
        var file = Pga2K25.CourseFormat.CourseFile.Load(FixturePath).ReadModel();
        Assert.Equal(file.Holes.Select(h => h.Number), c.Holes.Select(h => h.Number));
        Assert.All(c.Holes, h => Assert.InRange(h.Yards - file.Holes.Single(x => x.Number == h.Number).TeeSetLength(99) * 1.0936133, -2, 2));
        Assert.All(c.Holes, h => Assert.NotNull(h.RiseFeet));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void ThePage_IsDrawn_WithAndWithoutPairs_AndOthersToCompare(int others)
    {
        string dir = Directory.CreateTempSubdirectory("variety").FullName;
        try
        {
            byte[] before = File.ReadAllBytes(FixturePath);
            var log = new List<string>();
            var build = CourseVarietyBuilder.Build(FixturePath, dir, Enumerable.Repeat(FixturePath, others).Append(Path.Combine(dir, "gone.course")).ToList(), new Said(log));
            Assert.Equal(others, build.Others.Count);
            Assert.Contains(log, l => l.Contains("gone.course") && l.Contains("could not be read"));
            Assert.Equal([".png", ".pdf"], build.Files.Select(Path.GetExtension));
            Assert.All(build.Files, f => Assert.Contains(" - Course Variety.", f));
            using var page = SKBitmap.Decode(build.Files[0]);
            Assert.Equal(3200, page.Width);
            Assert.Equal(before, File.ReadAllBytes(FixturePath));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ManyPairs_StillFitOnePage()
    {
        // Eighteen par 4s, all the same: 153 pairs.
        var c = Course("Same Again", Enumerable.Range(1, 18).Select(n => Hole(n)).ToArray());
        using var page = new CourseVarietySheet(c, [], _ => null).Render(1);
        Assert.InRange(page.Height, 800, 6000);
    }

    sealed class Said(List<string> lines) : IProgress<string> { public void Report(string value) => lines.Add(value); }
}
