using SkiaSharp;

namespace Pga2K25.HoleSim;

/// <summary>
/// The Strategy tab's risk and reward chart (5.3): each line's full play-out as a point, blow-up share across and
/// expected strokes up the page (fewer strokes higher), with its 95% range as a whisker. A heroic line sits up and to
/// the right: cheaper on average, dearer when it goes wrong.
/// </summary>
public static class StrategyChartRenderer
{
    static readonly SKColor Ink = SKColor.Parse("#1F2A24"), Muted = SKColor.Parse("#6B7069"), Hairline = SKColor.Parse("#DCDDD6");

    public static byte[] RenderPng(IReadOnlyList<LinePlayout> lines, int bestIndex = 0, int width = 520, int height = 300, float scale = 2)
    {
        var info = new SKImageInfo((int)(width * scale), (int)(height * scale));
        using var surface = SKSurface.Create(info);
        var c = surface.Canvas;
        c.Scale(scale);
        c.Clear(SKColors.White);
        Draw(c, lines, bestIndex, new SKRect(0, 0, width, height));
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public static void Draw(SKCanvas c, IReadOnlyList<LinePlayout> lines, int bestIndex, SKRect rect)
    {
        var plot = new SKRect(rect.Left + 48, rect.Top + 14, rect.Right - 14, rect.Bottom - 36);
        using var font = new SKFont(SKTypeface.FromFamilyName("Segoe UI") ?? SKTypeface.Default, 10.5f);
        using var bold = new SKFont(SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold) ?? SKTypeface.Default, 11.5f);
        using var muted = new SKPaint { Color = Muted, IsAntialias = true };
        using var hair = new SKPaint { Color = Hairline, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1 };
        if (lines.Count == 0) { c.DrawText("No lines to chart.", plot.MidX, plot.MidY, SKTextAlign.Center, font, muted); return; }

        double xMax = Math.Max(0.05, lines.Max(l => l.BlowUp) * 1.25);
        double yLo = lines.Min(l => l.Expected - l.Ci95), yHi = lines.Max(l => l.Expected + l.Ci95);
        double pad = Math.Max(0.05, (yHi - yLo) * 0.25);
        yLo -= pad; yHi += pad;
        float X(double v) => plot.Left + (float)(v / xMax) * plot.Width;
        float Y(double e) => plot.Top + (float)((e - yLo) / (yHi - yLo)) * plot.Height;   // fewer strokes higher

        c.DrawRect(plot, hair);
        // Quadrants split at the lines' middle: up and right is the heroic corner.
        double xm = lines.Average(l => l.BlowUp), ym = lines.Average(l => l.Expected);
        using (var dash = new SKPaint { Color = Hairline, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1, PathEffect = SKPathEffect.CreateDash([4f, 3f], 0) })
        {
            c.DrawLine(X(xm), plot.Top, X(xm), plot.Bottom, dash);
            c.DrawLine(plot.Left, Y(ym), plot.Right, Y(ym), dash);
        }
        c.DrawText("cheaper, steady", plot.Left + 6, plot.Top + 13, SKTextAlign.Left, font, muted);
        c.DrawText("cheaper, risky", plot.Right - 6, plot.Top + 13, SKTextAlign.Right, font, muted);
        c.DrawText("dearer, steady", plot.Left + 6, plot.Bottom - 6, SKTextAlign.Left, font, muted);
        c.DrawText("dearer, risky", plot.Right - 6, plot.Bottom - 6, SKTextAlign.Right, font, muted);

        // Axes: blow-up share across, expected strokes up.
        for (int i = 0; i <= 4; i++)
        {
            double v = xMax * i / 4;
            c.DrawText(v.ToString("P0"), X(v), plot.Bottom + 14, SKTextAlign.Center, font, muted);
        }
        c.DrawText("Double bogey or worse", plot.MidX, rect.Bottom - 6, SKTextAlign.Center, font, muted);
        for (int i = 0; i <= 3; i++)
        {
            double e = yLo + (yHi - yLo) * i / 3;
            c.DrawText(e.ToString("0.00"), plot.Left - 6, Y(e) + 4, SKTextAlign.Right, font, muted);
        }

        for (int i = lines.Count - 1; i >= 0; i--)
        {
            var l = lines[i]; var colour = StrategyMapRenderer.LineColours[i % StrategyMapRenderer.LineColours.Length];
            float x = X(l.BlowUp), y = Y(l.Expected);
            using var s = new SKPaint { Color = colour, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = i == bestIndex ? 2.2f : 1.4f };
            c.DrawLine(x, Y(l.Expected - l.Ci95), x, Y(l.Expected + l.Ci95), s);
            c.DrawLine(x - 4, Y(l.Expected - l.Ci95), x + 4, Y(l.Expected - l.Ci95), s);
            c.DrawLine(x - 4, Y(l.Expected + l.Ci95), x + 4, Y(l.Expected + l.Ci95), s);
            using (var f = new SKPaint { Color = colour, IsAntialias = true }) c.DrawCircle(x, y, i == bestIndex ? 9 : 7.5f, f);
            using var t = new SKPaint { Color = SKColors.White, IsAntialias = true };
            c.DrawText(l.Letter, x, y + 4, SKTextAlign.Center, bold, t);
        }
    }
}
