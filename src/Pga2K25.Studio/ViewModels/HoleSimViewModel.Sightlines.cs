using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.HoleSim;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// Shots › Sightlines (4.7): what a golfer on the tee can see of the hole, from the terrain the gate chose (or the
/// smoothed replay until it chooses), labelled with the gate's verdict. Worked out when the tab opens, for every tee,
/// and set against the Live checks answer once that answer is in.
/// </summary>
public partial class HoleSimViewModel
{
    public const string SightlinesStep = "Sightlines";
    public bool IsSightlines => Step == SightlinesStep;

    public sealed record SightTeeRow(string Tee, string Answer, string Line, string Green, string Flags, bool Chosen)
    {
        public FontWeight Weight => Chosen ? FontWeight.SemiBold : FontWeight.Normal;
    }

    SightlineResult? _sight;
    int _sightBuild;
    public ObservableCollection<SightTeeRow> SightTeeRows { get; } = [];
    [ObservableProperty] private Bitmap? _sightMap;
    [ObservableProperty] private bool _hasSight;
    [ObservableProperty] private bool _sightBusy;
    [ObservableProperty] private string _sightStatus = "";
    [ObservableProperty] private string _sightTerrainNote = "";
    [ObservableProperty] private bool _sightTerrainWarn;
    [ObservableProperty] private string _sightTitle = "";
    [ObservableProperty] private string _sightAnswerLabel = "";
    [ObservableProperty] private string _sightAnswerValue = "";
    [ObservableProperty] private string _sightAnswerWord = "";
    [ObservableProperty] private string _sightLineValue = "";
    [ObservableProperty] private string _sightLineWord = "";
    [ObservableProperty] private string _sightGreenValue = "";
    [ObservableProperty] private string _sightFlagsValue = "";
    [ObservableProperty] private string _sightFlagsWord = "";
    [ObservableProperty] private string _sightSettingsText = "";
    [ObservableProperty] private string _sightCompare = "";
    [ObservableProperty] private IBrush _sightCompareBrush = MutedBrush;

    void ClearSightlines()
    {
        _sightBuild++;
        _sight = null; HasSight = false; SightMap = null; SightTeeRows.Clear(); SightStatus = ""; SightCompare = "";
    }

    void RefreshSightlines()
    {
        if (_sight is null && !SightBusy) WorkOutSightlines();
        else UpdateSightCompare();
    }

    /// <summary>The terrain the gate chose, else the smoothed replay; and how far to trust it.</summary>
    (ITerrainModel? Terrain, string Note, bool Warn) SightTerrain()
    {
        if (_chosenTerrain is { } t && _chosenGate is { } g)
            return g.Band switch
            {
                GateBand.Trustworthy => (t, $"Terrain: {t.Name}, Trustworthy against your readings.", false),
                GateBand.Indicative => (t, $"Terrain: {t.Name}, Indicative against your readings: treat the edges of what's hidden as approximate.", true),
                _ => (t, "Terrain unverified: the gate says Check for this hole, so this view is from the model it would pick. Treat it as a guide until the gate passes.", true),
            };
        return (_smoothed, "Terrain unverified: the gate hasn't judged this hole yet, so this view is from the smoothed brush replay. Treat it as a guide until the gate says Trustworthy.", true);
    }

    [RelayCommand] private void WorkOutSightlines()
    {
        var m = _model;
        if (m is null) return;
        var (terrain, note, warn) = SightTerrain();
        if (terrain is null) { SightStatus = "The terrain is still building; this fills in when it's ready."; return; }
        SightTerrainNote = note; SightTerrainWarn = warn;
        var settings = _sheet.Sightline();
        int pin = _pin, build = ++_sightBuild;
        SightBusy = true; SightStatus = "Working out what each tee can see…";
        Task.Run(() =>
        {
            try
            {
                var all = Sightlines.FromEveryTee(m, terrain, settings);
                var mine = all[m.TeeIndex];
                var png = Sightlines.RenderPng(m, mine, pin);
                Dispatcher.UIThread.Post(() =>
                {
                    if (build != _sightBuild || !ReferenceEquals(m, _model)) return;
                    SightBusy = false;
                    ShowSight(m, all, mine, png, settings);
                });
            }
            catch (Exception ex)
            {
                Dispatcher.UIThread.Post(() => { if (build != _sightBuild) return; SightBusy = false; SightStatus = $"Could not work out the sightlines: {ex.Message}"; });
            }
        });
    }

