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
            var themed = options with { Theme = theme };
            if (theme == MapThemeKind.Record)
            {
                files.AddRange(BuildRecord(course, layers, themed, Path.Combine(outputDir, $"{baseName} - Scorecard Map ({MapTheme.For(theme).Name})"), pdf, scale, log));
                continue;
            }
            if (theme == MapThemeKind.FieldGuide)
            {
                files.AddRange(BuildFieldGuide(course, layers, themed, Path.Combine(outputDir, $"{baseName} - Scorecard Map ({MapTheme.For(theme).Name})"), pdf, scale, log));
                continue;
            }
            if (theme == MapThemeKind.ArtisanPlan)
            {
                files.AddRange(BuildArtisanPlan(course, layers, themed, Path.Combine(outputDir, $"{baseName} - Scorecard Map ({MapTheme.For(theme).Name})"), pdf, scale, log));
                continue;
            }
            if (theme == MapThemeKind.OcmStyle)
            {
                files.AddRange(BuildOcmStyle(course, layers, themed, Path.Combine(outputDir, $"{baseName} - Scorecard Map ({MapTheme.For(theme).Name})"), pdf, scale, log));
                continue;
            }
            if (theme == MapThemeKind.HurdzanStyle)
            {
                files.AddRange(BuildHurdzanStyle(course, layers, themed, Path.Combine(outputDir, $"{baseName} - Scorecard Map ({MapTheme.For(theme).Name})"), pdf, scale, log));
                continue;
            }
            if (theme == MapThemeKind.StrantzStyle)
            {
                files.AddRange(BuildStrantzStyle(course, layers, themed, Path.Combine(outputDir, $"{baseName} - Scorecard Map ({MapTheme.For(theme).Name})"), pdf, scale, log));
                continue;
            }
            if (theme == MapThemeKind.ClubMap)
            {
                files.AddRange(BuildClubMap(course, layers, themed, Path.Combine(outputDir, $"{baseName} - Scorecard Map ({MapTheme.For(theme).Name})"), pdf, scale, log));
                continue;
            }
            if (theme == MapThemeKind.Print1974)
            {
                files.AddRange(BuildPrint1974(course, layers, themed, Path.Combine(outputDir, $"{baseName} - Scorecard Map ({MapTheme.For(theme).Name})"), pdf, scale, log));
                continue;
            }
            if (theme == MapThemeKind.Gallery)
            {
                files.AddRange(BuildGallery(course, layers, themed, Path.Combine(outputDir, $"{baseName} - Scorecard Map ({MapTheme.For(theme).Name})"), pdf, scale, log));
                continue;
            }
            if (theme == MapThemeKind.CoursePortrait)
            {
                files.AddRange(BuildPortrait(course, layers, themed, Path.Combine(outputDir, $"{baseName} - Scorecard Map ({MapTheme.For(theme).Name})"), pdf, scale, log));
                continue;
            }
            using var renderer = new ScorecardMapRenderer(themed);
            var (page, land, rot) = renderer.Plan(layers);
            rotation = rot; landscape = land;

            string png = Path.Combine(outputDir, $"{baseName} - Scorecard Map ({MapTheme.For(theme).Name}).png");
            var info = new SKImageInfo((int)Math.Round(page.Width * scale), (int)Math.Round(page.Height * scale));
            using (var surface = SKSurface.Create(info))
            {
                surface.Canvas.Scale(scale);
                renderer.Draw(surface.Canvas, course.Name, course, layers);
                using var image = surface.Snapshot();
                using var data = image.Encode(SKEncodedImageFormat.Png, 100);
                using var f = File.Create(png);
                data.SaveTo(f);
            }
            files.Add(png);
            log?.Report($"{theme}: {(land ? "landscape" : "portrait")}, rotated {rot:0}°  →  {png}");

            if (pdf)
            {
                string pdfPath = Path.ChangeExtension(png, ".pdf");
                using var stream = File.Create(pdfPath);
                using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
                {
                    Title = $"{course.Name} — Scorecard Map", Author = options.Credit, Creator = "PGA 2K25 Course Designer",
                });
                renderer.Draw(doc.BeginPage(page.Width * 72 / 100, page.Height * 72 / 100).Also(c => c.Scale(0.72f)), course.Name, course, layers);
                doc.EndPage();
                doc.Close();
                files.Add(pdfPath);
            }
        }
        return new ScorecardMapResult(files, rotation, landscape);
    }

    static SKCanvas Also(this SKCanvas canvas, Action<SKCanvas> act) { act(canvas); return canvas; }

    /// <summary>The Course Portrait: 12 × 16 in (300 dpi at the default scale), north up; PNG, and a PDF of the art with vector type.</summary>
    static List<string> BuildPortrait(CourseModel course, CourseLayers layers, ScorecardMapOptions options, string stem, bool pdf, float scale, IProgress<string>? log)
    {
        using var renderer = new CoursePortraitRenderer(course, layers, options);
        var files = new List<string>();
        string png = stem + ".png";
        var info = new SKImageInfo((int)Math.Round(renderer.Page.Width * scale), (int)Math.Round(renderer.Page.Height * scale));
        using (var surface = SKSurface.Create(info))
        {
            surface.Canvas.Scale(scale);
            renderer.Draw(surface.Canvas, scale);
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var f = File.Create(png);
            data.SaveTo(f);
        }
        files.Add(png);
        log?.Report($"CoursePortrait: {(renderer.Landscape ? "landscape" : "portrait")}, north up, parcel {renderer.Parcel.Count} corners, " +
                    $"{(renderer.Land is null ? "no coast" : $"coast from {CoursePortraitRenderer.Foam(course).Count} foam objects")}  →  {png}");
        if (pdf)
        {
            string pdfPath = stem + ".pdf";
            using var stream = File.Create(pdfPath);
            using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
            {
                Title = $"{course.Name} — Course Portrait", Author = options.Credit, Creator = "PGA 2K25 Course Designer",
            });
            renderer.Draw(doc.BeginPage(renderer.Page.Width * 72 / 100, renderer.Page.Height * 72 / 100).Also(c => c.Scale(0.72f)), scale, jpegArt: true);
            doc.EndPage();
            doc.Close();
            files.Add(pdfPath);
        }
        return files;
    }

    /// <summary>The Gallery Print: 16 × 20 in (20 × 16 when the course is much wider than tall), 300 dpi at the default scale; PNG, and a vector PDF.</summary>
    static List<string> BuildGallery(CourseModel course, CourseLayers layers, ScorecardMapOptions options, string stem, bool pdf, float scale, IProgress<string>? log)
    {
        using var renderer = new GalleryRenderer(course, layers, options);
        var files = new List<string>();
        string png = stem + ".png";
        var info = new SKImageInfo((int)Math.Round(renderer.Page.Width * scale), (int)Math.Round(renderer.Page.Height * scale));
        using (var surface = SKSurface.Create(info))
        {
            surface.Canvas.Scale(scale);
            renderer.Draw(surface.Canvas);
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var f = File.Create(png);
            data.SaveTo(f);
        }
        files.Add(png);
        log?.Report($"Gallery: {(renderer.Landscape ? "landscape" : "portrait")}, rotated {renderer.Rotation:0}°, {renderer.Islands.Count} island rings  →  {png}");
        if (pdf)
        {
            string pdfPath = stem + ".pdf";
            using var stream = File.Create(pdfPath);
            using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
            {
                Title = $"{course.Name} — Gallery Print", Author = options.Credit, Creator = "PGA 2K25 Course Designer",
            });
            // Vectors throughout; the paper grain is a raster effect, so the PDF is drawn without it.
            renderer.Draw(doc.BeginPage(renderer.Page.Width * 72 / 100, renderer.Page.Height * 72 / 100).Also(c => c.Scale(0.72f)), texture: false);
            doc.EndPage();
            doc.Close();
            files.Add(pdfPath);
        }
        return files;
    }

    /// <summary>The Course Record: 16 × 12 in landscape, 300 dpi at the default scale; PNG, and a PDF drawn without the paper grade.</summary>
    static List<string> BuildRecord(CourseModel course, CourseLayers layers, ScorecardMapOptions options, string stem, bool pdf, float scale, IProgress<string>? log)
    {
        using var renderer = new CourseRecordRenderer(course, layers, options);
        var files = new List<string>();
        string png = stem + ".png";
        var info = new SKImageInfo((int)Math.Round(renderer.Page.Width * scale), (int)Math.Round(renderer.Page.Height * scale));
        using (var surface = SKSurface.Create(info))
        {
            surface.Canvas.Scale(scale);
            renderer.Draw(surface.Canvas);
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var f = File.Create(png);
            data.SaveTo(f);
        }
        files.Add(png);
        log?.Report($"Record: rotated {renderer.Projection.RotationDegrees:0}°, parcel {renderer.Parcel.Count} corners  →  {png}");
        if (pdf)
        {
            string pdfPath = stem + ".pdf";
            using var stream = File.Create(pdfPath);
            using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
            {
                Title = $"{course.Name} — Course Record", Author = options.Credit, Creator = "PGA 2K25 Course Designer", RasterDpi = 300,
            });
            renderer.Draw(doc.BeginPage(renderer.Page.Width * 72 / 100, renderer.Page.Height * 72 / 100).Also(c => c.Scale(0.72f)), grade: false);
            doc.EndPage();
            doc.Close();
            files.Add(pdfPath);
        }
        return files;
    }

    /// <summary>The Field Guide: 18 × 24 in portrait, 300 dpi at the default scale; PNG and a vector PDF.</summary>
    static List<string> BuildFieldGuide(CourseModel course, CourseLayers layers, ScorecardMapOptions options, string stem, bool pdf, float scale, IProgress<string>? log)
    {
        using var renderer = new FieldGuideRenderer(course, layers, options);
        var files = new List<string>();
        string png = stem + ".png";
        var info = new SKImageInfo((int)Math.Round(renderer.Page.Width * scale), (int)Math.Round(renderer.Page.Height * scale));
        using (var surface = SKSurface.Create(info))
        {
            surface.Canvas.Scale(scale);
            renderer.Draw(surface.Canvas);
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var f = File.Create(png);
            data.SaveTo(f);
        }
        files.Add(png);
        log?.Report($"Field Guide: rotated {renderer.Projection.RotationDegrees:0}°  →  {png}");
        if (pdf)
        {
            string pdfPath = stem + ".pdf";
            using var stream = File.Create(pdfPath);
            using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
            {
                Title = $"{course.Name} — Field Guide", Author = options.Credit, Creator = "PGA 2K25 Course Designer", RasterDpi = 300,
            });
            renderer.Draw(doc.BeginPage(renderer.Page.Width * 72 / 100, renderer.Page.Height * 72 / 100).Also(c => c.Scale(0.72f)));
            doc.EndPage();
            doc.Close();
            files.Add(pdfPath);
        }
        return files;
    }

    /// <summary>The Artisan Plan: 40 × 24 in landscape, art at up to 200 dpi; PNG, and a PDF.</summary>
    static List<string> BuildArtisanPlan(CourseModel course, CourseLayers layers, ScorecardMapOptions options, string stem, bool pdf, float scale, IProgress<string>? log)
    {
        using var renderer = new ArtisanPlanRenderer(course, layers, options);
        var files = new List<string>();
        string png = stem + ".png";
        float s = Math.Min(scale, 2f);
        var info = new SKImageInfo((int)Math.Round(renderer.Page.Width * s), (int)Math.Round(renderer.Page.Height * s));
        using (var surface = SKSurface.Create(info))
        {
            surface.Canvas.Scale(s);
            renderer.Draw(surface.Canvas);
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var f = File.Create(png);
            data.SaveTo(f);
        }
        files.Add(png);
        log?.Report($"Artisan Plan: turned {renderer.View.RotationDegrees:0}°, viewed from {renderer.View.ElevationDegrees:0}° up, " +
                    $"{renderer.ScrubMasses.Count} scrub clumps  →  {png}");
        if (pdf)
        {
            string pdfPath = stem + ".pdf";
            using var stream = File.Create(pdfPath);
            using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
            {
                Title = $"{course.Name} — Artisan Plan", Author = options.Credit, Creator = "PGA 2K25 Course Designer", RasterDpi = 200,
            });
            renderer.Draw(doc.BeginPage(renderer.Page.Width * 72 / 100, renderer.Page.Height * 72 / 100).Also(c => c.Scale(0.72f)));
            doc.EndPage();
            doc.Close();
            files.Add(pdfPath);
        }
        return files;
    }

    /// <summary>The Strantz Style: 14 × 11 in landscape, 300 dpi at the default scale; PNG, and a PDF with a vector plan over a picture of the leather.</summary>
    static List<string> BuildStrantzStyle(CourseModel course, CourseLayers layers, ScorecardMapOptions options, string stem, bool pdf, float scale, IProgress<string>? log)
    {
        using var renderer = new StrantzPlanRenderer(course, layers, options);
        var files = new List<string>();
        string png = stem + ".png";
        var info = new SKImageInfo((int)Math.Round(renderer.Page.Width * scale), (int)Math.Round(renderer.Page.Height * scale));
        using (var surface = SKSurface.Create(info))
        {
            surface.Canvas.Scale(scale);
            renderer.Draw(surface.Canvas);
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var f = File.Create(png);
            data.SaveTo(f);
        }
        files.Add(png);
        log?.Report($"Strantz Style: rotated {renderer.Projection.RotationDegrees:0}°  →  {png}");
        if (pdf)
        {
            string pdfPath = stem + ".pdf";
            using var stream = File.Create(pdfPath);
            using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
            {
                Title = $"{course.Name} — Strantz Style", Author = options.Credit, Creator = "PGA 2K25 Course Designer", RasterDpi = 300,
            });
            renderer.Draw(doc.BeginPage(renderer.Page.Width * 72 / 100, renderer.Page.Height * 72 / 100).Also(c => c.Scale(0.72f)), leatherAsImage: true);
            doc.EndPage();
            doc.Close();
            files.Add(pdfPath);
        }
        return files;
    }

    /// <summary>The OCM Style: 17 × 11 in landscape, 300 dpi at the default scale; PNG and a vector PDF.</summary>
    static List<string> BuildOcmStyle(CourseModel course, CourseLayers layers, ScorecardMapOptions options, string stem, bool pdf, float scale, IProgress<string>? log)
    {
        using var renderer = new OcmPlanRenderer(course, layers, options);
        var files = new List<string>();
        string png = stem + ".png";
        var info = new SKImageInfo((int)Math.Round(renderer.Page.Width * scale), (int)Math.Round(renderer.Page.Height * scale));
        using (var surface = SKSurface.Create(info))
        {
            surface.Canvas.Scale(scale);
            renderer.Draw(surface.Canvas);
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var f = File.Create(png);
            data.SaveTo(f);
        }
        files.Add(png);
        log?.Report($"OCM Style: rotated {renderer.Projection.RotationDegrees:0}°, contours every {renderer.IntervalFeet:0} ft  →  {png}");
        if (pdf)
        {
            string pdfPath = stem + ".pdf";
            using var stream = File.Create(pdfPath);
            using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
            {
                Title = $"{course.Name} — OCM Style", Author = options.Credit, Creator = "PGA 2K25 Course Designer", RasterDpi = 300,
            });
            renderer.Draw(doc.BeginPage(renderer.Page.Width * 72 / 100, renderer.Page.Height * 72 / 100).Also(c => c.Scale(0.72f)));
            doc.EndPage();
            doc.Close();
            files.Add(pdfPath);
        }
        return files;
    }

    /// <summary>The Hurdzan Style: 17 × 11 in landscape, 300 dpi at the default scale over art at up to 200 dpi; PNG, and a PDF with the art as a JPEG.</summary>
    static List<string> BuildHurdzanStyle(CourseModel course, CourseLayers layers, ScorecardMapOptions options, string stem, bool pdf, float scale, IProgress<string>? log)
    {
        using var renderer = new HurdzanStyleRenderer(course, layers, options);
        var files = new List<string>();
        string png = stem + ".png";
        var info = new SKImageInfo((int)Math.Round(renderer.Page.Width * scale), (int)Math.Round(renderer.Page.Height * scale));
        using (var surface = SKSurface.Create(info))
        {
            surface.Canvas.Scale(scale);
            renderer.Draw(surface.Canvas, scale);
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var f = File.Create(png);
            data.SaveTo(f);
        }
        files.Add(png);
        log?.Report($"Hurdzan Style: turned {renderer.View.RotationDegrees:0}°, viewed from {renderer.View.ElevationDegrees:0}° up, " +
                    $"{renderer.TreeCount} trees and {renderer.BushCount} bushes  →  {png}");
        if (pdf)
        {
            string pdfPath = stem + ".pdf";
            using var stream = File.Create(pdfPath);
            using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
            {
                Title = $"{course.Name} — Hurdzan Style", Author = options.Credit, Creator = "PGA 2K25 Course Designer", RasterDpi = 300,
            });
            renderer.Draw(doc.BeginPage(renderer.Page.Width * 72 / 100, renderer.Page.Height * 72 / 100).Also(c => c.Scale(0.72f)), scale, jpegArt: true);
            doc.EndPage();
            doc.Close();
            files.Add(pdfPath);
        }
        return files;
    }

    /// <summary>The 1974 Print: 24 × 18 in either way up (or 27 × 18), shaped to the course; art at up to 200 dpi; PNG, and a PDF with the art as a JPEG.</summary>
    static List<string> BuildPrint1974(CourseModel course, CourseLayers layers, ScorecardMapOptions options, string stem, bool pdf, float scale, IProgress<string>? log)
    {
        using var renderer = new Print1974Renderer(course, layers, options);
        var files = new List<string>();
        string png = stem + ".png";
        var info = new SKImageInfo((int)Math.Round(renderer.Page.Width * scale), (int)Math.Round(renderer.Page.Height * scale));
        using (var surface = SKSurface.Create(info))
        {
            surface.Canvas.Scale(scale);
            renderer.Draw(surface.Canvas, scale);
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var f = File.Create(png);
            data.SaveTo(f);
        }
        files.Add(png);
        log?.Report($"1974 Print: {renderer.Page.Width / 100:0} × {renderer.Page.Height / 100:0} in, rotated {renderer.Projection.RotationDegrees:0}°, site \"{string.Join(" / ", renderer.SiteLines)}\"  →  {png}");
        if (pdf)
        {
            string pdfPath = stem + ".pdf";
            using var stream = File.Create(pdfPath);
            using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
            {
                Title = $"{course.Name} — 1974 Print", Author = options.Credit, Creator = "PGA 2K25 Course Designer", RasterDpi = 200,
            });
            renderer.Draw(doc.BeginPage(renderer.Page.Width * 72 / 100, renderer.Page.Height * 72 / 100).Also(c => c.Scale(0.72f)), 2f, jpegArt: true);
            doc.EndPage();
            doc.Close();
            files.Add(pdfPath);
        }
        return files;
    }

    /// <summary>The Club Map: 18 in on the short side, shaped to the course; art at up to 200 dpi; PNG, and a PDF with the art as a JPEG.</summary>
    static List<string> BuildClubMap(CourseModel course, CourseLayers layers, ScorecardMapOptions options, string stem, bool pdf, float scale, IProgress<string>? log)
    {
        using var renderer = new ClubMapRenderer(course, layers, options);
        var files = new List<string>();
        string png = stem + ".png";
        var info = new SKImageInfo((int)Math.Round(renderer.Page.Width * scale), (int)Math.Round(renderer.Page.Height * scale));
        using (var surface = SKSurface.Create(info))
        {
            surface.Canvas.Scale(scale);
            renderer.Draw(surface.Canvas, scale);
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var f = File.Create(png);
            data.SaveTo(f);
        }
        files.Add(png);
        log?.Report($"ClubMap: {renderer.Page.Width / 100:0} × {renderer.Page.Height / 100:0} in, rotated {renderer.Projection.RotationDegrees:0}°, {renderer.Land.Count} land rings  →  {png}");
        if (pdf)
        {
            string pdfPath = stem + ".pdf";
            using var stream = File.Create(pdfPath);
            using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
            {
                Title = $"{course.Name} — Club Map", Author = options.Credit, Creator = "PGA 2K25 Course Designer", RasterDpi = 200,
            });
            renderer.Draw(doc.BeginPage(renderer.Page.Width * 72 / 100, renderer.Page.Height * 72 / 100).Also(c => c.Scale(0.72f)), 2f, jpegArt: true);
            doc.EndPage();
            doc.Close();
            files.Add(pdfPath);
        }
        return files;
    }

    static string SafeFileName(string name) =>
        string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
}
