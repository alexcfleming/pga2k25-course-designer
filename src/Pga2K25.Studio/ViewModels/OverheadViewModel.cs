using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.CourseFormat;
using Pga2K25.CourseCard;
using Pga2K25.HoleSim;
using Pga2K25.Overhead;
using Pga2K25.View3D;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// Overhead playthrough: one hole or a run of holes, played from straight above on a topographic map in the Field Guide
/// style. The plays are the hole design simulator's (its confirmed assumptions, calm air); the page is one offline file
/// shown in a web view, and Save MP4 films it. The course file is read afresh for every build and never written.
/// </summary>
public partial class OverheadViewModel : ObservableObject
{
    public const string PowerPlayer = "Power Drive", NormalPlayer = "Normal", Widescreen = "Widescreen (1920 × 1080)", Phone = "Phone (1080 × 1920)",
        BestWay = "Best way (A)", SecondWay = "Second way (B)", BackTee = "Back tee", Folder = "Overhead playthroughs";

    static readonly string PageFolder = Path.Combine(Path.GetTempPath(), "CourseDesignerStudio", "Overhead");
    static readonly string SimFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CourseDesignerStudio", "holesim");

    readonly string _coursePath, _outputDir, _credit;
    readonly StrategyCache _cache = new();   // keyed by the file's contents, so a save never reads old plays
    CancellationTokenSource? _buildCancel, _videoCancel;
    string _built = "";   // what the shown page is of, for the video's name

    public OverheadViewModel(string coursePath, string courseName, string outputDir, string credit)
    {
        _coursePath = coursePath; _outputDir = outputDir; _credit = credit; CourseName = courseName;
        try
        {
            var course = CourseFile.Load(coursePath).ReadModel();
            Holes = course.Holes.Select(h => h.Number).Order().ToList();
            Pins = Enumerable.Range(1, Math.Max(1, course.Holes.Select(h => h.Pins.Count).DefaultIfEmpty(1).Max())).ToList();
            // Shortest first in the file; the list reads from the back tee forward.
            _teeSets = CourseBookBuilder.TeeChoices(course, CourseHolesFile.Load(outputDir));
            Tees = [BackTee, .. _teeSets.Take(_teeSets.Count - 1).Reverse()];
            if (Holes.Count == 0) Status = "This course has no holes to play yet.";
            else _firstHole = _lastHole = Holes[0];
        }
        catch (Exception ex) { Status = $"The course couldn't be read: {ex.Message}"; }
        _tee = Tees[0];
    }

    readonly IReadOnlyList<string> _teeSets = [];

    public string CourseName { get; }
    public IReadOnlyList<int> Holes { get; } = [];
    public IReadOnlyList<int> Pins { get; } = [1];
    public IReadOnlyList<string> Tees { get; } = [BackTee];
    public IReadOnlyList<string> Players { get; } = [PowerPlayer, NormalPlayer];
    public IReadOnlyList<string> Shapes { get; } = [Widescreen, Phone];
    public IReadOnlyList<string> Ways { get; } = [BestWay, SecondWay];

