using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.YardageBook;

/// <summary>
/// 6.1.0: the hole's height along its line of play, for the profile graphs on yardage book pages, Fried Egg and Field
/// Guide plates. The same heights as the hole facts file: every <see cref="HoleFacts.ProfileStepYards"/> yds from the
/// back tee, feet above (+) or below (−) the back tee.
/// </summary>
public static class HoleProfile
{
    /// <summary>
    /// The smallest height range a graph spans, in feet: a nearly flat hole draws as nearly flat, not as its few feet
    /// of ripple stretched to the full box.
    /// </summary>
    public const double MinSpanFeet = 20;

    /// <summary>The heights from the back tee to the green; empty when there is no terrain model.</summary>
    public static IReadOnlyList<ProfilePoint> Of(HoleAnalysis a)
    {
        if (a.Field is not { } field || a.Route.Count < 2) return [];
        var frame = new RouteFrame(a.Route);
        double lineYards = frame.LengthMetres / HoleAnalysis.Yard, teeH = field.Sample(a.BackTee);
        var profile = new List<ProfilePoint>();
        for (int y = 0; y <= lineYards; y += HoleFacts.ProfileStepYards)
            profile.Add(new ProfilePoint(y, Math.Round((field.Sample(frame.PointAt(y * HoleAnalysis.Yard)) - teeH) / HoleAnalysis.Foot, 1)));
        return profile;
    }

    /// <summary>
    /// The height range a graph of <paramref name="profile"/> spans: its lowest to highest point, widened evenly to at
    /// least <see cref="MinSpanFeet"/>.
    /// </summary>
    public static (double Low, double High) Span(IReadOnlyList<ProfilePoint> profile)
    {
        if (profile.Count == 0) return (0, MinSpanFeet);
        double lo = profile.Min(p => p.Feet), hi = profile.Max(p => p.Feet), grow = Math.Max(0, MinSpanFeet - (hi - lo)) / 2;
        return (lo - grow, hi + grow);
    }

    /// <summary>
    /// The graph's points in <paramref name="box"/>: yards left to right (by <paramref name="x"/> when given, else across
    /// the box), feet from <paramref name="span"/>'s low at the box's bottom to its high at the top.
    /// </summary>
    public static SKPoint[] Points(IReadOnlyList<ProfilePoint> profile, SKRect box, (double Low, double High) span, Func<double, float>? x = null)
    {
        double last = Math.Max(1, profile.Count == 0 ? 1 : profile[^1].Yards);
        x ??= y => (float)(box.Left + box.Width * y / last);
        return profile.Select(p => new SKPoint(x(p.Yards), (float)(box.Bottom - box.Height * (p.Feet - span.Low) / (span.High - span.Low)))).ToArray();
    }

    /// <summary>The line through <paramref name="points"/>, and the same closed down to <paramref name="floor"/> for a fill.</summary>
    public static (SKPath Line, SKPath Area) Paths(SKPoint[] points, float floor)
    {
        using var line = new SKPathBuilder();
        using var area = new SKPathBuilder();
        if (points.Length > 0)
        {
            line.MoveTo(points[0]);
            area.MoveTo(points[0].X, floor);
            area.LineTo(points[0]);
            foreach (var p in points.Skip(1)) { line.LineTo(p); area.LineTo(p); }
            area.LineTo(points[^1].X, floor);
            area.Close();
        }
        return (line.Detach(), area.Detach());
    }
}
