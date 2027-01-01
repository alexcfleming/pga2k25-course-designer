using Pga2K25.CourseFormat;
using static Pga2K25.CourseMemory.Tests.Edit;

namespace Pga2K25.CourseMemory.Tests;

public class ChangeFinderTests
{
    [Fact]
    public void TheSameSave_HasNoChanges() { var f = ChangeFinder.Find(Base, Base); Assert.Empty(f.Changes); Assert.Empty(f.Stop); }

    // ── bunkers ──

    [Theory]
    [InlineData(25, "left")]
    [InlineData(-25, "right")]
    public void ABunkerAddedInTheLandingArea_IsPlacedOnItsHole(double left, string side)
    {
        var c = Assert.Single(Found(Base, Base.AddBunker(Out(1, 320, left))));
        Assert.Equal((1, ChangeKind.BunkerAdded, Zone.Landing), (c.Hole, c.Kind, c.Zone));
        Assert.Contains("321 yds from the back tee", c.Line);   // straight, as the game measures: 320 out and 25 across
        Assert.Contains($"25 yds {side} of the line", c.Line);
    }

    [Fact]
    public void ABunkerTakenOut_IsRemoved_WhereItWas()
    {
        var c = Assert.Single(Found(Base.AddBunker(Out(1, 320, 25)), Base));
        Assert.Equal(ChangeKind.BunkerRemoved, c.Kind);
        Assert.Equal(0, Vec2.Distance(Out(1, 320, 25), c.At), 1.0);
    }

    [Fact]
    public void ABunkerShiftedThirtyYards_IsOneMove_NotAnAddAndARemove()
    {
        var c = Assert.Single(Found(Base.AddBunker(Out(1, 300, 25)), Base.AddBunker(Out(1, 330, 25))));
        Assert.Equal(ChangeKind.BunkerMoved, c.Kind);
        Assert.Contains("30 yds", c.Line);
        Assert.Contains("toward the green", c.Line);
        Assert.NotEmpty(c.Caution);
    }

    [Fact]
    public void ABunkerNudgedSoItStillOverlapsItsOldSelf_IsAMove() =>
        Assert.Equal(ChangeKind.BunkerMoved, Assert.Single(Found(Base.AddBunker(Out(1, 320, 25)), Base.AddBunker(Out(1, 328, 25)))).Kind);

    [Fact]
    public void ABunkerMovedRightAcrossTheCourse_IsNotCalledAMove() =>
        Assert.Equal([ChangeKind.BunkerAdded, ChangeKind.BunkerRemoved], Found(Base.AddBunker(Out(1, 120, 25)), Base.AddBunker(Out(1, 320, 25))).Select(c => c.Kind).Order());

    [Fact]
    public void PaintedSand_IsGroupedIntoOneBunker()
    {
        var c = Assert.Single(Found(Base, Base.PaintBunker(Out(1, 320, 25))));
        Assert.Equal(ChangeKind.BunkerAdded, c.Kind);
        Assert.Contains("painted", c.Caution);
    }

    [Fact]
    public void ABiggerBunker_IsResized()
    {
        var c = Assert.Single(Found(Base.AddBunker(Out(1, 320, 30)), Base.Splines(s => s.Append(Bunker(Out(1, 320, 30), half: 10 * Yard)))));
        Assert.Equal(ChangeKind.BunkerResized, c.Kind);
        Assert.Contains("larger", c.Line);
        Assert.True(c.Now > c.Was * 1.6);
    }

    [Fact]
    public void ABunkerSavedInAnotherOrder_IsNotAChange() => Assert.Empty(Found(Base, Base.Splines(s => s.Reverse())));

    [Fact]
    public void AFairwayEditBesideABunker_DoesNotChangeTheBunker() =>
        Assert.DoesNotContain(Found(Base.AddBunker(Out(1, 320, 27)), Base.AddBunker(Out(1, 320, 27)).EachPoint(0, p => new(p.X, -80 + (p.Z + 80) * 1.3))), c => c.Feature == "bunker");

    [Fact]
    public void ABunkerFarFromEveryHole_IsANote_NotAChange()
    {
        var f = ChangeFinder.Find(Base, Base.AddBunker(new Vec2(0, 400)));
        Assert.Empty(f.Changes);
        Assert.Contains(f.Notes, n => n.Contains("away from the holes"));
    }

    // ── fairway ──

    /// <summary>Hole 3's fairway is 36 m wide at Z = 80 and runs past driver distance.</summary>
    [Theory]
    [InlineData(0.6, ChangeKind.FairwayNarrower)]
    [InlineData(1.4, ChangeKind.FairwayWider)]
    public void AFairwayWidth_IsMeasuredInTheLandingArea(double times, ChangeKind kind)
    {
        var c = Assert.Single(Found(Base, Base.EachPoint(1, p => new(p.X, 80 + (p.Z - 80) * times))), c => c.Feature == "fairway");
        Assert.Equal((3, kind, Zone.Landing), (c.Hole, c.Kind, c.Zone));
        Assert.InRange(c.Now / c.Was, times - 0.06, times + 0.06);
        Assert.Contains($"{c.Now:0} yds wide", c.Line);
    }

    [Fact]
    public void AMovedTee_DoesNotReadAsANarrowerFairway() =>
        Assert.DoesNotContain(Found(Base, Base.Change(3, h => h with { Tees = [.. h.Tees.SkipLast(1), h.Tees[^1] + new Vec2(-20, 60)] })), c => c.Feature == "fairway");

