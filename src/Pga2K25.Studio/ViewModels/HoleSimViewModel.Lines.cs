using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.HoleSim;
using SkiaSharp;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// Shots › Lines (4.6): grades the hole's strategy in strokes. Every club and aim from the tee (driver, then the 3-wood
/// and 5-iron lay-ups), or a grid of aims for the approach, is costed against the best play from the same spot and
/// grouped into lines. Graded for every pin in the bar's wind; the wind sweep repeats the bar's pin with the game's
/// wind blowing toward each of its eight directions at H.
/// </summary>
public partial class HoleSimViewModel
{
    public const string LinesStep = "Lines";
    public bool IsLines => Step == LinesStep;

    CancellationTokenSource? _linesCancel;
    string _linesShot = "tee";
    Dictionary<int, LineGrade> _lineGrades = [];

    public ObservableCollection<TabViewModel> LinesShotButtons { get; } = [];
    public ObservableCollection<TabViewModel> LinesPricingButtons { get; } = [];
    [ObservableProperty] private bool _linesPricingVisible;

    /// <summary>5.3: tee lines are priced through the hole by default (each drive valued by what the rest of the hole costs from where it finishes).</summary>
    LinePricing _linesPricing = LinePricing.ThroughHole;
    void SelectLinesPricing(LinePricing p) { if (_linesPricing == p) return; _linesPricing = p; ClearLines(); RefreshLines(); }
    public ObservableCollection<LineRowViewModel> LineRows { get; } = [];
    public ObservableCollection<LineConditionRowViewModel> LinePinRows { get; } = [];
    public ObservableCollection<LineConditionRowViewModel> LineWindRows { get; } = [];

    [ObservableProperty] private bool _linesBusy;
    [ObservableProperty] private string _linesStatus = "";
    [ObservableProperty] private bool _hasLines;
    [ObservableProperty] private bool _hasLineWind;
    [ObservableProperty] private bool _linesFromVisible;
    [ObservableProperty] private string _linesYards = "150";
    [ObservableProperty] private string _linesPickText = "";

    /// <summary>A spot picked on the Approach map (4.7): the approach is graded from there for every pin until cleared.</summary>
    (FramePoint Where, int Pin)? _linesPick;
    partial void OnLinesYardsChanged(string value) { if (_linesPick is not null) { _linesPick = null; RefreshLines(); } }
    [RelayCommand] private void ClearLinesPick() { _linesPick = null; ClearLines(); RefreshLines(); }
    [ObservableProperty] private string _linesIntro = "";
    [ObservableProperty] private string _linesTitle = "";
    [ObservableProperty] private string _linesCount = "";
    [ObservableProperty] private string _linesHeadline = "";
    [ObservableProperty] private string _linesFlag = "";
    [ObservableProperty] private IBrush _linesFlagInk = Brushes.Transparent;
    [ObservableProperty] private IBrush _linesFlagBack = Brushes.Transparent;
    [ObservableProperty] private string _linesNote = "";
    [ObservableProperty] private string _linesDepends = "";
    [ObservableProperty] private string _linesWindTitle = "";
    [ObservableProperty] private Bitmap? _linesChart;
    [ObservableProperty] private Bitmap? _linesMap;

