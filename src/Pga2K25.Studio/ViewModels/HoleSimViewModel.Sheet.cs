using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.Studio.Services;
using Pga2K25.StrategySheet;
using Pga2K25.YardageBook;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// Hole › Strategy › Build strategy sheet (5.3, stage 2): Power Drive from the back tee and Normal one tee forward,
/// every pin, calm (or the wind version), through the Strategy tab's cache, saved as
/// <c>Hole Sim/HNN strategy sheet.pdf</c>. The bar's tee and player don't change it.
/// </summary>
public partial class HoleSimViewModel
{
    [ObservableProperty] private bool _sheetBusy;
    [ObservableProperty] private string _sheetStatus = "";
    /// <summary>6.4.0: also write the Fried Egg strategy sheet beside the strategy sheet.</summary>
    [ObservableProperty] private bool _sheetFriedEgg = true;
    /// <summary>Also make the 3D picture set. Off until asked for: it takes longer than the PDFs.</summary>
    [ObservableProperty] private bool _sheetPictures;
    /// <summary>The set shown on the Strategy page: the one just built, or one picked from the built sheets.</summary>
    public PictureSetViewModel Pictures { get; } = new();
    public bool IsStrategyPage => IsStrategy && !Pictures.IsLarge;
    public bool IsPictureLarge => IsStrategy && Pictures.IsLarge;
    void RaisePicturePages() { OnPropertyChanged(nameof(IsStrategyPage)); OnPropertyChanged(nameof(IsPictureLarge)); }

    /// <summary>The designer credit for the Fried Egg sheet's header (the workspace's credit).</summary>
    public string Credit { get; set; } = "";

    /// <summary>The wind version's wind: the bar's wind when one is set, else the course's prevailing wind; none on a calm bar with no rose.</summary>
    WindSetting? SheetWind() => !WindNow().IsCalm && WindNow().Mode != WindMode.Year ? WindNow() : _rose is { } r ? WindSetting.Prevailing(r) : null;

    public string SheetWindText => SheetWind() is { } w ? $"Build wind version ({w.Label})" : "Build wind version (set a wind first)";
    public bool CanBuildSheetWind => !SheetBusy && SheetWind() is not null;

    partial void OnSheetBusyChanged(bool value) => OnPropertyChanged(nameof(CanBuildSheetWind));

    // ── Built sheets: which holes have a sheet in Hole Sim, each with Open PDF (or Show pictures) ──
    [ObservableProperty] private bool _showBuiltSheets;
    public ObservableCollection<BuiltSheetRow> BuiltSheets { get; } = [];
    [ObservableProperty] private string _builtSheetsSummary = "";
    public string BuiltSheetsButtonText => ShowBuiltSheets ? "Hide built sheets" : "Built sheets";

    partial void OnShowBuiltSheetsChanged(bool value)
    {
        OnPropertyChanged(nameof(BuiltSheetsButtonText));
        if (value) RefreshBuiltSheets();
    }

    [RelayCommand] private void ToggleBuiltSheets() => ShowBuiltSheets = !ShowBuiltSheets;

    /// <summary>Reads the Hole Sim folder again. A sheet written before the course's last save is marked, since the hole may have changed since.</summary>
    void RefreshBuiltSheets()
    {
        BuiltSheets.Clear();
        var sheets = StrategySheetFiles.List(_outputDir);
        DateTime? savedUtc = _stamp?.ModifiedUtc;
        int current = _model?.Number ?? 0;
        foreach (var s in sheets)
            BuiltSheets.Add(new BuiltSheetRow(s, s.Hole == current, savedUtc is { } t && s.BuiltUtc < t, OpenBuiltSheet));
        int total = _course?.Holes.Count ?? 0;
        BuiltSheetsSummary = sheets.Count == 0
            ? "No strategy sheets built yet for this course."
            : $"{StrategySheetFiles.CountText(sheets, total)}. Saved in {StrategySheetFiles.Folder(_outputDir)}";
    }

    void OpenBuiltSheet(BuiltSheetRow row)
    {
        if (row.Sheet.IsPictures && Pictures.Show(row.Sheet, large: true)) { SheetStatus = ""; return; }
        SheetStatus = ShellOpen.Open(row.Path) ?? $"Opened {Path.GetFileName(row.Path)}";
    }

    [RelayCommand] private void OpenSheetFolder() => SheetStatus = ShellOpen.Open(StrategySheetFiles.Folder(_outputDir)) ?? "";

    [RelayCommand] private void BuildStrategySheet() => StartSheet(WindSetting.Calm);
    [RelayCommand] private void BuildStrategySheetWind() { if (SheetWind() is { } w) StartSheet(w); }

