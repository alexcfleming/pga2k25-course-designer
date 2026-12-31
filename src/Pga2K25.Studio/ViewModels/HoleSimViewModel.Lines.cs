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
/// Strategy › Approach (4.6, its own page called Lines until 8.7): a grid of aims for the approach, each costed against
/// the best play from the same spot and grouped into lines. Graded for every pin in the bar's wind from the yards typed
/// or a spot picked on the Approach map; the winds repeat the bar's pin with the game's wind blowing toward each of its
/// eight directions at H. The tee shot's lines are on Strategy's other two tabs.
/// </summary>
public partial class HoleSimViewModel
{
    public const string StrategyApproachStep = "Strategy approach";
    public bool IsStrategyApproach => Step == StrategyApproachStep;

    CancellationTokenSource? _linesCancel;
    Dictionary<int, LineGrade> _lineGrades = [];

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
        LinesFromVisible = _linesPick is null;
        LinesPickText = _linesPick is { } lp && _model is { } lm
            ? $"From the spot picked on the map: {Describe(lm, lp.Pin, lp.Where)}. Every pin is graded from this same spot." : "";
    }

    void ClearLines()
    {
        _linesCancel?.Cancel();
        _lineGrades = [];
        HasLines = false; HasLineWind = false; LineRows.Clear(); LinePinRows.Clear(); LineWindRows.Clear(); LinesChart = null; LinesMap = null; LinesStatus = "";
    }

    (FramePoint From, string FromText)? LinesSpot(HoleModel m, int pin)
    {
        if (_linesPick is { } lp) return (lp.Where, $"from the spot picked on the map ({Describe(m, pin, lp.Where)})");
        if (!double.TryParse(LinesYards, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) || y < 20 || y > 400) return null;
        return (ApproachSetup.SpotOnRoute(m, pin, y), $"from {y:0} yds on the line of play");
    }

    [RelayCommand] private void GradeLines() => StartLines(sweep: false);
    [RelayCommand] private void GradeLinesWind() => StartLines(sweep: true);

    void StartLines(bool sweep)
    {
        if (_model is null) return;
        if (_greenSurface is null) { LinesStatus = "The green is still building; try again in a moment."; return; }
        var m = _model; var green = _greenSurface; var terrain = CurrentTerrain(); var sheet = _sheet; double stimp = StimpNow;
        string playerId = _player; int barPin = _pin;
        if (LinesSpot(m, barPin) is not { } spot0) { LinesStatus = "Type the yards to the pin (20 to 400)."; return; }
        string key = ShotKey(); var wind = HoleWindFor(m);
        if (key != _shotKey) { _shotContext = null; _shotKey = key; }
        var baseCtx = _shotContext; var putts = _puttingMaps.ToList();
        string cond = wind.IsCalm ? "calm" : wind.Setting.Label;
        double h = sheet.GameWindMph("H");
        _sheet.SavePriors(_priorsPath);
        _linesCancel?.Cancel();
        var cancel = new CancellationTokenSource(); _linesCancel = cancel;
        bool pins = !sweep || !HasLines;   // the winds show under the pins' result, so the first run of either makes that too
        LinesBusy = true; LinesStatus = "Getting ready…";
        var progress = new Progress<string>(s => { if (!cancel.IsCancellationRequested) LinesStatus = s; });
        IProgress<string> report = progress;
        Task.Run(() =>
        {
            try
            {
                var (fitted, fit) = ContextNow(m, green, terrain?.Model, sheet, stimp, baseCtx, putts, progress, cancel.Token, wind);
                var ctx = fitted.ForPlayer(sheet, playerId);
                LineGrade Grade(int pin, ShotWind w, string condition) =>
                    LineGrading.Approach(ReferenceEquals(w, wind) ? ctx : ctx.WithWind(w), LinesSpot(m, pin)!.Value.From, pin, fromTee: false, condition, cancel: cancel.Token);
                if (pins)
                {
                    var grades = new Dictionary<int, LineGrade>();
                    foreach (var p in m.Pins)
                    {
                        cancel.Token.ThrowIfCancellationRequested();
                        report.Report($"Grading pin {p.Number} of {m.Pins.Count}…");
                        grades[p.Number] = Grade(p.Number, wind, cond);
                    }
                    var sel = grades[barPin];
                    var chart = LineChartRenderer.RenderPng(sel);
                    var map = RenderLinesMap(m, sel, barPin, tee: false);
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (cancel.IsCancellationRequested || !ReferenceEquals(m, _model)) return;
                        if (key == _shotKey) _shotContext = ctx.Fitted;
                        if (fit is not null) _golferFit = fit;
                        if (!sweep) { LinesBusy = false; LinesStatus = ""; }
                        _lineGrades = grades;
                        ShowLines(m, sel, grades, chart, map, playerId, spot0.FromText);
                    });
                }
                if (sweep)
                {
                    var rows = new List<LineGrade>();
                    foreach (var w in LineGrading.GameWindSweep(h, "H"))
                    {
                        cancel.Token.ThrowIfCancellationRequested();
                        report.Report($"Wind {w.Label}…");
                        rows.Add(Grade(barPin, new ShotWind(w, m.Frame, sheet.WindEffect()), w.Label));
                    }
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (cancel.IsCancellationRequested || !ReferenceEquals(m, _model)) return;
                        if (key == _shotKey) _shotContext = ctx.Fitted;
                        LinesBusy = false; LinesStatus = "";
                        ShowLineWind(rows, barPin, h);
                    });
                }
            }
            catch (OperationCanceledException) { Dispatcher.UIThread.Post(() => { if (_linesCancel == cancel) LinesBusy = false; }); }
            catch (Exception ex) { Dispatcher.UIThread.Post(() => { LinesBusy = false; LinesStatus = $"Grading the approach failed: {ex.Message}"; }); }
        });
    }

    /// <summary>The hole round the landing area (or the green), each line's best play shown by its finishes and a lettered ring at its aim.</summary>
    static byte[] RenderLinesMap(HoleModel m, LineGrade g, int pin, bool tee)
    {
        var points = new List<(FramePoint, SKColor)>(); var rings = new List<(FramePoint, SKColor)>(); var labels = new List<(FramePoint, string, SKColor)>();
        foreach (var (line, i) in g.Lines.Select((l, i) => (l, i)))
        {
            var ink = StrategyMapRenderer.LineColours[i % StrategyMapRenderer.LineColours.Length];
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

    void ShowLines(HoleModel m, LineGrade sel, Dictionary<int, LineGrade> grades, byte[] chart, byte[] map, string playerId, string fromText)
    {
        string player = playerId == "power" ? "Power Drive" : "Normal";
        LinesTitle = $"Hole {m.Number} · {m.TeeLabel} · {player} · {sel.Shot.ToLowerInvariant()} {fromText} · pin {sel.Pin} · {sel.Condition}";
        LinesChart = new Bitmap(new MemoryStream(chart));
        LinesMap = new Bitmap(new MemoryStream(map));
        LinesCount = sel.Lines.Count.ToString();
        LinesHeadline = sel.Lines.Count == 1 ? "line worth taking" : "lines worth taking";
        (LinesFlag, LinesFlagInk, LinesFlagBack) = sel.SingleIdealLine ? ("Single ideal line", Brush.Parse("#A32D2D"), Brush.Parse("#F6E0DA"))
            : sel.Lines.Count > 1 ? ("Real choice", Brush.Parse("#1F4D30"), Brush.Parse("#E4EFE6"))
            : (sel.NextBestCost is null ? "Forgiving" : "One line", Brush.Parse("#56605A"), Brush.Parse("#EEF0EA"));
        LinesNote = NoteOnLines(sel);
        LineRows.Clear();
        foreach (var (l, i) in sel.Lines.Select((l, i) => (l, i)))
            LineRows.Add(new LineRowViewModel(l, LineGrading.Describe(l, tee: false), StrategyMapRenderer.LineColours[i % StrategyMapRenderer.LineColours.Length]));
        LinePinRows.Clear();
        foreach (var (pin, g) in grades.OrderBy(kv => kv.Key)) LinePinRows.Add(new LineConditionRowViewModel($"Pin {pin}", g, pin == sel.Pin));
        var ph = _sheet.Rows.Where(r => r.IsPlaceholder && (r.Group is "Approach" or "Greens" or "Scoring")).Select(r => r.Label).ToList();
        LinesDepends = ph.Count == 0 ? "" : $"Depends on {ph.Count} estimated values: {string.Join("; ", ph)}.";
        HasLines = true;
        LogLines(sel);
    }

    void ShowLineWind(List<LineGrade> rows, int pin, double mph)
    {
        LinesWindTitle = $"Pin {pin} · the game's wind at H ({mph:0} mph{(_sheet["wind.game"].IsPlaceholder ? ", estimated" : "")}) blowing toward each direction";
        LineWindRows.Clear();
        foreach (var g in rows) LineWindRows.Add(new LineConditionRowViewModel(g.Condition.Split(',')[0], g, false));
        HasLineWind = true;
    }

    /// <summary>How many lines a grade found and how far behind the next play is, in a sentence or two.</summary>
    static string NoteOnLines(LineGrade g)
    {
        string note = g.SingleIdealLine ? $"One line, and every other play costs {g.NextBestCost:0.00} strokes or more."
            : g.Lines.Count > 1 ? $"{g.Lines.Count} lines within {LineBands.Good:0.00} strokes of each other" + (g.NextBestCost is { } next ? $"; the next play costs {next:0.00}." : ".")
            : g.NextBestCost is { } nb ? $"One line, but the next play is only {nb:0.00} behind: not a single ideal line."
            : "Every aim tried is within reach of the best: a forgiving spot.";
        return note + (g.BestAtEdge ? " The best play is at the edge of the aims tried, so the true best may lie further out." : "");
    }

    void LogLines(LineGrade g)
    {
        var lines = new List<string> { LinesTitle, $"{g.Lines.Count} {LinesHeadline}. {LinesNote}" };
        lines.AddRange(g.Lines.Select(l => $"{l.Letter}: {LineGrading.Describe(l, tee: false)} · {l.Best.Expected:0.00} strokes · cost {l.Cost:0.00} ({LineBands.Name(l.Band)})"));
        if (g.SingleIdealLine)
            RecordResult("Strategy, approach", $"{g.Shot}, pin {g.Pin}", lines, LinesDepends,
                ($"lines.approach.{g.Pin}", $"{g.Shot} to pin {g.Pin} has a single ideal line: {LineGrading.Describe(g.Lines[0], tee: false)}; every other play costs {g.NextBestCost:0.00} or more.",
                 "Play the line and a couple of the alternatives in playtest: does the game punish the alternatives as hard?"));
        else RecordResult("Strategy, approach", $"{g.Shot}, pin {g.Pin}", lines, LinesDepends);
    }
}

/// <summary>One approach line in the table.</summary>
public sealed class LineRowViewModel(GradedLine l, string what, SKColor ink)
{
    public string Letter { get; } = l.Letter;
    public IBrush LetterInk { get; } = ToBrush(ink);
    public string What { get; } = what;
    public string Best { get; } = BestAim(l, tee: false);
    public string Expected { get; } = l.Best.Expected.ToString("0.00");
    public string Cost { get; } = l.Cost.ToString("0.00");
    public string Band { get; } = LineBands.Name(l.Band);
    public IBrush BandInk { get; } = ToBrush(LineChartRenderer.BandInk(l.Band));
    public string OnGreen { get; } = l.Best.Share(Ground.Green).ToString("P0");
    public string Trouble { get; } = TroubleShare(l);

    /// <summary>A line's best aim: yards left or right of the aim marker off the tee, across and along from the pin on an approach.</summary>
    public static string BestAim(GradedLine l, bool tee) => tee
        ? Math.Abs(l.Best.Offset.Lat) < 0.5 ? "marker" : $"{Math.Abs(l.Best.Offset.Lat):0} {(l.Best.Offset.Lat < 0 ? "L" : "R")}"
        : $"{l.Best.Offset.Lat:+0;-0;0}, {l.Best.Offset.Along:+0;-0;0}";
    public static string TroubleShare(GradedLine l) => (l.Best.Share(Ground.Bunker) + l.Best.Share(Ground.Water) + l.Best.Share(Ground.Scrub)).ToString("P0");
    static IBrush ToBrush(SKColor c) => new SolidColorBrush(Color.FromRgb(c.Red, c.Green, c.Blue));
}

/// <summary>One condition (a pin, or a wind direction) and what its approach grade found.</summary>
public sealed class LineConditionRowViewModel(string name, LineGrade g, bool selected)
{
    public string Name { get; } = name;
    public string Lines { get; } = g.Lines.Count.ToString();
    public string Best { get; } = g.Lines.Count == 0 ? "—" : LineGrading.Describe(g.Lines[0], tee: false);
    public string Expected { get; } = g.BestExpected.ToString("0.00");
    public string Flag { get; } = g.SingleIdealLine ? "single ideal line" : g.Lines.Count > 1 ? "real choice" : g.NextBestCost is null ? "forgiving" : "";
    public IBrush FlagInk { get; } = g.SingleIdealLine ? Brush.Parse("#A32D2D") : Brush.Parse("#1F4D30");
    public FontWeight Weight { get; } = selected ? FontWeight.SemiBold : FontWeight.Normal;
}
