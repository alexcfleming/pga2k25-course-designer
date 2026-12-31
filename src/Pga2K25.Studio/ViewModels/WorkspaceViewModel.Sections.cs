using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.Maps;
using Pga2K25.Studio.Services;

namespace Pga2K25.Studio.ViewModels;

/// <summary>The workspace's section menu, recent courses, measurements page and per-course settings.</summary>
public partial class WorkspaceViewModel
{
    public const string HomeSection = "Course home", TerrainSection = "Terrain map", MeasurementsSection = "Measurements", SettingsSection = "Course setup",
        EstimateInputsSection = "Estimate inputs", EstimateProduct = "Construction estimate", ReadinessSection = "Publish readiness",
        HoleSimSection = "Hole design simulator", RoutingLabSection = "Routing Lab", OverheadSection = "Playthrough video", CompareSection = "Compare saves";

    [ObservableProperty] private string _section = HomeSection;
    public bool IsHome => Section == HomeSection;
    public bool IsTerrain => Section == TerrainSection;
    public bool IsMeasurements => Section == MeasurementsSection;
    public bool IsCourseSettings => Section == SettingsSection;
    public bool IsEstimateInputs => Section == EstimateInputsSection;
    public bool IsReadiness => Section == ReadinessSection;
    public bool IsHoleSim => Section == HoleSimSection;
    public bool IsRoutingLab => Section == RoutingLabSection;
    public bool IsOverhead => Section == OverheadSection;
    public bool IsCompare => Section == CompareSection;

    /// <summary>Compare saves, made when the section first opens.</summary>
    [ObservableProperty] private CompareSavesViewModel? _compareSaves;

    /// <summary>Routing Lab, made when the section first opens (it reads the course and its saved routings).</summary>
    [ObservableProperty] private RoutingLabViewModel? _routingLab;

    /// <summary>The overhead playthrough, made when the section first opens; its clip pauses when the section is left.</summary>
    [ObservableProperty] private OverheadViewModel? _overhead;

    /// <summary>The height strip (the sea datum) beside the page title: only where heights are compared, on Measurements.</summary>
    public bool ShowsHeightStrip => IsMeasurements;
    public bool ShowsModelCheck => ShowsHeightStrip && HasModelCheck;
    partial void OnHasModelCheckChanged(bool value) => OnPropertyChanged(nameof(ShowsModelCheck));

    /// <summary>The hole design simulator, made when the section first opens; its save watcher runs only while the section is open.</summary>
    [ObservableProperty] private HoleSimViewModel? _holeSim;

    /// <summary>Publish readiness, made when the section first opens and kept (its checks re-run on Re-read).</summary>
    [ObservableProperty] private ReadinessViewModel? _readiness;

    /// <summary>The estimate's inputs, read fresh from Estimate.json and the price overrides each time the section opens.</summary>
    [ObservableProperty] private EstimateInputsViewModel? _estimateInputs;

    [ObservableProperty] private ProductViewerViewModel? _productViewer;
    public bool IsProductView => ProductViewer is not null;
    partial void OnProductViewerChanged(ProductViewerViewModel? value) => OnPropertyChanged(nameof(IsProductView));
    public ObservableCollection<RecentCourseViewModel> Recent { get; } = [];
    public Bitmap? CourseThumbnail { get; private set; }
    public string CourseKindText => Entry.Kind switch { CourseKind.InProgress => "In progress", CourseKind.Blank => "Blank plot", _ => "Routed" };

