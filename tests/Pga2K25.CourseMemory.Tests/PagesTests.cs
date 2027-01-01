using System.Text.Json;
using System.Text.RegularExpressions;
using Pga2K25.CourseFormat;
using static Pga2K25.CourseMemory.Tests.Edit;

namespace Pga2K25.CourseMemory.Tests;

public class PagesTests
{
    static readonly CourseModel After = Base.AddBunker(Out(1, 320, 25)).With(nameof(CourseModel.SourceHash), "later");
    static readonly LoadedSave Older = new(Base, "May <1>.course"), Newer = new(After, "June.course");

    static string Page(Memory? memory = null)
    {
        var found = ChangeFinder.Find(Base, After);
        return Pages.Ask(Older, Newer, found, Ranking.Pick(found.Changes, memory ?? new()), memory ?? new());
    }

    [Fact]
    public void TheQuestionPage_HasTwoMaps_ThreeAnswers_FourReasons_AndABox()
    {
        string html = Page();
        Assert.Equal(2, Regex.Matches(html, "<img [^>]*src=\"data:image/jpeg;base64,").Count);
        Assert.Equal(3, Regex.Matches(html, "type=\"radio\"").Count);
        foreach (string r in new[] { "angle", "hide", "wind", "look" }) Assert.Contains($"value=\"{r}\"", html);
        Assert.Single(Regex.Matches(html, "<textarea[^>]*data-words"));
        Assert.Contains("A new bunker 321 yds", html);
    }

    [Fact]
    public void APage_StandsAlone_AndEscapesNames()
    {
        string html = Page();
        Assert.DoesNotMatch("(src|href)=\"https?:", html);
        Assert.DoesNotContain("May <1>", html);
        Assert.Contains("May &lt;1&gt;", html);
    }

    [Fact]
    public void ThePageData_ReadsBackAsAnAnswer()
    {
        string json = Regex.Match(Page(), "<script type=\"application/json\" id=\"data\">(.*?)</script>", RegexOptions.Singleline).Groups[1].Value;
        var data = JsonDocument.Parse(json).RootElement;
        var a = data.GetProperty("questions")[0].Deserialize<Answer>(Memory.Json)!;
        Assert.Equal(ChangeKind.BunkerAdded, a.Lead.Kind);
        Assert.Equal("later", a.Newer.Hash);
        Assert.True(a.Covers(ChangeFinder.Find(Base, After).Changes[0]));
    }

    [Fact]
    public void WhatWasSaidBefore_AndTheFixList_AreOnThePage()
    {
        var c = ChangeFinder.Find(Base, After).Changes[0];
        var other = c with { Hole = 3, At = Out(3, 200), Line = "The bunker by the path is gone." };
        string html = Page(new()
        {
            Answers = [
            new() { Id = c.Id, Lead = Mark.Of(c), Verdict = Verdicts.StillTrying, Words = "Not sure it sees the wind.", AnsweredOn = "2027-01-01" },
            new() { Id = other.Id, Lead = Mark.Of(other), Verdict = Verdicts.Oops, Words = "Put it back." }]
        });
        Assert.Contains("Not sure it sees the wind.", html);
        Assert.Contains("The bunker by the path is gone.", html);
        Assert.Contains("Put it back.", html);
    }

    [Fact]
    public void AChangedGreen_IsShownByItsEdges()
    {
        int green = Base.SurfaceSplines.First(s => s.Surface == Surfaces.Green).Index;
        var was = Geometry.SampleSpline(Base.SurfaceSplines.First(s => s.Index == green), 24); var mid = new Vec2(was.Average(p => p.X), was.Average(p => p.Z));
        var bigger = Base.EachPoint(green, p => mid + (p - mid) * 1.3);
        var found = ChangeFinder.Find(Base, bigger);
        Assert.Contains("Dashed line: the old edge", Pages.Ask(Older, new(bigger, "b.course"), found, Ranking.Pick(found.Changes, new()), new()));
    }

    [Fact]
    public void NothingToAsk_SaysSo() => Assert.Contains("Nothing to ask", Pages.Ask(Older, Older, new([], "", []), [], new()));

    [Fact]
    public void TheMakingOfPage_PutsReasonsUnderTheSaveTheyBelongTo()
    {
        var c = ChangeFinder.Find(Base, After).Changes[0];
        var m = new Memory { Course = "FX", Answers = [new() { Lead = Mark.Of(c), Verdict = Verdicts.OnPurpose, Reasons = ["angle"], Words = "Makes the left side earn it.", Newer = Newer.Mark }] };
        string html = Pages.MakingOf(m, [Older, Newer], 1);
        Assert.Equal(2, Regex.Matches(html, "<img ").Count);
        Assert.True(html.IndexOf("May &lt;1&gt;") < html.IndexOf("June") && html.IndexOf("June") < html.IndexOf("Makes the left side earn it."));
        Assert.Contains("angle", html);
        Assert.Contains("The red mark", html);
        Assert.DoesNotContain("Makes the left", Pages.MakingOf(m, [Older, Newer], 3));
    }
}
