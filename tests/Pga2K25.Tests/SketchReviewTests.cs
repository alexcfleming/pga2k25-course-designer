using Pga2K25.CourseFormat;
using Pga2K25.TerrainMap;

namespace Pga2K25.Tests;

/// <summary>The questions Studio asks after an import: only about what it guessed at, or didn't find.</summary>
[Trait("Area", "Products")]
public class SketchReviewTests
{
    const double Yd = 0.9144;

    /// <summary>A square of so many square yards about a point (metres).</summary>
    static SketchShape Shape(string kind, double x, double z, double yards, params string[] why)
    {
        double h = Math.Sqrt(yards) * Yd / 2;
        return new SketchShape(kind, [x - h, z - h, x + h, z - h, x + h, z + h, x - h, z + h], yards) { Why = why };
    }

    /// <summary>A par 4 of 400 yards up the z axis, its fairway drawn between these yards from the tee.</summary>
    static IReadOnlyDictionary<int, SketchHole> Holes(int par = 4) => new Dictionary<int, SketchHole> { [1] = new(par, [new(0, 0), new(0, 400 * Yd)]) };
    static SketchShape Fairway(double from, double to) => new(SketchKinds.Fairway, [-15, from * Yd, 15, from * Yd, 15, to * Yd, -15, to * Yd], 33 * (to - from), Holes: [1]);
    static readonly SketchShape Green = Shape(SketchKinds.Green, 0, 400 * Yd, 600, SketchWhy.AtGreen);

    static SketchReviewList Review(SketchShape[] shapes, SketchShape[]? fairways = null, int par = 4, params SketchAnswer[] answers) => SketchReview.For(
        new HoleSketchSet { Sheets = [new HoleSketch { Hole = 1, Lines = "1.json" }], Fairways = [.. fairways ?? [Fairway(150, 375)]], Answers = [.. answers] },
        new Dictionary<int, SketchLines> { [1] = new() { Shapes = [.. shapes] } }, Holes(par));

    [Fact]
    public void OnlyGuesses_AreAskedAbout_LargestFirst()
    {
        var clear = Shape(SketchKinds.Bunker, 40, 200, 300, SketchWhy.Cross);
        var guess = Shape(SketchKinds.Bunker, -40, 200, 250, SketchWhy.Narrow);
        var larger = Shape(SketchKinds.Bunker, -40, 260, 500, SketchWhy.Cross, SketchWhy.Scallops, SketchWhy.Gap);
        var r = Review([Green, clear, guess, larger, Shape(SketchKinds.Dot, 0, 0, 0)]);
        Assert.Equal((4, 2, 2, 0), (r.Shapes, r.Clear, r.Doubtful, r.NotFound));
        Assert.Equal([500, 250], r.Questions.Select(q => q.SquareYards));
        Assert.Equal("Hole 1: what is this shape?", r.Questions[0].Title);
        Assert.Equal("500 sq yds, read as a bunker. The marks inside look like a cross, which means sand. The edge looks scalloped, which means trees. The outline also had a gap, which was closed.", r.Questions[0].Text);
        Assert.Equal("250 sq yds, read as a bunker. It is long and narrow, with no cross in it.", r.Questions[1].Text);
    }

    [Fact]
    public void AGreenRoundThePin_IsClear_HoweverItsEdgeIsDrawn() =>
        Assert.Empty(Review([Green with { Why = [SketchWhy.AtGreen, SketchWhy.Scallops, SketchWhy.Gap] }]).Questions);

    [Fact]
    public void AShapeSetByHand_IsNotAskedAboutAgain()
    {
        var guess = Shape(SketchKinds.Bunker, -40, 200, 250, SketchWhy.Narrow);
        Assert.Single(Review([Green, guess]).Questions);
        Assert.Empty(Review([Green, guess with { Picked = true }]).Questions);
    }

    [Fact]
    public void Trees_AreAskedAboutOncePerHole()
    {
        var r = Review([Green, .. Enumerable.Range(0, 3).Select(i => Shape(SketchKinds.Tree, 40, 100 + 30 * i, 80 + i, SketchWhy.BesideTree))]);
        var q = Assert.Single(r.Questions);
        Assert.Equal((3, 3), (r.Doubtful, q.Shapes.Count));
        Assert.Equal("Hole 1: are these 3 shapes trees?", q.Title);
    }

    [Fact]
    public void AMissingGreen_AndAGapInTheFairway_AreAskedAbout_UntilLeftAsTheyAre()
    {
        var r = Review([], [Fairway(150, 242), Fairway(318, 375)]);
        Assert.Equal(2, r.NotFound);
        Assert.Equal(["Hole 1: no green found", "Hole 1: no fairway, 240 to 320 yds"], r.Questions.Select(q => q.Title));
        var settled = r.Questions.Select(q => q.Settle()!).ToArray();
        Assert.Empty(Review([], [Fairway(150, 242), Fairway(318, 375)], 4, settled).Questions);
        // The gap has grown since it was left: it is asked about again.
        Assert.Single(Review([], [Fairway(150, 202), Fairway(318, 375)], 4, settled).Questions);
    }

    [Fact]
    public void AHolesOwnFairwayBendingRoundTheLine_IsNoGap_ButAnothersIs()
    {
        SketchShape Beside(int hole) => new(SketchKinds.Fairway, [18, 230 * Yd, 45, 230 * Yd, 45, 330 * Yd, 18, 330 * Yd], 3000, Holes: [hole]);
        Assert.Empty(Review([Green], [Fairway(150, 242), Fairway(318, 375), Beside(1)]).Questions);
        Assert.Single(Review([Green], [Fairway(150, 242), Fairway(318, 375), Beside(2)]).Questions);
    }

    [Fact]
    public void ShortBreaks_AndPar3s_HaveNoGap()
    {
        Assert.Empty(Review([Green], [Fairway(150, 240), Fairway(270, 375)]).Questions);
        Assert.Empty(Review([Green], [], par: 3).Questions);
        Assert.Equal("Hole 1: no fairway found", Assert.Single(Review([Green], []).Questions).Title);
    }

    [Fact]
    public void AnOlderImport_AsksOnlyAboutShapesWithNoKind()
    {
        var old = Shape(SketchKinds.Bunker, 40, 200, 300) with { Why = null };
        var r = Review([Green with { Why = null }, old, old with { Kind = SketchKinds.Other, Xz = [0, 0, 5, 0, 5, 5] }]);
        Assert.True(r.OlderImport);
        Assert.Equal(SketchKinds.Other, Assert.Single(r.Questions).Shapes[0].Kind);
    }

    [Fact]
    public void Answers_AreSavedWithTheSketches()
    {
        string dir = Directory.CreateTempSubdirectory("review").FullName;
        try
        {
            HoleSketches.Save(dir, new HoleSketchSet { Sheets = [new HoleSketch { Hole = 1 }] });
            HoleSketches.SaveAnswer(dir, new SketchAnswer(1, SketchAnswer.NoGreen));
            HoleSketches.SaveAnswer(dir, new SketchAnswer(1, SketchAnswer.NoFairway, 240, 320));
            HoleSketches.SaveAnswer(dir, new SketchAnswer(1, SketchAnswer.NoFairway, 200, 320));
            Assert.Equal([new(1, SketchAnswer.NoGreen), new SketchAnswer(1, SketchAnswer.NoFairway, 200, 320)], HoleSketches.Load(dir).Answers);
            HoleSketches.Remove(dir, 1);
            Assert.Empty(HoleSketches.Load(dir).Answers);
        }
        finally { Directory.Delete(dir, true); }
    }
}
