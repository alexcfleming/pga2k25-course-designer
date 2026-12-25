using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>Finds the largest scale at which a course lies clear of a sheet's lettering, for styles whose boxes aren't in a row.</summary>
static class CourseFit
{
    /// <summary>
    /// The largest placing, over the given turns from north-up, with every point on open paper; the earlier turn wins a near-tie.
    /// Null when nothing clears at any size.
    /// </summary>
    public static MapProjection? Largest(IReadOnlyList<Vec2> points, SKRect room, Func<SKPoint, bool> isOpen, IEnumerable<double> turns, float largestScale)
    {
        var mid = new SKPoint(room.MidX, room.MidY);
        MapProjection? best = null;
        foreach (double turn in turns)
        {
            var full = Capped(MapProjection.Fit(points, room, MapProjection.NorthUpRotation + turn, 1.0), mid, largestScale);
            var centre = full.Unmap(mid);
            var page = points.Select(full.Map).ToArray();
            for (float s = 1; s > 0.45f && (best is null || full.PointsPerMetre * s > best.PointsPerMetre * 1.004f); s -= 0.01f)
            {
                var at = page.Select(p => new SKPoint(mid.X + (p.X - mid.X) * s, mid.Y + (p.Y - mid.Y) * s)).ToArray();
                float left = room.Left - at.Min(p => p.X), right = room.Right - at.Max(p => p.X), top = room.Top - at.Min(p => p.Y), bottom = room.Bottom - at.Max(p => p.Y);
                float nearest = float.MaxValue; SKPoint shift = default;
                for (float dx = left; dx <= right + 0.5f; dx += 12)
                    for (float dy = top; dy <= bottom + 0.5f; dy += 10)
                    {
                        float off = dx * dx + dy * dy;
                        if (off >= nearest || !at.All(p => isOpen(new SKPoint(p.X + dx, p.Y + dy)))) continue;
                        nearest = off; shift = new SKPoint(dx, dy);
                    }
                if (nearest == float.MaxValue) continue;
                best = MapProjection.Place(MapProjection.NorthUpRotation + turn, centre, full.PointsPerMetre * s, new SKPoint(mid.X + shift.X, mid.Y + shift.Y));
                break;
            }
        }
        return best;
    }

    /// <summary>Every fifth degree up to 90° either way, the smallest turns first.</summary>
    public static IEnumerable<double> AllTurns => Enumerable.Range(-18, 37).Select(i => i * 5.0).OrderBy(Math.Abs);

    /// <summary>The placing, or the same one about <paramref name="about"/> at the largest scale allowed.</summary>
    public static MapProjection Capped(MapProjection p, SKPoint about, float largestScale) => p.PointsPerMetre <= largestScale ? p
        : MapProjection.Place(p.RotationDegrees, p.Unmap(about), largestScale, about);
}
