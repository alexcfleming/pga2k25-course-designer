using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.CourseFormat;
using Pga2K25.Studio.Views;
using Pga2K25.TeeView;
using SkiaSharp;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// "View from the tee": pins 1 to 4 and key positions A to D are put on the selected hole by clicking the map, then the
/// hole's view from the game's tee camera is checked and drawn in pencil. Works on the hole's imported sketch, or on the
/// hole as built when it has none. Marks and settings are saved in TeeView.json in the output folder.
/// </summary>
public partial class WorkspaceViewModel
{
    public const string TeeViewCardKey = "teeview";
    const string TeeMarkPin = "teemark:";
    static readonly Color PinColour = Color.Parse("#B23426"), LetterColour = Color.Parse("#1F1D1A");

    TeeViewFile _teeView = new();
    public PanelCardViewModel TeeViewCard { get; private set; } = null!;
    public ObservableCollection<TeeMarkViewModel> TeeMarks { get; } = [];
    public ObservableCollection<string> TeeViewTees { get; } = [];
    public ObservableCollection<TeeViewRowViewModel> TeeViewRows { get; } = [];
    public ObservableCollection<string> TeeViewFixes { get; } = [];

    /// <summary>The mark the next click on the map puts down, or null when none is picked.</summary>
    [ObservableProperty] private string? _placingTeeMark;
    [ObservableProperty] private string? _teeViewTee;
    [ObservableProperty] private bool _hasTeeViewTees;
    [ObservableProperty] private decimal? _teeCameraFeet = (decimal)TeeViewFile.DefaultCameraFeet;
    [ObservableProperty] private decimal? _teeBackFeet = (decimal)TeeViewFile.DefaultBackFeet;
    [ObservableProperty] private decimal? _teeTreeFeet = (decimal)TeeViewFile.DefaultTreeFeet;
    [ObservableProperty] private string _teeViewIntro = "";
    [ObservableProperty] private string _teeMarksText = "";
    [ObservableProperty] private bool _hasTeeMarks;
    [ObservableProperty] private bool _teeViewDrawing;
    [ObservableProperty] private string _teeViewError = "";
    [ObservableProperty] private bool _hasTeeViewResult;
    [ObservableProperty] private bool _hasTeeViewFixes;
    /// <summary>A mark, a height or the tee has changed since the results on the card were worked out.</summary>
    [ObservableProperty] private bool _teeViewStale;
    [ObservableProperty] private string _teeViewResultTitle = "";
    [ObservableProperty] private Bitmap? _teeViewPicture;
    [ObservableProperty] private bool _teeViewOpen;
    /// <summary>The heading over the picture: the hole's, or the whole sheet's.</summary>
    [ObservableProperty] private string _teeViewOpenTitle = "";
    /// <summary>The sheet of every hole's view is being drawn: how far it has got.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanDrawTeeView))] private bool _allViewsDrawing;
    [ObservableProperty] private string _allViewsText = "";
    [ObservableProperty] private double _allViewsDone;
    [ObservableProperty] private bool _hasAllViews;
    (string Sheet, Bitmap Picture, string Title)? _allViews;
    CancellationTokenSource? _allViewsStop;
    Bitmap? _teeHolePicture;
    string? _teeHoleSheet;
    public bool CanDrawTeeView => !TeeViewDrawing && !AllViewsDrawing;
    partial void OnTeeViewDrawingChanged(bool value) => OnPropertyChanged(nameof(CanDrawTeeView));
    string? _teeViewSheet;
    bool _loadingTeeView;
    /// <summary>The hole the results on the card belong to.</summary>
    int _teeViewHole;
    /// <summary>The tee picked, counted from the back one, so it carries from hole to hole.</summary>
    int _teeFromBack;

    /// <summary>A click on the map is wanted: for a note, a shape being drawn, or a mark of the tee view.</summary>
    public bool PlacingOnMap => PlacingNote || DrawingShape || PlacingTeeMark is not null;

    void LoadTeeView()
    {
        _teeView = TeeViewFile.Load(OutputFolder);
        _loadingTeeView = true;
        TeeCameraFeet = (decimal)_teeView.CameraFeet;
        TeeBackFeet = (decimal)_teeView.BackFeet;
        TeeTreeFeet = (decimal)_teeView.TreeFeet;
        _loadingTeeView = false;
        TeeMarks.Clear();
        foreach (string name in TeeMark.Pins.Concat(TeeMark.Letters)) TeeMarks.Add(new TeeMarkViewModel(name, PickTeeMark));
        RefreshTeeMarks();
    }