    void RefreshLines()
    {
        bool par3 = _model?.Par == 3;
        if (par3) _linesShot = "approach";
        LinesShotButtons.Clear();
        if (!par3) LinesShotButtons.Add(new TabViewModel("Tee shot", _linesShot == "tee", () => SelectLinesShot("tee")));
        LinesShotButtons.Add(new TabViewModel(par3 ? "Tee shot" : "Approach", _linesShot == "approach", () => SelectLinesShot("approach")));
        LinesFromVisible = !par3 && _linesShot == "approach" && _linesPick is null;
        LinesPricingVisible = !par3 && _linesShot == "tee";
        LinesPricingButtons.Clear();
        LinesPricingButtons.Add(new TabViewModel("Through the hole", _linesPricing == LinePricing.ThroughHole, () => SelectLinesPricing(LinePricing.ThroughHole)));
        LinesPricingButtons.Add(new TabViewModel("Drive only", _linesPricing == LinePricing.DriveOnly, () => SelectLinesPricing(LinePricing.DriveOnly)));
        LinesPickText = !par3 && _linesShot == "approach" && _linesPick is { } lp && _model is { } lm
            ? $"From the spot picked on the map: {Describe(lm, lp.Pin, lp.Where)}. Every pin is graded from this same spot." : "";
        LinesIntro = par3
            ? "A grid of aims round the pin from the tee, 5 yds apart. Each aim is played with the same shots and costed against the best aim."
            : _linesShot == "tee"
                ? "Driver, 3-wood and 5-iron across the aim sweep, each costed against the best play from the tee. The 3-wood and 5-iron use estimated distances (the Player rows) until measured. "
                  + (_linesPricing == LinePricing.ThroughHole ? "Through the hole: each drive is valued by what the rest of the hole costs from where it finishes, so angle into the pin counts." : "Drive only: each drive is valued by its distance and lie alone, as before 5.3.")
                : "A grid of aims round the pin from the spot below, 5 yds apart. Each aim is played with the same shots and costed against the best aim.";
    }

    void SelectLinesShot(string shot) { _linesShot = shot; ClearLines(); RefreshLines(); }

    void ClearLines()
    {
        _linesCancel?.Cancel();
        _lineGrades = [];
        HasLines = false; HasLineWind = false; LineRows.Clear(); LinePinRows.Clear(); LineWindRows.Clear(); LinesChart = null; LinesMap = null; LinesStatus = "";
    }

    (bool Tee, FramePoint From, string FromText)? LinesSpot(HoleModel m, int pin)
    {
        if (m.Par == 3) return (true, new FramePoint(0, 0), "from the tee");
        if (_linesShot == "tee") return (false, new FramePoint(0, 0), "from the tee");
        if (_linesPick is { } lp) return (false, lp.Where, $"from the spot picked on the map ({Describe(m, pin, lp.Where)})");
        if (!double.TryParse(LinesYards, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) || y < 20 || y > 400) return null;
        return (false, ApproachSetup.SpotOnRoute(m, pin, y), $"from {y:0} yds on the line of play");
    }

    [RelayCommand] private void GradeLines() => StartLines(sweep: false);
    [RelayCommand] private void GradeLinesWind() => StartLines(sweep: true);