    void StartSheet(WindSetting sheetWind)
    {
        if (_model is null || _course is null || _desc is null || _layers is null || _stamp is null || SheetBusy) return;
        if (HasNewSave) { SheetStatus = "A newer save is waiting: reload it (or choose Not now) before building the sheet."; return; }
        if (_greenSurface is null || _greenTerrain is null) { SheetStatus = "The green is still building; try again when it's ready."; return; }
        var m = _model; var green = _greenSurface; var greenTerrain = _greenTerrain; var terrain = CurrentTerrain(); var sheet = _sheet; double stimp = StimpNow;
        var course = _course; var desc = _desc; var layers = _layers; var stamp = _stamp; var water = _water; var treatments = new Dictionary<int, Ground?>(_treatments);
        var rose = _rose; string outputDir = _outputDir;
        string key = ShotKey(); var wind = HoleWindFor(m);
        var baseCtx = key == _shotKey ? _shotContext : null; var putts = _puttingMaps.ToList();
        var settings = RunSettingsNow with { SamplesPerAim = Math.Min(RunSettingsNow.SamplesPerAim, 1500) };
        var yardage = new YardageOptions { Holes = CourseHolesFile.Load(_outputDir) };
        var cache = _strategyCache;
        bool friedEgg = SheetFriedEgg, pictures = SheetPictures; string credit = Credit;

        // The sheet's warnings: the tab's badges, and which of its two tees' setup isn't confirmed.
        var warnings = StrategyBadgeTexts().Where(b => !b.StartsWith("Shot-type", StringComparison.Ordinal) && !b.StartsWith("600 play-outs", StringComparison.Ordinal)).ToList();
        int n = m.Tees.Count;
        var tees = new[] { StrategyTees.TeeIndex(n, "power"), StrategyTees.TeeIndex(n, "normal") }.Distinct();
        var unread = tees.Where(t => !(ReadBackAccepted && t == m.TeeIndex)).Select(t => m.Tees[t].Name).ToList();
        if (unread.Count > 0) warnings.Add($"Read-back not confirmed: {string.Join(", ", unread)}");
        if (!sheet.AllConfirmed) warnings.Add("Assumptions not all confirmed");

        _sheet.SavePriors(_priorsPath);
        if (pictures) Pictures.Clear();
        SheetBusy = true; SheetStatus = "Getting ready…";
        var progress = new Progress<string>(s => SheetStatus = s);
        IProgress<string> report = progress;
        Task.Run(async () =>
        {
            try
            {
                var (ctx, _) = ContextNow(m, green, terrain?.Model, sheet, stimp, baseCtx, putts, progress, CancellationToken.None, wind);
                var holes = new Dictionary<int, StrategyHole>();
                StrategyHole HoleAt(int tee)
                {
                    if (holes.TryGetValue(tee, out var got)) return got;
                    if (tee == m.TeeIndex) return holes[tee] = new StrategyHole { Model = m, Context = ctx, Sheet = sheet, Ground = ctx.Ground, Terrain = terrain };
                    report.Report($"Setting up the {m.Tees[tee].Name} tee…");
                    var options = new HoleModelOptions { TeeIndex = tee, Treatments = treatments, Water = water, Yardage = yardage };
                    var m2 = HoleModelBuilder.Build(course, desc, m.Number, options, stamp, layers);
                    var g2 = GreenSurface.Build(m2, greenTerrain);
                    var (c2, _) = ApproachSetup.Build(m2, g2, terrain?.Model, sheet, ctx.Baseline, stimp, FitCacheFolder, progress, CancellationToken.None, new ShotWind(WindSetting.Calm, m2.Frame, sheet.WindEffect()));
                    return holes[tee] = new StrategyHole { Model = m2, Context = c2, Sheet = sheet, Ground = c2.Ground, Terrain = terrain };
                }
                var data = StrategySheetBuilder.Build(new StrategySheetInput
                {
                    CourseName = course.Name, HoleNumber = m.Number, TeeNames = m.Tees.Select(t => t.Name).ToList(), HoleAt = HoleAt, Sheet = sheet,
                    Settings = settings, Cache = cache, SaveHash = stamp.With(course.NotWater).Sha256, Wind = sheetWind, Rose = rose, Warnings = warnings,
                }, progress);
                report.Report("Drawing the sheet…");
                var analysis = HoleAnalysis.Analyze(course, layers, course.Holes.First(x => x.Number == m.Number), yardage, StrategySheetRenderer.MapAspect, water);
                string path = StrategySheetFiles.PathFor(outputDir, m.Number, sheetWind);
                var story = StrategyStory.Build(data, analysis);
                StrategySheetRenderer.WritePdf(path, story, analysis, yardage, DateTime.Now);
                string? fePath = null;
                if (friedEgg)
                {
                    report.Report("Drawing the Fried Egg sheet…");
                    fePath = StrategySheetFiles.FriedEggPathFor(outputDir, m.Number, sheetWind);
                    using var logos = Pga2K25.GreensBook.CourseLogoArt.Load(outputDir);
                    var feOptions = new Pga2K25.HoleIllustrations.IllustrationOptions
                    {
                        Look = Pga2K25.HoleIllustrations.IllustrationLook.FriedEgg, Credit = credit, Holes = yardage.Holes,
                        PlaceLines = CoursePlaces.Load(outputDir).PlaceLines, Logos = logos,
                    };
                    var feA = FriedEggSheetRenderer.Analyze(course, course.Holes.First(x => x.Number == m.Number), feOptions);
                    FriedEggSheetRenderer.WritePdf(fePath, story, feA, feOptions, course.Name);
                }
                // The calm sheet's cells are the Shot variety card's two golfers: they analyse the hole for it (D6).
                if (sheetWind.IsCalm)
                    StrategyTypesFile.Write(StrategyTypesFile.PathIn(outputDir), m.Number, m.Par, stamp.With(course.NotWater).Sha256, DateTime.Now, data.Power.Cells.Concat(data.Normal.Cells));
                // Last, so the PDFs are safe on disk if the pictures can't be made (no browser to draw them in, say).
                string pictureText = ""; BuiltSheet? set = null;
                if (pictures)
                {
                    try
                    {
                        string folder = StrategySheetFiles.PicturesPathFor(outputDir, m.Number, sheetWind);
                        var made = await StrategyPictures.BuildAsync(course, story, analysis, folder, progress);
                        set = new BuiltSheet(m.Number, sheetWind.IsCalm ? null : sheetWind.Label, folder, DateTime.UtcNow, IsPictures: true);
                        pictureText = $" · {made.Count} 3D pictures in {Path.GetFileName(folder)}";
                    }
                    catch (Exception ex) { pictureText = $" · the 3D pictures couldn't be made: {ex.Message}"; }
                }
                Dispatcher.UIThread.Post(() =>
                {
                    SheetBusy = false;
                    if (set is not null) Pictures.Show(set);
                    if (ShowBuiltSheets) RefreshBuiltSheets();
                    SheetStatus = $"Saved {path}" + (fePath is null ? "" : $" and {Path.GetFileName(fePath)}") + pictureText + (data.Decisions.Count > 0 ? $" · {data.Decisions.Count} decision{(data.Decisions.Count == 1 ? "" : "s")}" : " · no decision worth more than " + data.Settings.DecisionMin.ToString("0.00"));
                });
            }
            catch (Exception ex) { Dispatcher.UIThread.Post(() => { SheetBusy = false; SheetStatus = $"The sheet failed: {ex.Message}"; }); }
        });
    }
}

