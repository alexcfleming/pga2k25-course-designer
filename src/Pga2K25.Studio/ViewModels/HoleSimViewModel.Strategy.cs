using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// Hole › Strategy (5.3). Chosen pin: the bar's pin and condition graded both ways (drive only and through the hole),
/// its lines played through the hole, what every aim costs, where the shots finish and the shot types the rules find,
/// built when the tab opens. Every pin and wind, when asked for, says whether the strategy holds: every pin in the
/// default conditions and the bar's own, and the bar's pin and player in the game's wind each way. Cached by save,
/// hole, tee, pin, player, wind and assumptions, and cleared when a new save is loaded.
/// </summary>
public partial class HoleSimViewModel
{
    public const string StrategyStep = "Strategy";
    public bool IsStrategy => Step == StrategyStep;
    public const string StrategyGridStep = "Every pin and wind";
    public bool IsStrategyGrid => Step == StrategyGridStep;

    readonly StrategyCache _strategyCache = new();
    readonly Dictionary<string, IReadOnlyList<LinePlayout>> _strategyPlayouts = [];
    LinePricing _strategyPricing = LinePricing.ThroughHole;
    CancellationTokenSource? _strategyCancel;
    StrategyCell? _strategyCell;
    string? _strategyCellKey;
    HoleAnalysis? _strategyAnalysis;
    List<StrategyCell> _strategyGrid = [], _strategyWindGrid = [];
    IReadOnlyList<StrategyCondition> _strategyConditions = [];

    public ObservableCollection<string> StrategyBadges { get; } = [];
    public ObservableCollection<TabViewModel> StrategyPricingButtons { get; } = [];
    public ObservableCollection<StrategyLedgerRowViewModel> StrategyLedger { get; } = [];
    public ObservableCollection<StrategyEvidenceRowViewModel> StrategyEvidence { get; } = [];
    public ObservableCollection<string> StrategyGridHeader { get; } = [];
    public ObservableCollection<StrategyGridRowViewModel> StrategyGridRows { get; } = [];
    public ObservableCollection<StrategyGridCellViewModel> StrategyWindCells { get; } = [];
    public ObservableCollection<string> StrategyLegend { get; } = [];

    [ObservableProperty] private bool _strategyBusy;
    [ObservableProperty] private string _strategyStatus = "";
    [ObservableProperty] private bool _hasStrategy;
    [ObservableProperty] private bool _hasStrategyGrid;
    [ObservableProperty] private bool _hasStrategyWind;
    [ObservableProperty] private string _strategyTitle = "";
    [ObservableProperty] private string _strategyTeeType = "";
    [ObservableProperty] private string _strategyNextLabel = "";
    [ObservableProperty] private string _strategyNextType = "";
    [ObservableProperty] private bool _hasStrategyNext;
    [ObservableProperty] private string _strategyFlagText = "";
    [ObservableProperty] private IBrush _strategyFlagInk = Brushes.Transparent;
    [ObservableProperty] private IBrush _strategyFlagBack = Brushes.Transparent;
    [ObservableProperty] private string _strategyVerdict = "";
    [ObservableProperty] private string _strategyVerdictNote = "";
    [ObservableProperty] private string _strategyEvidenceTitle = "";
    [ObservableProperty] private string _strategyThresholds = "";
    [ObservableProperty] private string _strategyGridSummary = "";
    [ObservableProperty] private string _strategyWindTitle = "";
    /// <summary>How many lines, how far behind the next play is, and whether the best aim is at the edge of those tried.</summary>
    [ObservableProperty] private string _strategyLinesNote = "";
    [ObservableProperty] private string _strategyDepends = "";
    [ObservableProperty] private Bitmap? _strategyAimChart;
    [ObservableProperty] private Bitmap? _strategyFinishMap;
    [ObservableProperty] private string _strategySaved = "";
    [ObservableProperty] private string _strategySendText = "Send findings to Record";
    [ObservableProperty] private bool _canSendStrategy;
    [ObservableProperty] private string _strategyFairwayHead = "Fairway";
    [ObservableProperty] private bool _strategyHasClubs = true;
    public bool ShowGridHint => !HasStrategyGrid && !StrategyBusy;
    partial void OnHasStrategyGridChanged(bool value) => OnPropertyChanged(nameof(ShowGridHint));
    partial void OnStrategyBusyChanged(bool value) => OnPropertyChanged(nameof(ShowGridHint));
    IReadOnlyList<StrategyFinding> _strategyFindings = [];
    [ObservableProperty] private Bitmap? _strategyMap;
    [ObservableProperty] private Bitmap? _strategyChart;
    byte[]? _strategyMapPng;

