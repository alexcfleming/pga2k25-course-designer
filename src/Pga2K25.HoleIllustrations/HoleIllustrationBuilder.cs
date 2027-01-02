using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.HoleIllustrations;

/// <summary>What to write: the PDF (one plate per page) is the primary deliverable.</summary>
public sealed record IllustrationOutputs
{
    public bool Pdf { get; init; } = true;

    /// <summary>One 2550 × 3300 px PNG per hole ("&lt;course&gt; - Hole Illustrations/Hole_NN.png").</summary>
    public bool Pngs { get; init; }

    /// <summary>JPEG quality of the art raster embedded in the PDF (the type stays vector).</summary>
    public int PdfArtQuality { get; init; } = 90;

    /// <summary>Charcoal only: a layer contact sheet per plate beside its PNG (a tuning aid).</summary>
    public bool LayerSheets { get; init; }
}

public sealed record IllustrationResult(string? PdfPath, IReadOnlyList<string> PngPaths, IReadOnlyList<HoleAnalysis> Holes);

public static class HoleIllustrationBuilder
{
    /// <summary>One hole's finished plate and the pictures saved from it.</summary>
    sealed record Painted(Plate Plate, string? Png, string? LayerSheet) : IDisposable
    {
        public void Dispose() => Plate.Dispose();
    }

    /// <summary>PDF points per page unit (page units are 1/100 in; PDF points are 1/72 in).</summary>
    const float PointsPerUnit = 0.72f;

    /// <summary>The yardage book's options for a plate: more room behind the tee and beyond the green, and tee names.</summary>
    public static YardageOptions YardageFor(IllustrationOptions o, CourseHoles? holes) =>
        new() { MetresBehindTee = 30, MetresBeyondGreen = 45, Holes = holes, Credit = o.Credit };

    /// <summary>
    /// The hole analysis at the plate's own scale: the window is widened (and lengthened past the green) to cover the
    /// whole art zone, so neighbouring shapes fade out instead of stopping at a window edge.
    /// </summary>
    public static HoleAnalysis Analyze(CourseModel course, CourseLayers layers, Hole hole, IllustrationOptions o, YardageOptions yardage,
        GreensBook.WaterMap? water = null)
    {
        int set = Math.Max(0, hole.Tees.Count - 1);
        int yards = (int)Math.Round(hole.TeeSetLength(set) / HoleAnalysis.Yard);
        float upm = (float)(PlateLayout.UnitsPerYard(PlateLayout.RulerTop(yards, o.RulerMarginYards, o.RulerStepYards)) / HoleAnalysis.Yard);
        var back = hole.Tees.Count > 0 ? hole.Tees[^1] : hole.Route[0];
        double length = Vec2.Distance(back, hole.GreenAnchor);
        var zone = PlateLayout.ArtZone;
        double beyond = Math.Max(yardage.MetresBeyondGreen, (PlateLayout.ZeroY - zone.Top) / upm - length + 10);
        double behind = Math.Max(yardage.MetresBehindTee, (zone.Bottom - PlateLayout.ZeroY) / upm + 10);
        var fwd = (hole.GreenAnchor - back).Normalized();
        var side = new Vec2(fwd.Z, -fwd.X);
        var lateral = new[] { back }.Concat(hole.Route.Skip(1)).Select(p => (p - back).X * side.X + (p - back).Z * side.Z).ToList();
        double spread = lateral.Max() - lateral.Min();
        double windowWidth = zone.Width / upm + spread + 20;
        double aspect = windowWidth / (length + beyond + behind);
        if (o.Look is IllustrationLook.Oblique or IllustrationLook.TrentJones or IllustrationLook.StoneEagle or IllustrationLook.Shackelford)
        {
            // These looks show ground on all sides of the hole, up to 75 m behind the tee and 90 m past the green.
            (behind, beyond) = (75, 90);
            aspect = Math.Max(300, spread + 220) / (length + beyond + behind);
        }
        if (o.Look == IllustrationLook.HazardsBook)
        {
            // Sea and broken ground reach well out to the sides, as far as the page does on a long hole.
            (behind, beyond) = (75, 90);
            aspect = Math.Max(480, spread + 420) / (length + beyond + behind);
        }
        yardage = yardage with { MetresBeyondGreen = beyond, MetresBehindTee = behind, WholeGreen = false };
        if (o.Look == IllustrationLook.HazardsBook)
        {
            var coast = HoleAnalysis.Analyze(course, layers, hole, yardage, aspect, water);
            coast.SeaLevelMetres = GreensBook.TerrainReplay.DetectSeaLevel(course);
            return coast;
        }
        if (o.Look != IllustrationLook.Shackelford) return HoleAnalysis.Analyze(course, layers, hole, yardage, aspect, water);
        // The Shackelford sheet draws the green's own contours, from the greens book's outline and heights.
        var a = HoleAnalysis.Analyze(course, layers, hole, yardage, aspect, water);
        a.Green3D = GreensBook.GreenAnalyzer.Analyze(course, hole, new GreensBook.GreensBookOptions());
        return a;
    }

