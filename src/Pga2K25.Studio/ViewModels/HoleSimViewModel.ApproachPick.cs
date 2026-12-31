using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.HoleSim;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// Picking the approach spot on the map (4.7). Hovering over the Approach map reads out the spot under the pointer;
/// a click picks the nearest spot in reach, shows it against the best angle, and can be played (Play a shot, From
/// "Picked on the map") or graded (Lines, approach from the same spot). The values are the heat map's own: each spot
/// was already played with its best aim when the map was built, so picking needs no new run.
/// </summary>
public partial class HoleSimViewModel
{
    /// <summary>A pick is kept for its hole, tee and pin until cleared.</summary>
    sealed record Pick(HoleModel Model, int Pin, HeatSpot Spot);

    Pick? _pick;

    [ObservableProperty] private string _heatHover = "";
    [ObservableProperty] private bool _hasPick;
    [ObservableProperty] private string _pickTitle = "";
    [ObservableProperty] private string _pickLie = "";
    [ObservableProperty] private string _pickYourExpected = "";
    [ObservableProperty] private string _pickYourGreen = "";
    [ObservableProperty] private string _pickYourRelative = "";
    [ObservableProperty] private string _pickBestLabel = "";
    [ObservableProperty] private string _pickBestExpected = "";
    [ObservableProperty] private string _pickBestGreen = "";
    [ObservableProperty] private string _pickBestRelative = "";
    [ObservableProperty] private string _pickVerdict = "";

    /// <summary>The pick, when it belongs to the hole, tee and pin given.</summary>
    HeatSpot? PickFor(HoleModel? m, int pin) => _pick is { } p && ReferenceEquals(p.Model, m) && p.Pin == pin ? p.Spot : null;

    (ApproachHeatMap Heat, MapView View)? HeatNow()
    {
        if (_model is null || _greenSurface is null || !_pinMaps.TryGetValue(_mapPin, out var maps) || maps.Heat is not { } heat) return null;
        return (heat, HoleMapRenderer.HeatView(_model, heat, _greenSurface));
    }

    /// <summary>The heat spot nearest a map pixel, when one is close enough to mean it.</summary>
    static HeatSpot? SpotAt(ApproachHeatMap heat, FramePoint f)
    {
        var s = heat.Spots.MinBy(s => s.Where.DistanceTo(f));
        return s is not null && s.Where.DistanceTo(f) <= heat.Spacing * 0.75 ? s : null;
    }

    string Describe(HoleModel m, int pin, FramePoint where)
    {
        var (yards, side) = ApproachSetup.YardsAndSide(m, pin, where);
        return $"{yards:0} yds to pin {pin}" + (Math.Abs(side) < 0.5 ? ", on the line" : $", {Math.Abs(side):0} yds {(side > 0 ? "right" : "left")} of the line");
    }

    /// <summary>The pointer over the heat map, in image pixels.</summary>
    public void HoverHeat(double x, double y)
    {
        if (HeatNow() is not { } h || _model is not { } m) { HeatHover = ""; return; }
        var f = HoleMapRenderer.PixelToFrame(h.View, x, y);
        if (SpotAt(h.Heat, f) is not { } s) { HeatHover = $"{Describe(m, _mapPin, f)}: not a spot in the golfer's reach."; return; }
        HeatHover = $"{Describe(m, _mapPin, s.Where)} · {Grounds.Name(s.Lie).ToLowerInvariant()} · {s.Expected:0.00} expected, {s.GreenHit:P0} on the green"
            + (h.Heat.Relative.TryGetValue(s, out var r) ? $" · {r:+0.00;-0.00;0.00} against its 10-yd band" : "") + ". Click to pick it.";
    }

    public void LeaveHeat() => HeatHover = "";

    /// <summary>A click on the heat map, in image pixels: picks the nearest spot in reach.</summary>
    public void PickHeat(double x, double y)
    {
        if (HeatNow() is not { } h || _model is not { } m) return;
        var f = HoleMapRenderer.PixelToFrame(h.View, x, y);
        if (SpotAt(h.Heat, f) is not { } s) { HeatHover = "Pick one of the coloured squares: those are the spots in the golfer's reach."; return; }
        _pick = new Pick(m, _mapPin, s);
        ShowPick();
    }