    void RefreshStrategy()
    {
        BuildStrategyPricingButtons();
        if (_model is null || StrategyBusy) return;
        if (_strategyCellKey != StrategyBarKey()) StartStrategy(everything: false);
    }

    /// <summary>The bar's pin, player or wind changed with Strategy open: its result was cleared, so the new choice is graded in its place.</summary>
    void RegradeStrategy() { if (IsStrategy) RefreshStrategy(); }

    /// <summary>The save the hole was read from, with its "not water in game" marks.</summary>
    string SaveKey => _stamp?.With(_course?.NotWater ?? []).Sha256 ?? "";

    /// <summary>The bar's state the shown result belongs to: save, hole, tee, pin, player, wind.</summary>
    string StrategyBarKey() => _model is null || _stamp is null ? "" : $"{SaveKey}|{_model.Number}|{_model.TeeIndex}|{_pin}|{_player}|{WindNow().Label}|{ShotKey()}|{StrategyCache.AssumptionsHash(_sheet)}";

    void BuildStrategyPricingButtons()
    {
        StrategyPricingButtons.Clear();
        StrategyPricingButtons.Add(new TabViewModel("Through the hole", _strategyPricing == LinePricing.ThroughHole, () => SelectStrategyPricing(LinePricing.ThroughHole)));
        StrategyPricingButtons.Add(new TabViewModel("Drive only", _strategyPricing == LinePricing.DriveOnly, () => SelectStrategyPricing(LinePricing.DriveOnly)));
    }

    void SelectStrategyPricing(LinePricing p)
    {
        if (_strategyPricing == p) return;
        _strategyPricing = p;
        BuildStrategyPricingButtons();
        if (_strategyGrid.Count > 0) ShowStrategyGrid();
        if (_strategyWindGrid.Count > 0) ShowStrategyWind();
        if (_strategyCell is null) return;
        if (_strategyPlayouts.ContainsKey(PlayoutKey(_strategyCellKey!, p))) ShowStrategy();
        else StartStrategy(everything: false);   // the other pricing's lines still need playing through
    }

    static string PlayoutKey(string cellKey, LinePricing p) => $"{cellKey}|{p}";

    /// <summary>Clears the strategy results and cache (a new save, or a change that invalidates results).</summary>
    void ClearStrategy()
    {
        _strategyCancel?.Cancel();
        _strategyCache.Clear(); _strategyPlayouts.Clear();
        _strategyCell = null; _strategyCellKey = null; _strategyAnalysis = null; _strategyMapPng = null;
        _strategyGrid = []; _strategyWindGrid = [];
        HasStrategy = false; HasStrategyGrid = false; HasStrategyWind = false; StrategyBusy = false; StrategyStatus = "";
        StrategyLedger.Clear(); StrategyEvidence.Clear(); StrategyGridRows.Clear(); StrategyGridHeader.Clear(); StrategyWindCells.Clear();
        StrategyMap = null; StrategyChart = null; StrategyAimChart = null; StrategyFinishMap = null; StrategySaved = "";
    }

    [RelayCommand] private void GradeStrategyEverything() => StartStrategy(everything: true);

    /// <summary>What the every-pin table rests on besides the pin and the bar's player: another tee, or changed assumptions, and it no longer holds.</summary>
    string StrategyGridKey() => _model is null || _stamp is null ? "" : $"{SaveKey}|{_model.Number}|{_model.TeeIndex}|{_greenSurface?.TerrainId}|{CurrentTerrain()?.Model.Id}|{StimpNow:F2}|{StrategyCache.AssumptionsHash(_sheet)}";
    string? _strategyGridKey;

