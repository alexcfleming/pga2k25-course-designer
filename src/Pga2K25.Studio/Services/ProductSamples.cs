using System.Collections.Concurrent;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;

namespace Pga2K25.Studio.Services;

/// <summary>
/// What a product is, for its page before it is built: a sentence on what it is for (<paramref name="Purpose"/>), what
/// building it leaves behind (<paramref name="Makes"/>) and what its sample picture shows (<paramref name="Caption"/>).
/// </summary>
public sealed record ProductSample(string Purpose, string Makes, string Caption)
{
    static readonly Dictionary<string, ProductSample> All = new()
    {
        ["Terrain map"] = new("The whole course on one sheet, with contours, spot heights and shaded ground.",
            "One page, saved as a picture and a PDF in the output folder.", "Sample: Blackwolf Lenz Heights"),
        ["Hole sheets"] = new("A printed page for each hole, with contours and heights, that you can sketch on and scan back in.",
            "One page a hole, saved as pictures and a PDF in the output folder.", "Sample: Blackwolf Lenz Heights, hole 13"),
        ["Course cards"] = new("The course in charts and tables: hole lengths and directions, green sizes, wind and the kinds of shot each hole asks for.",
            "A page for each card, saved as pictures and PDFs in the output folder.", "Sample: Blackwolf Lenz Heights, course data card"),
        [Products.DifficultyProduct] = new("How hard each hole plays, from every hole and pin played by the hole design simulator.",
            "One page, saved as a picture and a PDF in the output folder. It takes a few minutes.", "Sample: Blackwolf Lenz Heights"),
        [Products.VarietyProduct] = new("Pairs of holes that feel alike: every two holes of the same par compared on length, bend, direction, green size and rise. Set your other courses beside it to see how many pairs they have.",
            "One page, saved as a picture and a PDF in the output folder.", "Sample: Blackwolf Lenz Heights"),
        ["Greens book"] = new("Every green to one scale, coloured by its slope, then a study page for each.",
            "Saved as pictures and a PDF in the output folder.", "Sample: Blackwolf Lenz Heights"),
        ["Yardage book"] = new("A tall page for each hole with the distances a player wants from the tee and into the green.",
            "One page a hole, saved as pictures and a PDF in the output folder.", "Sample: Blackwolf Lenz Heights, hole 13"),
        [Products.CourseBookProduct] = new("The whole course in words: a scorecard, then each hole's tees, heights, fairway, hazards and green.",
            "A text file, saved in the output folder.", "Sample: Blackwolf Lenz Heights, first page"),
        ["Construction estimate"] = new("What the course might cost to build for real, with the low, likely and high figures and what they rest on.",
            "Saved as pictures and a PDF in the output folder.", "Sample: Blackwolf Lenz Heights, summary"),
    };

    /// <summary>The words for a product with one look; null for one that comes in styles, whose page is a gallery of samples.</summary>
    public static ProductSample? For(ProductDefinition p) => All.GetValueOrDefault(p.Name);

    /// <summary>The sample picture's file under Assets: a page of the product, or for one with styles a style of it.</summary>
    public static string FileOf(ProductDefinition p) => p.Name switch
    {
        "Scorecard map" => "Styles/map-vintage.jpg",
        "Hole illustrations" => "Styles/hole-watercolour.jpg",
        _ => $"Products/{p.Name.ToLowerInvariant().Replace(' ', '-')}.jpg",
    };
}

/// <summary>
/// The pictures of products: the samples that come with Studio, and small copies of the pages built for a course, each
/// read once and kept until its file changes.
/// </summary>
public static class ProductPictures
{
    const int TileWidth = 480;
    static readonly ConcurrentDictionary<(string File, bool Grey), Bitmap?> Samples = new();
    static readonly ConcurrentDictionary<string, (DateTime Written, Bitmap Picture)> Pages = new();

    /// <summary>A sample from Assets, greyed for a tile or in colour for the product's page; null when it can't be read (tests run without a window).</summary>
    public static Bitmap? Sample(string file, bool grey)
    {
        if (Samples.TryGetValue((file, grey), out var known)) return known;
        try
        {
            using var s = AssetLoader.Open(new Uri($"avares://CourseDesignerStudio/Assets/{file}"));
            return Samples[(file, grey)] = grey ? new Bitmap(Greyed(s)) : new Bitmap(s);
        }
        catch (Exception) { return null; }
    }

    /// <summary>The picture without its colour and washed towards white, as a PNG: plainly not this course's own page.</summary>
    public static MemoryStream Greyed(Stream picture)
    {
        using var from = SKBitmap.Decode(picture);
        using var surface = SKSurface.Create(new SKImageInfo(from.Width, from.Height));
        const float r = 0.2126f * 0.5f, g = 0.7152f * 0.5f, b = 0.0722f * 0.5f, up = 0.47f;
        using var paint = new SKPaint { ColorFilter = SKColorFilter.CreateColorMatrix([r, g, b, 0, up, r, g, b, 0, up, r, g, b, 0, up, 0, 0, 0, 1, 0]) };
        surface.Canvas.DrawBitmap(from, 0, 0, paint);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return new MemoryStream(data.ToArray());
    }

    /// <summary>The small copy of a built page when it has been read since the page was written, else null.</summary>
    public static Bitmap? Known(string path) =>
        Pages.TryGetValue(path, out var p) && File.Exists(path) && p.Written == File.GetLastWriteTimeUtc(path) ? p.Picture : null;

    /// <summary>Reads a built page small; null when it is missing or half written. Slow for a large sheet, so off the window's thread.</summary>
    public static Bitmap? Read(string path)
    {
        if (Known(path) is { } known) return known;
        try
        {
            var written = File.GetLastWriteTimeUtc(path);
            var small = Bitmap.DecodeToWidth(new MemoryStream(File.ReadAllBytes(path)), TileWidth);
            Pages[path] = (written, small);
            return small;
        }
        catch (Exception) { return null; }
    }
}
