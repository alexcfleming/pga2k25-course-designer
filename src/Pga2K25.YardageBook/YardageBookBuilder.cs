using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.YardageBook;

/// <summary>What to write. The multi-page PDF workbook is the primary deliverable.</summary>
public sealed record YardageBookOutputs
{
    /// <summary>One PDF, one portrait 4.25 × 11 in page per hole, drawn as vectors (raster effects at 300 dpi).</summary>
    public bool Pdf { get; init; } = true;

    /// <summary>One PNG per hole ("&lt;course&gt; - Yardage Book/Hole_NN.png").</summary>
    public bool Pngs { get; init; }

    /// <summary>PNG resolution: pixels per page unit (100 units/in, so 3 = 300 dpi → 1275 × 3300 px).</summary>
    public float PngScale { get; init; } = 3;

    /// <summary>The pocket yardage book as well: a PDF to read, one to print and fold, and with <see cref="Pngs"/> a picture of each spread.</summary>
    public bool Pocket { get; init; }
}

public sealed record YardageBookResult(string? PdfPath, IReadOnlyList<string> PngPaths, IReadOnlyList<HoleAnalysis> Holes, PocketBookResult? Pocket = null);

public static class YardageBookBuilder
{
    /// <summary>PDF points per page unit (page units are 1/100 in; PDF points are 1/72 in).</summary>
    const float PointsPerUnit = 0.72f;

