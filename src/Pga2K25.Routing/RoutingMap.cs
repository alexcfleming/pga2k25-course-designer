using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Routing;

/// <summary>
/// The routing map: the course's fairways and greens faint, each hole's corridor (tee → aim points → green) in ink
/// with a dot at the green, dotted gold walks from each green to the next tee, out-of-play holes dashed grey with an
/// ordinal badge ("19th"), the routing's slot numbers in badges ringed by par colour, and the clubhouse marked with
/// where it came from. Turned to fit, as the scorecard maps are.
/// </summary>
public static class RoutingMap
{
    public static readonly SKColor Ink = SKColor.Parse("#1f1d1a"), Cream = SKColor.Parse("#F4F1EA"), Gold = SKColor.Parse("#B09766"),
        Par3 = SKColor.Parse("#5CC09E"), Par4 = SKColor.Parse("#E06A3A"), Par5 = SKColor.Parse("#A8A2E0"),
        FairwayTint = SKColor.Parse("#dfe3cf"), GreenTint = SKColor.Parse("#b9c79f"), Grey = SKColor.Parse("#9a968e");

    public static SKColor ParColour(int par) => par <= 3 ? Par3 : par == 4 ? Par4 : Par5;

    /// <summary>"19th", "10th", "1st".</summary>
    public static string Ordinal(int n) => n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    public static MapProjection Fit(CourseLayers layers, HolePool pool, SKRect rect)
    {
        var pts = pool.Holes.SelectMany(h => h.Route.Concat(h.Tees)).ToList();
        if (pts.Count < 2) pts = [new Vec2(0, 0), new Vec2(1, 1)];
        double rot = MapProjection.BestRotation(pts, rect);
        return MapProjection.Fit(pts, rect, rot, 1.08);
    }

    public static void Draw(SKCanvas canvas, SKRect rect, CourseLayers layers, HolePool pool, RoutingReport report, float textScale = 1)
    {
        var p = Fit(layers, pool, rect);
        using (var bg = new SKPaint { Color = Cream }) canvas.DrawRect(rect, bg);
        canvas.Save(); canvas.ClipRect(rect);
        using (var f = new SKPaint { Color = FairwayTint, IsAntialias = true })
            foreach (var fw in layers.Fairways.Where(x => x.Count >= 3)) { using var path = p.Path(fw, true); canvas.DrawPath(path, f); }
        using (var g = new SKPaint { Color = GreenTint, IsAntialias = true })
            foreach (var gr in layers.Greens.Where(x => x.Count >= 3)) { using var path = p.Path(gr, true); canvas.DrawPath(path, g); }

        var playing = report.Slots.Select(s => s.Hole.Id).ToHashSet();
        // Out-of-play holes: dashed grey corridors.
        using (var dash = Stroke(Grey, 1.4f * textScale))
        {
            dash.PathEffect = SKPathEffect.CreateDash([5 * textScale, 4 * textScale], 0);
            foreach (var h in pool.Holes.Where(h => !playing.Contains(h.Id))) { using var path = p.Path(h.Route, false); canvas.DrawPath(path, dash); }
        }
        // Walks: dotted gold, green to next tee.
        using (var walk = Stroke(Gold, 1.6f * textScale))
        {
            walk.PathEffect = SKPathEffect.CreateDash([1.5f * textScale, 3.5f * textScale], 0);
            for (int i = 0; i + 1 < report.Slots.Count; i++) canvas.DrawLine(p.Map(report.Slots[i].Hole.Green), p.Map(report.Slots[i + 1].Hole.BackTee), walk);
        }
        // Corridors in ink, greens as dots.
        using (var line = Stroke(Ink, 1.3f * textScale))
        using (var dot = new SKPaint { Color = Ink, IsAntialias = true })
            foreach (var s in report.Slots)
            {
                using var path = p.Path(s.Hole.Route, false);
                canvas.DrawPath(path, line);
                canvas.DrawCircle(p.Map(s.Hole.Green), 2.6f * textScale, dot);
            }
        // Clubhouse.
        var club = p.Map(report.Clubhouse.At);
        using (var house = new SKPaint { Color = Ink, IsAntialias = true })
        {
            float r = 6 * textScale;
            using var glyph = new SKPath();
            glyph.MoveTo(club.X - r, club.Y); glyph.LineTo(club.X, club.Y - r); glyph.LineTo(club.X + r, club.Y);
            glyph.LineTo(club.X + r, club.Y + r); glyph.LineTo(club.X - r, club.Y + r); glyph.Close();
            canvas.DrawPath(glyph, house);
            Label(canvas, report.Clubhouse.Label, club.X + r + 3 * textScale, club.Y + r, 9 * textScale, Ink, SKTextAlign.Left, halo: true);
        }
        // Badges: the routing's slot numbers, ringed by par; out-of-play holes by their club ordinal.
        foreach (var s in report.Slots) Badge(canvas, BadgeAt(p, s.Hole), s.Slot.ToString(), ParColour(s.Hole.Par), textScale, false);
        foreach (var h in pool.Holes.Where(h => !playing.Contains(h.Id))) Badge(canvas, BadgeAt(p, h), Ordinal(h.Id), Grey, textScale, true);
        canvas.Restore();
    }

