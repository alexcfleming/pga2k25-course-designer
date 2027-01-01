using Pga2K25.CourseFormat;
using Pga2K25.CourseMemory;

namespace Pga2K25.CourseMemory.Tests;

public class RankingTests
{
    static Change C(int hole, ChangeKind kind, Zone zone, double size, double x = 0, string line = "Something changed.") => new(hole, kind, zone, new(x, 0), line) { Size = size, Now = 30, Was = 40 };
    static Memory Said(string verdict, Change about, params Change[] also) => new()
    {
        Answers = [new() { Id = about.Id, Lead = Mark.Of(about), Also = also.Select(Mark.Of).ToList(), Question = "Why?", Verdict = verdict, Words = "Because of the wind.", AnsweredOn = "2027-01-01" }],
    };

    [Fact]
    public void AtMostThree_AndOnePerHole()
    {
        var q = Ranking.Pick([C(1, ChangeKind.BunkerAdded, Zone.Landing, 3), C(1, ChangeKind.TeeMoved, Zone.Tee, 9), .. Enumerable.Range(2, 6).Select(n => C(n, ChangeKind.BunkerAdded, Zone.Landing, 2))], new());
        Assert.Equal(3, q.Count);
        Assert.Equal(3, q.Select(x => x.Lead.Hole).Distinct().Count());
    }

    [Fact]
    public void LandingAreasAndGreens_ComeBeforeBiggerChangesElsewhere() =>
        Assert.Equal([2, 3, 1], Ranking.Pick([C(1, ChangeKind.TeeMoved, Zone.Tee, 9), C(2, ChangeKind.GreenMoved, Zone.Green, 3), C(3, ChangeKind.BunkerAdded, Zone.Landing, 2)], new()).Select(q => q.Lead.Hole));

    [Fact]
    public void ASmallChangeInTheLandingArea_DoesNotBeatABigOneElsewhere() =>
        Assert.Equal(1, Ranking.Pick([C(1, ChangeKind.TeeMoved, Zone.Tee, 4), C(2, ChangeKind.BunkerMoved, Zone.Landing, 0.5)], new())[0].Lead.Hole);

    [Fact]
    public void ChangesInTheSamePlace_AreOneQuestion()
    {
        var q = Assert.Single(Ranking.Pick([C(4, ChangeKind.FairwayNarrower, Zone.Landing, 2), C(4, ChangeKind.BunkerAdded, Zone.Landing, 3), C(4, ChangeKind.GreenResized, Zone.Green, 1)], new()));
        Assert.Equal(ChangeKind.BunkerAdded, q.Lead.Kind);
        Assert.Equal([ChangeKind.FairwayNarrower], q.Also.Select(c => c.Kind));
    }

    [Fact]
    public void TheReason_SaysWhereAndHowItRanked()
    {
        var q = Ranking.Pick([C(1, ChangeKind.BunkerAdded, Zone.Landing, 3), C(2, ChangeKind.GreenMoved, Zone.Green, 2), C(3, ChangeKind.TeeMoved, Zone.Tee, 2)], new());
        Assert.Contains("landing area", q[0].Why);
        Assert.Contains("green", q[1].Why);
        Assert.Contains("3 changes", q[0].Why);
    }

    [Theory]
    [InlineData(Verdicts.OnPurpose)]
    [InlineData(Verdicts.Oops)]
    public void OnPurposeAndOops_AreNotAskedAgain(string verdict)
    {
        var c = C(1, ChangeKind.BunkerAdded, Zone.Landing, 3); var also = C(1, ChangeKind.FairwayNarrower, Zone.Landing, 2, 40);
        Assert.Empty(Ranking.Pick([c, also], Said(verdict, c, also)));
    }

    [Fact]
    public void TheSameThingFoundAFewYardsOff_IsStillTheSameThing()
    {
        var c = C(1, ChangeKind.BunkerAdded, Zone.Landing, 3);
        Assert.Empty(Ranking.Pick([c with { At = new(2, 1) }], Said(Verdicts.OnPurpose, c)));
    }

