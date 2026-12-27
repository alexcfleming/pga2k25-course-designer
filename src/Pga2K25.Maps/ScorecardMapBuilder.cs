using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

public sealed record ScorecardMapResult(IReadOnlyList<string> Files, double RotationDegrees, bool Landscape);

public static class ScorecardMapBuilder
{
    /// <summary>
    /// Writes "&lt;course&gt; - Scorecard Map (&lt;theme name&gt;).png" (and optionally a PDF) for each theme.
    /// PNG resolution: 300 dpi on an 11 × 8.5 in page (3300 × 2550 px) at the default scale.
    /// </summary>
    public static ScorecardMapResult Build(string coursePath, string outputDir, ScorecardMapOptions options,
        IEnumerable<MapThemeKind>? themes = null, bool pdf = false, float scale = 3, IProgress<string>? log = null)
    {
        var course = CourseFile.Load(coursePath).ReadModel();
        course.NotWater = NotWaterMarks.Points(outputDir);
        var place = CoursePlaces.Load(outputDir);
        if (options.PlaceLines.Count == 0) options = options with { PlaceLines = place.PlaceLines };
        if (string.IsNullOrWhiteSpace(options.About)) options = options with { About = place.About.Trim() };
        if (options.Wind is null && place.Rose(OceanFinder.SeaBearing(place, course)) is { } wind) options = options with { Wind = wind };
        if (options.Watermark is null && place.ShowsRegion && place.Watermark)
            options = options with { Watermark = RegionGenerator.Generate(RegionGenerator.Parse(place.Shape), place.Seed, OceanFinder.SeaBearing(place, course), place.SizeKm) };
        var layers = CourseLayers.From(course);
        if (course.HasWater)
            layers.AddInlandWater(GreensBook.WaterTracer.Trace(course, new GreensBook.TerrainModelOptions { CellMetres = 0.5 }));
        log?.Report($"{course.Name}: {layers.Grass.Count} grass areas, {layers.Greens.Count} greens, " +
                    $"{layers.BunkerAreas.Count + layers.BunkerRibbons.Count} bunker shapes + {layers.BunkerBrushes.Count} bunker brushes, " +
                    $"{layers.WasteAreas.Count + layers.WasteRibbons.Count} waste shapes + {layers.WasteBrushes.Count} waste brushes, " +
                    $"{layers.WaterAreas.Count + layers.WaterWalls.Count + layers.WaterRibbons.Count} water shapes + {layers.WaterBodies.Count} ponds/creeks from water entries, " +
                    $"{layers.Paths.Count + layers.Roads.Count} paths/roads.");

        if (options.Holes is null) options = options with { Holes = CourseHolesFile.Load(outputDir) };
        using var ownLogos = options.Logos is null ? GreensBook.CourseLogoArt.Load(outputDir) : null;
        if (ownLogos is not null) options = options with { Logos = ownLogos };
        if (options.Holes.Tees.Count > 0 && options.Holes.Tees.Count != course.Holes.Max(h => Math.Max(1, h.Tees.Count)))
            log?.Report($"Holes card names {options.Holes.Tees.Count} tee sets but the course file has {course.Holes.Max(h => Math.Max(1, h.Tees.Count))}; " +
                        "extra names are not used, missing ones print as \"Tee n\".");

        Directory.CreateDirectory(outputDir);
        string baseName = SafeFileName(string.IsNullOrWhiteSpace(course.Name) ? Path.GetFileNameWithoutExtension(coursePath) : course.Name);
        var files = new List<string>();
        double rotation = 0; bool landscape = true;

        foreach (var theme in themes ?? [options.Theme])
        {
            string stem = Path.Combine(outputDir, $"{baseName} - Scorecard Map ({MapTheme.For(theme).Name})");
            using var sheet = ScorecardSheet.For(course, layers, options with { Theme = theme }, scale);
            if (sheet.Plan is { } plan) (rotation, landscape) = plan;
            files.Add(WritePng(sheet, stem + ".png"));
            log?.Report($"{sheet.Summary}  →  {stem}.png");
            if (pdf) files.Add(WritePdf(sheet, stem + ".pdf", course.Name, options.Credit));
        }
        return new ScorecardMapResult(files, rotation, landscape);
    }

    static string WritePng(ScorecardSheet sheet, string path)
    {
        var info = new SKImageInfo((int)Math.Round(sheet.Page.Width * sheet.Scale), (int)Math.Round(sheet.Page.Height * sheet.Scale));
        using var surface = SKSurface.Create(info);
        surface.Canvas.Scale(sheet.Scale);
        sheet.Draw(surface.Canvas);
        using var image = surface.Snapshot();
        using var data = GreensBook.PngFile.Encode(image);
        using var file = File.Create(path);
        data.SaveTo(file);
        return path;
    }

    static string WritePdf(ScorecardSheet sheet, string path, string courseName, string credit)
    {
        using var stream = File.Create(path);
        using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
        {
            Title = $"{courseName} — {sheet.PdfTitle}", Author = credit, Creator = "PGA 2K25 Course Designer", RasterDpi = sheet.PdfRasterDpi, EncodingQuality = 100,
        });
        // Pages are laid out in hundredths of an inch; a PDF counts in points.
        var canvas = doc.BeginPage(sheet.Page.Width * 72 / 100, sheet.Page.Height * 72 / 100);
        canvas.Scale(0.72f);
        (sheet.DrawPdf ?? sheet.Draw)(canvas);
        doc.EndPage();
        doc.Close();
        return path;
    }

    static string SafeFileName(string name) =>
        string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
}
