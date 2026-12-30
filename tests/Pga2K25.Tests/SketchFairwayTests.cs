using Pga2K25.CourseFormat;
using Pga2K25.TerrainMap;

namespace Pga2K25.Tests;

/// <summary>
/// Finding every fairway on drawn sheets: out-of-bounds lines kept apart from fairway edges, fairways in several pieces,
/// the ground round a green, clicks in shapes of any size, shapes drawn by hand, and pages placed by their order.
/// </summary>
public class SketchFairwayTests
{
    const double Yd2 = 1.19599;

    static Vec2[] Pts(params double[] xz) => Enumerable.Range(0, xz.Length / 2).Select(i => new Vec2(xz[2 * i], xz[2 * i + 1])).ToArray();
    static double[] Xz(IEnumerable<Vec2> p) => p.SelectMany(q => new[] { q.X, q.Z }).ToArray();
    static SketchLines Sheet(IEnumerable<Vec2[]> lines, params SketchShape[] shapes) => new()
    {
        Lines = lines.Select(l => new SketchLine(false, Xz(l))).ToList(),
        Shapes = [new SketchShape(SketchKinds.Tee, [-3, -60, 3, -60, 3, -54, -3, -54], 43), .. shapes],
    };
    static Vec2[] Ring(double x, double z, double rx, double rz) => Enumerable.Range(0, 41)
        .Select(i => new Vec2(x + rx * Math.Cos(i * Math.PI / 20), z + rz * Math.Sin(i * Math.PI / 20))).ToArray();
    /// <summary>A handwritten O and B, <paramref name="tall"/> m high, the O's middle at the point.</summary>
    static Vec2[][] Ob(double x, double z, double tall = 10)
    {
        double r = tall / 2, b = x + tall;
        return [Ring(x, z, 0.8 * r, r), Pts(b, z - r, b, z + r), Pts(b, z - r, b + r, z - 0.8 * r, b + r, z - 0.2 * r, b, z), Pts(b, z, b + r, z + 0.2 * r, b + r, z + 0.8 * r, b, z + r)];
    }
    static Dictionary<int, IReadOnlyList<Vec2>> Play(params (int Hole, Vec2[] Line)[] holes) => holes.ToDictionary(h => h.Hole, h => (IReadOnlyList<Vec2>)h.Line);

    // ── out of bounds ──

    [Fact]
    public void ALineLabelledOb_IsABoundary_AndOtherLinesAreNot()
    {
        var sheets = new Dictionary<int, SketchLines>
        {
            [1] = Sheet([Pts(-20, 0, -20, 200), Pts(20, 0, 20, 200), Pts(60, -40, 62, 120, 60, 260), .. Ob(72, 100)]),
        };
        var marked = OutOfBounds.Mark(sheets)[1].Lines;
        Assert.Equal([false, false, true], marked.Take(3).Select(l => l.Boundary));
        Assert.All(marked.Skip(3), l => Assert.True(l.Boundary));   // the letters go with their line
    }

    [Fact]
    public void ALoneO_OrAFairwayLetterB_MarksNothing()
    {
        var o = Ob(72, 100);
        var line = Pts(60, -40, 60, 260);
        // Also a B with a sliver closed off beside it by a contour (Ahshum8ut's 13th): three loops, as O and B run together have.
        var sliver = Pts(82, 105, 80, 104, 80, 102, 82, 101);
        foreach (var letters in new[] { o.Take(1), o.Skip(1), o.Skip(1).Append(sliver) })
            Assert.DoesNotContain(OutOfBounds.Mark(new Dictionary<int, SketchLines> { [1] = Sheet([line, .. letters]) })[1].Lines, l => l.Boundary);
    }

    [Fact]
    public void ABoundary_CarriesOnToTheNextSheet()
    {
        var marked = OutOfBounds.Mark(new Dictionary<int, SketchLines>
        {
            [1] = Sheet([Pts(60, 0, 60, 200), .. Ob(72, 100)]),
            [2] = Sheet([Pts(61, 80, 61, 200), Pts(60.5, 205, 60.5, 320), Pts(20, 0, 20, 200)]),
        });
        Assert.Equal([true, true, false], marked[2].Lines.Select(l => l.Boundary));
    }