    [Fact]
    public void PaintedFairway_IsSaidToBeUnmeasured()
    {
        var painted = Base.With(nameof(CourseModel.SurfaceBrushes), Base.SurfaceBrushes.Append(new SurfaceBrush(1, Surfaces.Fairway, 54, Out(1, 300), 20, 0, 1)).ToList());
        var f = ChangeFinder.Find(Base, painted);
        Assert.Empty(f.Changes);
        Assert.Contains(f.Notes, n => n.Contains("ainted fairway") && n.Contains("hole 1"));
    }

    // ── tees ──

    [Fact]
    public void ATeeMovedBack_SaysHowFar_AndHowMuchLonger()
    {
        var c = Assert.Single(Found(Base, Base.Change(1, h => h with { Tees = [.. h.Tees.SkipLast(1), h.Tees[^1] + new Vec2(-20 * Yard, 0)] })));
        Assert.Equal((ChangeKind.TeeMoved, Zone.Tee), (c.Kind, c.Zone));
        Assert.Contains("back tee moved 20 yds back.", c.Line);
        Assert.Equal(20, c.LongerYards, 0.5);
        Assert.Equal(0, c.TurnDegrees, 0.1);
    }

    [Fact]
    public void ATeeMovedSideways_TurnsTheFirstShot()
    {
        // 280 yds to the aim point, 30 yds across: about 6 degrees.
        var c = Assert.Single(Found(Base, Base.Change(1, h => h with { Tees = [.. h.Tees.SkipLast(1), h.Tees[^1] + new Vec2(0, 30 * Yard)] })));
        Assert.Equal(6.1, c.TurnDegrees, 0.3);
        Assert.Contains("left", c.Line);
    }

    [Fact]
    public void AnotherTee_IsCounted_NotCalledAMove()
    {
        var c = Assert.Single(Found(Base, Base.Change(1, h => h with { Tees = [h.Tees[0] + new Vec2(40, 0), .. h.Tees] })));
        Assert.Equal(ChangeKind.TeesAddedOrRemoved, c.Kind);
        Assert.Contains("4 tees, now 5", c.Line);
    }

    // ── greens ──

    [Fact]
    public void AGreenMoved_IsMeasuredCentreToCentre()
    {
        var after = Base.MoveSpline(2, new Vec2(0, 12 * Yard)).Change(1, h => h with { Route = [.. h.Route.SkipLast(1), h.Route[^1] + new Vec2(0, 12 * Yard)], Pins = h.Pins.Select(p => p + new Vec2(0, 12 * Yard)).ToList() });
        var c = Assert.Single(Found(Base, after), c => c.Feature == "green");
        Assert.Equal((1, ChangeKind.GreenMoved, Zone.Green), (c.Hole, c.Kind, c.Zone));
        Assert.Contains("12 yds", c.Line);
        Assert.Contains("left", c.Line);
    }

    [Fact]
    public void AGreenMadeSmaller_GivesBothSizes()
    {
        var mid = new Vec2(18.3, -80);
        var c = Assert.Single(Found(Base, Base.EachPoint(2, p => mid + (p - mid) * 0.8)), c => c.Feature == "green");
        Assert.Equal(ChangeKind.GreenResized, c.Kind);
        Assert.Equal(0.64, c.Now / c.Was, 0.03);
        Assert.Contains("sq ft", c.Line);
        Assert.Contains("smaller", c.Line);
    }

    [Fact]
    public void AGreenDrawnInOnlyOneSave_IsANote()
    {
        var f = ChangeFinder.Find(Base.Splines(s => s.Where(x => x.Index != 2)), Base);
        Assert.DoesNotContain(f.Changes, c => c.Feature == "green");
        Assert.Contains(f.Notes, n => n.Contains("green") && n.Contains("hole 1"));
    }

    // ── ground ──

    [Theory]
    [InlineData(5)]
    [InlineData(-5)]
    public void GroundInTheLandingArea_IsInFeet(double feet)
    {
        var c = Assert.Single(Found(Base, Base.Raise(Out(1, 325), feet)));
        Assert.Equal((1, ChangeKind.Ground, Zone.Landing), (c.Hole, c.Kind, c.Zone));
        Assert.Equal(5, feet > 0 ? c.RaisedFeet : c.LoweredFeet, 0.8);
        Assert.Contains(feet > 0 ? "raised" : "lowered", c.Line);
    }

    [Fact]
    public void GroundByTheGreen_IsAtTheGreen() => Assert.Equal(Zone.Green, Assert.Single(Found(Base, Base.Raise(Out(1, 420, 25), 5))).Zone);

    [Fact]
    public void GroundElsewhere_OrUnderHalfAFoot_IsLeftOut()
    {
        Assert.Empty(Found(Base, Base.Raise(Out(1, 150), 5)));
        Assert.Empty(Found(Base, Base.Raise(Out(1, 325), 0.4)));
    }

    // ── the order of the holes ──

    [Fact]
    public void RenumberedHoles_StopTheComparison()
    {
        var swapped = Base.With(nameof(CourseModel.Holes), Base.Holes.Select(h => h with { Number = h.Number switch { 1 => 3, 3 => 1, _ => 2 } }).OrderBy(h => h.Number).ToList());
        var f = ChangeFinder.Find(Base, swapped);
        Assert.Empty(f.Changes);
        Assert.Contains("numbered differently", f.Stop);
        Assert.Contains("1", f.Stop);
    }

    [Fact]
    public void AHoleInOnlyOneSave_IsANote() =>
        Assert.Contains(ChangeFinder.Find(Base, Base.With(nameof(CourseModel.Holes), Base.Holes.Take(2).ToList())).Notes, n => n.Contains("Hole 3 is only in the earlier save"));
}