    /// <param name="everything">Also every pin in the default conditions and the bar's pin in the game's wind each way: only when asked for, as it keeps the computer busy for a while.</param>
    void StartStrategy(bool everything)
    {
        if (_model is null || _course is null || _desc is null || _layers is null || _stamp is null) return;
        if (HasNewSave) { StrategyStatus = "A newer save is waiting: reload it (or choose Not now) before grading."; return; }
        if (_greenSurface is null || _greenTerrain is null) { StrategyStatus = "The green is still building; the strategy starts when it's ready."; return; }
        var m = _model; var green = _greenSurface; var greenTerrain = _greenTerrain; var terrain = CurrentTerrain(); var sheet = _sheet; double stimp = StimpNow;
        var course = _course; var desc = _desc; var layers = _layers; var stamp = _stamp; var water = _water; var treatments = new Dictionary<int, Ground?>(_treatments);
        string playerId = _player; int barPin = _pin; var pricing = _strategyPricing; var rose = _rose;
        string key = ShotKey(); var wind = HoleWindFor(m);
        if (key != _shotKey) { _shotContext = null; _shotKey = key; }
        var baseCtx = _shotContext; var putts = _puttingMaps.ToList();
        var settings = RunSettingsNow with { SamplesPerAim = Math.Min(RunSettingsNow.SamplesPerAim, 1500) };
        string barKey = StrategyBarKey();
        var yardage = new YardageOptions { Holes = CourseHolesFile.Load(_outputDir) };
        _sheet.SavePriors(_priorsPath);
        _strategyCancel?.Cancel();
        var cancel = new CancellationTokenSource(); _strategyCancel = cancel;
        string gridKey = StrategyGridKey();
        if (_strategyGridKey != gridKey) { _strategyGrid = []; _strategyWindGrid = []; _strategyGridKey = null; HasStrategyGrid = false; HasStrategyWind = false; }
        StrategyBusy = true; StrategyStatus = "Getting ready…";
        var progress = new Progress<string>(s => { if (!cancel.IsCancellationRequested) StrategyStatus = s; });
        IProgress<string> report = progress;
        var cache = _strategyCache; var playouts = _strategyPlayouts;
        var previousAnalysis = _strategyAnalysis;
        Task.Run(() =>
        {
            try
            {
                var (ctx, fit) = ContextNow(m, green, terrain?.Model, sheet, stimp, baseCtx, putts, progress, cancel.Token, wind);
                var holes = new Dictionary<int, StrategyHole>();
                StrategyHole HoleAt(int tee)
                {
                    if (holes.TryGetValue(tee, out var got)) return got;
                    if (tee == m.TeeIndex) return holes[tee] = new StrategyHole { Model = m, Context = ctx, Sheet = sheet, Ground = ctx.Ground, Terrain = terrain };
                    report.Report($"Setting up the {m.Tees[tee].Name} tee…");
                    var options = new HoleModelOptions { TeeIndex = tee, Treatments = treatments, Water = water, Yardage = yardage };
                    var m2 = HoleModelBuilder.Build(course, desc, m.Number, options, stamp, layers);
                    return holes[tee] = OtherTee.Build(m, m2, greenTerrain, terrain, sheet, ctx.Baseline, stimp, FitCacheFolder, progress, cancel.Token);
                }
                var bar = new StrategyCondition("bar", $"{(playerId == "power" ? "Power" : "Normal")} · {m.Tee.Name} · {(wind.IsCalm ? "calm" : wind.Setting.Label)}", playerId, m.TeeIndex, wind.Setting);
                report.Report($"Grading pin {barPin}, both pricings…");
                var cell = StrategyAnalysis.Sweep(m.Number, sheet, HoleAt, [barPin], [bar], settings, cache, stamp.With(course.NotWater).Sha256, null, cancel.Token)[0];
                // Each line of the shown pricing played through the whole hole (E3), paired draws.
                var grade = cell.TeeGrade(pricing);
                string pk = PlayoutKey(barKey, pricing);
                if (!playouts.TryGetValue(pk, out var played))
                {
                    var h = HoleAt(m.TeeIndex);
                    var plan = PlanFor(h.In(bar), sheet, playerId, 0, terrain);
                    var clubs = sheet.TeeClubs(playerId).ToDictionary(c => c.Club, c => c.Profile);
                    played = StrategyPlayouts.Run(plan, grade, clubs, sheet.Strategy().BlowupOver, progress: progress, cancel: cancel.Token);
                }
                var analysis = previousAnalysis is not null && previousAnalysis.Hole.Number == m.Number ? previousAnalysis
                    : HoleAnalysis.Analyze(course, layers, course.Holes.First(x => x.Number == m.Number), yardage, 520.0 / 1400, water);
                var map = StrategyMapRenderer.RenderPng(analysis, yardage, m, grade, barPin, 1400, 520);
                Dispatcher.UIThread.Post(() =>
                {
                    if (cancel.IsCancellationRequested || !ReferenceEquals(m, _model)) return;
                    if (key == _shotKey) _shotContext = ctx;
                    if (fit is not null) _golferFit = fit;
                    _strategyCell = cell; _strategyCellKey = barKey; _strategyAnalysis = analysis; _strategyMapPng = map;
                    _strategyPlayouts[pk] = played;
                    StrategyMap = new Bitmap(new MemoryStream(map));
                    ShowStrategy();
                    LogStrategy(cell, played);
                    if (!everything) { StrategyBusy = false; StrategyStatus = ""; }
                });
                if (!everything) return;

                // The robustness grid: every pin in the default conditions (cached cells come straight back).
                var pins = m.Pins.Select(p => p.Number).ToList();
                var conditions = StrategyAnalysis.DefaultConditions(m.Tees.Select(t => t.Name).ToList(), m.TeeIndex, rose, bar);
                var grid = StrategyAnalysis.Sweep(m.Number, sheet, HoleAt, pins, conditions, settings, cache, stamp.With(course.NotWater).Sha256, progress, cancel.Token).ToList();
                Dispatcher.UIThread.Post(() =>
                {
                    if (cancel.IsCancellationRequested || !ReferenceEquals(m, _model)) return;
                    _strategyGrid = grid; _strategyConditions = conditions; _strategyGridKey = gridKey;
                    ShowStrategyGrid();
                });
                var windGrid = StrategyAnalysis.Sweep(m.Number, sheet, HoleAt, [barPin], StrategyAnalysis.WindConditions(sheet, m.TeeIndex, playerId), settings, cache, stamp.With(course.NotWater).Sha256, progress, cancel.Token).ToList();
                Dispatcher.UIThread.Post(() =>
                {
                    if (cancel.IsCancellationRequested || !ReferenceEquals(m, _model)) return;
                    StrategyBusy = false; StrategyStatus = "";
                    _strategyWindGrid = windGrid;
                    ShowStrategyWind();
                });
            }
            catch (OperationCanceledException) { Dispatcher.UIThread.Post(() => { if (_strategyCancel == cancel) StrategyBusy = false; }); }
            catch (Exception ex) { Dispatcher.UIThread.Post(() => { StrategyBusy = false; StrategyStatus = $"The strategy failed: {ex.Message}"; }); }
        });
    }

