using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.TeeView;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// "Sketch against built" (7.9.1): what came out different on the hole in hand, numbered as on the map. They can be pinned
/// to the ground as build notes, or one left as it was built.
/// </summary>
public sealed partial class SketchBuiltViewModel(Action<IReadOnlyList<SketchDifference>> pin, Action<SketchDifference> keep, Action<SketchDifference> show, Action? putBack = null, Func<SketchDifference, bool>? isPinned = null) : ObservableObject
{
    readonly HashSet<string> _pinned = [];
    int _hole;

    public ObservableCollection<SketchDifferenceRow> Rows { get; } = [];
    public string Summary { get; private set; } = "";
    public bool HasRows => Rows.Count > 0;
    public bool CanPin => Rows.Any(r => !IsPinned(r.Difference));
    public string PinLabel => HasRows && !CanPin ? "Pinned as build notes" : "Pin these as build notes";
    public SketchDifferenceRow? Picked => Rows.FirstOrDefault(r => r.IsPicked);
    public bool CanKeep => Picked is not null;
    [ObservableProperty] private bool _busy;

    /// <summary>How many were left as built on this hole; they can be put back.</summary>
    public int Kept { get; private set; }
    public bool HasKept => Kept > 0;

    bool IsPinned(SketchDifference d) => isPinned?.Invoke(d) ?? _pinned.Contains(Key(d));
    string Key(SketchDifference d) => $"{_hole} {d.Note}";

    public void Clear(string why)
    {
        Rows.Clear();
        Summary = why; Kept = 0;
        OnPropertyChanged(string.Empty);
    }

    public void Show(int hole, SketchComparison c)
    {
        _hole = hole; Kept = c.Kept;
        Rows.Clear();
        int n = 0;
        foreach (var d in c.Differences) Rows.Add(new(++n, d, Pick));
        Summary = !c.IsBuilt ? $"Hole {hole} isn't built yet. Once it has a fairway, green or sand in the designer, save the course and look again."
            : string.Join(" ", new[] { $"Hole {hole}.", n switch { 0 => c.Kept == 0 ? "Built as you drew it." : "", 1 => "1 difference.", _ => $"{n} differences." }, c.Kept > 0 ? $"{c.Kept} left as built." : "", c.Matches }.Where(s => s.Length > 0));
        OnPropertyChanged(string.Empty);
    }

    public void PickNumber(int number) { if (Rows.FirstOrDefault(r => r.Number == number) is { } row) Pick(row); }

    void Pick(SketchDifferenceRow row)
    {
        foreach (var r in Rows) r.IsPicked = r == row;
        OnPropertyChanged(nameof(CanKeep));
        show(row.Difference);
    }

    [RelayCommand] private void Pin()
    {
        var fresh = Rows.Select(r => r.Difference).Where(d => !IsPinned(d)).ToList();
        if (fresh.Count == 0) return;
        foreach (var d in fresh) _pinned.Add(Key(d));
        pin(fresh);
        OnPropertyChanged(nameof(CanPin)); OnPropertyChanged(nameof(PinLabel));
    }

    [RelayCommand] private void PutBack() => putBack?.Invoke();
    [RelayCommand] private void Keep() { if (Picked is { } row) keep(row.Difference); }
}

/// <summary>One difference in the list.</summary>
public sealed partial class SketchDifferenceRow(int number, SketchDifference difference, Action<SketchDifferenceRow> pick) : ObservableObject
{
    public int Number { get; } = number;
    public SketchDifference Difference { get; } = difference;
    public string Title => Difference.Title;
    public string Drawn => Difference.Drawn;
    public string Built => Difference.Built;
    public string Where => Difference.Where;
    [ObservableProperty] private bool _isPicked;
    [RelayCommand] private void Pick() => pick(this);
}