    [Fact]
    public void ALineSetByHand_StaysAsSet()
    {
        var sheet = Sheet([Pts(60, -40, 60, 260), .. Ob(72, 100)]);
        sheet.Lines[0] = sheet.Lines[0] with { Picked = true };
        Assert.False(OutOfBounds.Mark(new Dictionary<int, SketchLines> { [1] = sheet })[1].Lines[0].Boundary);
    }

    // ── fairways ──

    /// <summary>Rough closed in between a boundary and two fairways' edges isn't fairway once the boundary is known.</summary>
    [Fact]
    public void ABoundary_IsNotAFairwaysEdge()
    {
        // The hole's fairway is open on the right all the way; only the boundary would close it.
        var boundary = Pts(45, -20, 45, 260);
        var lines = new[] { Pts(45, 0, -20, 0, -20, 240, 45, 240), boundary };
        var play = Play((1, Pts(0, -60, 0, 300)));
        Assert.Single(SketchFairways.Find(new Dictionary<int, SketchLines> { [1] = Sheet(lines) }, play));
        var marked = Sheet(lines);
        marked.Lines[1] = marked.Lines[1] with { Boundary = true };
        marked.Shapes.Add(new SketchShape(SketchKinds.Green, Xz(Ring(0, 290, 10, 10)), 375));
        // Another fairway is found on the sheet, so nothing has to be guessed from the boundary.
        marked.Lines.Add(new SketchLine(false, Xz(Ring(0, 275, 22, 27))));
        Assert.DoesNotContain(SketchFairways.Find(new Dictionary<int, SketchLines> { [1] = marked }, play), f => f.Contains(new Vec2(35, 120)));
    }

    [Fact]
    public void AFairwayInThreePieces_IsFoundWhole()
    {
        var play = Play((1, Pts(0, -60, 0, 420)));
        var sheets = new Dictionary<int, SketchLines> { [1] = Sheet([Ring(0, 70, 20, 60), Ring(5, 210, 18, 50), Ring(-4, 330, 20, 40)]) };
        var found = SketchFairways.Find(sheets, play);
        Assert.Equal(3, found.Count);
        Assert.All(new[] { new Vec2(0, 70), new Vec2(5, 210), new Vec2(-4, 330) }, at => Assert.Single(found, f => f.Contains(at)));
        Assert.All(found, f => Assert.Equal([1], f.Holes!));
    }

    /// <summary>A fairway pinched in the middle: its two ends are closed in first, but it is one fairway.</summary>
    [Fact]
    public void AFairwayWithAnOpenSide_IsFoundWhole_NotJustItsEnds()
    {
        // Notes and arrows reach in from both sides at the middle, and one side is open there.
        var sheet = Sheet([Pts(-20, 95, -20, 0, 20, 0, 20, 200, -20, 200, -20, 107), Pts(20, 84, -12, 84), Pts(20, 118, -12, 118)]);
        var found = SketchFairways.Find(new Dictionary<int, SketchLines> { [1] = sheet }, Play((1, Pts(0, -60, 0, 300))));
        Assert.Contains(found, f => f.Contains(new Vec2(0, 40)) && f.Contains(new Vec2(0, 100)) && f.Contains(new Vec2(0, 160)));
    }

    /// <summary>A neighbour's fairway drawn on this sheet for reference is that hole's, and comes once.</summary>
    [Fact]
    public void ANeighboursFairway_DrawnOnBothSheets_IsFoundOnce()
    {
        var mine = Ring(0, 120, 20, 110);
        var theirs = Ring(36, 120, 14, 110);
        var found = SketchFairways.Find(new Dictionary<int, SketchLines> { [1] = Sheet([mine, theirs]), [2] = Sheet([theirs]) },
            Play((1, Pts(0, -60, 0, 300)), (2, Pts(36, 300, 36, -60))));
        Assert.Equal(2, found.Count);
        Assert.Equal([2], Assert.Single(found, f => f.Contains(new Vec2(36, 120))).Holes!);
    }

    [Fact]
    public void GroundBetweenAGreenAndTheLineRoundIt_IsFairway()
    {
        var green = new SketchShape(SketchKinds.Green, Xz(Ring(0, 300, 12, 12)), 540);
        var found = SketchFairways.Find(new Dictionary<int, SketchLines> { [1] = Sheet([Ring(0, 100, 20, 90), Ring(0, 300, 20, 22)], green) }, Play((1, Pts(0, -60, 0, 300))));
        var round = Assert.Single(found, f => f.Contains(new Vec2(16, 300)));
        Assert.False(round.Contains(new Vec2(0, 300)));
    }

