using System.Text.Json.Serialization;
using Pga2K25.TerrainMap;

namespace Pga2K25.Studio.Services;

/// <summary>
/// A course's terrain map options, saved with its other settings. The live view, the terrain map build and the
/// hole sheets all use them; only the printed resolution is for the build alone.
/// </summary>
public sealed class TerrainSettings
{
    public const string Routing = "Routing", WholePlot = "Whole plot", Buildable = "Buildable ground";

    public string Area { get; set; } = Routing;
    public double MarginMetres { get; set; } = 150;
    /// <summary>Contour interval in feet; null picks the smallest of 1 / 2 / 5 / 10 … that fits.</summary>
    public double? IntervalFeet { get; set; }
    public int IndexEvery { get; set; } = 5;
    public double GridYards { get; set; } = 100;
    public string Shading { get; set; } = "Relief";
    public bool ShowSurfaces { get; set; } = true;
    public bool ShowGrid { get; set; } = true;
    public bool ShowHilltops { get; set; } = true;
    public bool ShowWater { get; set; } = true;
    /// <summary>Dashed water-plane rectangles: where lowering the ground would flood.</summary>
    public bool ShowWaterFootprints { get; set; }
    /// <summary>Green-site circles on holes whose green spline is drawn (off: only greens not yet drawn keep theirs).</summary>
    public bool ShowDrawnGreenSites { get; set; } = true;
    /// <summary>Relief lit from the game's sun instead of the page's upper left.</summary>
    public bool SunLight { get; set; }
    /// <summary>
    /// The live map turned to the game's opening view of a plot: south at the top (+Z away from the camera, +X to the
    /// right), the north-up map turned 180°. Studio only; printed maps stay north up.
    /// </summary>
    public bool GameView { get; set; }
    /// <summary>Pixels per metre of the built PNG.</summary>
    public double PrintPixelsPerMetre { get; set; } = 4;

    public const string SketchesOff = "Off", SketchesThisHole = "This hole", SketchesAll = "All holes";
    /// <summary>Scanned hole sketches over the live map: off, the selected hole's, or every hole's.</summary>
    public string Sketches { get; set; } = SketchesAll;
    public const string ColourByType = "By type", ColourByHole = "By hole", ColourPlain = "Plain";
    /// <summary>How the sketches are coloured: shapes filled by what they are, each hole's lines in its own colour, or plain.</summary>
    public string? SketchColouring { get; set; }
    /// <summary>The earlier choice (each hole its own colour, or plain); off is still honoured until a colouring is picked.</summary>
    public bool SketchColours { get; set; } = true;
    public double SketchOpacity { get; set; } = 0.9;
    /// <summary>The selected hole's whole scanned sheet instead of just its pencil.</summary>
    public bool SketchScan { get; set; }
    /// <summary>Also the traced construction lines: shot lines through the lettered aim points, aim dots, hatching.</summary>
    public bool SketchConstruction { get; set; }
    /// <summary>The scanned pencil as it is instead of the traced lines.</summary>
    public bool SketchRawPencil { get; set; }
    public bool ShowNotes { get; set; } = true;

    /// <summary>The designer's planting over the live map (the map toolbar's Planting toggle).</summary>
    public bool ShowPlanting { get; set; }
    public bool PlantTrees { get; set; } = true;
    public bool PlantBushes { get; set; } = true;
    public bool PlantGrass { get; set; } = true;
    public bool PlantFlowers { get; set; } = true;
    public bool PlantWalls { get; set; } = true;
    /// <summary>Where the designer cleared the game's own trees and detail.</summary>
    public bool PlantCleared { get; set; } = true;
    public bool TreesByType { get; set; } = true;
    /// <summary>Builds print the planting layers that are switched on: on the terrain map by default, not on hole sheets.</summary>
    public bool PrintPlantingOnMap { get; set; } = true;
    public bool PrintPlantingOnSheets { get; set; }

    [JsonIgnore]
    public PlantingLayers PlantingLayers =>
        (PlantTrees ? PlantingLayers.Trees : 0) | (PlantBushes ? PlantingLayers.Bushes : 0) | (PlantGrass ? PlantingLayers.Grass : 0)
        | (PlantFlowers ? PlantingLayers.Flowers : 0) | (PlantWalls ? PlantingLayers.Walls : 0) | (PlantCleared ? PlantingLayers.Cleared : 0);

    public TerrainMapOptions ToOptions(string credit, double? pixelsPerMetre = null) => new()
    {
        Extent = Area switch { WholePlot => MapExtent.FullPlot, Buildable => MapExtent.Buildable, _ => MapExtent.Routing },
        MarginMetres = MarginMetres,
        ContourIntervalFeet = IntervalFeet,
        IndexEvery = IndexEvery,
        GridYards = ShowGrid ? GridYards : 0,
        Shading = Shading switch { "Slope" => ReliefShading.Slope, "Plain" => ReliefShading.None, _ => ReliefShading.Relief },
        ShowFeatures = ShowSurfaces,
        ShowSummits = ShowHilltops,
        ShowWater = ShowWater,
        ShowWaterFootprints = ShowWaterFootprints,
        ShowDrawnGreenSites = ShowDrawnGreenSites,
        SunLight = SunLight,
        PixelsPerMetre = pixelsPerMetre ?? PrintPixelsPerMetre,
        Planting = PrintPlantingOnMap ? PlantingLayers : PlantingLayers.None,
        TreesByType = TreesByType,
        Credit = credit,
    };

    /// <summary>The hole sheets' options: the plot map's interval would be too coarse there, and planting has its own switch.</summary>
    public TerrainMapOptions ToSheetOptions(string credit) =>
        ToOptions(credit) with { ContourIntervalFeet = null, Planting = PrintPlantingOnSheets ? PlantingLayers : PlantingLayers.None };

    /// <summary>The options that change what is surveyed (and so need a fresh survey, not just a redraw).</summary>
    [JsonIgnore]
    public (string, double, double?, int, bool) SurveyKey => (Area, MarginMetres, IntervalFeet, IndexEvery, ShowWater);
}
