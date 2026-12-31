using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// The simulator's navigation: a shared bar (hole, tee, pin, player) over three sections. Set up is done once per hole
/// (Hole, Assumptions, Live checks, Terrain) and shows how far along it is; Shots plays the shot types the hole's par
/// has (Drive, Second shot, Approach or Tee shot with its Play/Map switch, Green, Sightlines); Hole is the whole hole:
/// Strategy, Scoring, Sheets and film, and Record. The first three hold a few steps each, shown as tabs on one page.
/// Each section remembers the step it was left on, and each page its tab.
/// </summary>
public partial class HoleSimViewModel
{
    public const string SetupSection = "Set up", ShotsSection = "Shots", HoleSection = "Hole";

    readonly Dictionary<string, string> _lastStepIn = new() { [SetupSection] = ReadBackStep, [ShotsSection] = RunStep, [HoleSection] = StrategyStep };
    bool _updatingNav;

    public ObservableCollection<int> HoleNumbers { get; } = [];

    [ObservableProperty] private string _setupProgress = "";
    [ObservableProperty] private string _sectionHint = "";
    [ObservableProperty] private int _selectedHoleNumber;

    public bool IsApproachGroup => IsApproach || IsApproachMap;
    public bool IsSummary => Step == SummaryStep;
    public bool IsExperiments => Step == ExperimentsStep;

    partial void OnSelectedHoleNumberChanged(int value)
    {
        if (_updatingNav || value <= 0 || value == _hole) return;
        SelectHole(value);
    }

    static string SectionOf(string step) => step switch
    {
        ReadBackStep or AssumptionsStep or LiveChecksStep or GateStep => SetupSection,
        StrategyStep or StrategyGridStep or StrategyApproachStep or SummaryStep or ExperimentsStep or SheetStep or DroneStep or RecordStep => HoleSection,
        _ => ShotsSection,
    };

    bool[] SetupDone() =>
    [
        ReadBackAccepted,
        _sheet.AllConfirmed,
        _live.Readings.Count > 0 || _live.Drives.Count > 0,
        Mode == TerrainMode.On,
    ];

    List<(string Step, string Label)> SubsOf(string section)
    {
        var done = SetupDone();
        string Tick(int i, string label) => done[i] ? "✓ " + label : label;
        int par = _model?.Par ?? 4;
        return section switch
        {
            SetupSection => [(ReadBackStep, Tick(0, "Hole")), (AssumptionsStep, Tick(1, "Assumptions")), (LiveChecksStep, Tick(2, "Live checks")), (GateStep, Tick(3, "Terrain"))],
            HoleSection => [(StrategyStep, StrategyPage), (SummaryStep, ScoringPage), (SheetStep, SheetsPage), (RecordStep, OpenFindings > 0 ? $"Record · {OpenFindings} to check" : "Record")],
            _ => par == 3 ? [(ApproachStep, "Tee shot"), (GreenStep, "Green"), (SightlinesStep, "Sightlines")]
                : par >= 5 ? [(RunStep, "Drive"), (SecondShotStep, "Second shot"), (ApproachStep, "Approach"), (GreenStep, "Green"), (SightlinesStep, "Sightlines")]
                : [(RunStep, "Drive"), (ApproachStep, "Approach"), (GreenStep, "Green"), (SightlinesStep, "Sightlines")],
        };
    }

