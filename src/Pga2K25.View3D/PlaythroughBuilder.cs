using System.Text;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;
using Pga2K25.TerrainMap;

namespace Pga2K25.View3D;

/// <summary>How fine the drone playthrough's own model of one hole is.</summary>
public sealed record PlaythroughOptions
{
    /// <summary>Ground kept round the hole (tees, line of play, green and every shot), metres.</summary>
    public double MarginMetres { get; init; } = 110;

    /// <summary>The ground replay's spacing, metres: finer than the course model's 1 m, so contours and edges stay sharp up close.</summary>
    public double CellMetres { get; init; } = 0.35;

    /// <summary>Most ground points along the longer side (a long par 5 coarsens a little to fit).</summary>
    public int MaxGrid { get; init; } = 2200;

    /// <summary>The ground picture's longer side, pixels (about 12 px a metre on a par 5).</summary>
    public int MaxTexture { get; init; } = 8192;

    /// <summary>The ground picture is never finer than this, pixels a metre.</summary>
    public double MaxPixelsPerMetre { get; init; } = 14;
}

/// <summary>
/// The drone playthrough page: the 3D view's page, built for one hole at a finer grid and picture than the whole
/// course's, with the hole's greens book green, the plan to play (the hole sim's, as JSON) and the playthrough
/// switched on. One file, no network, like the 3D view.
/// </summary>
public static class PlaythroughBuilder
{
    /// <summary>The page as text. <paramref name="mustSee"/> are world points the model must hold (every shot's start, landing and finish).</summary>
    public static string Html(CourseModel course, int holeNumber, string planJson, IEnumerable<Vec2> mustSee, string name,
        PlaythroughOptions? options = null, IProgress<string>? log = null)
    {
        options ??= new PlaythroughOptions();
        var hole = course.Holes.FirstOrDefault(h => h.Number == holeNumber) ?? throw new ArgumentException($"The course has no hole {holeNumber}.");
        var map = new TerrainMapOptions
        {
            Terrain = new TerrainModelOptions { CellMetres = options.CellMetres, LargeBrushHardness = 0.3 },
            ShowSummits = false, MinContourSpacingPixels = 0,
        };
        var layers = CourseLayers.From(course);
        var pts = hole.Tees.Concat(hole.Pins).Concat(mustSee).ToList();
        var routing = layers.Holes.FirstOrDefault(h => h.Hole.Number == holeNumber);
        if (routing is not null) pts.AddRange(routing.Route);
        if (pts.Count == 0) throw new InvalidOperationException($"Hole {holeNumber} has no tees, pins or line of play to show.");
        double m = options.MarginMetres;
        var min = new Vec2(pts.Min(p => p.X) - m, pts.Min(p => p.Z) - m);
        var max = new Vec2(pts.Max(p => p.X) + m, pts.Max(p => p.Z) + m);
        var survey = TerrainSurvey.Build(course, map, layers, min, max, _ => true, datumMetres: null);
        var view = new View3DOptions { MaxGrid = options.MaxGrid, MaxTexture = options.MaxTexture, MaxPixelsPerMetre = options.MaxPixelsPerMetre };
        var scene = Scene3D.From(survey, view);
        log?.Report($"Hole {holeNumber}: ground {scene.Width:N0} × {scene.Depth:N0} points at {scene.Cell:0.##} m over {(scene.Width - 1) * scene.Cell:0} × {(scene.Depth - 1) * scene.Cell:0} m.");
        string? greens = View3DBuilder.GreensJson(course, new GreensBookOptions(), name, log, n => n == holeNumber);
        return View3DBuilder.Html(scene, name, view, log, greens, planJson);
    }

    /// <summary>Writes the page to <paramref name="path"/> and returns its size in bytes.</summary>
    public static long Write(string path, string html)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, html, new UTF8Encoding(false));
        return new FileInfo(path).Length;
    }
}