    // ───────── showing ─────────

    void ShowStrategy()
    {
        if (_strategyCell is not { } cell || _model is not { } m) return;
        var grade = cell.TeeGrade(_strategyPricing);
        var played = _strategyPlayouts.TryGetValue(PlayoutKey(_strategyCellKey!, _strategyPricing), out var p) ? p : [];
        string player = cell.Condition.PlayerId == "power" ? "Power Drive" : "Normal";
        StrategyTitle = $"Hole {m.Number} · par {m.Par} · {m.TeeLabel} yds · pin {cell.Pin} · {player} · {grade.Condition}";
        StrategyBadges.Clear();
        foreach (var b in StrategyBadgeTexts()) StrategyBadges.Add(b);

        StrategyTeeType = cell.TeeType.Text;
        HasStrategyNext = cell.NextType is not null;
        StrategyNextLabel = cell.NextName ?? "";
        StrategyNextType = cell.NextType?.Text ?? "";
        var flag = StrategyCell.FlagOf(grade);
        StrategyFlagText = StrategyCell.FlagText(grade);
        (StrategyFlagInk, StrategyFlagBack) = flag switch
        {
            StrategyFlag.SingleLine => (Brush.Parse("#A32D2D"), Brush.Parse("#F6E0DA")),
            StrategyFlag.OneLine => (Brush.Parse("#7A4A0E"), Brush.Parse("#FAEEDA")),
            StrategyFlag.Choice => (Brush.Parse("#1F4D30"), Brush.Parse("#E4EFE6")),
            _ => (Brush.Parse("#56605A"), Brush.Parse("#EEF0EA")),
        };
        (StrategyVerdict, StrategyVerdictNote) = StrategyVerdicts.For(cell, grade, played);

        // The ledger: the shown pricing's lines; angle credit against the best line (the hole's own difficulty cancels).
        StrategyLedger.Clear();
        bool tee = m.Par != 3;
        double? baseCredit = grade.Lines.Count > 0 && grade.Lines[0].Best.Pricing == LinePricing.ThroughHole ? grade.Lines[0].Best.AngleCredit : null;
        foreach (var (line, i) in grade.Lines.Select((l, i) => (l, i)))
        {
            var po = played.FirstOrDefault(x => x.Letter == line.Letter);
            StrategyLedger.Add(new StrategyLedgerRowViewModel(line, LineGrading.Describe(line, tee), po, StrategyMapRenderer.LineColours[i % StrategyMapRenderer.LineColours.Length],
                _strategyPricing, tee, baseCredit));
        }
        StrategyChart = played.Count == 0 ? null : new Bitmap(new MemoryStream(StrategyChartRenderer.RenderPng(played, played.ToList().FindIndex(x => x.Letter == grade.Lines.FirstOrDefault()?.Letter))));

        StrategyEvidence.Clear();
        StrategyEvidenceTitle = cell.TeeType.Labels.Count > 0 ? $"Why {cell.TeeType.Text.ToLowerInvariant()}" : "Why no type was found";
        AddEvidence(cell.TeeType, tee ? "Tee shot" : "Tee shot (approach from the tee)");
        if (cell.NextType is { } nt) AddEvidence(nt, cell.NextName!);
        StrategyThresholds = "Thresholds: " + string.Join(", ", _sheet.Rows.Where(r => r.Group == "Strategy").Select(r => r.Id))
            + ". Rules are Richardson's five shot types, tested on the simulator's own numbers.";
        StrategyLegend.Clear();
        foreach (var (line, i) in grade.Lines.Select((l, i) => (l, i))) StrategyLegend.Add($"{line.Letter}  {LineGrading.Describe(line, tee)}");
        StrategyFairwayHead = tee ? "Fairway" : "Green"; StrategyHasClubs = tee;
        StrategyAimChart = new Bitmap(new MemoryStream(LineChartRenderer.RenderPng(grade)));
        StrategyFinishMap = new Bitmap(new MemoryStream(RenderLinesMap(m, grade, cell.Pin, tee)));
        StrategyLinesNote = NoteOnLines(grade);
        var estimated = _sheet.Rows.Where(r => r.IsPlaceholder && (r.Id.StartsWith($"player.{cell.Condition.PlayerId}.", StringComparison.Ordinal) || r.Group is "Ground" or "Scoring" or "Approach" or "Greens")).Select(r => r.Label).ToList();
        StrategyDepends = estimated.Count == 0 ? "" : $"Depends on {estimated.Count} estimated values: {string.Join("; ", estimated)}.";
        _strategyFindings = StrategyFindings.For(cell, _sheet.Strategy(), tee);
        StrategySendText = _strategyFindings.Count == 0 ? "No findings to send" : $"Send {_strategyFindings.Count} finding{(_strategyFindings.Count == 1 ? "" : "s")} to Record";
        CanSendStrategy = _strategyFindings.Count > 0;
        HasStrategy = true;
        if (_strategyGrid.Count > 0) ShowStrategyGrid();
    }