/// <summary>A row of the built-sheets list: "Hole 3 · calm · built 9 Dec, 14:02", with Open PDF. A Fried Egg sheet and a 3D picture set have their own rows under the sheet they were built with.</summary>
public sealed class BuiltSheetRow
{
    readonly BuiltSheet sheet; readonly bool isCurrentHole, beforeLastSave;

    public BuiltSheetRow(BuiltSheet sheet, bool isCurrentHole, bool beforeLastSave, Action<BuiltSheetRow> open)
    {
        this.sheet = sheet; this.isCurrentHole = isCurrentHole; this.beforeLastSave = beforeLastSave;
        OpenCommand = new RelayCommand(() => open(this));
    }

    public BuiltSheet Sheet => sheet;
    public int Hole => sheet.Hole;
    public string Path => sheet.Path;
    public string Title => $"Hole {sheet.Hole}" + (sheet.IsPictures ? " · 3D pictures" : sheet.IsFriedEgg ? " · Fried Egg sheet" : "") + (isCurrentHole ? " (this hole)" : "");
    public string OpenText => sheet.IsPictures ? "Show pictures" : "Open PDF";
    public string Detail => (sheet.IsCalm ? "calm" : $"wind: {sheet.Wind}") + $" · built {sheet.BuiltUtc.ToLocalTime():d MMM, HH:mm}";
    public bool BeforeLastSave => beforeLastSave;
    public string BeforeLastSaveText => "built before the course's last save";
    public IRelayCommand OpenCommand { get; }
}