    void ShowSight(HoleModel m, IReadOnlyList<SightlineResult> all, SightlineResult r, byte[] png, SightlineSettings s)
    {
        _sight = r;
        SightMap = new Bitmap(new MemoryStream(png));
        bool par3 = m.Par == 3;
        SightTitle = $"What you see from {r.Tee}";
        SightAnswerLabel = par3 ? "Green surface" : "Fairway 300–350";
        SightAnswerValue = r.AnswerShare is { } a ? $"{a:P0}" : "—";
        SightAnswerWord = r.Answer is { } w ? $"in view: {w}" : "no fairway there from this tee";
        SightLineValue = r.LineHiddenFrom is { } lf ? $"{lf:0} yds" : "In view";
        SightLineWord = r.LineHiddenFrom is null ? "to the green" : "out of view from here";
        SightGreenValue = $"{r.GreenShare:P0}";
        SightFlagsValue = $"{r.FlagsSeen} of {r.Pins.Count}";
        SightFlagsWord = r.FlagsSeen == 0 ? "none show" : r.FlagsSeen == r.Pins.Count ? "every flag shows" : "pin " + string.Join(", ", r.Pins.Where(p => p.Flag).Select(p => p.Pin));
        SightSettingsText = $"Eye {s.EyeFeet:0.#} ft above the tee and flag top {s.FlagFeet:0.#} ft (the Sightlines assumption rows, PLACEHOLDER until measured). " +
            "A spot counts as in view when a straight line from your eye to the ground there clears the terrain in between. " +
            $"Only ground within {new SightlineSettings().CorridorYards:0} yds of the line of play is checked.";
        SightTeeRows.Clear();
        foreach (var t in all)
            SightTeeRows.Add(new SightTeeRow(t.Tee, t.AnswerShare is { } x ? $"{x:P0} {t.Answer}" : "—",
                t.LineHiddenFrom is { } l ? $"from {l:0}" : "in view", $"{t.GreenShare:P0}", $"{t.FlagsSeen} of {t.Pins.Count}", t.Tee == r.Tee));
        HasSight = true;
        SightStatus = "";
        UpdateSightCompare();
    }

    /// <summary>The Live checks answer against the model's, once there is an answer for this tee.</summary>
    void UpdateSightCompare()
    {
        if (_sight is null || _model is null) { SightCompare = ""; return; }
        string? yours = _live.SightlineTee == _model.Tee.Name ? _live.Sightline : null;
        if (yours is null)
        {
            SightCompare = $"No Live checks answer for {_model.Tee.Name} yet. Answer it in Set up › Live checks from the game (the model's answer won't show there, so it can't steer yours).";
            SightCompareBrush = MutedBrush;
            return;
        }
        int? apart = Sightlines.StepsApart(yours, _sight.Answer);
        SightCompare = $"You said, from {_model.Tee.Name}: {yours}. The model says: {_sight.Answer} ({_sight.AnswerShare:P0}). " + apart switch
        {
            0 => "They agree.",
            1 => "One step apart: close, but worth a look in the game.",
            _ => $"{apart} steps apart: the terrain model may be wrong here; take more height readings near the line.",
        };
        SightCompareBrush = apart == 0 ? Ok : apart == 1 ? Brush.Parse("#8A6A1E") : Warn;
    }

    [RelayCommand] private void ShowSightIn3D()
    {
        if (_sight is not { } r || _model is not { } m || ShowIn3D is null) return;
        ShowIn3D(Sightlines.Json3D(m, r, _pin));
    }

    [RelayCommand] private void SaveSightPng()
    {
        if (_sight is not { } r || _model is not { } m) return;
        try
        {
            var dir = Path.Combine(_outputDir, "Hole Sim");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"H{m.Number:00} sightlines {r.Tee}.png");
            File.WriteAllBytes(path, Sightlines.RenderPng(m, r, _pin));
            SightStatus = $"Saved {path}";
        }
        catch (Exception ex) { SightStatus = $"Could not save the picture: {ex.Message}"; }
    }
}