    void AddEvidence(ShotTypeResult r, string shot)
    {
        StrategyEvidence.Add(new StrategyEvidenceRowViewModel("", $"{shot}: {r.Text}", true));
        if (!r.Judged) { StrategyEvidence.Add(new StrategyEvidenceRowViewModel("·", "Not judged: too few plays to compare.", false)); return; }
        foreach (var l in r.Labels)
        {
            StrategyEvidence.Add(new StrategyEvidenceRowViewModel("✓", l.Strength > 0 ? $"{ShotTypes.Name(l.Type)} (strength {l.Strength:0.00})" : ShotTypes.Name(l.Type), false));
            foreach (var e in l.Evidence) StrategyEvidence.Add(new StrategyEvidenceRowViewModel("·", e, false));
        }
        if (r.NearestMiss is { } miss) StrategyEvidence.Add(new StrategyEvidenceRowViewModel("✗", miss, false));
        if (r.Exception is { } ex) StrategyEvidence.Add(new StrategyEvidenceRowViewModel("!", ex, false));
    }

    IEnumerable<string> StrategyBadgeTexts()
    {
        int ph = _sheet.Rows.Count(r => r.IsPlaceholder);
        if (ph > 0) yield return $"{ph} estimated values";
        if (_sheet.Rows.Any(r => r.Group == "Strategy" && r.IsPlaceholder)) yield return "Shot-type thresholds are estimated";
        yield return _greenGate is null || _greenGate.Band == GateBand.Check ? "Green contours unverified" : $"Green contours {_greenGate.BandText}";
        yield return CurrentTerrain() is { } tu ? $"Terrain: {tu.Label}" : "Terrain: geometry only";
        yield return $"Baseline {_sheet.BaselineId}";
        yield return "600 play-outs a line, paired draws, seed 61";
    }

