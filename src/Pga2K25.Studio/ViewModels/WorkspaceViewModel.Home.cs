using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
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
    /// <summary>The course couldn't be read, so its checks will never run.</summary>
    bool _checksFailed;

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
            if (stage.Length == 0 && _survey is { Holes.Count: > 0 }) OpenReadiness();   // a course back in progress is told about its checks
            RefreshNextSteps();
        }
    }

    // ───────────────────────── products and next steps ─────────────────────────

    void RefreshHome(Dictionary<string, ProductState> states)
    {
        _states = states;
        ProductTiles.Clear();
        foreach (var p in Products.All)
            ProductTiles.Add(new ProductTileViewModel(p, states[p.Name], TileDetail(p), () => Section = p.Name));
        PictureTiles();
        int built = states.Values.Count(s => s != ProductState.NotBuilt), stale = states.Values.Count(IsStale);
        ProductsSummary = $"{built} of {states.Count} built" + (stale > 0 ? $", {stale} older than the save" : "");
        OnPropertyChanged(nameof(HomeMeta));
        RefreshNextSteps();
    }

    int _pictureAsk;

    /// <summary>
    /// Puts each built product's own first page on its tile. A page not seen since it was written is read in the
    /// background, one at a time (the sheets are large); one half written shows nothing until the build is done.
    /// </summary>
    void PictureTiles()
    {
        int ask = ++_pictureAsk;
        var todo = new List<(ProductTileViewModel Tile, string Path)>();
        foreach (var tile in ProductTiles.Where(t => t.IsBuilt))
        {
            // The newest style of a product with several, else its first page.
            var page = Products.StylesOf(tile.Product, _place).FirstOrDefault()?.Pages[0] ?? Products.PagesOf(tile.Product, _place).FirstOrDefault();
            if (page is null) { tile.Words = FirstLines(tile.Product); continue; }
            tile.Picture = ProductPictures.Known(page.Path);
            if (tile.Picture is null) todo.Add((tile, page.Path));
        }
        if (todo.Count == 0) return;
        Task.Run(() =>
        {
            foreach (var (tile, path) in todo)
            {
                if (ask != _pictureAsk) return;   // the tiles have been made again since
                if (ProductPictures.Read(path) is { } picture) Dispatcher.UIThread.Post(() => tile.Picture = picture);
            }
        });
    }

    /// <summary>The top of a text product (the course book), for its tile.</summary>
    string FirstLines(ProductDefinition p)
    {
        try { return Products.PdfsOf(p, _place).FirstOrDefault() is { } file ? string.Join('\n', File.ReadLines(file).Where(l => l.Length > 0 && !l.StartsWith('|')).Take(14)) : ""; }
        catch (IOException) { return ""; }
    }

    static bool IsStale(ProductState s) => s is ProductState.OlderThanSave or ProductState.Unfinished;

    string TileDetail(ProductDefinition p)
    {
        if (p.StyleNames.Count > 0)
        {
            var built = Products.StylesOf(p, _place).Select(s => s.Name).ToHashSet();
            int done = p.StyleTiles.Count(t => t.Versions.Any(v => built.Contains(v.Style)));
            return done > 0 ? $"{done} of {p.StyleTiles.Count} styles" : "";
        }
        if (_states[p.Name] == ProductState.NotBuilt) return p.InBuildAll ? "" : "takes a few minutes";
        if (p.DocumentLabel is not null) return "Text";
        int pages = Products.PagesOf(p, _place).Count;
        return pages == 1 ? "1 page" : $"{pages} pages";
    }

    void RefreshNextSteps()
    {
        if (_states.Count == 0) return;
        NextSteps.Clear();
        foreach (var s in NextStep.For(new NextStepInputs(_states, Entry.Holes, Settings.ExtrasFor(Entry.Path, Entry.Id), CourseSaved,
                     Readiness is { HasReport: true } r ? r.OpenChecks : null, Readiness?.PassText ?? "") { ChecksFailed = _checksFailed || Readiness is { HasReport: false, Busy: false } }))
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
public sealed record NextStepInputs(IReadOnlyDictionary<string, ProductState> States, int Holes, CourseExtras Extras, DateTime Saved, int? OpenChecks, string Passing)
{
    /// <summary>The checks stopped without a result, so there is nothing to wait for.</summary>
    public bool ChecksFailed { get; init; }
}

/// <summary>One thing to do next: a set of products to <paramref name="Build"/>, or a <paramref name="Section"/> to open.</summary>
public sealed record NextStep(ProductState Dot, string Title, string Detail, string Action, string Section, IReadOnlyList<string> Build)
{
    /// <summary>False for a row that is only holding its place: its button can't be used yet.</summary>
    public bool Ready { get; init; } = true;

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

        // The checks take a while to run. Their row is there from the start and stays, whatever they find, so the rows
        // under it don't move while the designer reaches for one.
        steps.Add(x.OpenChecks switch
        {
            > 0 and int open => new(ProductState.OlderThanSave, $"{open} check{(open == 1 ? "" : "s")} to fix or mark deliberate", x.Passing, $"Review {open} check{(open == 1 ? "" : "s")}", WorkspaceViewModel.ReadinessSection, []),
            0 => new(ProductState.Built, "No checks left to fix", x.Passing, "See the checks", WorkspaceViewModel.ReadinessSection, []),
            _ when x.ChecksFailed => new(ProductState.NotBuilt, "The course couldn't be checked", "Publish readiness says why.", "See the checks", WorkspaceViewModel.ReadinessSection, []),
            _ => new(ProductState.NotBuilt, "Checking the course…", "This row says what the checks find.", "See the checks", WorkspaceViewModel.ReadinessSection, []) { Ready = false },
        });
        var missing = In(s => s == ProductState.NotBuilt);
        if (missing.Count > 0)
            steps.Add(new(ProductState.NotBuilt, missing.Count == 1 ? $"{missing[0]} isn't built yet" : $"{missing.Count} products aren't built yet",
                missing.Count == 1 ? "" : string.Join(", ", missing) + ".", missing.Count == 1 ? "Build it" : $"Build these {missing.Count}", "", missing));
        // The two kinds of artwork share a page in the menu, so with neither picked they share a row.
        var unpicked = Products.All.Where(p => p.StyleNames.Count > 0 && !Can(p) && x.States[p.Name] == ProductState.NotBuilt).OrderByDescending(p => p.StyleTiles.Count).ToList();
        if (unpicked.Count > 0)
            steps.Add(new(ProductState.NotBuilt, $"No {string.Join(" or ", unpicked.Select(p => p.Name.ToLowerInvariant().TrimEnd('s')))} styles picked",
                (unpicked.Count == 1 ? $"{unpicked[0].StyleTiles.Count} styles" : string.Join(" and ", unpicked.Select(p => $"{p.StyleTiles.Count} {p.Name.Split(' ')[^1].TrimEnd('s')} styles"))) + " to choose from.",
                "Pick styles", unpicked[0].Name, []));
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
    public bool Ready => step.Ready;
    public IRelayCommand ActCommand { get; } = new RelayCommand(act);
}

/// <summary>
/// A product on the home page: its first page as a picture (a greyed sample until it is built), its state and how much of
/// it there is. Clicking it opens its page.
/// </summary>
public sealed partial class ProductTileViewModel(ProductDefinition product, ProductState state, string detail, Action open) : ObservableObject
{
    public ProductDefinition Product { get; } = product;
    public string Name { get; } = product.Name == "Scorecard map" ? "Scorecard maps" : product.Name;
    public bool IsBuilt => state != ProductState.NotBuilt;
    public bool IsSample => !IsBuilt;

    /// <summary>What the dot stands for: how much is built, or in words why it isn't up to date.</summary>
    public string Line { get; } = state switch
    {
        ProductState.OlderThanSave => "Older than save", ProductState.Unfinished => "Not finished",
        ProductState.NotBuilt => detail.Length > 0 ? $"Not built, {detail}" : "Not built",
        _ => detail.Length > 0 ? detail : "Up to date",
    };
    public string Tip { get; } = $"{product.Name}: {WorkspaceViewModel.Words(state)}";
    public IBrush Fill => StateLook.Fill(state);
    public IBrush Edge => StateLook.Edge(state);

    [ObservableProperty] private Bitmap? _picture = state == ProductState.NotBuilt ? ProductPictures.Sample(ProductSample.FileOf(product), grey: true) : null;
    /// <summary>The top of a text product, shown where the others have a picture.</summary>
    [ObservableProperty] private string _words = "";
    public IRelayCommand OpenCommand { get; } = new RelayCommand(open);
}
