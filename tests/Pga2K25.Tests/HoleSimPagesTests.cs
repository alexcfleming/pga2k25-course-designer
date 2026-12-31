using Pga2K25.Studio.ViewModels;

namespace Pga2K25.Tests;

/// <summary>The simulator's tabbed pages: every step has one place, and a par 3 has no separate approach.</summary>
[Trait("Area", "HoleSim")]
public class HoleSimPagesTests
{
    static readonly string[] Pages = [HoleSimViewModel.StrategyPage, HoleSimViewModel.ScoringPage, HoleSimViewModel.SheetsPage];

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void EveryTabBelongsToItsPageAndAppearsOnce(int par)
    {
        var all = Pages.SelectMany(p => HoleSimViewModel.TabsOf(p, par).Select(t => (Page: p, t.Step, t.Label))).ToList();
        Assert.All(all, t => Assert.Equal(t.Page, HoleSimViewModel.PageOf(t.Step)));
        Assert.Equal(all.Count, all.Select(t => t.Step).Distinct().Count());
        Assert.Equal(par == 3 ? 6 : 7, all.Count);
    }

    [Fact]
    public void OnlyAParThreeHasNoApproachTab()
    {
        Assert.Equal(["Chosen pin", "Every pin and wind"], HoleSimViewModel.TabsOf(HoleSimViewModel.StrategyPage, 3).Select(t => t.Label));
        Assert.Equal(["Chosen pin", "Every pin and wind", "Approach"], HoleSimViewModel.TabsOf(HoleSimViewModel.StrategyPage, 4).Select(t => t.Label));
    }

    [Fact]
    public void AStepWithItsOwnPageHasNoTabs() => Assert.Null(HoleSimViewModel.PageOf(HoleSimViewModel.RecordStep));
}
