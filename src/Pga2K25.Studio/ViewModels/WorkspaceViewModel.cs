using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.CourseFormat;
using Pga2K25.Studio.Services;
using Pga2K25.TerrainMap;
using SkiaSharp;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// One course: a live terrain map (rendered by the same code as the printed map), the selected hole's
/// figures against any in-game measurements, and the products with build / open actions.
/// </summary>
public partial class WorkspaceViewModel : ObservableObject
{
    /// <summary>Viewer resolution. The survey's contour thinning depends on it, so survey and render share it.</summary>
    const double ViewerPixelsPerMetre = 2;

    readonly MainViewModel _main;
    public CourseEntry Entry { get; }
    StudioSettings Settings => _main.Settings;

    TerrainSurvey? _survey;
    TerrainMapRenderer? _renderer;
    SKRect _mapRect;
    Pga2K25.Maps.MapProjection? _projection;
    List<MeasuredLeg> _measured = [];   // typed in, saved in Measurements.csv
    List<MeasuredLeg> _fileLegs = [];   // read from the measure lines saved in the course file
    List<MeasuredLine> _fileLines = []; // the file's other measure-line legs, off the route markers

    /// <summary>The readings in use: the course file's legs, and the typed ones it doesn't replace.</summary>
    List<MeasuredLeg> AllMeasured => Measurements.Combine(_fileLegs, _measured);
    int _selectedHole;

    [ObservableProperty] private Bitmap? _mapImage;
    [ObservableProperty] private bool _loading = true;
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private string _status = "Rebuilding the terrain from the course's brushes…";
    [ObservableProperty] private string _hoverText = "Hover over the map for ground height and slope";
    [ObservableProperty] private string _shading = "Relief";
    [ObservableProperty] private bool _showSurfaces = true;
    [ObservableProperty] private bool _showGrid = true;
    [ObservableProperty] private bool _showHilltops = true;
    [ObservableProperty] private string _modelCheck = "";
    [ObservableProperty] private bool _hasModelCheck;
    [ObservableProperty] private string _seaText = "";

    // Selected hole.
    [ObservableProperty] private bool _hasHole;
    [ObservableProperty] private string _holeTitle = "";
    [ObservableProperty] private string _holeParYards = "";
    /// <summary>A warning when the plot's pre-made hills are on (hillsHeight): the map can't show that ground.</summary>
    [ObservableProperty] private string _premadeHillsText = "";
    [ObservableProperty] private string _teeFeet = "";
    [ObservableProperty] private string _greenFeet = "";
    [ObservableProperty] private string _changeFeet = "";
    [ObservableProperty] private string _siteText = "";
    [ObservableProperty] private double _tiltBarWidth;
    [ObservableProperty] private IBrush _tiltBarBrush = Brush.Parse("#2D6A42");
    [ObservableProperty] private bool _hasLegs;

    public ObservableCollection<HoleButtonViewModel> Holes { get; } = [];
    public ObservableCollection<LegRowViewModel> Legs { get; } = [];

    /// <summary>Ponds and creeks the selected hole plays over or beside.</summary>
    public ObservableCollection<WaterRowViewModel> WaterRows { get; } = [];
    [ObservableProperty] private bool _hasWater;
    public ObservableCollection<string> Log { get; } = [];
    public IReadOnlyList<string> Shadings { get; } = ["Relief", "Slope", "Plain"];

    public string CourseName => Entry.Name;
    public string CourseMeta => Entry.Holes == 0 ? "Blank plot · no holes yet" : $"{Entry.Holes} holes · par {Entry.Par} · {Entry.Yards:N0} yds";

    /// <summary>Raised to centre the viewer on a page point (bitmap pixels).</summary>
    public event Action<Point>? CentreOn;

    public WorkspaceViewModel(MainViewModel main, CourseEntry entry)
    {
        _main = main;
        Entry = entry;
        InitProductFolder();
        RefreshProducts();
        InitSections();
        LoadTerrainOptions();
        WatchOptions();
        LoadLayerSettings();
        LoadNotes();
        LoadNotWater();
        LoadRoutingTest();
        LoadTeeView();
        LoadSketches();
        Task.Run(() => { WatchSave(); LoadSurvey(); });
    }

