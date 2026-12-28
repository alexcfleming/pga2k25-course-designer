using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.Studio.Services;
using Pga2K25.TerrainMap;

namespace Pga2K25.Studio.ViewModels;

/// <summary>One picture of the terrain with every hole's sketch on it, to send to someone (<see cref="SharePicture"/>).</summary>
public partial class WorkspaceViewModel
{
    const string ReplacesHint = "Making another replaces this one.";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSharePicture))] private string? _sharePicturePath;
    [ObservableProperty] private string _sharePictureText = "";
    [ObservableProperty] private string _sharePictureHint = ReplacesHint;
    [ObservableProperty] private string _sharePictureError = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanMakeSharePicture)), NotifyPropertyChangedFor(nameof(SharePictureLabel))] private bool _sharePictureDrawing;

    public bool HasSharePicture => SharePicturePath is not null;
    public bool CanMakeSharePicture => !SharePictureDrawing;
    public string SharePictureLabel => SharePictureDrawing ? "Making the picture…" : "Make a picture to share";

    /// <summary>The picture follows the live map: its shading and layers, and how the sketches are coloured.</summary>
    public static SharePictureOptions ShareLook(TerrainSettings t, string credit) => new()
    {
        Map = t.ToOptions(credit) with { Planting = t.ShowPlanting ? t.PlantingLayers : PlantingLayers.None },
        Ink = (t.SketchColouring ?? (t.SketchColours ? TerrainSettings.ColourByType : TerrainSettings.ColourPlain)) switch
        {
            TerrainSettings.ColourByHole => SketchInk.ByHole,
            TerrainSettings.ColourPlain => SketchInk.Plain,
            _ => SketchInk.ByType,
        },
        Opacity = t.SketchOpacity,
        ShotLines = t.SketchConstruction,
        RawPencil = t.SketchRawPencil,
        Date = DateTime.Today,
    };

    /// <summary>The one made earlier, if it is still there.</summary>
    void FindSharePicture()
    {
        var file = new FileInfo(SharePicture.PathFor(OutputFolder, ProductStem));
        SharePicturePath = file.Exists ? file.FullName : null;
        if (file.Exists) SharePictureText = $"Made {file.LastWriteTime.ToString("d MMM", CultureInfo.InvariantCulture)} · {SizeText(file.Length)}";
        SharePictureHint = ReplacesHint;
    }

    static string SizeText(long bytes) => $"JPG, {(bytes / 1e6).ToString("0.0", CultureInfo.InvariantCulture)} MB";

    [RelayCommand] private async Task MakeSharePicture()
    {
        if (SharePictureDrawing) return;
        SharePictureError = "";
        if (_survey is not { } survey) { SharePictureError = "The map is still being drawn. Try again in a moment."; return; }
        SharePictureDrawing = true;
        var look = ShareLook(Terrain, Settings.Credit);
        string folder = SketchFolder, path = SharePicture.PathFor(OutputFolder, ProductStem);
        try
        {
            var made = await Task.Run(() => SharePicture.Write(survey, folder, path, look));
            SharePicturePath = made.Path;
            SharePictureText = $"Picture ready · {SizeText(made.Bytes)}";
            SharePictureHint = ReplacesHint;
            Status = $"Made a picture of the course with {made.Sketched} sketched hole{(made.Sketched == 1 ? "" : "s")}";
        }
        catch (Exception ex)
        {
            Program.LogCrash(ex);
            SharePictureError = ex is IOException or UnauthorizedAccessException
                ? "The picture could not be saved. If the last one is open in another app, close it and try again."
                : $"The picture could not be made: {ex.Message}";
        }
        finally { SharePictureDrawing = false; }
    }

    public void SharePictureCopied() => SharePictureHint = "Copied. Paste it into a message or an email.";

    [RelayCommand] private void OpenSharePicture() { if (SharePicturePath is { } f) OpenPath(f); }
    [RelayCommand] private void RevealSharePicture() { if (SharePicturePath is { } f && ShellOpen.Reveal(f) is { } fault) Status = fault; }
}
