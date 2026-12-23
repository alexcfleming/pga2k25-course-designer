using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Pga2K25.TerrainMap;
using SkiaSharp;

namespace Pga2K25.Studio.Services;

/// <summary>
/// The live map's lines and lettering, kept apart from its ground picture so they can be drawn for the view on screen:
/// sharp at any zoom, and upright however the map is turned. Recorded once for each turn; safe to draw off the UI thread.
/// </summary>
public sealed class MapOverlay(TerrainMapRenderer renderer, TerrainSurvey survey)
{
    readonly object _gate = new();
    int _turn;
    SKPicture? _picture;

    /// <summary>The overlay lettered for a turn, to the nearest degree. The last one made is kept.</summary>
    SKPicture For(int turn)
    {
        lock (_gate)
        {
            if (_picture is not null && _turn == turn) return _picture;
            _turn = turn;
            return _picture = renderer.RecordOverlay(survey, turn);
        }
    }

    /// <summary>
    /// The overlay as seen through <paramref name="view"/> (map pixels to the bitmap's pixels), transparent where there is
    /// only ground. <paramref name="turn"/> is the turn its letters are upright for.
    /// </summary>
    public WriteableBitmap Draw(PixelSize size, Matrix view, int turn)
    {
        var bitmap = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var fb = bitmap.Lock();
        using var surface = SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul), fb.Address, fb.RowBytes);
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.SetMatrix(new SKMatrix((float)view.M11, (float)view.M21, (float)view.M31, (float)view.M12, (float)view.M22, (float)view.M32, 0, 0, 1));
        surface.Canvas.DrawPicture(For(turn));
        return bitmap;
    }
}