    /// <summary>Opens on a page and hole (after a refresh, the ones it was on).</summary>
    public void OpenAt(string section, int hole)
    {
        _selectedHole = hole;
        if (section != Section) Section = section;
    }

    /// <summary>The course's saved terrain options at the viewer's resolution.</summary>
    TerrainMapOptions ViewerOptions() => Terrain.ToOptions(Settings.Credit, ViewerPixelsPerMetre) with
    {
        Planting = Terrain.ShowPlanting ? Terrain.PlantingLayers : PlantingLayers.None,
    };

    void LoadSurvey()
    {
        try
        {
            var course = CourseFile.Load(Entry.Path).ReadModel(OutputFolder);
            // Hilltops are always surveyed; the layer toggle only decides whether they are drawn.
            var survey = TerrainSurvey.Build(course, ViewerOptions() with { ShowSummits = true });
            _measured = Measurements.Load(Measurements.PathIn(OutputFolder));
            var fileLegs = Measurements.FromCourse(course);
            var fileLines = Measurements.OtherLegs(course);
            var look = SurfacesSummary.Build(course);
            Dispatcher.UIThread.Post(() =>
            {
                _survey = survey;
                _fileLegs = fileLegs;
                _fileLines = fileLines;
                RefreshView3D();
                // The Surfaces card is a side panel: a fault there is logged and must not stop the map drawing.
                try { ApplySurfaces(look); }
                catch (Exception ex) { Program.LogCrash(ex); }
                HasInlandWater = survey.InlandWater is not null || _notWater.Count > 0;
                RebuildNotWaterRows();
                RebuildRoutingRows();
                RebuildPlanting();
                SetSheetLayouts(survey);
                SeaText = survey.SeaLevelMetres is null ? "No sea on the sheet" : "Elevations above sea level";
                PremadeHillsText = course.HasPremadeHills
                    ? $"Pre-made hills {course.HillsHeightMetres * 3.2808399:0} ft: not on this map"
                    : "";
                Holes.Clear();
                foreach (var h in survey.Holes)
                    Holes.Add(new HoleButtonViewModel(h.Hole.Number, n => SelectHole(n, centre: true)));
                UpdateModelCheck();
                HoleNumbers.Clear();
                foreach (var h in survey.Holes) HoleNumbers.Add(h.Hole.Number);
                NewHole = HoleNumbers.FirstOrDefault() is int first and > 0 ? first : null;
                RebuildMeasurementRows();
                LoadReview();
                Status = $"{survey.Contours.Count:N0} contour lines every {survey.IntervalFeet:0.##} ft";
                Render();
                int keep = Holes.Any(h => h.Number == _selectedHole) ? _selectedHole : Holes.FirstOrDefault()?.Number ?? 0;
                if (keep > 0) SelectHole(keep, centre: false);
                if (survey.Holes.Count == 0) { _checksFailed = true; RefreshNextSteps(); }
                else if (Stage == CourseStage.Labels[0]) OpenReadiness();   // the home page says how many checks are open
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() => { Loading = false; Status = $"Could not read the course: {ex.Message}"; _checksFailed = true; RefreshNextSteps(); });
        }
    }

    /// <summary>The live map in two layers: the ground is drawn again only when it looks different, the lines each time.</summary>
    [ObservableProperty] private MapOverlay? _mapLines;
    /// <summary>A small picture of the course for the home page: ground, lines and all, without the sheet's margins.</summary>
    [ObservableProperty] private Bitmap? _homeMap;
    (TerrainSurvey Survey, TerrainMapOptions Look)? _groundDrawn;
    int _renderAsk;

    void Render()
    {
        if (_survey is null) return;
        var survey = _survey;
        var options = ViewerOptions();
        // What the ground picture shows: with these the same, only the lines over it are new.
        var look = options with { ShowSummits = false, GridYards = 0, Planting = options.Planting };
        bool ground = _groundDrawn is not { } was || was.Survey != survey || was.Look != look;
        int ask = ++_renderAsk;
        Loading = true;
        Task.Run(() =>
        {
            var renderer = new TerrainMapRenderer(options);
            var size = renderer.PageSize(survey);
            var (map, projection) = renderer.MapFrame(survey);
            var bitmap = ground ? DrawGround(renderer, survey, size) : null;
            var home = ground ? DrawHome(renderer, survey, map) : null;
            Dispatcher.UIThread.Post(() =>
            {
                if (ask != _renderAsk) return;   // a later look is on its way
                _renderer = renderer;
                _mapRect = map;
                _projection = projection;
                if (bitmap is not null)
                {
                    _groundDrawn = (survey, look);
                    MapImage = bitmap;
                    HomeMap = home;
                }
                MapLines = new MapOverlay(renderer, survey);
                Loading = false;
                LayersChanged?.Invoke();
            });
        });
    }

    static Bitmap DrawGround(TerrainMapRenderer renderer, TerrainSurvey survey, SKSizeI size)
    {
        var bitmap = new WriteableBitmap(new PixelSize(size.Width, size.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var fb = bitmap.Lock();
        using var surface = SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul), fb.Address, fb.RowBytes);
        renderer.DrawGround(surface.Canvas, survey);
        return bitmap;
    }

    static Bitmap DrawHome(TerrainMapRenderer renderer, TerrainSurvey survey, SKRect map)
    {
        const int Width = 480;
        float scale = Width / map.Width;
        var size = new PixelSize(Width, Math.Max(1, (int)(map.Height * scale)));
        var bitmap = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var fb = bitmap.Lock();
        using var surface = SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul), fb.Address, fb.RowBytes);
        surface.Canvas.Scale(scale);
        surface.Canvas.Translate(-map.Left, -map.Top);
        renderer.Draw(surface.Canvas, survey);
        return bitmap;
    }

    partial void OnHoleViewChanged(bool value) { OnPropertyChanged(nameof(MapView)); SketchViewsNow(); }
    partial void OnShadingChanged(string value) { SaveToolbar(); Render(); }
    partial void OnShowSurfacesChanged(bool value) { SaveToolbar(); Render(); }
    partial void OnShowGridChanged(bool value) { SaveToolbar(); Render(); }
    partial void OnShowHilltopsChanged(bool value) { SaveToolbar(); Render(); }

    /// <summary>Ground height, slope and grid square under a bitmap pixel.</summary>
    public void Hover(Point px)
    {
        if (_survey is null || _projection is null || _renderer is null) return;
        var p = new SKPoint((float)px.X, (float)px.Y);
        if (!_mapRect.Contains(p)) { HoverText = "Off the map"; return; }
        var w = _projection.Unmap(p);
        string grid = _renderer.GridReference(_survey, p) is { } g ? $" · {g}" : "";
        HoverText = (PlacingNote ? "Click to pin the note · " : DrawingShape ? "Click round the edge · " : PlacingTeeMark is { } mark ? $"Click for {TeeMarkText(mark)} · " : _routingTool > 0 ? $"Par {_routingTool}: press at the tee, drag to aim · " : "") + $"{_survey.Feet(w):0} ft · slope {_survey.SlopePct(w):0.0} %{grid}";
    }

    void SelectHole(int number, bool centre)
    {
        if (_survey?.Holes.FirstOrDefault(h => h.Hole.Number == number) is not { } h) return;
        _selectedHole = number;
        if (centre && View3D) View3DHoleRequested?.Invoke(number);
        foreach (var b in Holes) b.IsSelected = b.Number == number;
        HasHole = true;
        HoleTitle = $"Hole {number}";
        HoleParYards = $"Par {h.Hole.Par} · {h.Yards} yds";
        TeeFeet = $"{h.TeeFeet:0} ft";
        GreenFeet = $"{h.GreenFeet:0} ft";
        ChangeFeet = Math.Abs(h.ChangeFeet) < 0.5 ? "level" : $"{(h.ChangeFeet > 0 ? "+" : "−")}{Math.Abs(h.ChangeFeet):0} ft";
        OnPropertyChanged(nameof(HoleLine));
        SiteText = $"{h.GreenSiteGradePct:0.0} % tilt · ±{h.GreenSiteReliefFeet:0.0} ft";
        TiltBarWidth = Math.Min(1, h.GreenSiteGradePct / 15) * 240;
        TiltBarBrush = Brush.Parse(h.GreenSiteGradePct > 8 ? "#B87514" : "#2D6A42");

        Legs.Clear();
        // The file's own route waypoints: readings are taken from the route's tee marker, not necessarily the back tee.
        var r = h.Hole.Route;
        foreach (var m in AllMeasured.Where(m => m.Hole == number))
        {
            var (a, b) = m.TeeToAim ? (r[0], r[1]) : (r[^2], r[^1]);
            double model = _survey.Feet(b) - _survey.Feet(a);
            Legs.Add(new LegRowViewModel((m.TeeToAim ? "Tee → aim · " : "Aim → green · ") + $"{m.Yards} yd", m.Feet, model));
        }
        _holeLines = _fileLines.Where(l => l.Hole == number).Select(l => (l.Yards, l.Feet, Model: _survey.Feet(l.To) - _survey.Feet(l.From))).ToList();
        ShowLines(all: _holeLines.Count <= FewLines);
        HasLegs = Legs.Count + _holeLines.Count > 0;

        WaterRows.Clear();
        foreach (var w in HoleWater.Along(_survey, h)) WaterRows.Add(new WaterRowViewModel(w));
        HasWater = WaterRows.Count > 0;

        TeeViewTakesHole();   // and the map's layers follow
        SketchViewsNow();
        if (centre && HoleView) RequestFrame(number);
        else if (centre && _projection is not null)
        {
            var p = _projection.Map(new Vec2((r[0].X + r[^1].X) / 2, (r[0].Z + r[^1].Z) / 2));
            CentreOn?.Invoke(new Point(p.X, p.Y));
        }
    }

    /// <summary>Up to this many measure lines are listed one by one; more are summed up in a line, with a button for the list.</summary>
    const int FewLines = 3;
    List<(int Yards, double Feet, double Model)> _holeLines = [];
    public ObservableCollection<LegRowViewModel> LineRows { get; } = [];
    [ObservableProperty] private string _lineSummary = "";
    [ObservableProperty] private bool _hasLineSummary;
    [ObservableProperty] private string _lineButton = "";
    [RelayCommand] private void ToggleLines() => ShowLines(all: LineRows.Count == 0);

    void ShowLines(bool all)
    {
        LineRows.Clear();
        if (all) foreach (var l in _holeLines) LineRows.Add(new LegRowViewModel($"Line · {l.Yards} yd", l.Feet, l.Model));
        HasLineSummary = _holeLines.Count > FewLines;
        LineSummary = HasLineSummary ? MeasureLineWords(_holeLines) : "";
        LineButton = all ? "Hide the list" : "Show every line";
    }

    /// <summary>"18 measure lines, 2 to 41 yd. The model is 0.4 ft off on average and 1.2 ft at most."</summary>
    public static string MeasureLineWords(IReadOnlyList<(int Yards, double Feet, double Model)> lines)
    {
        int from = lines.Min(l => l.Yards), to = lines.Max(l => l.Yards);
        var off = lines.Select(l => Math.Abs(l.Model - l.Feet)).ToList();
        return $"{lines.Count} measure lines, {(from == to ? $"{to}" : $"{from} to {to}")} yd. The model is {off.Average():0.0} ft off on average and {off.Max():0.0} ft at most.";
    }

    void UpdateModelCheck()
    {
        var all = AllMeasured;
        if (_survey is null || all.Count + _fileLines.Count == 0) { HasModelCheck = false; return; }
        double sum = 0;
        int n = 0;
        foreach (var m in all)
        {
            if (_survey.Holes.FirstOrDefault(h => h.Hole.Number == m.Hole) is not { } h) continue;
            var r = h.Hole.Route;
            var (a, b) = m.TeeToAim ? (r[0], r[1]) : (r[^2], r[^1]);
            double e = _survey.Feet(b) - _survey.Feet(a) - m.Feet;
            sum += e * e;
            n++;
        }
        double lineSum = _fileLines.Sum(l => Math.Pow(_survey.Feet(l.To) - _survey.Feet(l.From) - l.Feet, 2));
        int lines = _fileLines.Count;
        HasModelCheck = n + lines > 0;
        var parts = new List<string>();
        if (n > 0) parts.Add($"{Math.Sqrt(sum / n):0.0} ft RMS over {n} measured leg{(n == 1 ? "" : "s")}");
        if (lines > 0) parts.Add($"{Math.Sqrt(lineSum / lines):0.0} ft over {lines} other measure-line leg{(lines == 1 ? "" : "s")}");
        ModelCheck = parts.Count > 0 ? "Model check · " + string.Join(" · ", parts) : "";
    }

    // ───────────────────────── products ─────────────────────────

    ProductDefinition TerrainProduct => Products.All.First(p => p.Name == "Terrain map");

    /// <summary>The built terrain map's PDF and image, for the buttons on the terrain page; null when not built.</summary>
    [ObservableProperty] private string? _terrainPdf;
    [ObservableProperty] private string? _terrainImage;
    public bool HasTerrainPdf => TerrainPdf is not null;
    public bool HasTerrainImage => TerrainImage is not null;
    public string BuildTerrainLabel => TerrainPdf is null && TerrainImage is null ? "Build" : "Rebuild";
    partial void OnTerrainPdfChanged(string? value) { OnPropertyChanged(nameof(HasTerrainPdf)); OnPropertyChanged(nameof(BuildTerrainLabel)); }
    partial void OnTerrainImageChanged(string? value) { OnPropertyChanged(nameof(HasTerrainImage)); OnPropertyChanged(nameof(BuildTerrainLabel)); }

    [RelayCommand] private void OpenTerrainPdf() { if (TerrainPdf is { } f) OpenPath(f); }
    [RelayCommand] private void OpenTerrainImage() { if (TerrainImage is { } f) OpenPath(f); }
    [RelayCommand] private Task BuildTerrain() => BuildAsync([TerrainProduct]);

    void RefreshProducts()
    {
        TerrainPdf = Products.PdfsOf(TerrainProduct, _place).FirstOrDefault();
        string image = Products.FileFor(TerrainProduct, _place);
        TerrainImage = File.Exists(image) ? image : null;
    }

    [RelayCommand] private void OpenOutputFolder()
    {
        string dir = OutputFolder;
        Directory.CreateDirectory(dir);
        OpenPath(dir);
    }

    [RelayCommand] private void BackToLibrary() => _main.ShowLibrary();

    void OpenPath(string path)
    {
        if (ShellOpen.Open(path) is { } problem) Status = problem;
    }
}