    void ShowStrategyGrid()
    {
        if (_strategyGrid.Count == 0) return;
        StrategyGridHeader.Clear();
        foreach (var c in _strategyConditions) StrategyGridHeader.Add(c.Label);
        StrategyGridRows.Clear();
        foreach (var pin in _strategyGrid.Select(c => c.Pin).Distinct().OrderBy(x => x))
            StrategyGridRows.Add(new StrategyGridRowViewModel($"Pin {pin}", pin == _pin,
                _strategyConditions.Select(cond => _strategyGrid.FirstOrDefault(c => c.Pin == pin && c.Condition.Id == cond.Id)).Select(c => new StrategyGridCellViewModel(c, _strategyPricing)).ToList()));
        StrategyGridSummary = StrategyAnalysis.Summary(_strategyGrid, _strategyPricing);
        HasStrategyGrid = true;
    }

    void ShowStrategyWind()
    {
        if (_strategyWindGrid.Count == 0) return;
        var first = _strategyWindGrid[0]; double mph = first.Condition.Wind.Mph;
        string player = first.Condition.PlayerId == "power" ? "Power Drive" : "Normal";
        StrategyWindTitle = $"Pin {first.Pin} · {player} · the game's wind at H ({mph:0} mph{(_sheet["wind.game"].IsPlaceholder ? ", estimated" : "")}) blowing toward each direction";
        StrategyWindCells.Clear();
        foreach (var c in _strategyWindGrid) StrategyWindCells.Add(new StrategyGridCellViewModel(c, _strategyPricing, c.Condition.Label[(c.Condition.Label.IndexOf(" · ", StringComparison.Ordinal) + 3)..]));
        HasStrategyWind = true;
    }

