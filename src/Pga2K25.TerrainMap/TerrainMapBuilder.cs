using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.TerrainMap;

public sealed record TerrainMapResult(string PngPath, SKSizeI Size, TerrainSurvey Survey)
{
    /// <summary>The vector copy, when <see cref="TerrainMapOptions.Pdf"/> asked for one.</summary>
    public string? PdfPath { get; init; }
}

public static class TerrainMapBuilder
{
    /// <summary>PDF's largest page side, points (200 in).</summary>
    const float MaxPdfPoints = 14400;

    /// <summary>Writes "&lt;course&gt; - Terrain Map.png" (and .pdf, if asked) to <paramref name="outputDir"/>.</summary>
    public static TerrainMapResult Build(string coursePath, string outputDir, TerrainMapOptions options, IProgress<string>? log = null)
    {
        var course = CourseFile.Load(coursePath).ReadModel();
        course.NotWater = NotWaterMarks.Points(outputDir);
        using var ownLogos = options.Logos is null ? GreensBook.CourseLogoArt.Load(outputDir) : null;
        if (ownLogos is not null) options = options with { Logos = ownLogos };
        var place = CoursePlaces.Load(outputDir);
        if (string.IsNullOrWhiteSpace(options.Place)) options = options with { Place = place.Line };
        if (place.ShowsSite) options = options with { SiteInset = true };
        if (place.ShowsRegion && options.Region is null)
            options = options with { Region = Maps.RegionGenerator.Generate(Maps.RegionGenerator.Parse(place.Shape), place.Seed, Maps.OceanFinder.SeaBearing(place, course), place.SizeKm) };
        if (options.Wind is null && place.Rose(Maps.OceanFinder.SeaBearing(place, course)) is { } wind)
            options = options with { Wind = wind };
        if (options.Region is not null && string.IsNullOrWhiteSpace(options.RegionName))
            options = options with { RegionName = place.PlaceLines.FirstOrDefault() ?? "" };

        var survey = TerrainSurvey.Build(course, options);
        log?.Report($"Terrain: {course.HeightStamps.Count:N0} stamps replayed over {(survey.Max.X - survey.Min.X):0} × {(survey.Max.Z - survey.Min.Z):0} m " +
                    $"at {options.Terrain.CellMetres:0.##} m; relief {survey.MaxFeet:0} ft.");
        log?.Report($"Contours: every {survey.IntervalFeet:0.##} ft ({survey.Contours.Count(c => c.Index)} index / {survey.Contours.Count:N0} lines), " +
                    $"{survey.Summits.Count} hilltop spot heights.");
        log?.Report(survey.SeaLevelMetres is { } sea
            ? $"Sea level {sea:0.##} m ({(TerrainSurvey.OceanPropLevel(course) is null ? "the game's sea plane" : "ocean props")}); shoreline traced in {survey.Shoreline.Count} piece(s){ShoreCheck(survey)}; elevations above sea level."
            : "No sea on the sheet; elevations above the lowest point.");
        if (course.HasWater && options.ShowWater) log?.Report(PaintedWaterNote(survey));
        if (survey.Holes.Count == 0)
            log?.Report($"No holes routed: whole plot mapped; landmarks: {string.Join(", ", survey.Landmarks.Where(l => !l.Minor).Select(l => l.Name).DefaultIfEmpty("none"))}.");
        foreach (var h in survey.Holes)
            log?.Report($"Hole {h.Hole.Number,2}: par {h.Hole.Par}, {h.Yards} yds, tee {h.TeeFeet:0} ft → green {h.GreenFeet:0} ft " +
                        $"({h.ChangeFeet:+0;-0;0} ft), {SiteNote(h)}.");

        using var renderer = new TerrainMapRenderer(options);
        var size = renderer.PageSize(survey);
        var info = new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info)
            ?? throw new InvalidOperationException($"Could not allocate a {size.Width} × {size.Height} px image; lower the resolution.");
        renderer.Draw(surface.Canvas, survey);

        Directory.CreateDirectory(outputDir);
        string baseName = string.Concat((string.IsNullOrWhiteSpace(course.Name) ? Path.GetFileNameWithoutExtension(coursePath) : course.Name)
            .Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        string path = Path.Combine(outputDir, $"{baseName} - Terrain Map.png");
        // Lossless at any effort; full effort took longer than the rest of the map put together.
        using (var pixmap = surface.PeekPixels())
        using (var data = GreensBook.PngFile.Encode(pixmap))
        using (var f = File.Create(path))
            data.SaveTo(f);
        log?.Report($"Terrain map ({size.Width:N0} × {size.Height:N0} px): {path}");

        string? pdfPath = null;
        if (options.Pdf)
        {
            pdfPath = Path.ChangeExtension(path, ".pdf");
            double dpi = WritePdf(pdfPath, course.Name, size, options, canvas => renderer.Draw(canvas, survey));
            log?.Report($"Terrain map PDF ({size.Width / dpi:0.#} × {size.Height / dpi:0.#} in at {dpi:0} dpi): {pdfPath}");
        }
        return new TerrainMapResult(path, size, survey) { PdfPath = pdfPath };
    }

