using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.Studio.Services;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// Course home (7.0): the course, how far along it is, what to do next, and every product with its state. The one place
/// that builds everything at once.
/// </summary>
public partial class WorkspaceViewModel
{
    public ObservableCollection<NextStepViewModel> NextSteps { get; } = [];
    public ObservableCollection<ProductTileViewModel> ProductTiles { get; } = [];
    [ObservableProperty] private bool _nothingNext;
    [ObservableProperty] private string _nothingNextText = "";
    [ObservableProperty] private string _productsSummary = "";
    Dictionary<string, ProductState> _states = [];

    public string HomeMeta => $"{CourseMeta.Replace(" · ", ", ")}. Last saved in the designer {CourseSaved:d MMM, h:mm tt}.";

    // ───────────────────────── stage ─────────────────────────

    public IReadOnlyList<string> Stages { get; } = CourseStage.Labels;
    public string Stage
    {
        get => CourseStage.Label(Settings.ExtrasFor(Entry.Path, Entry.Id).Stage);
        set
        {
            var extras = Settings.ExtrasFor(Entry.Path, Entry.Id);
            string stage = CourseStage.FromLabel(value);
            if (extras.Stage == stage) return;
            extras.Stage = stage;
            Settings.Save();
            OnPropertyChanged();
            RefreshNextSteps();
        }
    }

    // ───────────────────────── products and next steps ─────────────────────────

    void RefreshHome(Dictionary<string, ProductState> states)
    {
        _states = states;
        ProductTiles.Clear();
        foreach (var p in Products.All)
            ProductTiles.Add(new ProductTileViewModel(p.Name == ScorecardProduct ? "Scorecard maps" : p.Name, states[p.Name], TileDetail(p), () => Section = p.Name));
        int built = states.Values.Count(s => s != ProductState.NotBuilt), stale = states.Values.Count(IsStale);
        ProductsSummary = $"{built} of {states.Count} built" + (stale > 0 ? $", {stale} older than the save" : "");
        OnPropertyChanged(nameof(HomeMeta));
        RefreshNextSteps();
    }

    static bool IsStale(ProductState s) => s is ProductState.OlderThanSave or ProductState.Unfinished;

    string TileDetail(ProductDefinition p)
    {
        if (p.StyleNames.Count > 0)
        {
            int done = Products.StylesOf(p, _place).Count;
            if (done > 0) return $"{done} of {p.StyleNames.Count} styles";
            return p.CantBuild?.Invoke(Settings.ExtrasFor(Entry.Path, Entry.Id)) is null ? "Style picked" : "No style picked";
        }
        if (_states[p.Name] == ProductState.NotBuilt) return p.InBuildAll ? "" : "Takes a few minutes";
        if (p.DocumentLabel is not null) return "Text";
        int pages = Products.PagesOf(p, _place).Count;
        return pages == 1 ? "1 page" : $"{pages} pages";
    }

    void RefreshNextSteps()
    {
        if (_states.Count == 0) return;
        NextSteps.Clear();
        foreach (var s in NextStep.For(new NextStepInputs(_states, Entry.Holes, Settings.ExtrasFor(Entry.Path, Entry.Id), CourseSaved,
                     Readiness is { HasReport: true } r ? r.OpenChecks : null, Readiness?.PassText ?? "")))
            NextSteps.Add(new NextStepViewModel(s, () => Do(s)));
        NothingNext = NextSteps.Count == 0;
        NothingNextText = Stage == CourseStage.Labels[0] ? "Nothing is waiting: every product you've built matches the last save." : $"{Stage}. Every product you've built matches the last save.";
    }

    void Do(NextStep step)
    {
        if (step.Build.Count > 0) _ = BuildAsync(Products.All.Where(p => step.Build.Contains(p.Name)).ToList());
        else Section = step.Section;
    }

    [RelayCommand] private void OpenMap() => Section = TerrainSection;
}

/// <summary>What the home page's list goes by. <paramref name="OpenChecks"/> is null until the readiness checks have run.</summary>
public sealed record NextStepInputs(IReadOnlyDictionary<string, ProductState> States, int Holes, CourseExtras Extras, DateTime Saved, int? OpenChecks, string Passing);

