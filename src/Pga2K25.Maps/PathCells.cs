using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// Asks a path whether it holds a point, thousands of times over. <see cref="SKPath.Contains"/> walks the whole outline for
/// every point, which on a course's scrub is tens of thousands of segments. Here the page is cut into unit cells first: a
/// cell with no edge near it is all in or all out, so only points in the cells along the edge are asked of the path itself.
/// The answers are the path's own.
/// </summary>
public static class PathCells
{
    public static Func<float, float, bool> Test(SKPath path)
    {
        var box = path.Bounds;
        int left = (int)MathF.Floor(box.Left) - 3, top = (int)MathF.Floor(box.Top) - 3;
        int w = (int)MathF.Ceiling(box.Right) + 3 - left, h = (int)MathF.Ceiling(box.Bottom) + 3 - top;
        if (path.IsEmpty || w <= 0 || h <= 0 || (long)w * h > 60_000_000) return path.Contains;
        byte[] Cells(bool edge)
        {
            using var map = new SKBitmap(new SKImageInfo(w, h, SKColorType.Alpha8, SKAlphaType.Premul));
            map.Erase(SKColors.Transparent);
            using (var c = new SKCanvas(map))
            using (var p = new SKPaint { Color = SKColors.White, IsAntialias = edge, Style = edge ? SKPaintStyle.Stroke : SKPaintStyle.Fill, StrokeWidth = 4 })
            {
                c.Translate(-left, -top);
                c.DrawPath(path, p);
            }
            var cells = new byte[w * h];
            for (int y = 0; y < h; y++) map.GetPixelSpan().Slice(y * map.RowBytes, w).CopyTo(cells.AsSpan(y * w));
            return cells;
        }
        byte[] near = Cells(edge: true), inside = Cells(edge: false);
        return (x, y) =>
        {
            int cx = (int)MathF.Floor(x) - left, cy = (int)MathF.Floor(y) - top;
            if (cx < 0 || cy < 0 || cx >= w || cy >= h) return path.Contains(x, y);
            int i = cy * w + cx;
            return near[i] != 0 ? path.Contains(x, y) : inside[i] != 0;
        };
    }
}
