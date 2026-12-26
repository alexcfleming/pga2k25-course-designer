using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// A shape on the page as a half-unit grid, for growing, shrinking and rounding outlines the way a cutter's path is
/// prepared, and for asking what lies under a spot. Every operation returns a new mask.
/// </summary>
sealed class PageMask
{
    const int PerUnit = 2;
    readonly int _w, _h;
    readonly bool[] _in;
    double[]? _toShape;

    PageMask(int w, int h, bool[] cells) { _w = w; _h = h; _in = cells; }

    public static PageMask Of(SKSize page, SKPath path)
    {
        int w = (int)(page.Width * PerUnit), h = (int)(page.Height * PerUnit);
        using var map = new SKBitmap(new SKImageInfo(w, h, SKColorType.Gray8, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(map))
        {
            canvas.Clear(SKColors.Black);
            canvas.Scale(PerUnit);
            using var white = new SKPaint { Color = SKColors.White, IsAntialias = true };
            canvas.DrawPath(path, white);
        }
        var cells = new bool[w * h];
        var span = map.GetPixelSpan();
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) cells[y * w + x] = span[y * map.RowBytes + x] >= 128;
        return new PageMask(w, h, cells);
    }

    PageMask With(Func<int, bool> cell)
    {
        var o = new bool[_in.Length];
        Parallel.For(0, _h, y => { for (int i = y * _w; i < (y + 1) * _w; i++) o[i] = cell(i); });
        return new PageMask(_w, _h, o);
    }

    public bool IsEmpty => !Array.Exists(_in, c => c);

    public PageMask And(PageMask other) => With(i => _in[i] && other._in[i]);
    public PageMask Or(PageMask other) => With(i => _in[i] || other._in[i]);
    public PageMask Without(PageMask other) => With(i => _in[i] && !other._in[i]);

    /// <summary>Squared distance in cells from every cell to the shape.</summary>
    double[] ToShape => _toShape ??= ShapeMerger.DistanceTransform(_in, _w, _h);

    public PageMask Grow(double units)
    {
        if (units <= 0 || IsEmpty) return this;
        double r2 = units * PerUnit * units * PerUnit;
        var d = ToShape;
        return With(i => d[i] <= r2);
    }

    public PageMask Shrink(double units)
    {
        if (units <= 0) return this;
        var outside = With(i => !_in[i]);
        if (outside.IsEmpty) return this;
        double r2 = units * PerUnit * units * PerUnit;
        var d = outside.ToShape;
        return With(i => d[i] > r2);
    }

    /// <summary>Fills notches, then takes off spurs, narrower than about twice <paramref name="units"/>.</summary>
    public PageMask Smooth(double units) => Grow(units).Shrink(2 * units).Grow(units);

    public bool Has(SKPoint p)
    {
        int x = (int)(p.X * PerUnit), y = (int)(p.Y * PerUnit);
        return x >= 0 && y >= 0 && x < _w && y < _h && _in[y * _w + x];
    }

    /// <summary>Distance in page units from a spot to the shape; 0 inside it, very large when it is empty.</summary>
    public float DistanceTo(SKPoint p)
    {
        int x = Math.Clamp((int)(p.X * PerUnit), 0, _w - 1), y = Math.Clamp((int)(p.Y * PerUnit), 0, _h - 1);
        return (float)Math.Min(1e6, Math.Sqrt(ToShape[y * _w + x]) / PerUnit);
    }

    /// <summary>
    /// The outline, lightly rounded (fill even-odd). Pieces and holes smaller than the given areas (square units) are left out.
    /// <paramref name="round"/> is how far, in grid cells, corners are softened.
    /// </summary>
    public SKPath Outline(double smallestPiece = 0, double smallestHole = 0, double round = 1.1)
    {
        using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
        if (IsEmpty) return b.Detach();
        var f = new float[_in.Length];
        for (int y = 1; y < _h - 1; y++)
            for (int x = 1; x < _w - 1; x++) f[y * _w + x] = _in[y * _w + x] ? 1 : 0;
        ShapeMerger.Blur(f, _w, _h, round);
        foreach (var loop in ShapeMerger.Contours(f, _w, _h, 0.5f))
        {
            if (loop.Count < 6) continue;
            double twice = 0;
            for (int i = 0; i < loop.Count; i++) { SKPoint a = loop[i], z = loop[(i + 1) % loop.Count]; twice += (double)a.X * z.Y - (double)z.X * a.Y; }
            double area = Math.Abs(twice) / 2 / (PerUnit * PerUnit);
            if (area < Math.Max(smallestPiece, smallestHole) && area < (IsHole(loop) ? smallestHole : smallestPiece)) continue;
            // One point per 0.6 unit looks the same as one per cell crossing.
            var kept = new List<SKPoint>();
            foreach (var p in loop)
            {
                var q = new SKPoint((p.X + 0.5f) / PerUnit, (p.Y + 0.5f) / PerUnit);
                if (kept.Count == 0 || SKPoint.Distance(kept[^1], q) >= 0.6f) kept.Add(q);
            }
            if (kept.Count >= 3) b.AddPoly(kept.ToArray(), close: true);
        }
        return b.Detach();
    }

    /// <summary>A loop is a hole when the cells just inside its topmost edge are empty.</summary>
    bool IsHole(List<SKPoint> loop)
    {
        var top = loop.MinBy(p => p.Y);
        int x = Math.Clamp((int)MathF.Round(top.X), 0, _w - 1), y = Math.Clamp((int)MathF.Ceiling(top.Y) + 1, 0, _h - 1);
        return !_in[y * _w + x];
    }
}