    /// <summary>Halfway along the corridor by length.</summary>
    static SKPoint BadgeAt(MapProjection p, PoolHole h)
    {
        var pts = h.Route.Select(p.Map).ToList();
        float total = 0; for (int i = 1; i < pts.Count; i++) total += SKPoint.Distance(pts[i - 1], pts[i]);
        float want = total / 2;
        for (int i = 1; i < pts.Count; i++)
        {
            float seg = SKPoint.Distance(pts[i - 1], pts[i]);
            if (want <= seg) { float t = seg < 1e-4f ? 0 : want / seg; return new SKPoint(pts[i - 1].X + (pts[i].X - pts[i - 1].X) * t, pts[i - 1].Y + (pts[i].Y - pts[i - 1].Y) * t); }
            want -= seg;
        }
        return pts[^1];
    }

    static void Badge(SKCanvas canvas, SKPoint at, string text, SKColor ring, float k, bool dashed)
    {
        float r = (text.Length > 2 ? 11 : 9) * k;
        using (var f = new SKPaint { Color = SKColors.White, IsAntialias = true }) canvas.DrawCircle(at, r, f);
        using (var s = Stroke(ring, 2.2f * k)) { if (dashed) s.PathEffect = SKPathEffect.CreateDash([3 * k, 2 * k], 0); canvas.DrawCircle(at, r, s); }
        Label(canvas, text, at.X, at.Y + 3.6f * k, (text.Length > 2 ? 8 : 10) * k, Ink, SKTextAlign.Center, bold: true);
    }

    static SKPaint Stroke(SKColor c, float w) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = w, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };

    internal static void Label(SKCanvas canvas, string text, float x, float y, float size, SKColor colour, SKTextAlign align, bool bold = false, bool halo = false)
    {
        using var face = SKTypeface.FromFamilyName("Segoe UI", bold ? SKFontStyle.Bold : SKFontStyle.Normal);
        using var font = new SKFont(face, size) { Subpixel = true };
        if (halo) { using var h = new SKPaint { Color = Cream, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = size * 0.35f, StrokeJoin = SKStrokeJoin.Round }; canvas.DrawText(text, x, y, align, font, h); }
        using var paint = new SKPaint { Color = colour, IsAntialias = true };
        canvas.DrawText(text, x, y, align, font, paint);
    }

    /// <summary>The map as a PNG, <paramref name="width"/> × <paramref name="height"/> px.</summary>
    public static byte[] RenderPng(CourseLayers layers, HolePool pool, RoutingReport report, int width, int height)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        float k = Math.Max(1, width / 900f);
        Draw(surface.Canvas, new SKRect(0, 0, width, height), layers, pool, report, k);
        using var img = surface.Snapshot();
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