    [RelayCommand] private void SaveStrategyPicture()
    {
        if (_strategyMapPng is null || _model is null) return;
        string dir = Path.Combine(_outputDir, "Hole Sim");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, $"H{_model.Number:00} strategy P{_strategyCell?.Pin ?? _pin}.png");
        File.WriteAllBytes(path, _strategyMapPng);
        StrategySaved = $"Saved {path}";
    }

    [RelayCommand] private void ShowStrategyIn3D()
    {
        if (_strategyCell is not { } cell || _model is not { } m || ShowIn3D is null) return;
        var g = cell.TeeGrade(_strategyPricing);
        if (g.Lines.Count == 0) return;
        static string Hex(SKColor c) => $"#{c.Red:x2}{c.Green:x2}{c.Blue:x2}";
        ShowIn3D(DriveShots3D.JsonLines(m, cell.Pin, $"Hole {m.Number} · pin {cell.Pin} · {g.Lines.Count} line{(g.Lines.Count == 1 ? "" : "s")} · {g.Condition}",
            g.Lines.Select((l, i) => (l.Letter, l.Best.Finishes, Hex(StrategyMapRenderer.LineColours[i % StrategyMapRenderer.LineColours.Length]))).ToList()));
    }

    /// <summary>Sends the bar cell's findings to the session record, and saves the types graded on this save to strategy types.json (D6).</summary>
    [RelayCommand] private void SendStrategyFindings()
    {
        if (_strategyCell is not { } cell || _model is not { } m || _stamp is null) return;
        var g = cell.TeeGrade(LinePricing.ThroughHole);
        RecordResult("Strategy", $"Pin {cell.Pin}, {g.Condition}: findings", [StrategyVerdict], string.Join(" · ", StrategyBadgeTexts()),
            _strategyFindings.Select(f => (f.Id, f.Text, f.How)).ToArray());
        string path = StrategyTypesFile.PathIn(_outputDir);
        try
        {
            StrategyTypesFile.Write(path, m.Number, m.Par, SaveKey, DateTime.Now, _strategyGrid.Append(cell).Concat(_strategyWindGrid));
            StrategySaved = $"Sent {_strategyFindings.Count} finding{(_strategyFindings.Count == 1 ? "" : "s")} to Record, and saved the shot types to {path}";
        }
        catch (Exception ex) { StrategySaved = $"Sent the findings, but couldn't save the shot types: {ex.Message}"; }
        CanSendStrategy = false;
    }

    void LogStrategy(StrategyCell cell, IReadOnlyList<LinePlayout> played)
    {
        var g = cell.TeeGrade(LinePricing.ThroughHole);
        var lines = new List<string> { StrategyTitle, $"Tee shot: {cell.TeeType.Text}" + (cell.NextType is { } nt ? $" · {cell.NextName}: {nt.Text}" : ""), StrategyVerdict };
        lines.AddRange(played.Select(x => FormattableString.Invariant($"{x.Letter}: {x.Club} · {x.Expected:0.00} through the hole (±{x.Ci95:0.00}) · double+ {x.BlowUp:P0} · vs best {x.VsBest:+0.00;-0.00;0.00}")));
        RecordResult("Strategy", $"Pin {cell.Pin}, {g.Condition}", lines, string.Join(" · ", StrategyBadgeTexts()));
    }
}

