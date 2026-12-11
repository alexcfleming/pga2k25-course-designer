using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.HoleSim;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// Approach map columns (5.4): every pin side by side at the top of the step. Each column is the pin's card as the
/// strategy sheet draws it (its best angle in, play left to right) above its heat map, every heat map on one frame so
/// the yard lines are level across pins, with the best spot under it. Details opens the pin's maps and tables below.
/// </summary>
public partial class HoleSimViewModel
{
    /// <summary>A column's heat map width in pixels (the frame is fitted to it).</summary>
    const double ColumnWidth = 300;

    public ObservableCollection<ApproachColumnViewModel> ApproachColumns { get; } = [];
    [ObservableProperty] private string _mapDetailTitle = "";

    int _mapWanted = 1;
    readonly HashSet<int> _loggedMapPins = [];

    /// <summary>The session record gets a pin's maps once, when its details are first shown: building every pin for the columns doesn't log them all.</summary>
    void LogMapsOnce(int pin, PinMaps maps)
    {
        if (!_loggedMapPins.Add(pin)) return;
        LogMaps(pin, maps.Heat, maps.Tees, maps.Angles, maps.AngleYards, maps.LineName, maps.TeeAngles);
    }

    void RefreshColumns()
    {
        if (_model is null) return;
        if (ApproachColumns.Count != _model.Pins.Count)
        {
            ApproachColumns.Clear();
            foreach (var p in _model.Pins) { int n = p.Number; ApproachColumns.Add(new ApproachColumnViewModel(n, $"PIN {n}  {p.Where}", () => SelectMapPin(n))); }
        }
        var open = _model.Pins[Math.Clamp(_mapPin, 1, _model.Pins.Count) - 1];
        MapDetailTitle = $"PIN {open.Number}  {open.Where}  ·  IN DETAIL";
        foreach (var col in ApproachColumns)
        {
            col.IsSelected = col.Pin == _mapPin;
            if (!_pinMaps.TryGetValue(col.Pin, out var maps)) { col.Clear(); continue; }
            col.Show(maps.CardPng, maps.ColumnPng, BestLines(maps));
        }
    }

    /// <summary>The two lines under a column: where to come in from and what it's worth (par 3: the best tee aim).</summary>
    (string Best, string Worth) BestLines(PinMaps maps)
    {
        if (maps.Heat is { } heat)
            return heat.BestAngle is { } b
                ? ($"Best spot  {b.Yards:0} yds out, {Math.Abs(b.Where.Lat):0} {(b.Where.Lat < 0 ? "L" : "R")} of the tee line", $"{heat.Relative[b]:+0.00;-0.00} against the median spot that far out")
                : ("No spot clearly best", "the angle in hardly matters for this pin");
        if (maps.Tees is { Count: > 0 } tees)
        {
            var sel = tees.FirstOrDefault(t => t.Tee.Index == _model!.TeeIndex) ?? tees[0];
            return ($"From {sel.Tee.Name}: aim {AimWords(sel.Best.Offset)}", $"{sel.Best.Expected:0.00} strokes, {sel.Best.GreenHit:P0} on the green");
        }
        return ("", "");
    }
}

/// <summary>One pin's column on the Approach map step.</summary>
public partial class ApproachColumnViewModel(int pin, string title, Action open) : ObservableObject
{
    public int Pin { get; } = pin;
    public string Title { get; } = title;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsBuilding))] private bool _isReady;
    [ObservableProperty] private Bitmap? _card;
    [ObservableProperty] private Bitmap? _heat;
    [ObservableProperty] private string _best = "";
    [ObservableProperty] private string _worth = "";
    public bool IsBuilding => !IsReady;
    public string DetailsText => IsSelected ? "Details below" : "Open details ›";
    /// <summary>The open pin's column is outlined in the simulator's green.</summary>
    public IBrush Edge => IsSelected ? SelectedEdge : Brushes.Transparent;
    static readonly IBrush SelectedEdge = new SolidColorBrush(Color.Parse("#2F5D46"));
    partial void OnIsSelectedChanged(bool value) { OnPropertyChanged(nameof(DetailsText)); OnPropertyChanged(nameof(Edge)); }

    [RelayCommand] private void Open() => open();

    public void Clear() { IsReady = false; Card = null; Heat = null; Best = ""; Worth = ""; }

    public void Show(byte[]? card, byte[]? heat, (string Best, string Worth) lines)
    {
        if (IsReady) return;
        Card = card is null ? null : new Bitmap(new MemoryStream(card));
        Heat = heat is null ? null : new Bitmap(new MemoryStream(heat));
        (Best, Worth) = lines;
        IsReady = true;
    }
}
