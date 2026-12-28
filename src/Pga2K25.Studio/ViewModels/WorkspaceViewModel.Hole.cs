using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// One hole across the tools (7.0): the hole picked on the map, in the simulator, on a product's pages or in the hole
/// checks is the one the next page opens on. Also the map's three views, and the hole card's ways on.
/// </summary>
public partial class WorkspaceViewModel
{
    public const string CourseView = "Course", HoleOnlyView = "Hole", ModelView = "3D";
    public IReadOnlyList<string> MapViews { get; } = [CourseView, HoleOnlyView, ModelView];

    /// <summary>The whole course, the selected hole turned as on its sheet, or the 3D model.</summary>
    public string MapView
    {
        get => View3D ? ModelView : HoleView ? HoleOnlyView : CourseView;
        set
        {
            if (value is null || value == MapView) return;
            View3D = value == ModelView;
            if (value == HoleOnlyView) ShowHoleView();
            else if (value == CourseView) ShowWholeMap();
        }
    }

    /// <summary>The map keeps the panel's column in a small window: the panel then lies over the map's right edge.</summary>
    public int MapSpan => IsNarrow ? 2 : 1;

    [RelayCommand] private void MarkDryWater() => MarkingNotWater = true;

    public string HoleLine => HasHole ? $"{HoleParYards.Replace(" · ", ", ")}. Tee {TeeFeet}, green {GreenFeet}." : "";
    [RelayCommand] private void PreviousHole() => StepHole(-1);
    [RelayCommand] private void NextHole() => StepHole(1);

    void StepHole(int by)
    {
        if (Holes.Count == 0) return;
        int at = Holes.ToList().FindIndex(h => h.Number == _selectedHole);
        SelectHole(Holes[(Math.Max(at, 0) + by + Holes.Count) % Holes.Count].Number, centre: true);
    }

    [RelayCommand] private void HoleInSimulator() => Section = HoleSimSection;
    [RelayCommand] private void HoleInYardageBook() => Section = YardageProduct;
    [RelayCommand] private void HoleChecks()
    {
        Section = ReadinessSection;
        Readiness?.ShowHoleChecks();
    }

    /// <summary>A tool moved to a hole: the map's selection follows, and so does the next page opened.</summary>
    void FollowHole(int hole)
    {
        if (hole > 0 && hole != _selectedHole) SelectHole(hole, centre: true);
    }

    /// <summary>Takes the page just opened to the hole in hand.</summary>
    void TakeHoleTo(string section)
    {
        if (_selectedHole <= 0) return;
        if (section == HoleSimSection) HoleSim?.GoToHole(_selectedHole);
        else if (section == ReadinessSection) Readiness?.GoToHole(_selectedHole);
        else if (section == OverheadSection) Overhead?.GoToHole(_selectedHole);
        else if (section == CompareSection) CompareSaves?.GoToHole(_selectedHole);
    }
}