    /// <summary>Rebuilds the section and tab buttons for the current step, hole and setup state.</summary>
    void UpdateNav()
    {
        if (_updatingNav) return;
        _updatingNav = true;
        try
        {
            string section = SectionOf(Step);
            var subs = SubsOf(section);
            // A step the hole doesn't have (Drive or Second shot on a par 3, say): go to the section's first tab.
            string current = Step == ApproachMapStep ? ApproachStep : PageOf(Step) is { } page && TabsOf(page).Any(t => t.Step == Step) ? TabsOf(page)[0].Step : Step;
            if (!subs.Any(s => s.Step == current)) { _updatingNav = false; Step = subs[0].Step; return; }
            _lastStepIn[section] = Step;
            BuildPageTabs();
            int done = SetupDone().Count(d => d);
            SetupProgress = $"{done} of 4";
            BuildRail(done);
            var todo = new[] { "Hole", "Assumptions", "Live checks", "Terrain" }.Where((_, i) => !SetupDone()[i]).ToList();
            SectionHint = section == SetupSection ? "Done once per hole. Shots and Hole stay open, but warn while anything here is unconfirmed."
                + (todo.Count > 0 ? $" Still to do: {string.Join(", ", todo)}." : "") : "";
            SetupChip = done < 4 && section != SetupSection ? $"Set up {done} of 4, results are estimates" : "";
            if (HoleNumbers.Count > 0 && SelectedHoleNumber != _hole) SelectedHoleNumber = _hole;
        }
        finally { _updatingNav = false; }
    }

    // ───────── pages with tabs ─────────
    public const string StrategyPage = "Strategy", ScoringPage = "Scoring", SheetsPage = "Sheets and film";
    readonly Dictionary<string, string> _lastTabOn = [];
    public ObservableCollection<TabViewModel> PageTabs { get; } = [];
    [ObservableProperty] private string _pageTitle = "";

    /// <summary>The page a step is a tab of, or null when it has a page to itself.</summary>
    public static string? PageOf(string step) => step switch
    {
        StrategyStep or StrategyGridStep or StrategyApproachStep => StrategyPage,
        SummaryStep or ExperimentsStep => ScoringPage,
        SheetStep or DroneStep => SheetsPage,
        _ => null,
    };

    /// <summary>A page's tabs. On a par 3 the tee shot is the approach, so Strategy's first tab already grades it.</summary>
    public static IReadOnlyList<(string Step, string Label)> TabsOf(string page, int par) => page switch
    {
        StrategyPage => par == 3 ? [(StrategyStep, "Chosen pin"), (StrategyGridStep, "Every pin and wind")]
            : [(StrategyStep, "Chosen pin"), (StrategyGridStep, "Every pin and wind"), (StrategyApproachStep, "Approach")],
        ScoringPage => [(SummaryStep, "Every pin"), (ExperimentsStep, "Design changes")],
        SheetsPage => [(SheetStep, "Strategy sheet and pictures"), (DroneStep, "Drone playthrough")],
        _ => [],
    };

    IReadOnlyList<(string Step, string Label)> TabsOf(string page) => TabsOf(page, _model?.Par ?? 4);

    void BuildPageTabs()
    {
        PageTabs.Clear();
        PageTitle = PageOf(Step) switch { StrategyPage => "Strategy: the lines, tee to cup", { } p => p, null => "" };
        if (PageOf(Step) is not { } page) return;
        _lastTabOn[page] = Step;
        foreach (var (step, label) in TabsOf(page)) PageTabs.Add(new TabViewModel(label, step == Step, () => Step = step));
    }

    /// <summary>Opens a page on the tab it was left on (its first the first time, or when the hole no longer has that tab).</summary>
    void OpenPage(string page)
    {
        var tabs = TabsOf(page);
        Step = _lastTabOn.TryGetValue(page, out var last) && tabs.Any(t => t.Step == last) ? last : tabs[0].Step;
    }

    void GoSection(string section)
    {
        var subs = SubsOf(section);
        string last = _lastStepIn.TryGetValue(section, out var l) ? l : subs[0].Step;
        string check = last == ApproachMapStep ? ApproachStep : PageOf(last) is { } page && TabsOf(page).Any(t => t.Step == last) ? TabsOf(page)[0].Step : last;
        Step = subs.Any(s => s.Step == check) ? last : subs[0].Step;
    }

    void BuildHoleNumbers()
    {
        _updatingNav = true;
        try
        {
            HoleNumbers.Clear();
            foreach (var h in _course!.Holes) HoleNumbers.Add(h.Number);
            SelectedHoleNumber = _hole;
        }
        finally { _updatingNav = false; }
    }
}
