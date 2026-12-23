using SkiaSharp;

namespace Pga2K25.GreensBook;

/// <summary>
/// Saves a page as a PNG quickly. PNG is lossless at every setting, so the pixels are the same whichever is used; the
/// setting only trades time for size. One filter and a light zlib effort save a large page several times faster than
/// SkiaSharp's own default (and fifteen times faster than full effort, which took 30 s on Cassimbo's terrain map) for a
/// file about 5% to 10% larger.
/// </summary>
public static class PngFile
{
    static readonly SKPngEncoderOptions Fast = new(SKPngEncoderFilterFlags.Up, 4);

    public static SKData Encode(SKImage image)
    {
        using var pixels = image.PeekPixels();
        return pixels?.Encode(Fast) ?? image.Encode(SKEncodedImageFormat.Png, 100);
    }

    public static SKData Encode(SKPixmap pixels) =>
        pixels.Encode(Fast) ?? throw new InvalidOperationException("The page could not be saved as a PNG.");
}
