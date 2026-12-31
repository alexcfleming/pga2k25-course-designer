using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.Maps;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// The Wind choice on the simulator bar (4.5): calm, the course's prevailing wind, a wind you set, or across the year
/// (every shot draws its own wind from the course's wind rose). The rose comes from the Place card (Place.json);
/// without one only calm and a set wind are offered. Changing the wind clears results like changing the player.
/// </summary>
public partial class HoleSimViewModel
{
    WindRose? _rose;
    string _windMode = "calm";

    public ObservableCollection<TabViewModel> WindButtons { get; } = [];
    /// <summary>The game's eight directions; a set wind blows TOWARD the one picked, as in the game.</summary>
    public IReadOnlyList<string> WindDirections { get; } = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];
    public IReadOnlyList<string> WindStrengths { get; } = AssumptionSheet.GameStrengths;
    [ObservableProperty] private string _windDirection = "E";
    [ObservableProperty] private string _windStrength = "M";
    [ObservableProperty] private bool _windSetVisible;
    [ObservableProperty] private string _windNote = "";

    partial void OnWindDirectionChanged(string value) { if (_windMode == "set") WindChanged(); }
    partial void OnWindStrengthChanged(string value) { if (_windMode == "set") WindChanged(); }

    /// <summary>Reads the course's wind rose (Place card) once the course is loaded, and builds the choices.</summary>
    void LoadWind()
    {
        try
        {
            var place = CoursePlaces.Load(_outputDir);
            _rose = _course is null ? null : place.Rose(OceanFinder.SeaBearing(place, _course));
        }
        catch (Exception) { _rose = null; }
        if (_rose is null && _windMode is "prevailing" or "year") _windMode = "calm";
        BuildWindButtons();
    }

    void BuildWindButtons()
    {
        WindButtons.Clear();
        WindButtons.Add(new TabViewModel("Calm", _windMode == "calm", () => SelectWind("calm")));
        if (_rose is not null)
            WindButtons.Add(new TabViewModel($"Prevailing · {WindSetting.Prevailing(_rose).Label}", _windMode == "prevailing", () => SelectWind("prevailing")));
        WindButtons.Add(new TabViewModel("Set…", _windMode == "set", () => SelectWind("set")));
        if (_rose is not null)
            WindButtons.Add(new TabViewModel("Across the year", _windMode == "year", () => SelectWind("year")));
        WindSetVisible = _windMode == "set";
        WindNote = WindNoteText();
    }

    void SelectWind(string mode)
    {
        _windMode = mode;
        BuildWindButtons();
        WindChanged();
    }

    void WindChanged()
    {
        WindNote = WindNoteText();
        HasApproach = false; HasSecond = false;
        ClearResults();
        UpdateContext();
        RegradeStrategy();
        if (IsSheet) RefreshSheet();
    }

    string WindNoteText()
    {
        string push = $"Push per mph: {_sheet["wind.head"].Value}% of carry into it, {_sheet["wind.tail"].Value}% with it, {_sheet["wind.cross"].Value}% drift across"
            + (_sheet.Rows.Where(r => r.Group == "Wind").Any(r => r.IsPlaceholder) ? " (estimated: the Wind assumption rows)." : ".");
        string rose = _rose is null ? "No wind rose for this course: set one on the Place card to play its prevailing wind or across the year."
            : $"Wind rose from the Place card ({(_rose.IsData ? _rose.Source : "climate model")}).";
        return _windMode switch
        {
            "calm" => rose,
            "year" => $"Every shot draws its own wind, as often as each direction and speed blows. {push} {rose}",
            "set" => $"Set the game's way: the wind blows toward {WindDirection} at {WindStrength} ({_sheet.GameWindMph(WindStrength):0} mph{(_sheet["wind.game"].IsPlaceholder ? ", estimated" : "")}). {push} Drives take the wind in full; other shots allow for it and misjudge it by {_sheet["wind.judge"].Value}%.",
            _ => $"{push} Drives take the wind in full; other shots allow for it and misjudge it by {_sheet["wind.judge"].Value}%. {rose}",
        };
    }

    /// <summary>The wind chosen on the bar.</summary>
    WindSetting WindNow() => _windMode switch
    {
        "prevailing" when _rose is not null => WindSetting.Prevailing(_rose),
        "year" when _rose is not null => WindSetting.Year(_rose),
        "set" => WindSetting.Toward(Math.Max(0, Array.IndexOf(WindDirections.ToArray(), WindDirection)) * 45, _sheet.GameWindMph(WindStrength), WindStrength),
        _ => WindSetting.Calm,
    };

    /// <summary>The chosen wind on a hole, with the Wind rows' push.</summary>
    ShotWind HoleWindFor(HoleModel m) => new(WindNow(), m.Frame, _sheet.WindEffect());

    /// <summary>Part of the shot context's key: another wind (or another push) needs new shot maps.</summary>
    string WindKey() { var w = WindNow(); return w.IsCalm ? "calm" : FormattableString.Invariant($"{w.Mode}:{w.FromDegrees:0.#}:{w.Mph:0.#}:{w.GameStyle}:{_sheet.WindEffect()}"); }

    /// <summary>" · wind NW 14 mph" for result titles, empty in calm.</summary>
    string WindTitle() { var w = WindNow(); return w.IsCalm ? "" : $" · wind {w.Label}"; }
}