    /// <summary>A green drawn with its approach on to it reads as one green; the ink between says which part is which.</summary>
    [Fact]
    public void AGreenWithItsApproachDrawnOnToIt_IsParted()
    {
        var both = new SketchShape(SketchKinds.Green, [-15, 270, 15, 270, 15, 330, -15, 330], Math.Round(1800 * Yd2));
        var sheet = Sheet([Pts(-15, 270, 15, 270, 15, 330, -15, 330, -15, 270), Pts(-15, 300, 15, 300)], both);
        var parted = SketchFairways.PartGreens(sheet, Pts(0, -60, 0, 315));
        var green = Assert.Single(parted.Shapes, s => s.Kind == SketchKinds.Green);
        var approach = Assert.Single(parted.Shapes, s => s.Kind == SketchKinds.Fairway);
        Assert.True(green.Contains(new Vec2(0, 318)) && !green.Contains(new Vec2(0, 285)));
        Assert.True(approach.Contains(new Vec2(0, 285)) && !approach.Contains(new Vec2(0, 318)));
        // So it does where the line across stops short of the far side.
        var shortOf = SketchFairways.PartGreens(Sheet([Pts(-15, 270, 15, 270, 15, 330, -15, 330, -15, 270), Pts(-15, 300, 10, 300)], both), Pts(0, -60, 0, 315));
        Assert.Equal([SketchKinds.Fairway, SketchKinds.Green], shortOf.Shapes.Skip(1).Select(s => s.Kind).Order());
        // One set by hand is left as it is.
        var picked = Sheet([], both with { Picked = true });
        Assert.Equal(picked.Shapes, SketchFairways.PartGreens(picked, Pts(0, -60, 0, 315)).Shapes);
    }

    // ── a click, a drawn shape ──

    [Fact]
    public void AWholeFairwayLeftOpen_IsFoundRoundAClick()
    {
        // 40 m by 200 m, with a 12 m gap in one side and another at the end.
        var sheet = Sheet([Pts(-20, 90, -20, 0, 20, 0, 20, 200, 6, 200), Pts(-6, 200, -20, 200, -20, 102)]);
        var shape = OpenShapes.Find(sheet, new Vec2(0, 60))!;
        Assert.NotNull(shape);
        Assert.True(shape is { Added: true, Picked: false });
        Assert.InRange(shape.SquareYards, 0.93 * 8000 * Yd2, 1.05 * 8000 * Yd2);
        Assert.Null(OpenShapes.Find(sheet, new Vec2(60, 60)));
    }

    [Fact]
    public void AClick_DoesNotFillUpToABoundary()
    {
        var sheet = Sheet([Pts(60, 0, -20, 0, -20, 200, 60, 200), Pts(60, -10, 60, 210)]);
        Assert.NotNull(OpenShapes.Find(sheet, new Vec2(20, 100)));
        sheet.Lines[1] = sheet.Lines[1] with { Boundary = true };
        Assert.Null(OpenShapes.Find(sheet, new Vec2(20, 100)));
    }

    [Fact]
    public void ADrawnShape_SnapsToTheInk_AndMeasuresItself()
    {
        var sheet = Sheet([Pts(-20, 0, -20, 100)]);
        Assert.Equal(new Vec2(-20, 40), DrawnShape.Snap([sheet], new Vec2(-17, 40), within: 4));
        Assert.Equal(new Vec2(-10, 40), DrawnShape.Snap([sheet], new Vec2(-10, 40), within: 4));
        Assert.Null(DrawnShape.Make(Pts(0, 0, 10, 0)));
        var shape = DrawnShape.Make(Pts(0, 0, 30, 0, 30, 100, 0, 100))!;
        Assert.True(shape is { Added: true, Kind: SketchKinds.Fairway });
        Assert.Equal(Math.Round(3000 * Yd2), shape.SquareYards);
    }

    // ── what is kept ──