/// <summary>One line in the strategy ledger.</summary>
public sealed class StrategyLedgerRowViewModel(GradedLine l, string what, LinePlayout? po, SKColor ink, LinePricing pricing, bool tee, double? baseCredit)
{
    static string F(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    public string Letter { get; } = l.Letter;
    public IBrush LetterInk { get; } = new SolidColorBrush(Color.FromRgb(ink.Red, ink.Green, ink.Blue));
    public string What { get; } = what;
    public string BestAim { get; } = LineRowViewModel.BestAim(l, tee);
    /// <summary>The best play's share finishing on the fairway, or on the green when the tee shot is played at it (par 3).</summary>
    public string Fairway { get; } = l.Best.Share(tee ? Ground.Fairway : Ground.Green).ToString("P0");
    public string Trouble { get; } = LineRowViewModel.TroubleShare(l);
    public string DriveOnly { get; } = !tee ? "—" : l.Best.Pricing == LinePricing.DriveOnly ? F(l.Best.Expected) : l.Best.DriveOnlyExpected is { } d ? F(d) : "—";
    public string ThroughHole { get; } = po is null ? "—" : F(po.Expected);
    public FontWeight DriveOnlyWeight { get; } = pricing == LinePricing.DriveOnly ? FontWeight.Bold : FontWeight.Normal;
    public FontWeight ThroughWeight { get; } = pricing == LinePricing.ThroughHole ? FontWeight.Bold : FontWeight.Normal;
    public string Credit { get; } = !tee || l.Best.Pricing != LinePricing.ThroughHole || baseCredit is null ? "—" : (l.Best.AngleCredit - baseCredit.Value).ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture);
    public string Ci { get; } = po is null ? "—" : "±" + F(po.Ci95);
    public string Blow { get; } = po is null ? "—" : po.BlowUp.ToString("0%", CultureInfo.InvariantCulture);
    public string Bogey { get; } = po is null ? "—" : po.BogeyOrWorse.ToString("0%", CultureInfo.InvariantCulture);
    public string Cost { get; } = l.Cost.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture);
    public string Band { get; } = LineBands.Name(l.Band);
    public IBrush BandInk { get; } = new SolidColorBrush(Color.FromRgb(LineChartRenderer.BandInk(l.Band).Red, LineChartRenderer.BandInk(l.Band).Green, LineChartRenderer.BandInk(l.Band).Blue));
}

public sealed class StrategyEvidenceRowViewModel(string mark, string text, bool heading)
{
    public string Mark { get; } = mark;
    public string Text { get; } = text;
    public FontWeight Weight { get; } = heading ? FontWeight.SemiBold : FontWeight.Normal;
    public IBrush MarkInk { get; } = mark switch { "✓" => Brush.Parse("#1F4D30"), "✗" => Brush.Parse("#A32D2D"), "!" => Brush.Parse("#A32D2D"), _ => Brush.Parse("#56605A") };
}

public sealed class StrategyGridRowViewModel(string name, bool bar, IReadOnlyList<StrategyGridCellViewModel> cells)
{
    public string Name { get; } = name;
    public IReadOnlyList<StrategyGridCellViewModel> Cells { get; } = cells;
    public IBrush Outline { get; } = bar ? Brush.Parse("#18211C") : Brushes.Transparent;
    public FontWeight Weight { get; } = bar ? FontWeight.SemiBold : FontWeight.Normal;
}

/// <summary>One pin × condition: its tee-shot type, flag, best line and score, coloured by flag (choice green, single line orange, one line sand, forgiving grey).</summary>
public sealed class StrategyGridCellViewModel(StrategyCell? c, LinePricing pricing, string? heading = null)
{
    public string Heading { get; } = heading ?? "";
    public bool HasHeading => Heading.Length > 0;
    public string Type { get; } = c is null ? "—" : c.TeeType.Text;
    public string Flag { get; } = c is null ? "" : StrategyCell.FlagText(c.TeeGrade(pricing));
    public string Line { get; } = c is null || c.TeeGrade(pricing).Lines.Count == 0 ? "" : LineGrading.Describe(c.TeeGrade(pricing).Lines[0], tee: c.Par != 3);
    public string Score { get; } = c is null ? "" : c.TeeGrade(pricing).BestExpected.ToString("0.00", CultureInfo.InvariantCulture) + " strokes";
    public IBrush Back { get; } = c is null ? Brushes.Transparent : c.Flag(pricing) switch
    {
        StrategyFlag.Choice => Brush.Parse("#E4EFE6"),
        StrategyFlag.SingleLine => Brush.Parse("#F6E0DA"),
        StrategyFlag.OneLine => Brush.Parse("#FAEEDA"),
        _ => Brush.Parse("#EEF0EA"),
    };
    public IBrush Ink { get; } = c is null ? Brush.Parse("#56605A") : c.Flag(pricing) switch
    {
        StrategyFlag.Choice => Brush.Parse("#1F4D30"),
        StrategyFlag.SingleLine => Brush.Parse("#A32D2D"),
        StrategyFlag.OneLine => Brush.Parse("#7A4A0E"),
        _ => Brush.Parse("#56605A"),
    };
}