    /// <summary>
    /// One page drawn by the same renderer, in pixels scaled to points: contours, routing, labels and the panel stay
    /// vector, and only the shading is an image. Returns the dpi the page size came from.
    /// </summary>
    static double WritePdf(string path, string courseName, SKSizeI size, TerrainMapOptions options, Action<SKCanvas> draw)
    {
        double dpi = Math.Max(options.PrintDpi, Math.Max(size.Width, size.Height) * 72.0 / MaxPdfPoints);
        float scale = (float)(72 / dpi);
        using var stream = File.Create(path);
        using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
        {
            Title = $"{courseName} — Terrain map",
            Author = options.Credit,
            Creator = "PGA 2K25 Course Designer",
            RasterDpi = (float)dpi,
            EncodingQuality = 100,
        });
        var canvas = doc.BeginPage(size.Width * scale, size.Height * scale);
        canvas.Scale(scale);
        draw(canvas);
        doc.EndPage();
        doc.Close();
        return dpi;
    }

    internal static string SiteNote(HoleRouting h) =>
        $"{(h.GreenSiteIsDrawn ? "drawn green" : "green site")} {h.GreenSiteGradePct:0.0}% tilt, ±{h.GreenSiteReliefFeet:0.0} ft";

    /// <summary>The inland water: how the entries were read, then each body's level, area, depth and any joining channel.</summary>
    static string PaintedWaterNote(TerrainSurvey s)
    {
        double Feet(double m) => (m - s.DatumMetres) * TerrainSurvey.FeetPerMetre;
        if (s.InlandWater is not { } water)
        {
            var levels = s.Course.Water.Select(w => Math.Round(Feet(w.Level))).Distinct().Order();
            return $"Water: {s.Course.Water.Count} entr{(s.Course.Water.Count == 1 ? "y" : "ies")} at {string.Join(", ", levels)} ft" +
                   $" and {s.Course.WaterPaths.Count} water-tool path(s), none on the sheet.";
        }
        int planes = water.Strokes.Where(k => k.Kind == WaterKind.Plane).Sum(k => k.Members.Count);
        int strokes = water.Strokes.Count(k => k.Kind == WaterKind.CutStroke);
        int ponds = s.Course.WaterPaths.Count(p => p.IsBody), streams = s.Course.WaterPaths.Count - ponds;
        string kinds = string.Join(", ", new[]
        {
            planes > 0 ? $"{planes} water plane{(planes == 1 ? "" : "s")}" : null,
            strokes > 0 ? $"{strokes} painted stroke{(strokes == 1 ? "" : "s")}" : null,
            ponds > 0 ? $"{ponds} body-of-water outline{(ponds == 1 ? "" : "s")}" : null,
            streams > 0 ? $"{streams} running-water path{(streams == 1 ? "" : "s")}" : null,
        }.Where(t => t is not null));
        var bodies = water.Bodies.OrderByDescending(b => b.AreaM2).Select(b =>
            $"{Feet(b.Level):0} ft {b.AreaM2:N0} m²" +
            (b.MaxDepthMetres > 0 ? $" ({b.MaxDepthMetres * TerrainSurvey.FeetPerMetre:0} ft deep)" : "") +
            (b.ChannelMetres > 0 ? $" + {b.ChannelMetres:0} m shallow channel" : ""));
        return $"Water: {kinds}; {water.Bodies.Count} bod{(water.Bodies.Count == 1 ? "y" : "ies")} on the sheet: {string.Join("; ", bodies)}.";
    }

    /// <summary>How far the on-sheet surf props sit from the modelled shoreline: a check on the terrain replay.</summary>
    static string ShoreCheck(TerrainSurvey s)
    {
        var pts = s.Shoreline.SelectMany(l => l).Where((_, i) => i % 4 == 0).ToList();
        var props = s.Course.PlacedObjects
            .Where(p => p.AssetPath.Contains("Ocean", StringComparison.OrdinalIgnoreCase)
                        && p.Position.X >= s.Min.X && p.Position.X <= s.Max.X && p.Position.Z >= s.Min.Z && p.Position.Z <= s.Max.Z)
            .Select(p => (Distance: pts.Count == 0 ? 0 : pts.Min(q => Vec2.Distance(p.Position, q)), Wet: s.IsWater(s.Field.Sample(p.Position))))
            .OrderBy(p => p.Distance).ToList();
        return props.Count == 0 || pts.Count == 0 ? ""
            : $" ({props.Count} surf props on the sheet, {props.Count(p => p.Wet)} offshore; median {props[props.Count / 2].Distance:0} m " +
              $"from the line, worst {props[^1].Distance:0} m)";
    }
}

public sealed record HoleSheetResult(IReadOnlyList<string> PngPaths, string? PdfPath, IReadOnlyList<HoleSheet> Sheets);