    /// <summary>The key positions (A to D) placed with View from the tee, by hole.</summary>
    public static IReadOnlyDictionary<int, IReadOnlyList<KeyMark>> PlacedKeyPoints(string outputDir) =>
        TeeView.TeeViewFile.Load(outputDir).Marks.Where(m => !m.IsPin).GroupBy(m => m.Hole)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<KeyMark>)g.OrderBy(m => m.Name, StringComparer.Ordinal).Select(m => new KeyMark(m.Name, m.At)).ToList());

    public static IllustrationResult Build(string coursePath, string outputDir, IllustrationOptions options,
        IllustrationOutputs? outputs = null, IEnumerable<int>? holeNumbers = null, IProgress<string>? log = null, bool verbose = false)
    {
        outputs ??= new IllustrationOutputs();
        if (options.Holes is null) options = options with { Holes = CourseHolesFile.Load(outputDir) };
        if (options.Look == IllustrationLook.Shackelford && ReferenceEquals(options.KeyPoints, IllustrationOptions.NoKeyPoints))
            options = options with { KeyPoints = PlacedKeyPoints(outputDir) };
        var course = CourseFile.Load(coursePath).ReadModel(outputDir);
        var layers = CourseLayers.From(course);
        var selected = holeNumbers?.ToHashSet();
        var holes = course.Holes.Where(h => selected is null || selected.Contains(h.Number)).ToList();
        if (holes.Count == 0) throw new InvalidOperationException("No matching holes found in the course.");

        if (options.Look == IllustrationLook.Raynor && options.LongestHoleYards == 0)
            options = options with { LongestHoleYards = course.Holes.Max(h => (int)Math.Round(h.TeeSetLength(Math.Max(0, h.Tees.Count - 1)) / HoleAnalysis.Yard)) };
        var yardage = YardageFor(options, options.Holes);
        var water = course.HasWater ? GreensBook.WaterTracer.Trace(course, yardage.Terrain) : null;
        var waste = options.Waste ? new WasteShapes(layers.WasteAreas, layers.WasteRibbons, layers.WasteBrushes)
            : options.Look == IllustrationLook.Oblique ? new WasteShapes(layers.WasteAreas, [], [])   // its sandy ground always shows drawn waste outlines
            : null;

        Directory.CreateDirectory(outputDir);
        string baseName = string.Concat((string.IsNullOrWhiteSpace(course.Name) ? Path.GetFileNameWithoutExtension(coursePath) : course.Name)
            .Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        if (options.PlaceLines.Count == 0) options = options with { PlaceLines = CoursePlaces.Load(outputDir).PlaceLines };
        using var ownLogos = options.Logos is null ? GreensBook.CourseLogoArt.Load(outputDir) : null;
        if (ownLogos is not null) options = options with { Logos = ownLogos };
        IPlateRenderer NewRenderer(IProgress<string>? log) => options.Look switch
        {
            IllustrationLook.CooreCrenshaw => new SketchPlateRenderer(options, log),
            IllustrationLook.FriedEgg => new FriedEggPlateRenderer(options, log),
            IllustrationLook.Charcoal => new CharcoalPlateRenderer(options, log),
            IllustrationLook.Engraved => new EngravedPlateRenderer(options, log),
            IllustrationLook.Raynor => new RaynorPlateRenderer(options, log),
            IllustrationLook.FieldGuide => new FieldGuidePlateRenderer(options, log),
            IllustrationLook.Oblique => new ObliquePlateRenderer(options, log),
            IllustrationLook.TrentJones => new TrentJonesPlateRenderer(options, log),
            IllustrationLook.StoneEagle => new StoneEaglePlateRenderer(options, log),
            IllustrationLook.Shackelford => new ShackelfordPlateRenderer(options, log),
            IllustrationLook.HazardsBook => new HazardsBookPlateRenderer(options, log),
            _ => new HoleIllustrationRenderer(options, log),
        };
        using var renderer = NewRenderer(log);   // draws the PDF, so its fonts go in once
        var page = renderer.PageSize;

        string? pdfPath = outputs.Pdf ? Path.Combine(outputDir, $"{baseName} - {options.ProductName}.pdf") : null;
        string pngDir = Path.Combine(outputDir, $"{baseName} - {options.ProductName}");
        if (outputs.Pngs) Directory.CreateDirectory(pngDir);
        var pngs = new List<string>();
        var analyses = new List<HoleAnalysis>();

        // Several plates are painted side by side, each with a renderer of its own, and go into the PDF in hole order. A plate
        // takes a good deal of working memory, the watercolour looks most, so the memory decides how many.
        int atOnce = GreensBook.PagePool.AtOnce(options.Look switch { IllustrationLook.StoneEagle => 2200, IllustrationLook.Shackelford => 900, IllustrationLook.Watercolour => 1600, _ => 700 });
        Painted Paint(Hole h)
        {
            using var own = NewRenderer(null);
            var a = Analyze(course, layers, h, options, yardage, water);
            using var sheet = outputs.LayerSheets && own is CharcoalPlateRenderer ? new LayerContactSheet(new CharcoalPlateRenderer.Style().Paper) : null;
            if (own is CharcoalPlateRenderer charcoal) charcoal.OnBand = sheet is null ? null : sheet.Add;
            var plate = own.Render(a, options.Holes?.NameOf(h.Number), waste);
            string? path = null, sheetPath = null;
            if (outputs.Pngs)
            {
                var info = new SKImageInfo((int)(page.Width * PlateLayout.RasterScale), (int)(page.Height * PlateLayout.RasterScale));
                using var surface = SKSurface.Create(info);
                surface.Canvas.Scale(PlateLayout.RasterScale);
                own.DrawPage(surface.Canvas, course.Name, plate);
                using var image = surface.Snapshot();
                using var data = Pga2K25.GreensBook.PngFile.Encode(image);
                path = Path.Combine(pngDir, options.PngName(h.Number) + ".png");
                using (var f = File.Create(path)) data.SaveTo(f);
                if (sheet is not null)
                {
                    sheetPath = Path.Combine(pngDir, options.PngName(h.Number) + " - layers.png");
                    sheet.Save(sheetPath, image, $"{course.Name} hole {h.Number}");
                }
            }
            return new Painted(plate, path, sheetPath);
        }
        Stream? stream = pdfPath is null ? null : File.Create(pdfPath);
        SKDocument? doc = stream is null ? null : SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
        {
            Title = $"{course.Name} — {options.ProductName}",
            Author = options.Credit,
            Subject = $"{holes.Count} hole plate(s), par {holes.Sum(h => h.Par)}",
            Creator = "PGA 2K25 Course Designer",
            RasterDpi = 300,
            EncodingQuality = outputs.PdfArtQuality,
        });
        try
        {
            foreach (var painted in GreensBook.PagePool.InOrder(holes, atOnce, Paint))
            {
                using var plate = painted.Plate;
                var a = plate.Analysis;
                var h = a.Hole;
                analyses.Add(a);
                log?.Report($"Hole {h.Number,2}: par {h.Par}, {a.LengthYards} yds, ruler to {plate.RulerTop} yds" +
                            (plate.HoleName is { } n ? $", \"{n}\"" : "") + $", tees {string.Join(" / ", a.TeeSets.Select(t => $"{t.Name} {t.Yards}"))}.");
                if (verbose) log?.Report($"    back tee at y {plate.BackTee.Y:0.0} (0 YDS. at {PlateLayout.ZeroY}), green at y {plate.Green.Y:0.0}");

                if (doc is not null)
                {
                    // The art goes in as a JPEG so an 18-plate book stays a sensible size; the type stays vector.
                    using var jpeg = plate.Art.Encode(SKEncodedImageFormat.Jpeg, outputs.PdfArtQuality);
                    using var art = SKImage.FromEncodedData(jpeg);
                    var canvas = doc.BeginPage(page.Width * PointsPerUnit, page.Height * PointsPerUnit);
                    canvas.Scale(PointsPerUnit);
                    renderer.DrawPage(canvas, course.Name, new Plate
                    {
                        Analysis = plate.Analysis, Projection = plate.Projection, RulerTop = plate.RulerTop, UnitsPerYard = plate.UnitsPerYard,
                        HoleName = plate.HoleName, Art = art, Darkness = plate.Darkness,
                    });
                    doc.EndPage();
                }

                if (painted.LayerSheet is { } layerSheet) log?.Report($"    layer contact sheet: {layerSheet}");
                if (painted.Png is { } png) pngs.Add(png);
            }
            doc?.Close();
        }
        finally
        {
            doc?.Dispose();
            stream?.Dispose();
        }
        if (pdfPath is not null) log?.Report($"Hole illustrations PDF ({analyses.Count} plates, {new FileInfo(pdfPath).Length / 1048576.0:0.0} MB): {pdfPath}");
        if (outputs.Pngs) log?.Report($"Hole illustration PNGs ({pngs.Count}, {page.Width * PlateLayout.RasterScale:0} × {page.Height * PlateLayout.RasterScale:0} px): {pngDir}");
        return new IllustrationResult(pdfPath, pngs, analyses);
    }
}