    partial void OnTeeCameraFeetChanged(decimal? value) => SaveTeeView();
    partial void OnTeeBackFeetChanged(decimal? value) => SaveTeeView();
    partial void OnTeeTreeFeetChanged(decimal? value) => SaveTeeView();

    void SaveTeeView()
    {
        if (_loadingTeeView) return;
        TeeViewStale = HasTeeViewResult;
        _teeView = _teeView with
        {
            CameraFeet = (double)(TeeCameraFeet ?? (decimal)TeeViewFile.DefaultCameraFeet), BackFeet = (double)(TeeBackFeet ?? (decimal)TeeViewFile.DefaultBackFeet),
            TreeFeet = (double)(TeeTreeFeet ?? (decimal)TeeViewFile.DefaultTreeFeet),
        };
        try { _teeView.Save(OutputFolder); }
        catch (Exception ex) { Status = $"The tee view's marks were not saved: {ex.Message}"; }
    }

    // ───────────────────────────── marks ─────────────────────────────

    /// <summary>A mark's button: picks it for the next click, or puts it back when it was picked already.</summary>
    void PickTeeMark(string name) => PlacingTeeMark = PlacingTeeMark == name ? null : name;

    static string TeeMarkText(string name) => TeeMark.Pins.Contains(name) ? $"pin {name}" : $"position {name}";

    partial void OnPlacingTeeMarkChanged(string? value)
    {
        if (value is not null)
        {
            DrawingShape = false; PlacingNote = false; MarkingNotWater = false; SetRoutingTool(0);
            HoverText = $"Click the map where {TeeMarkText(value)} of hole {_selectedHole} goes";
        }
        foreach (var m in TeeMarks) m.IsPicked = m.Name == value;
        OnPropertyChanged(nameof(PlacingOnMap));
    }

    void PlaceTeeMark(string name, Point px)
    {
        if (_projection is null || _selectedHole == 0 || !_mapRect.Contains(new SKPoint((float)px.X, (float)px.Y))) return;
        PutTeeMark(name, px);
        // The next of its kind that isn't down yet, so four pins are four clicks.
        var kind = TeeMark.Pins.Contains(name) ? TeeMark.Pins : TeeMark.Letters;
        var down = _teeView.On(_selectedHole).Select(m => m.Name).ToHashSet();
        PlacingTeeMark = kind == TeeMark.Pins ? kind.FirstOrDefault(n => !down.Contains(n)) : null;
        if (PlacingTeeMark is null) HoverText = "Drag a mark on the map to move it";
    }

    void PutTeeMark(string name, Point px)
    {
        var w = _projection!.Unmap(new SKPoint((float)px.X, (float)px.Y));
        _teeView = _teeView.Place(new TeeMark(_selectedHole, name, Math.Round(w.X, 2), Math.Round(w.Z, 2)));
        SaveTeeView();
        RefreshTeeMarks();
    }

    [RelayCommand] private void ClearTeeMarks()
    {
        foreach (var m in _teeView.On(_selectedHole)) _teeView = _teeView.Remove(m.Hole, m.Name);
        PlacingTeeMark = null;
        SaveTeeView();
        RefreshTeeMarks();
    }

    IEnumerable<MapPin> TeeMarkPins() => !_panel.IsWorking(TeeViewCardKey) ? [] : _teeView.On(_selectedHole)
        .Select(m => new MapPin(TeeMarkPin + m.Name, MapPx(m.At), m.Name, m.IsPin ? PinColour : LetterColour, $"Hole {m.Hole}, {TeeMarkText(m.Name)}"));

    void RefreshTeeMarks()
    {
        var on = _teeView.On(_selectedHole);
        foreach (var m in TeeMarks) m.IsPlaced = on.Any(o => o.Name == m.Name);
        HasTeeMarks = on.Count > 0;
        bool pins = on.Any(m => m.IsPin);
        TeeMarksText = (pins ? "Pins: the ones you placed. " : "Pins: the course file's, until you place your own. ") + "Pick a mark, then click the map. Drag to move it.";
        LayersChanged?.Invoke();
    }

