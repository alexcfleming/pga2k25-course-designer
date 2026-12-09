using Pga2K25.CourseFormat;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.HoleSim;

/// <summary>
/// The Strategy tab's lines map (5.3): the yardage book's map turned so play runs left to right (<see cref="YardageMapLayer"/>,
/// spot heights and back-tee arcs left off), with each graded line on top: its tee-to-landing stick, its landing zone
/// (<see cref="LandingZone.Contour"/>), its approach leg to the pin and its letter chip. The best line is drawn heavier.
/// </summary>
public static class StrategyMapRenderer
{
    /// <summary>A blue, an orange and a dashed grey, then colours that step in lightness as well as hue.</summary>
    public static readonly SKColor[] LineColours =
        [SKColor.Parse("#1E5AC8"), SKColor.Parse("#B4560C"), SKColor.Parse("#56605A"), SKColor.Parse("#6B2E8A"), SKColor.Parse("#2F9E8F"), SKColor.Parse("#A8A29A")];

    public static bool Dashed(int index) => index == 2;

    /// <summary>
    /// Where a line's stick ends and its approach starts: the median across and the median along of its best play's
    /// finishes, taken separately, so the point sits in the middle of the cluster (one drive picked by its distance
    /// could lie anywhere across the landing area).
    /// </summary>
    public static FramePoint Landing(LineCandidate c)
    {
        return c.Finishes.Count == 0 ? c.Target : LandingZone.Centre(c.Finishes);
    }

    public static byte[] RenderPng(HoleAnalysis analysis, YardageOptions options, HoleModel hole, LineGrade grade, int pin, int width = 1400, int height = 560, float scale = 1)
    {
        var info = new SKImageInfo((int)(width * scale), (int)(height * scale));
        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;
        canvas.Scale(scale);
        canvas.Clear(SKColors.White);
        Draw(canvas, analysis, options, hole, grade, pin, new SKRect(0, 0, width, height));
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public static MapProjectionResult Draw(SKCanvas canvas, HoleAnalysis analysis, YardageOptions options, HoleModel hole, LineGrade grade, int pin, SKRect rect)
    {
        var proj = YardageMapLayer.Draw(canvas, analysis, rect, MapOrientation.PlayRight, options,
            new MapLayerOptions { SpotHeights = false, TeeArcs = false, NorthArrow = true, Padding = 1.04 });
        SKPoint P(FramePoint f) => proj.Map(hole.Frame.ToWorld(f));
        float k = proj.PointsPerMetre * (float)HoleFrame.Yard;   // points per yard
        var tee = P(new FramePoint(0, 0));
        var pinAt = P(hole.Pins[pin - 1].Frame);
        canvas.Save();
        canvas.ClipRect(rect);
        var zones = new List<(int Index, LandingZoneShape Zone)>();
        // Zones first (under every stick), the best line's last so its tint is on top.
        for (int i = grade.Lines.Count - 1; i >= 0; i--)
        {
            var z = LandingZone.Contour(grade.Lines[i].Best.Finishes);
            zones.Add((i, z));
            if (z.Ring.Count < 3) continue;
            var colour = LineColours[i % LineColours.Length];
            using var b = new SKPathBuilder();
            b.MoveTo(P(z.Ring[0]));
            foreach (var q in z.Ring.Skip(1)) b.LineTo(P(q));
            b.Close();
            using var path = b.Detach();
            using (var f = new SKPaint { Color = colour.WithAlpha(46), IsAntialias = true, Style = SKPaintStyle.Fill }) canvas.DrawPath(path, f);
            using var s = new SKPaint { Color = colour.WithAlpha(190), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = i == 0 ? 1.6f : 1.1f };
            if (z.Ellipse) s.PathEffect = SKPathEffect.CreateDash([2f, 2f], 0);
            canvas.DrawPath(path, s);
        }
        for (int i = grade.Lines.Count - 1; i >= 0; i--)
        {
            var line = grade.Lines[i]; var colour = LineColours[i % LineColours.Length];
            var land = P(Landing(line.Best));
            float w = i == 0 ? 3.2f : 2f;
            using var stick = new SKPaint { Color = colour, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = w, StrokeCap = SKStrokeCap.Round };
            if (Dashed(i)) stick.PathEffect = SKPathEffect.CreateDash([7f, 5f], 0);
            canvas.DrawLine(tee, land, stick);
            using var leg = new SKPaint { Color = colour.WithAlpha(200), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = w * 0.55f, StrokeCap = SKStrokeCap.Round, PathEffect = SKPathEffect.CreateDash([3f, 3f], 0) };
            canvas.DrawLine(land, pinAt, leg);
            using (var dot = new SKPaint { Color = colour, IsAntialias = true }) canvas.DrawCircle(land, w + 1.5f, dot);
            Chip(canvas, line.Letter, new SKPoint(land.X, land.Y - 16), colour, i == 0);
        }
        using (var pinDot = new SKPaint { Color = SKColor.Parse("#23402f"), IsAntialias = true }) canvas.DrawCircle(pinAt, 3.2f, pinDot);
        canvas.Restore();
        return new MapProjectionResult(proj, zones.OrderBy(z => z.Index).Select(z => z.Zone).ToList(), k);
    }

    static void Chip(SKCanvas canvas, string letter, SKPoint c, SKColor colour, bool best)
    {
        float r = best ? 11 : 9.5f;
        using (var f = new SKPaint { Color = colour, IsAntialias = true }) canvas.DrawCircle(c, r, f);
        using (var s = new SKPaint { Color = SKColors.White, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f }) canvas.DrawCircle(c, r, s);
        using var font = new SKFont(SKTypeface.FromFamilyName("Archivo", SKFontStyle.Bold) ?? SKTypeface.Default, best ? 13 : 11.5f);
        using var t = new SKPaint { Color = SKColors.White, IsAntialias = true };
        canvas.DrawText(letter, c.X, c.Y + font.Size * 0.36f, SKTextAlign.Center, font, t);
    }
}

/// <summary>What the strategy map drew with: the projection, each line's landing zone (line order) and points per yard.</summary>
public sealed record MapProjectionResult(Maps.MapProjection Projection, IReadOnlyList<LandingZoneShape> Zones, float PointsPerYard);
