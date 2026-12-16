using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.HoleSim;
using Pga2K25.View3D;
using Pga2K25.YardageBook;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// Hole › Drone playthrough (6.0): the Strategy tab's best plan for the bar's hole, tee, pin, player and wind, played
/// once with the simulator's own shots and filmed in 3D: a drone chases each shot's tracer, peels off to watch it land,
/// then drops to the green for two putts rolled over its slopes. The page is the 3D view's, built for the one hole at a
/// finer grid (sharper contours and edges); the clip starts as soon as it's ready. Plans and pages are kept per bar
/// state for the session, and the strategy cell comes from the Strategy tab's cache when it's there.
/// </summary>
public partial class HoleSimViewModel
{
    public const string DroneStep = "Drone playthrough";
    public bool IsDrone => Step == DroneStep;

    static readonly string PlaythroughFolder = Path.Combine(Path.GetTempPath(), "CourseDesignerStudio", "3D view");
    readonly Dictionary<string, (string Page, PlaythroughPlan Plan)> _drones = [];
    CancellationTokenSource? _droneCancel;
    string? _droneKey;

    [ObservableProperty] private bool _droneBusy;
    [ObservableProperty] private string _droneStatus = "";
    [ObservableProperty] private string _droneTitle = "";
    [ObservableProperty] private string _droneSummary = "";
    [ObservableProperty] private string? _dronePage;

    /// <summary>Raised when the shown page should play from the start again (the view asks the page).</summary>
    public event Action? DroneReplayRequested;

    void RefreshDrone()
    {
        if (_model is null) return;
        string key = StrategyBarKey();
        if (key == _droneKey && (DronePage is not null || DroneBusy)) return;
        if (_drones.TryGetValue(key, out var done)) { ShowDrone(key, done.Page, done.Plan); return; }
        StartDrone(key);
    }

    [RelayCommand] private void ReplayDrone() => DroneReplayRequested?.Invoke();

