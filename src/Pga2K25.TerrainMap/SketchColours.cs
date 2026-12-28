using SkiaSharp;

namespace Pga2K25.TerrainMap;

/// <summary>The colours the hole sketches are shown in, on the Studio's live map and on the picture made from it.</summary>
public static class SketchColours
{
    /// <summary>Kinds of shape in the order they are laid down, with their fill and how solid it is.</summary>
    public static readonly (string Kind, string Name, SKColor Colour, double Solid)[] Fills =
    [
        (SketchKinds.Fairway, "Fairway", SKColor.Parse("#82C878"), 0.6),
        (SketchKinds.Water, "Water", SKColor.Parse("#5096C8"), 0.7),
        (SketchKinds.Tee, "Tee", SKColor.Parse("#3C6E96"), 0.7),
        (SketchKinds.Green, "Green", SKColor.Parse("#3C9646"), 0.75),
        (SketchKinds.Tree, "Trees", SKColor.Parse("#2D5F3C"), 0.7),
        (SketchKinds.Bunker, "Bunker", SKColor.Parse("#EBBE6E"), 0.85),
        (SketchKinds.Dot, "", SKColor.Parse("#262626"), 1),
    ];

    public static readonly SKColor Pen = SKColor.Parse("#262626");
    public static readonly SKColor OutOfBounds = SKColor.Parse("#C81E1E");

    /// <summary>One colour per hole, dark enough to read over the relief shading and distinct side by side.</summary>
    static readonly SKColor[] Holes = [.. new[]
    {
        "#C62828", "#1565C0", "#2E7D32", "#6A1B9A", "#E65100", "#00838F", "#AD1457", "#4E342E", "#283593",
        "#827717", "#D84315", "#00695C", "#8E24AA", "#0277BD", "#558B2F", "#C2185B", "#5D4037", "#37474F",
    }.Select(SKColor.Parse)];

    public static SKColor OfHole(int hole) => Holes[(hole - 1 + Holes.Length) % Holes.Length];
}