    partial void OnSectionChanged(string value)
    {
        OnPropertyChanged(nameof(IsHome));
        OnPropertyChanged(nameof(IsTerrain));
        OnPropertyChanged(nameof(IsMeasurements));
        OnPropertyChanged(nameof(IsCourseSettings));
        OnPropertyChanged(nameof(IsEstimateInputs));
        OnPropertyChanged(nameof(IsReadiness));
        OnPropertyChanged(nameof(IsHoleSim));
        OnPropertyChanged(nameof(ShowNewSave));
        OnPropertyChanged(nameof(IsRoutingLab));
        OnPropertyChanged(nameof(IsOverhead));
        OnPropertyChanged(nameof(IsCompare));
        OnPropertyChanged(nameof(ShowsHeightStrip));
        OnPropertyChanged(nameof(ShowsModelCheck));
        if (!Busy) Status = "";   // the last page's status line doesn't carry over
        if (value == TerrainSection) RefreshView3D();   // tee names typed since the page was built
        if (value == HoleSimSection && HoleSim is null)
        {
            HoleSim = new HoleSimViewModel(Entry.Path, Entry.Name, OutputFolder) { Credit = Settings.Credit };
            HoleSim.ShowIn3D = ShowShotsIn3D;
            HoleSim.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(HoleSimViewModel.SelectedHoleNumber)) FollowHole(HoleSim.SelectedHoleNumber); };
        }
        HoleSim?.SetActive(value == HoleSimSection);
        if (value == RoutingLabSection && RoutingLab is null) RoutingLab = new RoutingLabViewModel(Entry.Path, Entry.Name, OutputFolder, Settings.Credit);
        if (value == OverheadSection && Overhead is null) Overhead = new OverheadViewModel(Entry.Path, Entry.Name, OutputFolder, Settings.Credit);
        Overhead?.SetActive(value == OverheadSection);
        if (value == CompareSection && CompareSaves is null)
        {
            CompareSaves = new CompareSavesViewModel(Entry.Path, Entry.Name, Entry.Id, OutputFolder);
            CompareSaves.HolePicked += FollowHole;
            ReadLibrary(CompareSaves.ShowLibrary);
        }
        EstimateInputs?.Flush();   // leaving it: anything just typed is saved
        if (value == EstimateInputsSection) OpenEstimateInputs();
        if (value == SettingsSection) { LoadCourseFileNotes(); RefreshSettingsSummaries(); }
        if (value == ReadinessSection) OpenReadiness();
        TakeHoleTo(value);
        ShowMenuSelection();
        ProductViewer = Products.All.FirstOrDefault(p => p.Name == value && p.Name != TerrainSection) is { } product
            ? NewViewer(product)
            : null;
    }

    /// <summary>Makes the readiness page, which runs its checks in the background. The home page needs the count too.</summary>
    void OpenReadiness()
    {
        if (Readiness is not null) return;
        Readiness = new ReadinessViewModel(Entry.Path, OutputFolder, Entry.Name, hole =>
        {
            Section = TerrainSection;
            SelectHole(hole, centre: true);
        });
        Readiness.HolePicked += FollowHole;
        WatchReadiness(Readiness);
    }

    ProductViewerViewModel NewViewer(ProductDefinition product)
    {
        var viewer = MakeViewer(product);
        viewer.GoToHole(_selectedHole);
        viewer.HolePicked += FollowHole;
        return viewer;
    }

    ProductViewerViewModel MakeViewer(ProductDefinition product) => product.Name switch
    {
        ScorecardProduct => new(product, _place, () => BuildAsync([product]), ScorecardStyles(), saved: CourseSaved, buildStyles: s => BuildAsync([product], s)),
        IllustrationsProduct => new(product, _place, () => BuildAsync([product]), IllustrationStyles(), saved: CourseSaved, buildStyles: s => BuildAsync([product], s)),
        GreensBookProduct => new(product, _place, () => BuildAsync([product]),
            green3D: new Green3DChoicesViewModel(Settings.ExtrasFor(Entry.Path, Entry.Id), _place, Settings.Save)),
        YardageProduct => new(product, _place, () => BuildAsync([product]), YardageChoices(), stylesLabel: "Add:"),
        Products.VarietyProduct => new(product, _place, () => BuildAsync([product]), beside: BesideCourses()),
        Products.CourseBookProduct => new(product, _place, () => BuildAsync([product]), tee: CourseBookTee()),
        _ => new(product, _place, () => BuildAsync([product])),
    };

    const string ScorecardProduct = "Scorecard map", IllustrationsProduct = "Hole illustrations", GreensBookProduct = "Greens book", YardageProduct = "Yardage book";

    /// <summary>The yardage book's choices: a 3D green card on each page, distance arcs from the pin, and a pocket book (all off to start with).</summary>
    List<StyleChoiceViewModel> YardageChoices()
    {
        var extras = Settings.ExtrasFor(Entry.Path, Entry.Id);
        return
        [
            new StyleChoiceViewModel("3D green card", extras.YardageGreen3D, on => { extras.YardageGreen3D = on; Settings.Save(); return true; }),
            new StyleChoiceViewModel("Distance arcs from the pin", extras.YardagePinArcs, on => { extras.YardagePinArcs = on; Settings.Save(); return true; }),
            new StyleChoiceViewModel("Pocket book to print and fold", extras.YardagePocket, on => { extras.YardagePocket = on; Settings.Save(); return true; }),
        ];
    }

    BesideCoursesViewModel BesideCourses()
    {
        var beside = new BesideCoursesViewModel(Settings, Entry.Path, Settings.Save);
        ReadLibrary(beside.ShowLibrary);
        return beside;
    }

    /// <summary>The courses in the library, read in the background (quick once they have been read before), then <paramref name="show"/>.</summary>
    void ReadLibrary(Action<IReadOnlyList<CourseEntry>> show) => Task.Run(() =>
    {
        try { var all = CourseLibrary.Scan(Settings).Where(e => e.Error is null).ToList(); Dispatcher.UIThread.Post(() => show(all)); }
        catch (Exception ex) { Program.LogCrash(ex); Dispatcher.UIThread.Post(() => show([])); }
    });

    /// <summary>The course book's "Notes for" tee, saved for this course; the back tee to start with. Null when the course can't be read.</summary>
    TeeChoiceViewModel? CourseBookTee()
    {
        var extras = Settings.ExtrasFor(Entry.Path, Entry.Id);
        try
        {
            var tees = Pga2K25.CourseCard.CourseBookBuilder.TeeChoices(_placeCourse ??= Pga2K25.CourseFormat.CourseFile.Load(Entry.Path).ReadModel(OutputFolder), Pga2K25.CourseFormat.CourseHolesFile.Load(OutputFolder));
            return new TeeChoiceViewModel("Notes for", tees, extras.CourseBookTee, i => { extras.CourseBookTee = i; Settings.Save(); });
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>A tick per hole illustration style, saved for this course, none ticked to start with, like the scorecard maps'.</summary>
    List<StyleChoiceViewModel> IllustrationStyles()
    {
        var picked = Settings.ExtrasFor(Entry.Path, Entry.Id).IllustrationLookKinds();
        return Enum.GetValues<Pga2K25.HoleIllustrations.IllustrationLook>().Select(look => new StyleChoiceViewModel(Products.IllustrationNames[(int)look], picked.Contains(look), on =>
        {
            Settings.ExtrasFor(Entry.Path, Entry.Id).SetIllustrationLook(look, on);
            Settings.Save();
            return true;
        })).ToList();
    }

    /// <summary>
    /// A tick per scorecard map style, saved for this course, none ticked to start with; Build and Build all make only
    /// the ticked ones, and skip scorecard maps while none is ticked.
    /// </summary>
    List<StyleChoiceViewModel> ScorecardStyles()
    {
        var picked = Settings.ExtrasFor(Entry.Path, Entry.Id).ScorecardThemeKinds();
        return Enum.GetValues<MapThemeKind>().Select(kind => new StyleChoiceViewModel(MapTheme.For(kind).Name, picked.Contains(kind), on =>
        {
            Settings.ExtrasFor(Entry.Path, Entry.Id).SetScorecardTheme(kind, on);
            Settings.Save();
            return true;
        })).ToList();
    }

    void InitSections()
    {
        if (Entry.Thumbnail is { } bytes)
        {
            try { CourseThumbnail = Bitmap.DecodeToWidth(new MemoryStream(bytes), 96); } catch (Exception) { CourseThumbnail = null; }
        }
        InitMenu();
        InitPanel();
        InitSettingsCards();
        var extras = Settings.ExtrasFor(Entry.Path, Entry.Id);
        CardConfigPath = extras.CardConfig ?? "";
        _bunkerMerge = BunkerMergeLabel(extras.BunkerMergeMetres);
        InitPlace();
        InitHoles();
        InitLogos();

        var recent = Settings.Recent.Where(p => !string.Equals(p, Entry.Path, StringComparison.OrdinalIgnoreCase) && File.Exists(p)).Take(5).ToList();
        Task.Run(() =>
        {
            // Courses archived in the library stay out of Recent too.
            var entries = recent.Select(CourseLibrary.Read).Where(e => e.Error is null && !Settings.IsArchived(e)).ToList();
            Dispatcher.UIThread.Post(() =>
            {
                foreach (var e in entries) Recent.Add(new RecentCourseViewModel(e, () => _main.OpenCourse(e)));
            });
        });
    }

    // ───────────────────────── measurements ─────────────────────────

    public ObservableCollection<MeasurementRowViewModel> MeasurementRows { get; } = [];
    public ObservableCollection<int> HoleNumbers { get; } = [];
    public IReadOnlyList<string> LegChoices { get; } = ["Tee → aim", "Aim → green"];
    public string MeasurementsFile => Measurements.PathIn(OutputFolder);

    [ObservableProperty] private int? _newHole;
    [ObservableProperty] private string _newLeg = "Tee → aim";
    [ObservableProperty] private string _newYards = "";
    [ObservableProperty] private string _newFeet = "";
    [ObservableProperty] private string _measureError = "";
    [ObservableProperty] private string _measurementSummary = "No measurements yet";

    partial void OnNewHoleChanged(int? value) => PrefillYards();
    partial void OnNewLegChanged(string value) => PrefillYards();

    /// <summary>The file's own leg length, so the yards you type can be checked against where you clicked.</summary>
    void PrefillYards()
    {
        if (_survey?.Holes.FirstOrDefault(h => h.Hole.Number == NewHole) is not { } h) return;
        var r = h.Hole.Route;
        var (a, b) = NewLeg == LegChoices[0] ? (r[0], r[1]) : (r[^2], r[^1]);
        NewYards = Math.Round(Pga2K25.CourseFormat.Vec2.Distance(a, b) * CourseLibrary.YardsPerMetre).ToString("0");
    }

    [RelayCommand] private void AddMeasurement()
    {
        MeasureError = "";
        if (NewHole is not int hole) { MeasureError = "Pick a hole."; return; }
        if (!int.TryParse(NewYards, out int yards) || yards <= 0) { MeasureError = "Yards should be a whole number."; return; }
        if (!Measurements.TryParseFeet(NewFeet, out double feet)) { MeasureError = "Height should look like +13'6\", -0'7 or -5.3."; return; }
        _measured.Add(new MeasuredLeg(hole, NewLeg == LegChoices[0], yards, feet));
        Measurements.Save(MeasurementsFile, _measured);
        NewFeet = "";
        MeasurementsChanged();
    }

    void RemoveMeasurement(MeasuredLeg m)
    {
        _measured.Remove(m);
        Measurements.Save(MeasurementsFile, _measured);
        MeasurementsChanged();
    }

    [RelayCommand] private void OpenMeasurementsFile()
    {
        if (File.Exists(MeasurementsFile)) OpenPath(MeasurementsFile);
    }

    void MeasurementsChanged()
    {
        UpdateModelCheck();
        if (_selectedHole > 0) SelectHole(_selectedHole, centre: false);
        RebuildMeasurementRows();
    }

    void RebuildMeasurementRows()
    {
        MeasurementRows.Clear();
        var all = AllMeasured; var rows = new List<MeasurementRowViewModel>();
        foreach (var m in all)
        {
            double? model = null;
            if (_survey?.Holes.FirstOrDefault(h => h.Hole.Number == m.Hole) is { } h)
            {
                var r = h.Hole.Route;
                var (a, b) = m.TeeToAim ? (r[0], r[1]) : (r[^2], r[^1]);
                model = _survey.Feet(b) - _survey.Feet(a);
            }
            rows.Add(new MeasurementRowViewModel(m, model, () => RemoveMeasurement(m)));
        }
        foreach (var l in _fileLines)
            rows.Add(new MeasurementRowViewModel(l, _survey is null ? null : _survey.Feet(l.To) - _survey.Feet(l.From)));
        foreach (var r in MeasurementRowViewModel.InOrder(rows)) MeasurementRows.Add(r);
        int replaced = _measured.Count - all.Count(m => !m.FromCourseFile);
        int fromFile = _fileLegs.Count + _fileLines.Count;
        string source = fromFile == 0 ? ""
            : $" · {fromFile} from the course file's measure lines" + (replaced > 0 ? $" (replacing {replaced} typed)" : "");
        int total = all.Count + _fileLines.Count;
        MeasurementSummary = total == 0 ? "No measurements yet" : (HasModelCheck ? ModelCheck : $"{total} measurement(s)") + source;
        if (Nav(MeasurementsSection) is { } nav) nav.Detail = total > 0 ? total.ToString() : "";
    }

    // ───────────────────────── course settings ─────────────────────────

    [ObservableProperty] private string _cardConfigPath = "";
    public string CoursePath => Entry.Path;

    public void SetCardConfig(string? path)
    {
        Settings.ExtrasFor(Entry.Path, Entry.Id).CardConfig = string.IsNullOrWhiteSpace(path) ? null : path;
        Settings.Save();
        CardConfigPath = path ?? "";
    }

    void OpenEstimateInputs()
    {
        try
        {
            var holes = HoleNumbers.Count > 0 ? HoleNumbers.ToList()
                : Pga2K25.CourseFormat.CourseFile.Load(Entry.Path).ReadModel(OutputFolder).Holes.Select(h => h.Number).ToList();
            var product = Products.All.First(p => p.Name == EstimateProduct);
            EstimateInputs = new EstimateInputsViewModel(Pga2K25.Estimate.EstimateBuilder.InputPath(OutputFolder), holes, async () =>
            {
                await BuildAsync([product]);
                Section = EstimateProduct;   // show the rebuilt report
            });
        }
        catch (Exception ex)
        {
            EstimateInputs = null;
            Status = $"Estimate inputs could not be read: {ex.Message}";
        }
    }

    [RelayCommand] private void ClearCardConfig() => SetCardConfig(null);

    public IReadOnlyList<string> BunkerMerges { get; } = CourseExtras.BunkerMergeChoices.Select(BunkerMergeLabel).ToList();
    [ObservableProperty] private string _bunkerMerge = BunkerMergeLabel(CourseExtras.DefaultBunkerMerge);

    static string BunkerMergeLabel(double metres) =>
        metres == CourseExtras.DefaultBunkerMerge ? $"{metres:0} m (default)" : $"{metres:0.#} m";

    partial void OnBunkerMergeChanged(string value)
    {
        double metres = CourseExtras.BunkerMergeChoices.FirstOrDefault(m => BunkerMergeLabel(m) == value, CourseExtras.DefaultBunkerMerge);
        var extras = Settings.ExtrasFor(Entry.Path, Entry.Id);
        if (extras.BunkerMergeMetres == metres) return;
        extras.BunkerMergeMetres = metres;
        Settings.Save();
    }
}

public partial class RecentCourseViewModel : ObservableObject
{
    readonly Action _open;
    public string Name { get; }
    public Bitmap? Thumbnail { get; }

    public RecentCourseViewModel(CourseEntry entry, Action open)
    {
        Name = entry.Name;
        _open = open;
        if (entry.Thumbnail is { } bytes)
        {
            try { Thumbnail = Bitmap.DecodeToWidth(new MemoryStream(bytes), 64); } catch (Exception) { Thumbnail = null; }
        }
    }

    [RelayCommand] private void Open() => _open();
}

public partial class MeasurementRowViewModel : ObservableObject
{
    readonly Action? _remove;
    readonly (int Hole, int Leg) _order;

    MeasurementRowViewModel((int Hole, int Leg) order, string hole, string leg, int yards, double feet, double? model, bool fromFile, Action? remove)
    {
        _remove = remove; _order = order;
        Hole = hole; Leg = leg; Yards = $"{yards} yd"; Game = Signed(feet) + " ft";
        CanRemove = !fromFile; Source = fromFile ? "course file" : "typed";
        Model = model is double v ? Signed(v) + " ft" : "—";
        Diff = model is double d ? Signed(d - feet) + " ft" : "";
        DiffBrush = Brush.Parse(model is double e && Math.Abs(e - feet) > 4 ? "#7A4A0E" : "#1F4D30");
    }

    public MeasurementRowViewModel(MeasuredLeg m, double? model, Action remove)
        : this((m.Hole, m.TeeToAim ? 0 : 1), m.Hole.ToString(), m.TeeToAim ? "Tee → aim" : "Aim → green", m.Yards, m.Feet, model, m.FromCourseFile, remove) { }

    /// <summary>Another leg of a measure line in the course file.</summary>
    public MeasurementRowViewModel(MeasuredLine l, double? model)
        : this((l.Hole > 0 ? l.Hole : int.MaxValue, 2), l.Hole > 0 ? l.Hole.ToString() : "—", "Measure line", l.Yards, l.Feet, model, true, null) { }

    /// <summary>The list as it reads: hole by hole, the legs of a hole's own line before any other line near it, and lines near no hole last.</summary>
    public static IEnumerable<MeasurementRowViewModel> InOrder(IEnumerable<MeasurementRowViewModel> rows) =>
        rows.OrderBy(r => r._order.Hole).ThenBy(r => r._order.Leg);

    static string Signed(double v) => (v > 0.05 ? "+" : v < -0.05 ? "−" : "") + Math.Abs(v).ToString("0.0");
    public string Hole { get; }
    public string Leg { get; }
    public string Yards { get; }
    public string Game { get; }
    /// <summary>Typed readings can be removed here; a course-file one goes when its measure line is deleted in the game.</summary>
    public bool CanRemove { get; }
    public string Source { get; }
    public string Model { get; }
    public string Diff { get; }
    public IBrush DiffBrush { get; }
    [RelayCommand] private void Remove() => _remove?.Invoke();
}
