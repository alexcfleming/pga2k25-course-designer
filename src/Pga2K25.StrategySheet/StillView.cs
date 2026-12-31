using Pga2K25.CourseFormat;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.StrategySheet;

/// <summary>A point in the course's world: X and Z on the ground plane, Y up, all metres.</summary>
public readonly record struct Spot(double X, double Y, double Z)
{
    public static Spot At(Vec2 p, double y) => new(p.X, y, p.Z);
    public static Spot operator -(Spot a, Spot b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
}

/// <summary>
/// Where one of the 3D pictures is taken from: an eye, the point it looks at and its height of view in degrees. It puts
/// a world point on the picture exactly as the 3D view's own camera does, so lines and notes land on the ground they mean.
/// </summary>
public sealed record StillView(Spot Eye, Spot Look, double Fov, float Width, float Height)
{
    /// <summary>The point on the picture, or null when it is behind the eye.</summary>
    public SKPoint? Project(Spot p)
    {
        // Seen from above, X runs right and Z runs up the page, so "right" is up × forward here.
        var f = Look - Eye; double fl = f.Length; f = new(f.X / fl, f.Y / fl, f.Z / fl);
        double rl = Math.Sqrt(f.X * f.X + f.Z * f.Z); if (rl < 1e-9) return null;
        double rx = f.Z / rl, rz = -f.X / rl;
        double ux = -f.Y * f.X / rl, uy = rl, uz = -f.Y * f.Z / rl;
        var v = p - Eye;
        double depth = v.X * f.X + v.Y * f.Y + v.Z * f.Z;
        if (depth < 1.5) return null;
        double k = Height / 2 / Math.Tan(Fov * Math.PI / 360) / depth;
        return new SKPoint((float)(Width / 2 + (v.X * rx + v.Z * rz) * k), (float)(Height / 2 - (v.X * ux + v.Y * uy + v.Z * uz) * k));
    }

    /// <summary>From an eye, the narrowest view that holds every point inside <paramref name="box"/>, centred there.</summary>
    public static StillView Fit(Spot eye, IReadOnlyList<Spot> points, SKRect box, float width, float height, double min = 18, double max = 68)
    {
        var mid = new Spot(points.Average(p => p.X), points.Average(p => p.Y), points.Average(p => p.Z)) - eye;
        double yaw0 = Math.Atan2(mid.X, mid.Z), pitch0 = Math.Atan2(mid.Y, Math.Sqrt(mid.X * mid.X + mid.Z * mid.Z));
        StillView view = null!;
        for (double fov = min; fov <= max; fov += 1)
        {
            double yaw = yaw0, pitch = pitch0, perPixel = 2 * Math.Tan(fov * Math.PI / 360) / height;
            for (int i = 0; i < 14; i++)
            {
                view = new(eye, new(eye.X + 100 * Math.Sin(yaw) * Math.Cos(pitch), eye.Y + 100 * Math.Sin(pitch), eye.Z + 100 * Math.Cos(yaw) * Math.Cos(pitch)), fov, width, height);
                if (Bounds(view, points) is not { } b) break;
                yaw += (b.MidX - box.MidX) * perPixel; pitch = Math.Clamp(pitch - (b.MidY - box.MidY) * perPixel, -1.5, 0.6);
            }
            if (Bounds(view, points) is { } got && got.Left >= box.Left - 2 && got.Right <= box.Right + 2 && got.Top >= box.Top - 2 && got.Bottom <= box.Bottom + 2) break;
        }
        return view;
    }

    static SKRect? Bounds(StillView view, IReadOnlyList<Spot> points)
    {
        var on = points.Select(view.Project).ToList();
        return on.Any(p => p is null) ? null : new SKRect(on.Min(p => p!.Value.X), on.Min(p => p!.Value.Y), on.Max(p => p!.Value.X), on.Max(p => p!.Value.Y));
    }

    /// <summary>Straight down on the points, with <paramref name="up"/> up the page: they fill <paramref name="box"/>.</summary>
    public static StillView Above(IReadOnlyList<Vec2> points, Vec2 up, double ground, double above, SKRect box, float width, float height)
    {
        var right = new Vec2(up.Z, -up.X);
        double X(Vec2 p) => p.X * right.X + p.Z * right.Z; double Y(Vec2 p) => p.X * up.X + p.Z * up.Z;
        double x0 = points.Min(X), x1 = points.Max(X), y0 = points.Min(Y), y1 = points.Max(Y);
        double perPixel = Math.Max((x1 - x0) / box.Width, (y1 - y0) / box.Height);
        double cx = (x0 + x1) / 2 - (box.MidX - width / 2) * perPixel, cy = (y0 + y1) / 2 + (box.MidY - height / 2) * perPixel;
        var look = right * cx + up * cy;
        // A yard back from straight down, so the page has an up.
        return new(Spot.At(look - up * HoleAnalysis.Yard, ground + above), Spot.At(look, ground), 2 * Math.Atan(height / 2 * perPixel / above) * 180 / Math.PI, width, height);
    }
}
