using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// A bird's-eye view seen from high overhead at an angle: the course turned by <see cref="RotationDegrees"/>, ground
/// running away from the viewer squeezed by <see cref="Foreshortening"/> (the sine of the view's elevation), and each
/// point lifted up the page by its height times the cosine of that elevation, so the relief shows. Orthographic (no
/// perspective), and never mirrored: east stays clockwise from north whatever the turn.
/// </summary>
public sealed class ObliqueView
{
    readonly Vec2 _right, _away;
    readonly Func<Vec2, double> _height;
    readonly double _uMid, _yMid, _lift;
    readonly SKPoint _centre;

    public double RotationDegrees { get; }
    /// <summary>How much ground running away from the viewer is squeezed: 1 = straight down, smaller = lower and more oblique.</summary>
    public double Foreshortening { get; }
    /// <summary>Page units per metre across the page (along the away direction it is this times <see cref="Foreshortening"/>).</summary>
    public float PointsPerMetre { get; }
    /// <summary>The view's elevation above the horizon, in degrees.</summary>
    public double ElevationDegrees => Math.Asin(Foreshortening) * 180 / Math.PI;

    ObliqueView(double rotation, double f, float s, Func<Vec2, double> height, double uMid, double yMid, SKPoint centre)
    {
        RotationDegrees = rotation; Foreshortening = f; PointsPerMetre = s; _height = height;
        _uMid = uMid; _yMid = yMid; _centre = centre;
        (_right, _away) = Axes(rotation);
        _lift = Math.Sqrt(Math.Max(0, 1 - f * f));
    }

    /// <summary>
    /// The page's right and up directions in the world for a turn. At 0 the map is north-up (north is -Z, east is -X);
    /// both turn together, so the pair keeps its handedness.
    /// </summary>
    static (Vec2 Right, Vec2 Away) Axes(double degrees)
    {
        double a = degrees * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        return (new Vec2(-c, -s), new Vec2(s, -c));
    }

    public SKPoint Map(Vec2 w) => Map(w, _height(w));

    /// <summary>A point drawn at a given height above the course's base height (metres).</summary>
    public SKPoint Map(Vec2 w, double height)
    {
        double u = w.X * _right.X + w.Z * _right.Z, v = w.X * _away.X + w.Z * _away.Z;
        double y = v * Foreshortening + height * _lift;
        return new SKPoint((float)(_centre.X + PointsPerMetre * (u - _uMid)), (float)(_centre.Y - PointsPerMetre * (y - _yMid)));
    }

    public double HeightAt(Vec2 w) => _height(w);

    /// <summary>Adds a world polyline to a path, with long sides split every <paramref name="stepMetres"/> so the relief bends them.</summary>
    public void AddPolyline(SKPathBuilder b, IReadOnlyList<Vec2> pts, bool close, double stepMetres = 3)
    {
        if (pts.Count < 2) return;
        b.MoveTo(Map(pts[0]));
        int n = close ? pts.Count : pts.Count - 1;
        for (int i = 0; i < n; i++)
        {
            var a = pts[i]; var c = pts[(i + 1) % pts.Count];
            int parts = Math.Max(1, (int)Math.Ceiling(Vec2.Distance(a, c) / stepMetres));
            for (int k = 1; k <= parts; k++) b.LineTo(Map(a + (c - a) * ((double)k / parts)));
        }
        if (close) b.Close();
    }

    /// <summary>
    /// The turn and tilt that fill <paramref name="box"/> best with <paramref name="points"/>: every turn in 3° steps
    /// and every foreshortening between <paramref name="minF"/> and <paramref name="maxF"/>, scored by how much of the
    /// box the course's bounds cover. Ties go to the steeper (less tilted) view.
    /// </summary>
    public static ObliqueView Fit(IReadOnlyList<Vec2> points, Func<Vec2, double> height, SKRect box,
        double minF = 0.60, double maxF = 0.86, double padding = 1.05)
    {
        if (points.Count == 0) points = [new Vec2(0, 0), new Vec2(1, 1)];
        // A few thousand points are plenty to measure the bounds by.
        int stride = Math.Max(1, points.Count / 4000);
        var pts = points.Where((_, i) => i % stride == 0).ToArray();
        var hs = pts.Select(height).ToArray();
        double bestFill = -1, bestRot = 0, bestF = maxF;
        for (int deg = 0; deg < 360; deg += 3)
        {
            var (r, a) = Axes(deg);
            var us = new double[pts.Length]; var vs = new double[pts.Length];
            for (int i = 0; i < pts.Length; i++) { us[i] = pts[i].X * r.X + pts[i].Z * r.Z; vs[i] = pts[i].X * a.X + pts[i].Z * a.Z; }
            double bw = us.Max() - us.Min();
            for (double f = maxF; f >= minF - 1e-9; f -= 0.02)
            {
                double lift = Math.Sqrt(1 - f * f), lo = double.MaxValue, hi = double.MinValue;
                for (int i = 0; i < pts.Length; i++) { double y = vs[i] * f + hs[i] * lift; lo = Math.Min(lo, y); hi = Math.Max(hi, y); }
                double bh = Math.Max(1e-6, hi - lo);
                double s = Math.Min(box.Width / bw, box.Height / bh);
                double fill = s * bw * s * bh / (box.Width * box.Height);
                if (fill > bestFill + 1e-4) { bestFill = fill; bestRot = deg; bestF = f; }
            }
        }
        return Place(pts, hs, height, box, bestRot, bestF, padding);
    }

    /// <summary>A view with a set turn and tilt, scaled and centred so the points fill the box.</summary>
    public static ObliqueView Place(IReadOnlyList<Vec2> points, Func<Vec2, double> height, SKRect box, double rotation, double f, double padding = 1.05) =>
        Place(points.ToArray(), points.Select(height).ToArray(), height, box, rotation, f, padding);

    static ObliqueView Place(Vec2[] pts, double[] hs, Func<Vec2, double> height, SKRect box, double rotation, double f, double padding)
    {
        var (r, a) = Axes(rotation);
        double lift = Math.Sqrt(Math.Max(0, 1 - f * f));
        double uLo = double.MaxValue, uHi = double.MinValue, yLo = double.MaxValue, yHi = double.MinValue;
        for (int i = 0; i < pts.Length; i++)
        {
            double u = pts[i].X * r.X + pts[i].Z * r.Z, y = (pts[i].X * a.X + pts[i].Z * a.Z) * f + hs[i] * lift;
            uLo = Math.Min(uLo, u); uHi = Math.Max(uHi, u); yLo = Math.Min(yLo, y); yHi = Math.Max(yHi, y);
        }
        double s = Math.Min(box.Width / Math.Max(1e-6, uHi - uLo), box.Height / Math.Max(1e-6, yHi - yLo)) / padding;
        return new ObliqueView(rotation, f, (float)s, height, (uLo + uHi) / 2, (yLo + yHi) / 2, new SKPoint(box.MidX, box.MidY));
    }
}