/// <summary>One thing to do next: a set of products to <paramref name="Build"/>, or a <paramref name="Section"/> to open.</summary>
public sealed record NextStep(ProductState Dot, string Title, string Detail, string Action, string Section, IReadOnlyList<string> Build)
{
    /// <summary>
    /// What is waiting, most pressing first. A course marked finished or published is only told about products that have
    /// fallen behind its file; the nudges to pick, build and check are for a course still being worked on.
    /// </summary>
    public static List<NextStep> For(NextStepInputs x)
    {
        var steps = new List<NextStep>();
        if (x.Holes == 0)
        {
            steps.Add(new(ProductState.NotBuilt, "No holes on this plot yet", "Try a routing here before you place anything in the designer.", "Open Routing Lab", WorkspaceViewModel.RoutingLabSection, []));
            return steps;
        }
        bool working = x.Extras.Stage.Length == 0;
        bool Can(ProductDefinition p) => p.CantBuild?.Invoke(x.Extras) is null;
        List<string> In(Func<ProductState, bool> state) => Products.All.Where(p => p.InBuildAll && Can(p) && state(x.States[p.Name])).Select(p => p.Name).ToList();

        var stale = In(s => s is ProductState.OlderThanSave or ProductState.Unfinished);
        if (stale.Count > 0)
            steps.Add(new(ProductState.OlderThanSave, stale.Count == 1 ? $"{stale[0]} is older than this save" : $"{stale.Count} products are older than this save",
                (stale.Count == 1 ? "" : string.Join(", ", stale) + ". ") + $"You saved the course {x.Saved:d MMM, h:mm tt}.", stale.Count == 1 ? "Build it" : $"Build these {stale.Count}", "", stale));
        if (x.States[Products.DifficultyProduct] is ProductState.OlderThanSave or ProductState.Unfinished)
            steps.Add(new(ProductState.OlderThanSave, "Course difficulty is older than this save", "It plays every hole and pin again, so it takes a few minutes.", "Open it", Products.DifficultyProduct, []));
        if (!working) return steps;

        if (x.OpenChecks is > 0 and int open)
            steps.Add(new(ProductState.OlderThanSave, $"{open} check{(open == 1 ? "" : "s")} to fix or mark deliberate", x.Passing, "Review them", WorkspaceViewModel.ReadinessSection, []));
        var missing = In(s => s == ProductState.NotBuilt);
        if (missing.Count > 0)
            steps.Add(new(ProductState.NotBuilt, missing.Count == 1 ? $"{missing[0]} isn't built yet" : $"{missing.Count} products aren't built yet",
                missing.Count == 1 ? "" : string.Join(", ", missing) + ".", missing.Count == 1 ? "Build it" : $"Build these {missing.Count}", "", missing));
        foreach (var p in Products.All.Where(p => p.StyleNames.Count > 0 && !Can(p) && x.States[p.Name] == ProductState.NotBuilt))
            steps.Add(new(ProductState.NotBuilt, $"No {p.Name.ToLowerInvariant().TrimEnd('s')} styles picked", $"{p.StyleNames.Count} styles to choose from.", "Pick styles", p.Name, []));
        return steps;
    }
}

public sealed class NextStepViewModel(NextStep step, Action act)
{
    public string Title => step.Title;
    public string Detail => step.Detail;
    public bool HasDetail => step.Detail.Length > 0;
    public string Action => step.Action;
    public IBrush Fill => StateLook.Fill(step.Dot);
    public IBrush Edge => StateLook.Edge(step.Dot);
    /// <summary>A build can't start while another runs; a page can always be opened.</summary>
    public bool Builds => step.Build.Count > 0;
    public IRelayCommand ActCommand { get; } = new RelayCommand(act);
}

/// <summary>A product on the home page: its state and how much of it there is. Clicking it opens its page.</summary>
public sealed class ProductTileViewModel(string name, ProductState state, string detail, Action open)
{
    public string Name { get; } = name;
    public string Detail { get; } = detail;
    public string StateText { get; } = state switch { ProductState.Built => "Up to date", ProductState.OlderThanSave => "Older than save", ProductState.Unfinished => "Not finished", _ => "Not built" };
    public IBrush Fill => StateLook.Fill(state);
    public IBrush Edge => StateLook.Edge(state);
    public IRelayCommand OpenCommand { get; } = new RelayCommand(open);
}