    [Fact]
    public void ABoundarySetByHand_IsSaved_AndTheFairwaysAreFoundAgain()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-ob-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            var sheet = Sheet([Ring(0, 100, 20, 90), Pts(60, -40, 60, 260)]);
            var drawn = DrawnShape.Make(Pts(0, 220, 30, 220, 30, 260, 0, 260))! with { Picked = true };
            sheet.Shapes.Add(drawn);
            HoleSketches.WriteLines(Path.Combine(dir, "1.json"), sheet);
            HoleSketches.Save(dir, new HoleSketchSet { Sheets = [new HoleSketch { Hole = 1, Lines = "1.json" }] });
            Assert.True(HoleSketches.SetBoundary(dir, 1, sheet.Lines[1], true));
            Assert.False(HoleSketches.SetBoundary(dir, 1, sheet.Lines[1] with { Xz = [1, 2, 3, 4] }, true));
            Assert.True(HoleSketches.LoadLines(Path.Combine(dir, "1.json"))!.Lines[1] is { Boundary: true, Picked: true });

            HoleSketches.FindFairways(dir, Play((1, Pts(0, -60, 0, 300))));
            var again = HoleSketches.LoadLines(Path.Combine(dir, "1.json"))!;
            Assert.True(again.Lines[1] is { Boundary: true, Picked: true });
            Assert.Contains(again.Shapes, s => s.Added && s.Contains(new Vec2(15, 240)));
            Assert.True(Assert.Single(HoleSketches.Load(dir).Fairways).Contains(new Vec2(0, 100)));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void WhatWasSetByHand_IsKept_WhenTheSheetIsReadAgain()
    {
        var line = new SketchLine(false, [60, -40, 60, 260], Boundary: true, Picked: true);
        var fairway = DrawnShape.Make(Pts(0, 0, 30, 0, 30, 100, 0, 100))! with { Picked = true };
        // Read again: the line a little differently, and a bunker in the middle of the fairway drawn by hand.
        var bunker = new SketchShape(SketchKinds.Bunker, [12, 47, 18, 47, 18, 53, 12, 53], 43);
        var again = HoleSketches.KeepPicked(new SketchLines { Lines = [new SketchLine(false, [60.6, -38, 60.5, 258]), new SketchLine(false, [20, 0, 20, 200])], Shapes = [bunker] },
            new SketchLines { Lines = [line], Shapes = [fairway] });
        Assert.Equal([(true, true), (false, false)], again.Lines.Select(l => (l.Boundary, l.Picked)));
        Assert.Equal([SketchKinds.Bunker, SketchKinds.Fairway], again.Shapes.Select(s => s.Kind).Order());
    }

    // ── pages by their order ──

    /// <summary>Eight pages scanned in hole order. Hole i's score on page p is given where it isn't 0.1.</summary>
    static double[][] Scores(params (int Page, int Hole, double Score)[] given)
    {
        var s = Enumerable.Range(0, 8).Select(p => Enumerable.Range(0, 8).Select(h => h == p ? 0.45 : 0.1).ToArray()).ToArray();
        foreach (var (p, h, v) in given) s[p][h] = v;
        return s;
    }

    [Fact]
    public void APageOutOfOrder_GoesToTheHoleItsPlaceGives_WhenThatIsFree()
    {
        // Page 5 looked a little more like hole 3 than its own, and took it from page 3.
        var scores = Scores((2, 2, 0.36), (5, 2, 0.38), (5, 5, 0.33), (1, 1, 0.27));
        int[] holes = [0, -1, -1, 3, 4, 2, 6, 7];
        var by = PageOrder.Place(scores, holes, Enumerable.Range(0, 8).ToArray());
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7], by.Select(b => b.Hole));
        Assert.Equal([1, 2, 5], Enumerable.Range(0, 8).Where(p => by[p].ByOrder));
    }

    [Fact]
    public void APage_KeepsItsHole_WhenItMatchedItWell_OrTheScanHasNoOrder()
    {
        var scores = Scores((5, 2, 0.8), (5, 5, 0.2), (1, 1, 0.12));
        int[] holes = [0, -1, -1, 3, 4, 2, 6, 7];
        var by = PageOrder.Place(scores, holes, Enumerable.Range(0, 8).ToArray());
        Assert.Equal(2, by[5].Hole);
        Assert.Equal(-1, by[1].Hole);   // nothing like the hole its place gives
        int[] shuffled = [3, -1, 0, 5, 1, 7, 2, 4];
        Assert.Equal(shuffled, PageOrder.Place(Scores(), shuffled, Enumerable.Range(0, 8).ToArray()).Select(b => b.Hole));
    }
}