    [Fact]
    public void ABunkerMovedOn_AfterAnAnswer_IsAskedAgain_WithWhatWasSaid()
    {
        var c = C(1, ChangeKind.BunkerAdded, Zone.Landing, 3);
        var later = C(1, ChangeKind.BunkerMoved, Zone.Landing, 3, 30) with { From = new(0, 0) };
        var q = Assert.Single(Ranking.Pick([later], Said(Verdicts.OnPurpose, c)));
        Assert.Equal("Because of the wind.", q.Before!.Words);
    }

    [Fact]
    public void AWidthChangedAgain_IsAskedAgain()
    {
        var c = C(1, ChangeKind.FairwayNarrower, Zone.Landing, 3);
        Assert.Single(Ranking.Pick([c with { Now = 20 }], Said(Verdicts.OnPurpose, c)));
    }

    [Fact]
    public void StillTrying_ComesBack_EvenWhenNothingChangedThere()
    {
        var c = C(5, ChangeKind.GreenMoved, Zone.Green, 2, 100, "The green moved 10 yds left.");
        var q = Ranking.Pick([C(1, ChangeKind.BunkerAdded, Zone.Landing, 3)], Said(Verdicts.StillTrying, c));
        Assert.Equal([5, 1], q.Select(x => x.Lead.Hole));
        Assert.True(q[0].Returning);
        Assert.Equal("The green moved 10 yds left.", q[0].Lead.Line);
        Assert.Equal((100, ChangeKind.GreenMoved), (q[0].Lead.At.X, q[0].Lead.Kind));
    }

    [Fact]
    public void StillTrying_ThenOnPurpose_IsSettled()
    {
        var c = C(5, ChangeKind.GreenMoved, Zone.Green, 2);
        var m = Said(Verdicts.StillTrying, c);
        m.Answers.Add(m.Answers[0] with { Verdict = Verdicts.OnPurpose });
        Assert.Empty(Ranking.Pick([c], m));
    }

    [Fact]
    public void StillTrying_ChangedFurther_IsAskedOnce_AsTheNewChange()
    {
        var c = C(1, ChangeKind.BunkerMoved, Zone.Landing, 3);
        var later = C(1, ChangeKind.BunkerMoved, Zone.Landing, 3, 30) with { From = new(0, 0) };
        var m = Said(Verdicts.StillTrying, c);
        var q = Assert.Single(Ranking.Pick([later], m));
        Assert.Equal(30, q.Lead.At.X);
        // Once the new one is answered, the old one is done with.
        m.Answers.Add(new() { Id = later.Id, Lead = Mark.Of(later), Verdict = Verdicts.OnPurpose, Follows = c.Id });
        Assert.Empty(Ranking.Pick([], m));
    }

    [Fact]
    public void Oops_GoesOnTheFixList() => Assert.Equal(1, Assert.Single(Said(Verdicts.Oops, C(1, ChangeKind.BunkerRemoved, Zone.Landing, 3)).FixList).Lead.Hole);

    [Fact]
    public void EveryKindOfChange_HasAQuestion_ThatDoesNotGrade()
    {
        foreach (var kind in Enum.GetValues<ChangeKind>())
            foreach (var zone in Enum.GetValues<Zone>())
            {
                string ask = Assert.Single(Ranking.Pick([C(1, kind, zone, 2)], new())).Ask;
                Assert.EndsWith("?", ask);
                Assert.DoesNotMatch("(?i)better|worse|good|bad|interesting|boring|fair |unfair|too |should", ask);
            }
    }

    [Fact]
    public void Memory_SurvivesAFile_AndWillNotWriteOverACourse()
    {
        string dir = Directory.CreateTempSubdirectory("memory").FullName;
        try
        {
            string path = Path.Combine(dir, "answers.json");
            var c = C(1, ChangeKind.BunkerMoved, Zone.Landing, 3, 12) with { From = new(1, 2) };
            Said(Verdicts.OnPurpose, c).Write(path);
            var back = Memory.Read(path);
            Assert.Equal(Mark.Of(c), back.Answers[0].Lead);
            Assert.Equal("Because of the wind.", back.Answers[0].Words);
            Assert.Empty(Ranking.Pick([c], back));
            Assert.Throws<InvalidOperationException>(() => back.Write(Path.Combine(dir, "x.course")));
            Assert.Empty(Memory.Read(Path.Combine(dir, "none.json")).Answers);
        }
        finally { Directory.Delete(dir, true); }
    }
}
