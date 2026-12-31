using SkiaSharp;

namespace Pga2K25.YardageBook;

/// <summary>The pocket book's files: a PDF in reading order, one laid out to print and fold, and a picture of each spread.</summary>
public sealed record PocketBookResult(string ReadPdf, string PrintPdf, IReadOnlyList<string> PngPaths);

/// <summary>Writes the pocket yardage book's PDFs and pictures.</summary>
static class PocketBookWriter
{
    const float W = PocketBook.PageWidth, H = PocketBook.PageHeight, PointsPerUnit = 0.72f;

    public static PocketBookResult Write(string outputDir, string baseName, string course, IReadOnlyList<HoleAnalysis> holes, YardageOptions options, float? pngScale)
    {
        string read = Path.Combine(outputDir, $"{baseName} - Pocket Yardage Book.pdf"), print = Path.Combine(outputDir, $"{baseName} - Pocket Yardage Book (print).pdf");
        int pages = PocketBook.Pages(holes.Count).Count;
        using (var r = new PocketPageRenderer(course, holes, options))
        {
            Pdf(read, course, options, doc =>
            {
                for (int n = 1; n <= pages; n++)
                {
                    var canvas = doc.BeginPage(W * PointsPerUnit, H * PointsPerUnit);
                    canvas.Scale(PointsPerUnit);
                    r.Draw(canvas, n);
                    doc.EndPage();
                }
            });
            Pdf(print, course, options, doc => PrintSheets(doc, r, pages));
        }
        return new PocketBookResult(read, print, pngScale is { } scale ? Pictures(Path.Combine(outputDir, $"{baseName} - Pocket Yardage Book"), course, holes, options, scale) : []);
    }

    /// <summary>Two pages side by side across the top of a Letter sheet, both sides, with the cut line under them.</summary>
    static void PrintSheets(SKDocument doc, PocketPageRenderer r, int pages)
    {
        var sides = PocketBook.PrintSides(pages);
        var (regular, bold, heavy) = YardagePageRenderer.Faces();
        using (regular) using (bold) using (heavy)
        using (var cut = new SKPaint { Color = SKColor.Parse("#6b6f68"), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.7f, PathEffect = SKPathEffect.CreateDash([4, 4], 0) })
        using (var ink = new SKPaint { Color = SKColor.Parse("#6b6f68"), IsAntialias = true })
        using (var font = new SKFont(regular, 9) { Subpixel = true })
            for (int i = 0; i < sides.Count; i++)
            {
                var canvas = doc.BeginPage(612, 792);
                canvas.Scale(PointsPerUnit);
                r.Draw(canvas, sides[i].Left);
                canvas.Translate(W, 0);
                r.Draw(canvas, sides[i].Right);
                canvas.DrawLine(-W, H, W, H, cut);
                canvas.DrawText($"Cut along the dashed line.  Sheet {i / 2 + 1} of {sides.Count / 2}, {(i % 2 == 0 ? "front" : "back")}.", 0, H + 22, SKTextAlign.Center, font, ink);
                canvas.DrawText("Print at 100%, on both sides, flipped on the long edge. Stack the sheets in order, fold and staple.", 0, H + 36, SKTextAlign.Center, font, ink);
                doc.EndPage();
            }
    }

    /// <summary>"Pocket_02_Hole_1.png": the cover, then each pair of facing pages, then the back cover. Pictures left from an earlier, longer book go.</summary>
    static IReadOnlyList<string> Pictures(string folder, string course, IReadOnlyList<HoleAnalysis> holes, YardageOptions options, float scale)
    {
        Directory.CreateDirectory(folder);
        foreach (var old in Directory.GetFiles(folder, "Pocket_*.png")) File.Delete(old);
        var pages = PocketBook.Pages(holes.Count);
        var spreads = new List<int[]> { new[] { 1 } };
        for (int n = 2; n < pages.Count; n += 2) spreads.Add([n, n + 1]);
        spreads.Add([pages.Count]);
        string Name(int[] spread) => pages[spread[0] - 1] switch
        {
            { Kind: PocketPageKind.Map } p => $"Hole_{holes[p.Hole].Hole.Number}",
            { Kind: PocketPageKind.Back } => "Back_cover",
            var p => p.Kind.ToString(),
        };
        return GreensBook.PagePool.InOrder(spreads.Select((s, i) => (Pages: s, Path: Path.Combine(folder, $"Pocket_{i + 1:00}_{Name(s)}.png"))).ToList(),
            GreensBook.PagePool.AtOnce(megabytesPerPage: 200), s =>
            {
                using var r = new PocketPageRenderer(course, holes, options);
                using var surface = SKSurface.Create(new SKImageInfo((int)(W * s.Pages.Length * scale), (int)(H * scale)));
                surface.Canvas.Scale(scale);
                foreach (int n in s.Pages) { r.Draw(surface.Canvas, n); surface.Canvas.Translate(W, 0); }
                using var image = surface.Snapshot();
                using var data = GreensBook.PngFile.Encode(image);
                using var file = File.Create(s.Path);
                data.SaveTo(file);
                return s.Path;
            }).ToList();
    }

    static void Pdf(string path, string course, YardageOptions options, Action<SKDocument> draw)
    {
        using var stream = File.Create(path);
        using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
        {
            Title = $"{course} — Pocket Yardage Book", Author = options.Credit, Creator = "PGA 2K25 Course Designer", RasterDpi = 300, EncodingQuality = 100,
        });
        draw(doc);
        doc.Close();
    }
}