public static class HoleSheetBuilder
{
    /// <summary>
    /// Every sheet's 0 ft, the same as the course terrain map's: sea level, or the lowest ground of the routing
    /// window; and whether that is sea level.
    /// </summary>
    public static (double Datum, bool SeaLevel) PlotDatum(CourseModel course, HoleSheetOptions options)
    {
        var plot = TerrainSurvey.Build(course, options.Map with
        {
            Terrain = options.Map.Terrain with { CellMetres = 4 }, ShowSummits = false, ContourIntervalFeet = 100,
        });
        return (plot.DatumMetres, plot.SeaLevelMetres is not null);
    }

    /// <summary>
    /// Writes one Letter-size terrain sketch sheet per selected hole: PNGs in "&lt;course&gt; - Hole Sheets/"
    /// and a PDF with one page per hole ("&lt;course&gt; - Hole Sheets.pdf"), both print at true scale.
    /// </summary>
    public static HoleSheetResult Build(string coursePath, string outputDir, HoleSheetOptions options,
        IEnumerable<int>? holeNumbers = null, IProgress<string>? log = null)
    {
        var course = CourseFile.Load(coursePath).ReadModel();
        course.NotWater = NotWaterMarks.Points(outputDir);
        using var ownLogos = options.Map.Logos is null ? GreensBook.CourseLogoArt.Load(outputDir) : null;
        if (ownLogos is not null) options = options with { Map = options.Map with { Logos = ownLogos } };
        var selected = holeNumbers?.ToHashSet();
        var holes = course.Holes.Where(h => selected is null || selected.Contains(h.Number)).ToList();
        if (holes.Count == 0) throw new InvalidOperationException("No matching holes found in the course.");
        var layers = Maps.CourseLayers.From(course);

        var (datum, sea) = PlotDatum(course, options);

        var sheets = new List<HoleSheet>();
        int atOnce = GreensBook.PagePool.AtOnce(megabytesPerPage: 400);
        foreach (var sheet in GreensBook.PagePool.InOrder(holes, atOnce, h => HoleSheet.Build(course, layers, h, options, datum, datumIsSeaLevel: sea)))
        {
            var h = sheet.Routing.Hole;
            sheets.Add(sheet);
            var r = sheet.Routing;
            log?.Report($"Hole {h.Number,2}: par {h.Par}, {r.Yards} yds, sheet {(sheet.Along.To - sheet.Along.From) * TerrainSurvey.YardsPerMetre:0} × " +
                        $"{(sheet.Across.To - sheet.Across.From) * TerrainSurvey.YardsPerMetre:0} yds, {sheet.Survey.IntervalFeet:0.##} ft contours, " +
                        $"tee {r.TeeFeet:0} → green {r.GreenFeet:0} ft, {TerrainMapBuilder.SiteNote(r)}.");
        }

        string baseName = string.Concat((string.IsNullOrWhiteSpace(course.Name) ? Path.GetFileNameWithoutExtension(coursePath) : course.Name)
            .Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        Directory.CreateDirectory(outputDir);
        using var renderer = new HoleSheetRenderer(options);

        var pngs = new List<string>();
        if (options.Png)
        {
            string dir = Path.Combine(outputDir, $"{baseName} - Hole Sheets");
            Directory.CreateDirectory(dir);
            var size = renderer.PixelSize;
            // Each page has a renderer of its own: a renderer keeps the page it is on.
            pngs.AddRange(GreensBook.PagePool.InOrder(sheets, atOnce, sheet =>
            {
                using var own = new HoleSheetRenderer(options);
                using var surface = SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
                own.Draw(surface.Canvas, course.Name, sheet);
                using var image = surface.Snapshot();
                using var data = Pga2K25.GreensBook.PngFile.Encode(image);
                string path = Path.Combine(dir, $"Hole_{sheet.Routing.Hole.Number:00}.png");
                using (var f = File.Create(path)) data.SaveTo(f);
                return path;
            }));
            log?.Report($"Hole sheet PNGs ({pngs.Count}, {size.Width} × {size.Height} px = 8.5 × 11 in at {options.Dpi:0} dpi): {dir}");
        }

        string? pdfPath = null;
        if (options.Pdf)
        {
            pdfPath = Path.Combine(outputDir, $"{baseName} - Hole Sheets.pdf");
            using var stream = File.Create(pdfPath);
            using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
            {
                Title = $"{course.Name} — Hole terrain sheets",
                Author = options.Map.Credit,
                Creator = "PGA 2K25 Course Designer",
                RasterDpi = (float)options.Dpi,
                EncodingQuality = 100,
            });
            foreach (var sheet in sheets)
            {
                var canvas = doc.BeginPage(HoleSheet.PageWidth, HoleSheet.PageHeight);
                canvas.Scale((float)(72 / options.Dpi));   // the renderer works in pixels at Dpi
                renderer.Draw(canvas, course.Name, sheet);
                doc.EndPage();
            }
            doc.Close();
            log?.Report($"Hole sheet PDF ({sheets.Count} Letter page(s)): {pdfPath}");
        }
        return new HoleSheetResult(pngs, pdfPath, sheets);
    }
}