    /// <summary>Redraws the heat map with the pick and fills the pick card (or hides it when there's no pick for this pin).</summary>
    void ShowPick()
    {
        var spot = PickFor(_model, _mapPin);
        HasPick = spot is not null;
        if (HeatNow() is not { } h || _model is not { } m || _greenSurface is null) return;
        if (spot is null)
        {
            _heatDrawer?.Cancel();
            if (_pinMaps.TryGetValue(_mapPin, out var maps) && maps.HeatPng is { } png) HeatImage = new Bitmap(new MemoryStream(png));
            return;
        }
        var surface = _greenSurface;
        var picked = new HoleMapRenderer.HeatPick(spot.Where, spot.Aim, $"picked: {ApproachSetup.YardsAndSide(m, _mapPin, spot.Where).Yards:0} yds");
        (_heatDrawer ??= Drawer(b => HeatImage = b)).Draw(() => HoleMapRenderer.RenderHeatPng(m, h.Heat, surface, pick: picked));
        PickTitle = "Picked: " + Describe(m, _mapPin, spot.Where);
        PickLie = $"{Grounds.Name(spot.Lie)} lie. Played with its best aim ({AimWords(spot.Aim - m.Pins[_mapPin - 1].Frame)}), as the map played it.";
        PickYourExpected = $"{spot.Expected:0.00}"; PickYourGreen = $"{spot.GreenHit:P0}";
        PickYourRelative = h.Heat.Relative.TryGetValue(spot, out var r) ? $"{r:+0.00;-0.00;0.00}" : "—";
        var best = h.Heat.BestAngle ?? h.Heat.Bands().FirstOrDefault(b => spot.Yards >= b.From && spot.Yards < b.To)?.Best;
        if (best is null) { PickBestLabel = ""; PickBestExpected = PickBestGreen = PickBestRelative = ""; PickVerdict = ""; return; }
        PickBestLabel = h.Heat.BestAngle is null ? "Best in its band" : "Best angle";
        PickBestExpected = $"{best.Expected:0.00}"; PickBestGreen = $"{best.GreenHit:P0}";
        PickBestRelative = (h.Heat.Relative.TryGetValue(best, out var rb) ? $"{rb:+0.00;-0.00;0.00}" : "—") + $" ({Describe(m, _mapPin, best.Where)})";
        // Spots at different distances are compared by how each does against its own 10-yd band, so distance drops out.
        double? gap = h.Heat.Relative.TryGetValue(spot, out var rs) && h.Heat.Relative.TryGetValue(best, out var rb2) ? rb2 - rs : null;
        PickVerdict = ReferenceEquals(best, spot) ? "This is the best spot on the map for this pin."
            : gap is not { } g ? "Too few spots at this distance to compare it fairly."
            : Math.Abs(g) < 0.03 ? $"Within the noise of the best spot ({g:0.00} apart against spots the same distance away): the side hardly matters for this pin."
            : g > 0 ? $"{g:0.00} strokes worse than the best spot, each against spots the same distance away." : $"{-g:0.00} strokes better than the best spot, each against spots the same distance away.";
    }

    [RelayCommand] private void ClearPick()
    {
        _pick = null;
        if (_fromMode == "map") { _fromMode = "yards"; }
        ShowPick();
        UpdateFromText();
    }

    /// <summary>Opens Play a shot from the picked spot and plays it.</summary>
    [RelayCommand] private void PlayFromPick()
    {
        if (PickFor(_model, _mapPin) is null) return;
        _approachPin = _mapPin;
        _fromMode = "map";
        Step = ApproachStep;
        RunApproach();
    }

    /// <summary>Opens Strategy's Approach tab with the approach graded from the picked spot.</summary>
    [RelayCommand] private void GradeLinesFromPick()
    {
        if (PickFor(_model, _mapPin) is not { } spot) return;
        if (_model!.Par == 3) { Step = StrategyStep; return; }   // the tee shot is the approach: Chosen pin grades it
        _linesPick = (spot.Where, _mapPin);
        ClearLines();
        Step = StrategyApproachStep;
        GradeLines();
    }
}