    [ObservableProperty] private int _firstHole;
    [ObservableProperty] private int _lastHole;
    [ObservableProperty] private string _tee;
    [ObservableProperty] private int _pin = 1;
    [ObservableProperty] private string _player = PowerPlayer;
    [ObservableProperty] private string _shape = Widescreen;
    [ObservableProperty] private string _way = BestWay;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanBuild), nameof(CanSaveVideo))] private bool _busy;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _summary = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanSaveVideo), nameof(HasPage))] private string? _page;

    public bool HasPage => Page is not null;
    public bool CanBuild => Holes.Count > 0 && !Busy;

    // The run never ends before it starts: moving one end past the other takes the other with it.
    partial void OnFirstHoleChanged(int value) { if (LastHole < value) LastHole = value; }
    partial void OnLastHoleChanged(int value) { if (FirstHole > value) FirstHole = value; }

    /// <summary>Starts the page on the hole the other tools are on, unless a run or a clip is already set up.</summary>
    public void GoToHole(int hole)
    {
        if (Busy || HasPage || FirstHole != LastHole || !Holes.Contains(hole)) return;
        LastHole = Math.Max(LastHole, hole);
        FirstHole = LastHole = hole;
    }

    /// <summary>The choices as the builder takes them, for the holes the course has in the run.</summary>
    public OverheadOptions Options() => new()
    {
        Holes = Holes.Where(h => h >= FirstHole && h <= LastHole).ToList(), Pin = Pin, Player = Player == NormalPlayer ? "normal" : "power",
        TeeIndex = Tee == BackTee ? null : _teeSets.ToList().IndexOf(Tee), Credit = _credit, Names = CourseHolesFile.Load(_outputDir),
    };

    [RelayCommand]
    private void Build()
    {
        if (!CanBuild) return;
        var options = Options(); string tee = Tee, player = Player;
        var cancel = new CancellationTokenSource(); _buildCancel = cancel;
        Busy = true; Page = null; Summary = ""; Status = "Reading the course…"; VideoStatus = ""; VideoFile = null;
        var progress = new Progress<string>(s => { if (Busy && !cancel.IsCancellationRequested) Status = s; });
        Task.Run(() =>
        {
            try
            {
                var stamp = FileStamp.Read(_coursePath); var file = CourseFile.Load(_coursePath); var course = file.ReadModel();
                course.NotWater = NotWaterMarks.Points(_outputDir);
                var sheet = AssumptionSheet.Load(Path.Combine(SimFolder, "assumptions-confirmed.json"));
                var holes = OverheadPlans.Build(course, file.Description, stamp, sheet, options, out var skipped, _cache, SimFolder, progress, cancel.Token);
                string html = OverheadBuilder.Html(course, CourseName, holes, options, progress, cancel.Token);
                string what = $"{OverheadBuilder.HolesText(holes.Select(h => h.Number).ToList())} ({tee}, pin {options.Pin}, {player})";
                string path = Path.Combine(PageFolder, Safe($"{CourseName} - {what}") + $" {DateTime.Now:HHmmss}.html");
                cancel.Token.ThrowIfCancellationRequested();
                OverheadBuilder.Write(path, html);
                Dispatcher.UIThread.Post(() =>
                {
                    if (cancel.IsCancellationRequested) return;
                    _built = what; Busy = false; Page = path; Summary = SummaryOf(holes);
                    Status = skipped.Count == 0 ? "" : $"Left out: {string.Join(" ", skipped.Select(s => $"hole {s.Hole} ({s.Why.TrimEnd('.')})."))}";
                });
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Program.LogCrash(ex);
                Dispatcher.UIThread.Post(() => { if (cancel.IsCancellationRequested) return; Busy = false; Status = $"The playthrough couldn't be made: {ex.Message}"; });
            }
        });
    }

    [RelayCommand]
    private void CancelBuild()
    {
        _buildCancel?.Cancel();
        Busy = false; Status = "Cancelled.";
    }

    /// <summary>The run's best plays in a line: one hole's shots, or a run's strokes against par.</summary>
    static string SummaryOf(IReadOnlyList<OverheadHole> holes)
    {
        if (holes.Count == 1)
            return string.Join("   ", holes[0].Ways.Select(w => $"{w.Letter}: {string.Join(", ", w.Plan.Shots.Select(s => $"{s.Club.ToLowerInvariant()} {s.CarryYards:0}"))}, {w.Plan.ScoreName.ToLowerInvariant()}."));
        return $"{holes.Count} holes, par {holes.Sum(h => h.Par)}: the best way plays them in {holes.Sum(h => h.Ways[0].Plan.Strokes)}, and the simulator expects {holes.Sum(h => h.Ways[0].Plan.Expected):0.0}."
            + (holes.Count(h => h.Ways.Count > 1) is > 0 and var n ? $" {n} {(n == 1 ? "has" : "have")} a second way worth a look." : "");
    }

    /// <summary>Asks the view for something only the page can do: "restart" or "pause".</summary>
    public event Action<string>? PageAsked;

    [RelayCommand] private void Replay() => PageAsked?.Invoke("restart");

    /// <summary>Leaving the section pauses the clip, so its sound doesn't carry on behind another page.</summary>
    public void SetActive(bool active) { if (!active) PageAsked?.Invoke("pause"); }

    [RelayCommand]
    private void OpenInBrowser()
    {
        if (Page is not { } page || !File.Exists(page)) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(page) { UseShellExecute = true }); }
        catch (Exception ex) { Status = $"Couldn't open the browser: {ex.Message}"; }
    }

    // ───────── Save MP4: the shown page, filmed in a hidden browser like the drone playthrough ─────────
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanSaveVideo))] private bool _videoBusy;
    [ObservableProperty] private double _videoPercent;
    [ObservableProperty] private string _videoStatus = "";
    [ObservableProperty] private string? _videoFile;
    public bool CanSaveVideo => Page is not null && !VideoBusy && !Busy;

    /// <summary>The video's file: the products folder's Overhead playthroughs folder, one per run, choices, way and shape.</summary>
    public string VideoPath(string what) => Path.Combine(_outputDir, Folder,
        Safe($"{CourseName} - {char.ToUpperInvariant(what[0])}{what[1..]}{(Way == SecondWay ? " way B" : "")}{(Shape == Phone ? " phone" : "")}") + ".mp4");

    [RelayCommand]
    private void SaveVideo()
    {
        if (!CanSaveVideo || Page is not { } page) return;
        string target = VideoPath(_built); bool phone = Shape == Phone; string query = Way == SecondWay ? "way=1" : "";
        var cancel = new CancellationTokenSource(); _videoCancel = cancel;
        VideoBusy = true; VideoPercent = 0; VideoFile = null; VideoStatus = "Starting the MP4…";
        PageAsked?.Invoke("pause");
        var progress = new Progress<VideoProgress>(p =>
        {
            if (!VideoBusy || cancel.IsCancellationRequested) return;
            VideoPercent = p.Total > 0 ? 100.0 * p.Frames / p.Total : 0; VideoStatus = p.Stage;
        });
        Task.Run(async () =>
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                // The page is laid out as a 1280 × 720 screen or a 540 × 960 phone and drawn larger, so its words stay readable.
                var r = await PlaythroughVideo.ExportAsync(page, target, phone ? 1080 : 1920, phone ? 1920 : 1080, 30, progress, cancel.Token, OverheadBuilder.ClipObject, phone ? 2 : 1.5, query);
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

    [RelayCommand] private void CancelVideo() => _videoCancel?.Cancel();

    [RelayCommand]
    private void ShowVideo()
    {
        if (VideoFile is not { } f || !File.Exists(f)) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{f}\"") { UseShellExecute = true }); }
        catch (Exception ex) { VideoStatus = $"Couldn't open the folder: {ex.Message}"; }
    }

    static string Safe(string s) => string.Concat(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
}