    /// <summary>Another hole was selected: its marks, its tees, and no results from the last one.</summary>
    void TeeViewTakesHole()
    {
        PlacingTeeMark = null;
        var hole = _survey?.Holes.FirstOrDefault(h => h.Hole.Number == _selectedHole)?.Hole;
        int count = hole?.Tees.Count ?? 0;
        var names = CourseHolesFile.Load(OutputFolder).Tees;
        TeeViewTees.Clear();
        for (int i = count - 1; i >= 0; i--) if (TeeViewSheet.TeeText(i, count, names) is { } t) TeeViewTees.Add(char.ToUpperInvariant(t[0]) + t[1..]);
        HasTeeViewTees = TeeViewTees.Count > 1;
        int keep = _teeFromBack;
        TeeViewTee = TeeViewTees.ElementAtOrDefault(keep) ?? TeeViewTees.FirstOrDefault();
        _teeFromBack = keep;   // a hole with fewer tees doesn't lose the choice
        if (_teeViewHole != _selectedHole) ClearTeeViewResult();
        TeeViewIntroNow();
        RefreshTeeMarks();
    }

    void TeeViewIntroNow() => TeeViewIntro = _selectedHole == 0 ? "Pick a hole first."
        : _sketches.Any(s => s.Meta.Hole == _selectedHole) ? $"Hole {_selectedHole}, from your sketch on the course's ground."
        : $"Hole {_selectedHole} has no sketch, so it is checked as built.";

    partial void OnTeeViewTeeChanged(string? value) { if (value is not null && TeeViewTees.IndexOf(value) is int i and >= 0 && i != _teeFromBack) { _teeFromBack = i; TeeViewStale = HasTeeViewResult; } }

    // ───────────────────────────── the drawing ─────────────────────────────

    void ClearTeeViewResult()
    {
        _teeViewHole = 0; _teeViewSheet = null; _teeHolePicture = null; _teeHoleSheet = null;
        TeeViewRows.Clear(); TeeViewFixes.Clear();
        HasTeeViewResult = HasTeeViewFixes = TeeViewStale = TeeViewOpen = false;
        TeeViewPicture = null; TeeViewError = "";
    }

    [RelayCommand] private async Task DrawTeeView()
    {
        if (!CanDrawTeeView || _selectedHole == 0) return;
        int hole = _selectedHole, fromBack = HasTeeViewTees ? _teeFromBack : 0;
        PlacingTeeMark = null; TeeViewDrawing = true; TeeViewError = "";
        var settings = _teeView; string path = Entry.Path, dir = OutputFolder, sketches = SketchFolder, folder = TeeViewSheet.FolderFor(OutputFolder, ProductStem);
        try
        {
            var (result, sheet, picture) = await Task.Run(() =>
            {
                var file = CourseFile.Load(path); var course = file.ReadModel(dir);
                int tees = course.Holes.First(h => h.Number == hole).Tees.Count;
                var (r, s) = TeeViews.Build(course, file.Description, hole, sketches, settings, folder, tees > 1 ? Math.Max(0, tees - 1 - fromBack) : null, CourseHolesFile.Load(dir).Tees);
                return (r, s, new Bitmap(new MemoryStream(File.ReadAllBytes(s))));
            });
            if (hole != _selectedHole) { Status = $"Hole {hole}'s view from the tee is in the Tee Views folder"; return; }   // another hole was picked meanwhile
            ClearTeeViewResult();
            _teeViewHole = hole; _teeHoleSheet = sheet; _teeHolePicture = picture;
            foreach (var row in result.Rows) TeeViewRows.Add(new TeeViewRowViewModel(row));
            foreach (string fix in result.Fixes) TeeViewFixes.Add(fix);
            HasTeeViewFixes = TeeViewFixes.Count > 0; HasTeeViewResult = true;
            TeeViewResultTitle = $"Hole {hole}" + (result.Scene.TeeText is { } tee ? $", {tee}" : "") + (result.Scene.FromSketch ? ", as sketched" : ", as built");
            ShowTeeView();
            Status = $"Drew hole {hole}'s view from the tee";
        }
        catch (Exception ex)
        {
            Program.LogCrash(ex);
            TeeViewError = $"The view could not be drawn: {ex.Message}";
        }
        finally { TeeViewDrawing = false; SyncPanel(); }
    }

    [RelayCommand] private void ShowTeeView() => OpenPicture(_teeHolePicture, _teeHoleSheet, TeeViewResultTitle);
    [RelayCommand] private void ShowAllViews() { if (_allViews is { } a) OpenPicture(a.Picture, a.Sheet, a.Title); }