    [RelayCommand]
    private void OpenDroneInBrowser()
    {
        if (DronePage is not { } page || !File.Exists(page)) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(page) { UseShellExecute = true }); }
        catch (Exception ex) { DroneStatus = $"Couldn't open the browser: {ex.Message}"; }
    }

    // ───────── Save MP4 (6.0): one hole at a time, in a hidden browser that closes when it's done ─────────
    CancellationTokenSource? _videoCancel;
    [ObservableProperty] private bool _videoBusy;
    [ObservableProperty] private double _videoPercent;
    [ObservableProperty] private string _videoStatus = "";
    [ObservableProperty] private string? _videoFile;
    public bool CanSaveVideo => DronePage is not null && !VideoBusy && !DroneBusy;
    partial void OnDronePageChanged(string? value) => OnPropertyChanged(nameof(CanSaveVideo));
    partial void OnDroneBusyChanged(bool value) => OnPropertyChanged(nameof(CanSaveVideo));
    partial void OnVideoBusyChanged(bool value) => OnPropertyChanged(nameof(CanSaveVideo));

    /// <summary>The clip's file for this plan: the products folder's Drone playthroughs folder, one file per hole and bar state.</summary>
    string VideoPathFor(PlaythroughPlan plan) => Path.Combine(_outputDir, "Drone playthroughs",
        Safe($"{CourseName} - Hole {plan.Hole} drone playthrough ({plan.Tee}, pin {plan.Pin}, {plan.Player}, {plan.Condition})") + ".mp4");

    [RelayCommand]
    private void SaveDroneVideo()
    {
        if (!CanSaveVideo || _droneKey is null || !_drones.TryGetValue(_droneKey, out var drone)) return;
        string target = VideoPathFor(drone.Plan), page = drone.Page;
        var cancel = new CancellationTokenSource(); _videoCancel = cancel;
        VideoBusy = true; VideoPercent = 0; VideoFile = null; VideoStatus = $"Saving hole {drone.Plan.Hole} as an MP4…";
        var progress = new Progress<VideoProgress>(pr =>
        {
            if (cancel.IsCancellationRequested) return;
            VideoPercent = pr.Total > 0 ? 100.0 * pr.Frames / pr.Total : 0;
            VideoStatus = pr.Total > 0 ? $"Saving hole {drone.Plan.Hole}: {pr.Stage.ToLowerInvariant()}" : pr.Stage;
        });
        Task.Run(async () =>
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                var r = await PlaythroughVideo.ExportAsync(page, target, progress: progress, cancel: cancel.Token);
                Dispatcher.UIThread.Post(() =>
                {
                    VideoBusy = false; VideoPercent = 100; VideoFile = r.Path;
                    VideoStatus = $"Saved {Path.GetFileName(r.Path)}: {r.Width} × {r.Height}, {r.Frames / (double)r.Fps:0} s{(r.HasSound ? " with sound" : ", no sound (this computer couldn't encode it)")}, {r.Bytes / 1024.0 / 1024:0} MB, made in {r.Took.TotalSeconds:0} s.";
                });
            }
            catch (OperationCanceledException) { Dispatcher.UIThread.Post(() => { VideoBusy = false; VideoPercent = 0; VideoStatus = "MP4 cancelled; nothing was saved."; }); }
            catch (Exception ex)
            {
                Program.LogCrash(ex);
                Dispatcher.UIThread.Post(() => { VideoBusy = false; VideoPercent = 0; VideoStatus = $"The MP4 couldn't be made: {ex.Message}"; });
            }
        });
    }

    [RelayCommand] private void CancelDroneVideo() => _videoCancel?.Cancel();

    [RelayCommand]
    private void ShowDroneVideo()
    {
        if (VideoFile is not { } f || !File.Exists(f)) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{f}\"") { UseShellExecute = true }); }
        catch (Exception ex) { VideoStatus = $"Couldn't open the folder: {ex.Message}"; }
    }

    void ClearDrone()
    {
        _droneCancel?.Cancel();
        _drones.Clear(); _droneKey = null;
        DroneBusy = false; DroneStatus = ""; DroneTitle = ""; DroneSummary = ""; DronePage = null;
    }

    void StartDrone(string key)
    {
        if (_model is null || _course is null || _desc is null || _layers is null || _stamp is null) return;
        if (HasNewSave) { DroneStatus = "A newer save is waiting: reload it (or choose Not now) before filming."; return; }
        if (_greenSurface is null || _greenTerrain is null) { DroneStatus = "The green is still building; filming starts when it's ready."; DronePage = null; return; }
        var m = _model; var green = _greenSurface; var terrain = CurrentTerrain(); var sheet = _sheet; double stimp = StimpNow;
        var course = _course; var stamp = _stamp; string playerId = _player; int barPin = _pin;
        string shotKey = ShotKey(); var wind = HoleWindFor(m);
        if (shotKey != _shotKey) { _shotContext = null; _shotKey = shotKey; }
        var baseCtx = _shotContext; var putts = _puttingMaps.ToList();
        var settings = RunSettingsNow with { SamplesPerAim = Math.Min(RunSettingsNow.SamplesPerAim, 1500) };
        var cached = _strategyCellKey == key ? _strategyCell : null;
        var cache = _strategyCache; string name = CourseName; string outputDir = _outputDir;
        _droneCancel?.Cancel();
        var cancel = new CancellationTokenSource(); _droneCancel = cancel;
        _droneKey = key; DronePage = null;
        DroneBusy = true; DroneStatus = "Getting ready…"; DroneTitle = ""; DroneSummary = "";
        var progress = new Progress<string>(s => { if (!cancel.IsCancellationRequested) DroneStatus = s; });
        IProgress<string> report = progress;
        Task.Run(() =>
        {
            try
            {
                var (ctx, fit) = ContextNow(m, green, terrain?.Model, sheet, stimp, baseCtx, putts, progress, cancel.Token, wind);
                var h = new StrategyHole { Model = m, Context = ctx, Sheet = sheet, Ground = ctx.Ground, Terrain = terrain };
                var bar = new StrategyCondition("bar", $"{(playerId == "power" ? "Power" : "Normal")} · {m.Tee.Name} · {(wind.IsCalm ? "calm" : wind.Setting.Label)}", playerId, m.TeeIndex, wind.Setting);
                StrategyCell cell;
                if (cached is not null) cell = cached;
                else
                {
                    report.Report($"Finding the best plan for pin {barPin}…");
                    cell = StrategyAnalysis.Sweep(m.Number, sheet, _ => h, [barPin], [bar], settings, cache, stamp.Sha256, null, cancel.Token)[0];
                }
                report.Report("Playing the plan…");
                var plan = Playthrough.Plan(h, cell, cancel.Token);
                cancel.Token.ThrowIfCancellationRequested();
                report.Report($"Building hole {m.Number} in 3D…");
                course.NotWater = Pga2K25.CourseFormat.NotWaterMarks.Points(outputDir);
                var must = plan.Shots.SelectMany(s => new[] { s.From, s.Land, s.Finish });
                string html = PlaythroughBuilder.Html(course, m.Number, Playthrough.Json(plan, name), must, name);
                cancel.Token.ThrowIfCancellationRequested();
                string file = Path.Combine(PlaythroughFolder, $"{Safe(name)} - hole {m.Number} drone playthrough - {Math.Abs(key.GetHashCode()):x8}.html");
                PlaythroughBuilder.Write(file, html);
                Dispatcher.UIThread.Post(() =>
                {
                    if (cancel.IsCancellationRequested || !ReferenceEquals(m, _model)) return;
                    if (shotKey == _shotKey) _shotContext = ctx;
                    if (fit is not null) _golferFit = fit;
                    _drones[key] = (file, plan);
                    DroneBusy = false; DroneStatus = "";
                    ShowDrone(key, file, plan);
                });
            }
            catch (OperationCanceledException) { Dispatcher.UIThread.Post(() => { if (_droneCancel == cancel) DroneBusy = false; }); }
            catch (Exception ex)
            {
                Program.LogCrash(ex);
                Dispatcher.UIThread.Post(() => { if (_droneCancel != cancel) return; DroneBusy = false; DroneStatus = $"The playthrough couldn't be made: {ex.Message}"; });
            }
        });
    }

    void ShowDrone(string key, string page, PlaythroughPlan plan)
    {
        _droneKey = key;
        DroneTitle = $"Hole {plan.Hole} · par {plan.Par} · {plan.Tee} {plan.TeeYards} yds · pin {plan.Pin} · {plan.Player} · {plan.Condition} · plays {plan.ScoreName.ToLowerInvariant()}, {plan.Strokes} strokes";
        DroneSummary = string.Join("  ·  ", plan.Shots.Select(s => $"{s.Kind}: {s.Club}, {s.CarryYards:0} carry, {s.TotalYards:0} total")
            .Concat(plan.Putts.Count > 0 ? [$"{plan.Putts.Count} putt{(plan.Putts.Count == 1 ? "" : "s")}: {string.Join(", then ", plan.Putts.Select(p => p.Feet < 3 ? $"{p.Feet:0.0} ft" : $"{p.Feet:0} ft"))}"] : []))
            + $". The sim expects {plan.Expected:0.00} from this tee.";
        DronePage = page;
    }

    static string Safe(string s) => string.Concat(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
}