public partial class HoleButtonViewModel(int number, Action<int> select) : ObservableObject
{
    public int Number { get; } = number;
    [ObservableProperty] private bool _isSelected;
    [RelayCommand] private void Select() => select(Number);
}

/// <summary>One pond or creek in the hole inspector: what the line of play does with it, and where.</summary>
public sealed class WaterRowViewModel(HoleWaterRow w)
{
    public string Label { get; } = (w.Crosses ? "Carry over water" : $"Water {w.Side}") + $" · {w.LevelFeet:0} ft";
    public string Detail { get; } = w.Crosses
        ? (w.CarryYards - w.FrontYards < 3 ? $"{w.FrontYards}" : $"{w.FrontYards}–{w.CarryYards}") + $" yd · {w.ToGreenYards} to green"
        : $"{w.OffsetYards} yd off at {w.FrontYards} yd";
}

public sealed class LegRowViewModel(string label, double game, double model)
{
    static string Signed(double v) => (v > 0.05 ? "+" : v < -0.05 ? "−" : "") + Math.Abs(v).ToString("0.0");
    public string Label { get; } = label;
    public string Game { get; } = Signed(game);
    public string Model { get; } = Signed(model);
    public string Diff { get; } = Signed(model - game) + " ft";
    public IBrush DiffBrush { get; } = Brush.Parse(Math.Abs(model - game) > 4 ? "#7A4A0E" : "#1F4D30");
}
