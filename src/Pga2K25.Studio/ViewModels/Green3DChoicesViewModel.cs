using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.GreensBook;
using Pga2K25.Studio.Services;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// The greens book's 3D green choices, saved for this course: whether to build it, its magnification (the five stops,
/// on a slider) and colouring, the colours slope is shown in on every page, and a button that opens the interactive viewer page once it's built.
/// </summary>
public partial class Green3DChoicesViewModel : ObservableObject
{
    readonly CourseExtras _extras;
    readonly Action _save;
    readonly string _viewerPath;

    public static readonly IReadOnlyList<string> Colours = ["Elevation", "Slope"];
    public static readonly IReadOnlyList<string> SlopeSets = ["Green to red", "Cream to plum"];   // in SlopeColours' order

    [ObservableProperty] private bool _show3D;
    [ObservableProperty] private int _stop;
    [ObservableProperty] private string _colour;
    [ObservableProperty] private string _slopeColour;

    public string StopLabel => $"×{Green3DOptions.Stops[Math.Clamp(Stop, 0, Green3DOptions.Stops.Length - 1)]:0}";
    public bool ViewerBuilt => File.Exists(_viewerPath);

    public Green3DChoicesViewModel(CourseExtras extras, ProductPlace place, Action save)
    {
        _extras = extras;
        _save = save;
        _viewerPath = Path.Combine(place.Dir, $"{place.Stem} - Greens 3D.html");
        _show3D = extras.Green3D;
        int at = Array.IndexOf(Green3DOptions.Stops, extras.GreenExaggeration ?? 5);
        _stop = at < 0 ? 2 : at;
        _colour = string.Equals(extras.GreenColour, "Slope", StringComparison.OrdinalIgnoreCase) ? "Slope" : "Elevation";
        _slopeColour = SlopeSets[(int)extras.SlopeColours];
    }

    partial void OnShow3DChanged(bool value) { _extras.Green3D = value; _save(); }

    partial void OnStopChanged(int value)
    {
        _extras.GreenExaggeration = Green3DOptions.Stops[Math.Clamp(value, 0, Green3DOptions.Stops.Length - 1)];
        _save();
        OnPropertyChanged(nameof(StopLabel));
    }

    partial void OnColourChanged(string value) { _extras.GreenColour = value == "Slope" ? "Slope" : null; _save(); }

    partial void OnSlopeColourChanged(string value)
    {
        var set = (SlopeColours)Math.Max(0, SlopeSets.ToList().IndexOf(value));
        _extras.GreenSlopeColours = set == SlopeColours.GreenToRed ? null : set.ToString();
        _save();
    }

    /// <summary>Opens the interactive 3D greens page in the default browser.</summary>
    [RelayCommand]
    void OpenViewer()
    {
        if (!File.Exists(_viewerPath)) return;
        Process.Start(new ProcessStartInfo(_viewerPath) { UseShellExecute = true });
    }

    /// <summary>After a build, the viewer button wakes up.</summary>
    public void Refresh() => OnPropertyChanged(nameof(ViewerBuilt));
}