    void StartLines(bool sweep)
    {
        if (_model is null) return;
        if (_greenSurface is null) { LinesStatus = "The green is still building; try again in a moment."; return; }
        var m = _model; var green = _greenSurface; var terrain = CurrentTerrain(); var sheet = _sheet; double stimp = StimpNow;
        string playerId = _player; int barPin = _pin; string shot = m.Par == 3 ? "approach" : _linesShot; var pricing = _linesPricing;
        if (LinesSpot(m, barPin) is not { } spot0) { LinesStatus = "Type the yards to the pin (20 to 400)."; return; }
        string key = ShotKey(); var wind = HoleWindFor(m);
        if (key != _shotKey) { _shotContext = null; _shotKey = key; }
        var baseCtx = _shotContext; var putts = _puttingMaps.ToList();
        var ground = sheet.GroundRules(GreenFriction, m); var clubs = sheet.TeeClubs(playerId); var settings = RunSettingsNow with { SamplesPerAim = Math.Min(RunSettingsNow.SamplesPerAim, 1500) };
        string cond = wind.IsCalm ? "calm" : wind.Setting.Label;
        double h = sheet.GameWindMph("H");
        _sheet.SavePriors(_priorsPath);
        _linesCancel?.Cancel();
        var cancel = new CancellationTokenSource(); _linesCancel = cancel;
        LinesBusy = true; LinesStatus = "Getting ready…";
        var progress = new Progress<string>(s => { if (!cancel.IsCancellationRequested) LinesStatus = s; });
        IProgress<string> report = progress;
        Task.Run(() =>
        {
            try
            {
                LineGrade Grade(int pin, ShotWind w, string condition, ShotContext? ctx)
                {
                    if (shot == "tee")
                    {
                        if (pricing == LinePricing.DriveOnly) return LineGrading.TeeShots(m, clubs, pin, ground, sheet.Lies(), ctx?.Baseline ?? TableBaseline.LoadShipped(sheet.BaselineId), settings, terrain, w, condition);
                        var tc = ReferenceEquals(w, wind) ? ctx! : ctx!.WithWind(w);
                        return LineGrading.TeeShots(m, clubs, pin, tc.Ground, sheet.Lies(), tc.Baseline, settings, terrain, w, condition, LinePricing.ThroughHole, tc, cancel.Token, reach: sheet.Reach(playerId));
                    }
                    var s = LinesSpot(m, pin)!.Value;
                    var wc = ReferenceEquals(w, wind) ? ctx! : ctx!.WithWind(w);
                    return LineGrading.Approach(wc, s.From, pin, s.Tee, condition, cancel: cancel.Token);
                }
                ShotContext? ctx = null; GolferFit? fit = _golferFit;
                if (shot == "approach" || pricing == LinePricing.ThroughHole)
                {
                    (ctx, fit) = ContextNow(m, green, terrain?.Model, sheet, stimp, baseCtx, putts, progress, cancel.Token, wind);
                    ctx = ctx.ForPlayer(sheet, playerId);
                }
                if (!sweep)
                {
                    var grades = new Dictionary<int, LineGrade>();
                    foreach (var p in m.Pins)
                    {
                        cancel.Token.ThrowIfCancellationRequested();
                        report.Report($"Grading pin {p.Number} of {m.Pins.Count}…");
                        grades[p.Number] = Grade(p.Number, wind, cond, ctx);
                    }
                    var sel = grades[barPin];
                    var chart = LineChartRenderer.RenderPng(sel);
                    var map = RenderLinesMap(m, sel, barPin, shot == "tee");
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (cancel.IsCancellationRequested || !ReferenceEquals(m, _model)) return;
                        if (ctx is not null && key == _shotKey) _shotContext = ctx.Fitted;
                        if (fit is not null) _golferFit = fit;
                        LinesBusy = false; LinesStatus = "";
                        _lineGrades = grades;
                        ShowLines(m, sel, grades, chart, map, playerId, spot0.FromText, shot == "tee");
                    });
                }
                else
                {
                    var rows = new List<LineGrade>();
                    foreach (var w in LineGrading.GameWindSweep(h, "H"))
                    {
                        cancel.Token.ThrowIfCancellationRequested();
                        report.Report($"Wind {w.Label}…");
                        rows.Add(Grade(barPin, new ShotWind(w, m.Frame, sheet.WindEffect()), w.Label, ctx));
                    }
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (cancel.IsCancellationRequested || !ReferenceEquals(m, _model)) return;
                        if (ctx is not null && key == _shotKey) _shotContext = ctx.Fitted;
                        LinesBusy = false; LinesStatus = "";
                        ShowLineWind(rows, barPin, h, shot == "tee");
                    });
                }
            }
            catch (OperationCanceledException) { Dispatcher.UIThread.Post(() => { if (_linesCancel == cancel) LinesBusy = false; }); }
            catch (Exception ex) { Dispatcher.UIThread.Post(() => { LinesBusy = false; LinesStatus = $"Line grading failed: {ex.Message}"; }); }
        });
    }

    static readonly SKColor[] LineInks = [SKColor.Parse("#1F4D30"), SKColor.Parse("#3A6EA5"), SKColor.Parse("#8A4FA3"), SKColor.Parse("#B5473A"), SKColor.Parse("#C28A1A")];

    /// <summary>The hole round the landing area (or the green), each line's best play shown by its finishes and a lettered ring at its aim.</summary>
    static byte[] RenderLinesMap(HoleModel m, LineGrade g, int pin, bool tee)
    {
        var points = new List<(FramePoint, SKColor)>(); var rings = new List<(FramePoint, SKColor)>(); var labels = new List<(FramePoint, string, SKColor)>();
        foreach (var (line, i) in g.Lines.Select((l, i) => (l, i)))
        {
            var ink = LineInks[i % LineInks.Length];
            points.AddRange(line.Best.Finishes.Take(250).Select(f => (f, ink)));
            rings.Add((line.Best.Target, ink));
            labels.Add((line.Best.Target + new FramePoint(6, 4), line.Letter, ink));
        }
        double along = tee ? g.Lines.Count > 0 ? g.Lines.Average(l => l.Best.Target.Along) : m.AimFrame.Along : m.Pins[pin - 1].Frame.Along;
        return HoleMapRenderer.RenderPng(m, new MapView
        {
            PixelsPerYard = tee ? 2.4 : 4, SelectedPin = pin, Overlay = new MapOverlay(points, rings, labels),
            AlongFrom = Math.Max(-10, along - (tee ? 110 : 45)), AlongTo = Math.Min(m.GreenFrame.Along + 35, along + (tee ? 90 : 40)),
        });
    }

    void ShowLines(HoleModel m, LineGrade sel, Dictionary<int, LineGrade> grades, byte[] chart, byte[] map, string playerId, string fromText, bool tee)
    {
        string player = playerId == "power" ? "Power Drive" : "Normal";
        LinesTitle = $"Hole {m.Number} · {m.TeeLabel} · {player} · {sel.Shot.ToLowerInvariant()} {fromText} · pin {sel.Pin} · {sel.Condition}"
            + (tee ? _linesPricing == LinePricing.ThroughHole ? " · priced through the hole" : " · priced by the drive only" : "");
        LinesChart = new Bitmap(new MemoryStream(chart));
        LinesMap = new Bitmap(new MemoryStream(map));
        LinesCount = sel.Lines.Count.ToString();
        LinesHeadline = sel.Lines.Count == 1 ? "line worth taking" : "lines worth taking";
        if (sel.SingleIdealLine)
        {
            LinesFlag = "Single ideal line"; LinesFlagInk = Brush.Parse("#A32D2D"); LinesFlagBack = Brush.Parse("#F6E0DA");
            LinesNote = $"One line, and every other play costs {sel.NextBestCost:0.00} strokes or more.";
        }
        else if (sel.Lines.Count > 1)
        {
            LinesFlag = "Real choice"; LinesFlagInk = Brush.Parse("#1F4D30"); LinesFlagBack = Brush.Parse("#E4EFE6");
            LinesNote = $"{sel.Lines.Count} lines within {LineBands.Good:0.00} strokes of each other" + (sel.NextBestCost is { } nb ? $"; the next play costs {nb:0.00}." : ".");
        }
        else
        {
            LinesFlag = sel.NextBestCost is null ? "Forgiving" : "One line"; LinesFlagInk = Brush.Parse("#56605A"); LinesFlagBack = Brush.Parse("#EEF0EA");
            LinesNote = sel.NextBestCost is { } nb ? $"One line, but the next play is only {nb:0.00} behind: not a single ideal line." : "Every aim tried is within reach of the best: a forgiving spot.";
        }
        if (sel.BestAtEdge) LinesNote += " The best play is at the edge of the aims tried, so the true best may lie further out.";
        LineRows.Clear();
        foreach (var (l, i) in sel.Lines.Select((l, i) => (l, i)))
            LineRows.Add(new LineRowViewModel(l, LineGrading.Describe(l, tee), tee, LineInks[i % LineInks.Length]));
        LinePinRows.Clear();
        foreach (var (pin, g) in grades.OrderBy(kv => kv.Key)) LinePinRows.Add(new LineConditionRowViewModel($"Pin {pin}", g, tee, pin == sel.Pin));
        var ph = _sheet.Rows.Where(r => r.IsPlaceholder && (tee ? r.Id.StartsWith($"player.{playerId}.") || r.Group is "Ground" or "Scoring" : r.Group is "Approach" or "Greens" or "Scoring")).Select(r => r.Label).ToList();
        LinesDepends = ph.Count == 0 ? "" : $"Depends on {ph.Count} estimated values: {string.Join("; ", ph)}.";
        HasLines = true;
        LogLines(sel, tee);
    }

    void ShowLineWind(List<LineGrade> rows, int pin, double mph, bool tee)
    {
        LinesWindTitle = $"Pin {pin} · the game's wind at H ({mph:0} mph{(_sheet["wind.game"].IsPlaceholder ? ", estimated" : "")}) blowing toward each direction";
        LineWindRows.Clear();
        foreach (var g in rows) LineWindRows.Add(new LineConditionRowViewModel(g.Condition.Split(',')[0], g, tee, false));
        HasLineWind = true;
    }

    void LogLines(LineGrade g, bool tee)
    {
        var lines = new List<string> { LinesTitle, $"{g.Lines.Count} {LinesHeadline}. {LinesNote}" };
        lines.AddRange(g.Lines.Select(l => $"{l.Letter}: {LineGrading.Describe(l, tee)} · {l.Best.Expected:0.00} strokes · cost {l.Cost:0.00} ({LineBands.Name(l.Band)})"));
        if (g.SingleIdealLine)
            RecordResult("Lines", $"{g.Shot}, pin {g.Pin}", lines, LinesDepends,
                ($"lines.{(tee ? "tee" : "approach")}.{g.Pin}", $"{g.Shot} to pin {g.Pin} has a single ideal line: {LineGrading.Describe(g.Lines[0], tee)}; every other play costs {g.NextBestCost:0.00} or more.",
                 "Play the line and a couple of the alternatives in playtest: does the game punish the alternatives as hard?"));
        else RecordResult("Lines", $"{g.Shot}, pin {g.Pin}", lines, LinesDepends);
    }
}

