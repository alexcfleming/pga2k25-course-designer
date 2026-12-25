using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>A course's outlines as paths and masks on one page, for the styles that reshape them before drawing.</summary>
sealed class PageShapes(CourseLayers layers, MapProjection projection, SKSize page)
{
    double U(double metres) => metres * projection.PointsPerMetre;

    /// <summary>True for an outline within <paramref name="reach"/> metres of a line of play; every outline is, on a course with no holes.</summary>
    public bool Near(IReadOnlyList<Vec2> ring, double reach) => ring.Count >= 3 && (layers.Holes.Count == 0 || ring.Any(p => layers.DistanceToPlay(p) <= reach));

    /// <summary>Closed outlines as one path. Each is painted whole, whichever way round it was drawn, unless holes are asked for.</summary>
    public SKPath Rings(IEnumerable<IReadOnlyList<Vec2>> rings, bool holes = false)
    {
        using var b = new SKPathBuilder { FillType = holes ? SKPathFillType.EvenOdd : SKPathFillType.Winding };
        foreach (var r in rings.Where(r => r.Count >= 3))
        {
            var pts = r.Select(projection.Map).ToArray();
            double twice = 0;
            for (int i = 0; i < pts.Length; i++) { SKPoint a = pts[i], z = pts[(i + 1) % pts.Length]; twice += (double)a.X * z.Y - (double)z.X * a.Y; }
            if (!holes && twice < 0) Array.Reverse(pts);
            b.AddPoly(pts, close: true);
        }
        return b.Detach();
    }

    public PageMask MaskOf(IEnumerable<IReadOnlyList<Vec2>> rings, bool holes = false) { using var p = Rings(rings, holes); return PageMask.Of(page, p); }

    public PageMask Discs(IEnumerable<(SKPoint At, float Radius)> discs)
    {
        using var b = new SKPathBuilder();
        foreach (var (at, r) in discs) b.AddCircle(at.X, at.Y, r);
        using var p = b.Detach();
        return PageMask.Of(page, p);
    }

    public PageMask Boxes(params SKRect[] boxes)
    {
        using var b = new SKPathBuilder();
        foreach (var r in boxes) b.AddRect(r);
        using var p = b.Detach();
        return PageMask.Of(page, p);
    }

    /// <summary>Lines drawn as bands of their own width, no narrower than <paramref name="least"/> page units.</summary>
    public PageMask Bands(IEnumerable<Ribbon> ribbons, float least)
    {
        using var b = new SKPathBuilder();
        foreach (var r in ribbons.Where(r => r.Points.Count >= 2))
        {
            using var line = projection.Path(r.Points, false);
            using var pen = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(least, (float)U(r.Width)), StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
            using var band = pen.GetFillPath(line);
            if (band is not null) b.AddPath(band);
        }
        using var path = b.Detach();
        return PageMask.Of(page, path);
    }

    /// <summary>
    /// Ponds, creeks and walled water within <paramref name="reach"/> metres of play, with their islands. Turf drawn after a
    /// walled pond lies on top of it. Creeks are no narrower than <paramref name="leastCreek"/> page units.
    /// </summary>
    public PageMask Ponds(double reach, float leastCreek)
    {
        var all = MaskOf(layers.WaterAreas.Where(w => Near(w, reach)));
        foreach (var body in layers.WaterBodies.Where(b => b.Count > 0 && Near(b[0], reach))) all = all.Or(MaskOf(body, holes: true));
        for (int i = 0; i < layers.WaterWalls.Count; i++)
            if (Near(layers.WaterWalls[i], reach)) all = all.Or(MaskOf([layers.WaterWalls[i]]).Without(MaskOf(layers.WaterWallOver[i])));
        return all.Or(Bands(layers.TrimToPlay(layers.WaterRibbons, 60), leastCreek));
    }
}
