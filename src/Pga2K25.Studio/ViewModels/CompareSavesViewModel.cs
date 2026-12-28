using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.CompareSaves;
using Pga2K25.CourseFormat;
using Pga2K25.Studio.Services;
using SkiaSharp;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// Compare saves (7.9.1): what moved between two saves of a course. The whole course from above with raised ground red and
/// lowered ground blue, what else changed in words, a row for each hole, and the picked hole close up. Only reads the files.
/// </summary>
public sealed partial class CompareSavesViewModel(string coursePath, string courseName, string courseId, string outputDir) : ObservableObject
{
    const double WidestBar = 74;

    SaveComparison? _result;
    CourseHoles _names = new();
    int _asked, _hole;
    bool _loading;

    /// <summary>Saves of this course, newest first, and any picked as files.</summary>
    public ObservableCollection<SaveChoice> Saves { get; } = [];
    public ObservableCollection<SaveHoleRow> Rows { get; } = [];
    public ObservableCollection<string> Lines { get; } = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanCompare))] private SaveChoice? _earlier;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanCompare))] private SaveChoice? _later;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsEmpty))] private bool _busy;
    [ObservableProperty] private string _status = "Looking for saves of this course…";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsEmpty))] private bool _hasResult;
    [ObservableProperty] private bool _hasHole;
    [ObservableProperty] private string _holeTitle = "";
    [ObservableProperty] private Bitmap? _map;
    [ObservableProperty] private Bitmap? _fromAbove;
    [ObservableProperty] private Bitmap? _alongTheLine;
    [ObservableProperty] private bool _hasPictures;
    public bool CanCompare => Earlier is not null && Later is not null && Earlier.Path != Later.Path;
    public bool IsEmpty => !HasResult && !Busy;
    /// <summary>Raised with the hole picked, so the other tools open on it.</summary>
    public event Action<int>? HolePicked;

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Finds this course's saves among the library's courses: the same name, or the same id from the file.</summary>
    public void ShowLibrary(IReadOnlyList<CourseEntry> library)
    {
        _loading = true;
        Saves.Clear();
        foreach (var e in library.Where(e => Same(e.Path, coursePath) || Same(e.Name, courseName) || courseId.Length > 0 && e.Id == courseId).OrderByDescending(e => e.Saved)) Saves.Add(new(e));
        Later = Saves.FirstOrDefault(s => Same(s.Path, coursePath)) ?? Saves.FirstOrDefault();
        Earlier = Later is { } l ? Saves.FirstOrDefault(s => s.Saved < l.Saved) ?? Saves.FirstOrDefault(s => s != l) : null;
        _loading = false;
        Status = CanCompare ? "" : "There is only one save of this course in your courses folder. Choose another with \"Add a save\": a copy you kept, or one saved under another name.";
        _ = StartAsync();
    }

    /// <summary>A file picked by hand, which becomes the earlier of the two.</summary>
    public void AddSave(CourseEntry entry)
    {
        if (entry.Error is { } error) { Status = $"That file couldn't be read: {error}"; return; }
        var save = Saves.FirstOrDefault(s => Same(s.Path, entry.Path));
        if (save is null)
        {
            save = new SaveChoice(entry);
            int at = Saves.TakeWhile(s => s.Saved > save.Saved).Count();
            Saves.Insert(at, save);
        }
        _loading = true;
        if (Later == save) Later = Saves.FirstOrDefault(s => Same(s.Path, coursePath) && s != save) ?? Saves.FirstOrDefault(s => s != save);
        Earlier = save;
        _loading = false;
        _ = StartAsync();
    }

    partial void OnEarlierChanged(SaveChoice? value) => _ = StartAsync();
    partial void OnLaterChanged(SaveChoice? value) => _ = StartAsync();

    // The library lists saves a test or a moved folder no longer has; those are only named, never read.
    Task StartAsync() => _loading || !CanCompare || !File.Exists(Earlier!.Path) || !File.Exists(Later!.Path) ? Task.CompletedTask : CompareAsync();

    /// <summary>Reads both saves and works out what moved. A newer choice replaces one still being worked out.</summary>
    public async Task CompareAsync()
    {
        if (!CanCompare) return;
        int ask = ++_asked;
        string before = Earlier!.Path, after = Later!.Path;
        Busy = true; HasResult = false; Status = "Rebuilding the ground of both saves…";
        try
        {
            var (result, names, map) = await Task.Run(() =>
            {
                CourseModel Read(string path) => CourseFile.Load(path).ReadModel(outputDir);
                var c = SaveComparison.Of(Read(before), Read(after));
                return (c, CourseHolesFile.Load(outputDir), MapOf(c, null));
            });
            if (ask != _asked) return;
            (_result, _names, Map) = (result, names, map);
            Lines.Clear();
            foreach (string line in result.Lines) Lines.Add(line);
            Rows.Clear();
            double most = Math.Max(1, result.Holes.Max(h => (double?)h.SquareYards) ?? 0);
            foreach (var h in result.Holes) Rows.Add(new SaveHoleRow(h, h.SquareYards / most * WidestBar, () => Pick(h.Number)));
            Status = Earlier.Name == Later.Name ? "" : $"These files have different names inside, {Earlier.Name} and {Later.Name}, so check they are the same course.";
            HasResult = true;
            if (_hole > 0 && Rows.Any(r => r.Number == _hole)) Show(_hole); else { _hole = 0; HasHole = false; }
        }
        catch (Exception ex)
        {
            if (ask != _asked) return;
            Program.LogCrash(ex);
            Status = $"The two saves couldn't be compared: {ex.Message}";
        }
        finally { if (ask == _asked) Busy = false; }
    }

    void Pick(int hole)
    {
        if (_hole == hole) { ClearHole(); return; }
        Show(hole);
        HolePicked?.Invoke(hole);
    }

    /// <summary>The hole the other tools are on. Its close-up opens only if one is open already: the page starts with the whole course.</summary>
    public void GoToHole(int hole)
    {
        if (_hole > 0 && Rows.Any(r => r.Number == hole)) Show(hole);
    }

    async void Show(int hole)
    {
        if (_result is not { } c) return;
        _hole = hole;
        foreach (var r in Rows) r.IsSelected = r.Number == hole;
        HoleTitle = _names.NameOf(hole) is { Length: > 0 } name ? $"Hole {hole}, {name}" : $"Hole {hole}";
        HasHole = true;
        try
        {
            var (map, above, along) = await Task.Run(() => (MapOf(c, hole), Picture(() => SavePictures.FromAbove(c, hole, 752, 330, 2)), Picture(() => SavePictures.AlongTheLine(c, hole, 752, 330, 2))));
            if (hole == _hole && c == _result) (Map, FromAbove, AlongTheLine) = (map, above, along);
        }
        catch (Exception ex) { Program.LogCrash(ex); }
    }

    [RelayCommand] private void ClearHole()
    {
        _hole = 0; HasHole = false;
        foreach (var r in Rows) r.IsSelected = false;
        if (_result is { } c) _ = Redraw(c);
    }

    async Task Redraw(SaveComparison c)
    {
        var map = await Task.Run(() => MapOf(c, null));
        if (_hole == 0 && c == _result) Map = map;
    }

    /// <summary>Saves the map, and the picked hole's two pictures, in the course's folder.</summary>
    [RelayCommand] private async Task SavePicturesAsync()
    {
        if (_result is not { } c) return;
        IReadOnlyList<int> holes = _hole > 0 ? [_hole] : [];
        try
        {
            var files = await Task.Run(() => SavePictures.Write(c, outputDir, holes));
            HasPictures = true;
            Status = files.Count == 1 ? "Saved the map as a picture in the course's output folder." : $"Saved the map and {HoleTitle.ToLowerInvariant().Split(',')[0]}'s pictures in the course's output folder.";
        }
        catch (Exception ex) { Status = $"The pictures couldn't be saved: {ex.Message}"; }
    }

    [RelayCommand] private void OpenFolder() { if (ShellOpen.Open(outputDir) is { } problem) Status = problem; }

    static Bitmap? MapOf(SaveComparison c, int? hole)
    {
        double w = c.After.Max.X - c.After.Min.X, h = c.After.Max.Z - c.After.Min.Z;
        double size = 1100 / Math.Max(w, h);
        return Picture(() => SavePictures.Map(c, (int)Math.Round(w * size), (int)Math.Round(h * size), hole, 2));
    }

    /// <summary>A drawing as a picture for the window; null where there is no window (tests).</summary>
    static Bitmap? Picture(Func<SKBitmap> draw)
    {
        using var drawn = draw();
        try
        {
            return new Bitmap(drawn.ColorType == SKColorType.Bgra8888 ? PixelFormat.Bgra8888 : PixelFormat.Rgba8888, AlphaFormat.Premul, drawn.GetPixels(),
                new PixelSize(drawn.Width, drawn.Height), new Vector(96, 96), drawn.RowBytes);
        }
        catch (InvalidOperationException) { return null; }
    }
}