    void OpenPicture(Bitmap? picture, string? sheet, string title)
    {
        (TeeViewPicture, _teeViewSheet, TeeViewOpenTitle) = (picture, sheet, title);
        TeeViewOpen = picture is not null;
    }

    /// <summary>Every hole's view on one sheet, from the tee picked, with the holes that have A to D seen from those too.</summary>
    [RelayCommand] private async Task DrawAllViews()
    {
        if (!CanDrawTeeView || _survey is not { } survey) return;
        int count = survey.Holes.Count, fromBack = HasTeeViewTees ? _teeFromBack : 0, done = 0;
        if (count == 0) return;
        using var stop = new CancellationTokenSource(); _allViewsStop = stop;
        PlacingTeeMark = null; TeeViewError = ""; AllViewsDrawing = true; AllViewsDone = 0; AllViewsText = $"Hole 1 of {count}…";
        var settings = _teeView; string path = Entry.Path, dir = OutputFolder, sketches = SketchFolder, folder = TeeViewSheet.FolderFor(OutputFolder, ProductStem);
        var progress = new Progress<int>(_ => { done++; AllViewsDone = 100.0 * done / count; if (AllViewsDrawing) AllViewsText = done < count ? $"Hole {done + 1} of {count}…" : "Laying out the sheet…"; });
        try
        {
            var (sheet, picture, tee) = await Task.Run(() =>
            {
                var file = CourseFile.Load(path); var course = file.ReadModel(dir); var names = CourseHolesFile.Load(dir);
                using var all = AllViews.Look(course, file.Description, sketches, settings, fromBack, names.Tees, names.NameOf, progress, stop.Token);
                string s = AllViewsSheet.Write(all, folder);
                return (s, new Bitmap(new MemoryStream(File.ReadAllBytes(s))), all.TeeText);
            });
            _allViews = (sheet, picture, $"All {count} holes" + (tee is null ? ", from the back tees" : $", from the {tee}"));
            HasAllViews = true;
            ShowAllViews();
            Status = $"Drew all {count} views from the tee on one sheet";
        }
        catch (OperationCanceledException) { Status = "Stopped drawing the views."; }
        catch (Exception ex)
        {
            Program.LogCrash(ex);
            TeeViewError = $"The sheet could not be drawn: {ex.Message}";
        }
        finally { AllViewsDrawing = false; _allViewsStop = null; }
    }

    [RelayCommand] private void StopAllViews() => _allViewsStop?.Cancel();
    [RelayCommand] private void CloseTeeView() => TeeViewOpen = false;
    [RelayCommand] private void OpenTeeViewFolder()
    {
        string folder = TeeViewSheet.FolderFor(OutputFolder, ProductStem);
        Directory.CreateDirectory(folder);
        OpenPath(folder);
    }
    [RelayCommand] private void OpenTeeViewPicture() { if (_teeViewSheet is { } f && File.Exists(f)) OpenPath(f); }
}

/// <summary>A pin's number or a key position's letter on the card: picked for the next click, and ticked once it is on the hole.</summary>
public partial class TeeMarkViewModel(string name, Action<string> pick) : ObservableObject
{
    public string Name { get; } = name;
    public bool IsPin { get; } = TeeMark.Pins.Contains(name);
    [ObservableProperty] private bool _isPicked;
    [ObservableProperty] private bool _isPlaced;
    public string Help => (IsPin ? $"Pin {Name}" : $"Position {Name}") + (IsPlaced ? ": on the map. Click to place it again." : ": click, then click the map");
    public string State => (IsPin ? $"Pin {Name}" : $"Position {Name}") + (IsPlaced ? ", placed" : ", not placed");
    partial void OnIsPlacedChanged(bool value) { OnPropertyChanged(nameof(Help)); OnPropertyChanged(nameof(State)); }
    [RelayCommand] private void Pick() => pick(Name);
}

public sealed class TeeViewRowViewModel(CheckRow row)
{
    public string Name { get; } = row.Name;
    public string Value { get; } = row.Value;
    public string Text { get; } = row.Text;
    public IBrush Ink { get; } = Brush.Parse(row.Verdict switch { Verdict.Seen => "#1F4D30", Verdict.Hidden => "#A32D2D", _ => "#7A4A0E" });
}