/// <summary>One line in the table.</summary>
public sealed class LineRowViewModel(GradedLine l, string what, bool tee, SKColor ink)
{
    public string Letter { get; } = l.Letter;
    public IBrush LetterInk { get; } = new SolidColorBrush(Color.FromRgb(ink.Red, ink.Green, ink.Blue));
    public string What { get; } = what;
    public string Best { get; } = tee ? (Math.Abs(l.Best.Offset.Lat) < 0.5 ? "marker" : $"{Math.Abs(l.Best.Offset.Lat):0} {(l.Best.Offset.Lat < 0 ? "L" : "R")}")
        : $"{l.Best.Offset.Lat:+0;-0;0}, {l.Best.Offset.Along:+0;-0;0}";
    public string Expected { get; } = l.Best.Expected.ToString("0.00");
    public string Cost { get; } = l.Cost.ToString("0.00");
    public string Band { get; } = LineBands.Name(l.Band);
    public IBrush BandInk { get; } = ToBrush(LineChartRenderer.BandInk(l.Band));
    public string Fairway { get; } = tee ? l.Best.Share(Ground.Fairway).ToString("P0") : l.Best.Share(Ground.Green).ToString("P0");
    public string Trouble { get; } = (l.Best.Share(Ground.Bunker) + l.Best.Share(Ground.Water) + l.Best.Share(Ground.Scrub)).ToString("P0");
    static IBrush ToBrush(SKColor c) => new SolidColorBrush(Color.FromRgb(c.Red, c.Green, c.Blue));
}

/// <summary>One condition (a pin, or a wind direction) and what its grade found.</summary>
public sealed class LineConditionRowViewModel(string name, LineGrade g, bool tee, bool selected)
{
    public string Name { get; } = name;
    public string Lines { get; } = g.Lines.Count.ToString();
    public string Best { get; } = g.Lines.Count == 0 ? "—" : LineGrading.Describe(g.Lines[0], tee);
    public string Expected { get; } = g.BestExpected.ToString("0.00");
    public string Flag { get; } = g.SingleIdealLine ? "single ideal line" : g.Lines.Count > 1 ? "real choice" : g.NextBestCost is null ? "forgiving" : "";
    public IBrush FlagInk { get; } = g.SingleIdealLine ? Brush.Parse("#A32D2D") : Brush.Parse("#1F4D30");
    public FontWeight Weight { get; } = selected ? FontWeight.SemiBold : FontWeight.Normal;
}