/// <summary>One save in the two lists: when it was saved, and the file it is.</summary>
public sealed class SaveChoice(CourseEntry entry)
{
    public string Path => entry.Path;
    public string Name => entry.Name;
    public DateTime Saved => entry.Saved;
    public string Label { get; } = $"{entry.Saved.ToString("d MMM yyyy, h:mm tt", CultureInfo.InvariantCulture)}";
    public string File { get; } = System.IO.Path.GetFileName(entry.Path);
}

/// <summary>A hole's row in the table.</summary>
public sealed partial class SaveHoleRow(SaveHole hole, double bar, Action select) : ObservableObject
{
    public int Number => hole.Number;
    public string Raised { get; } = hole.RaisedFeet > 0 ? hole.RaisedFeet.ToString("0.0", CultureInfo.InvariantCulture) : "0";
    public string Lowered { get; } = hole.LoweredFeet > 0 ? hole.LoweredFeet.ToString("0.0", CultureInfo.InvariantCulture) : "0";
    public string Area { get; } = SaveComparison.Round(hole.SquareYards).ToString("#,0", CultureInfo.InvariantCulture);
    public double BarWidth { get; } = bar;
    public string Spoken => $"Hole {Number}, raised {Raised} feet, lowered {Lowered} feet, {Area} square yards changed";
    [ObservableProperty] private bool _isSelected;
    [RelayCommand] private void Select() => select();
}