    public static YardageBookResult Build(string coursePath, string outputDir, YardageOptions options,
        YardageBookOutputs? outputs = null, IEnumerable<int>? holeNumbers = null, IProgress<string>? log = null, bool verbose = false)
    {
        outputs ??= new YardageBookOutputs();
        if (options.Holes is null) options = options with { Holes = CourseHolesFile.Load(outputDir) };
        using var ownLogos = options.Logos is null ? GreensBook.CourseLogoArt.Load(outputDir) : null;
        if (ownLogos is not null) options = options with { Logos = ownLogos };
        var course = CourseFile.Load(coursePath).ReadModel(outputDir);
        var layers = CourseLayers.From(course);
        var selected = holeNumbers?.ToHashSet();
        var holes = course.Holes.Where(h => selected is null || selected.Contains(h.Number)).ToList();
        if (holes.Count == 0) throw new InvalidOperationException("No matching holes found in the course.");

        double aspect = YardagePageRenderer.MapRect.Width / YardagePageRenderer.MapRect.Height;
        var rocksShown = GreensBook.RockOutlines.For(course);
        int rockCount = course.PlacedObjects.Count(GreensBook.RockCatalogue.IsRock);
        if (rockCount > 0) log?.Report($"Rocks: {rocksShown.Count} of {rockCount} show above the ground.");
        // Ponds and creeks once for the whole course: every page shares the same shorelines.
        var water = course.HasWater ? GreensBook.WaterTracer.Trace(course, options.Terrain) : null;
        if (water is not null)
            log?.Report($"Water: {water.Bodies.Count} bod{(water.Bodies.Count == 1 ? "y" : "ies")} from {course.Water.Count} water entr{(course.Water.Count == 1 ? "y" : "ies")} and {course.WaterPaths.Count} water-tool path{(course.WaterPaths.Count == 1 ? "" : "s")}.");
        var analyses = new List<HoleAnalysis>();
        int atOnce = GreensBook.PagePool.AtOnce(megabytesPerPage: 400);
        // The greens book's own reading of the green (its finer cell), on the same terrain model as the page.
        GreensBook.GreenAnalysis ReadGreen(Hole h) =>
            GreensBook.GreenAnalyzer.Analyze(course, h, new GreensBook.GreensBookOptions { Terrain = options.Terrain with { CellMetres = new GreensBook.TerrainModelOptions().CellMetres } });
        HoleAnalysis Read(Hole h)
        {
            var a = HoleAnalysis.Analyze(course, layers, h, options, aspect, water);
            if (options.Green3D) a.Green3D = ReadGreen(h);
            return a;
        }
        foreach (var a in GreensBook.PagePool.InOrder(holes, atOnce, Read))
        {
            var h = a.Hole;
            analyses.Add(a);
            log?.Report($"Hole {h.Number,2}: par {h.Par}, {a.LengthYards} yds, {a.BunkerLabels.Count} hazard numbers, " +
                        $"{a.Widths.Count} widths, {a.Spots.Count} spot heights, green {a.GreenDepthYards} deep, " +
                        $"tees {string.Join(" / ", a.TeeSets.Select(t => $"{t.Name} {t.Yards}"))}.");
            if (verbose) foreach (var d in a.Diagnostics) log?.Report("    " + d);
        }

        Directory.CreateDirectory(outputDir);
        string baseName = string.Concat((string.IsNullOrWhiteSpace(course.Name) ? Path.GetFileNameWithoutExtension(coursePath) : course.Name)
            .Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        using var renderer = new YardagePageRenderer(options);

        string? pdfPath = null;
        if (outputs.Pdf)
        {
            pdfPath = Path.Combine(outputDir, $"{baseName} - Yardage Book.pdf");
            using (var stream = File.Create(pdfPath))
            using (var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
            {
                Title = $"{course.Name} — Yardage Book",
                Author = options.Credit,
                Subject = $"{analyses.Count} hole(s), par {analyses.Sum(a => a.Hole.Par)}",
                Creator = "PGA 2K25 Course Designer",
                RasterDpi = 300,
                EncodingQuality = 100,
            }))
            {
                foreach (var a in analyses)
                {
                    // Portrait 4.25 × 11 in (306 × 792 pt).
                    var canvas = doc.BeginPage(YardagePageRenderer.PageWidth * PointsPerUnit, YardagePageRenderer.PageHeight * PointsPerUnit);
                    canvas.Scale(PointsPerUnit);
                    renderer.Draw(canvas, course.Name, a);
                    doc.EndPage();
                }
                doc.Close();
            }
            log?.Report($"Yardage book PDF ({analyses.Count} pages): {pdfPath}");
        }

        var pngs = new List<string>();
        if (outputs.Pngs)
        {
            string dir = Path.Combine(outputDir, $"{baseName} - Yardage Book");
            Directory.CreateDirectory(dir);
            var info = new SKImageInfo((int)(YardagePageRenderer.PageWidth * outputs.PngScale), (int)(YardagePageRenderer.PageHeight * outputs.PngScale));
            // Each page has a renderer of its own: a renderer keeps the page it is on.
            pngs.AddRange(GreensBook.PagePool.InOrder(analyses, atOnce, a =>
            {
                using var own = new YardagePageRenderer(options);
                using var surface = SKSurface.Create(info);
                surface.Canvas.Scale(outputs.PngScale);
                own.Draw(surface.Canvas, course.Name, a);
                using var image = surface.Snapshot();
                using var data = Pga2K25.GreensBook.PngFile.Encode(image);
                string path = Path.Combine(dir, $"Hole_{a.Hole.Number:00}.png");
                using (var f = File.Create(path)) data.SaveTo(f);
                return path;
            }));
            log?.Report($"Yardage book PNGs ({pngs.Count}, {info.Width} × {info.Height} px): {dir}");
        }
        PocketBookResult? pocket = null;
        if (outputs.Pocket)
        {
            // Read again for the pocket page's shape: its map shows a different window of the same ground.
            var small = GreensBook.PagePool.InOrder(analyses, atOnce, full =>
            {
                var a = HoleAnalysis.Analyze(course, layers, full.Hole, PocketBook.MapOptions(options), PocketBook.MapAspect, water);
                a.Green3D = full.Green3D ?? ReadGreen(full.Hole);
                return a;
            }).ToList();
            pocket = PocketBookWriter.Write(outputDir, baseName, course.Name, small, options, outputs.Pngs ? outputs.PngScale : null);
            log?.Report($"Pocket yardage book ({PocketBook.Pages(small.Count).Count} pages, {PocketBook.Pages(small.Count).Count / 4} sheets to print): {pocket.PrintPdf}");
        }
        return new YardageBookResult(pdfPath, pngs, analyses, pocket);
    }
}
