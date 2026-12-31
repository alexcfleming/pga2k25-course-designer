using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.StrategySheet;

/// <summary>One pin's card with its green and the cost of each direction in, shown above the simulator's Approach map columns.</summary>
public static partial class StrategySheetRenderer
{
    /// <summary>
    /// One pin's card on its own, as the sheet draws it (play left to right): the simulator's Approach map columns show
    /// these above each pin's heat map. <paramref name="width"/> and <paramref name="height"/> are sheet units (100/in).
    /// </summary>
    public static byte[] RenderPinCardPng(SheetPin pin, HoleAnalysis a, HoleFrame frame, float width = 246, float height = 272, float scale = 2)
    {
        using var f = new Faces();
        using var surface = SKSurface.Create(new SKImageInfo((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale)));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.Scale(scale);
        Card(canvas, f, pin, a, PlayRightRotation(a), frame, new SKRect(0.5f, 0.5f, width - 0.5f, height - 0.5f));
        using var image = surface.Snapshot();
        using var png = Pga2K25.GreensBook.PngFile.Encode(image);
        return png.ToArray();
    }

    /// <summary>The map's turn with play running left to right, as the sheet's yardage map is drawn.</summary>
    public static double PlayRightRotation(HoleAnalysis a) => a.RotationDegrees - 90;

    static void Card(SKCanvas canvas, Faces f, SheetPin pin, HoleAnalysis a, double rotation, HoleFrame frame, SKRect card)
    {
        using (var fill = Fill(Paper)) canvas.DrawRoundRect(card, 6, 6, fill);
        using (var s = Stroke(CardEdge, 1)) canvas.DrawRoundRect(card, 6, 6, s);
        float x = card.Left + 10, tw = card.Width - 20, y = card.Top + 20;
        Text(canvas, $"PIN {pin.Number}", x, y, 16, f.Heavy, DeepGreen);
        Text(canvas, pin.Name, x + Measure($"PIN {pin.Number}  ", 16, f.Heavy), y, Body, f.Bold, Ink);
        y += 16;
        if (pin.Types.Length > 0) foreach (var line in Wrap(pin.Types, Small, f.Regular, tw)) { Text(canvas, line, x, y, Small, f.Regular, Muted); y += 14.5f; }
        if (pin.NormalTypes is { } nt) foreach (var line in Wrap("Normal: " + nt, Small, f.Regular, tw)) { Text(canvas, line, x, y, Small, f.Regular, Muted); y += 14.5f; }

        // The green, drawn larger, play left to right, with its spokes.
        var textLines = new List<(string Text, SKTypeface Face, SKColor Colour)>();
        foreach (var l in Wrap(pin.Direction, Small, f.Bold, tw)) textLines.Add((l, f.Bold, Ink));
        if (pin.WrongSide.Length > 0) foreach (var l in Wrap(pin.WrongSide, Small, f.Regular, tw)) textLines.Add((l, f.Regular, Ink));
        foreach (var l in Wrap(pin.Players, Small, f.Regular, tw)) textLines.Add((l, f.Regular, DeepGreen));
        float textTop = card.Bottom - 10 - textLines.Count * 15f;
        var panel = new SKRect(card.Left + 6, y - 4, card.Right - 6, textTop - 6);
        DrawGreen(canvas, f, pin, a, rotation, panel, frame);
        float ty = textTop + 11;
        foreach (var (t, face, c) in textLines) { Text(canvas, t, x, ty, Small, face, c); ty += 15f; }
    }

    static void DrawGreen(SKCanvas canvas, Faces f, SheetPin pin, HoleAnalysis a, double rotation, SKRect panel, HoleFrame frame)
    {
        if (panel.Height < 30) return;
        var outline = a.GreenOutline ?? a.Greens.FirstOrDefault() ?? [pin.World];
        // The green fills about the middle third of the panel; spokes run out from the pin to near its edge.
        var proj = MapProjection.Fit(outline, SKRect.Inflate(panel, -panel.Width * 0.3f, -panel.Height * 0.3f), rotation, 1.05);
        canvas.Save();
        canvas.ClipRect(panel);
        float reach = 40 / (float)HoleFrame.Yard;   // metres: hazards within 40 yds of the green's middle
        foreach (var (shapes, fillC, edgeC) in new[] { (a.Water, WaterFill, WaterFill), (a.Bunkers, BunkerFill, BunkerEdge) })
            foreach (var s in shapes.Where(s => s.Count >= 3 && s.Any(q => (q - a.Green).Length <= reach)))
            {
                using var b = new SKPathBuilder(); proj.AddPolyline(b, s, true); using var path = b.Detach();
                using (var fl = Fill(fillC)) canvas.DrawPath(path, fl);
                using (var st = Stroke(edgeC, 1)) canvas.DrawPath(path, st);
            }
        using (var b = new SKPathBuilder())
        {
            proj.AddPolyline(b, outline, true); using var path = b.Detach();
            using (var fl = Fill(GreenFill.WithAlpha(170))) canvas.DrawPath(path, fl);
            using (var st = Stroke(GreenEdge, 1)) canvas.DrawPath(path, st);
        }
        var at = proj.Map(pin.World);
        float len = Math.Min(panel.Width, panel.Height) / 2 - 16;
        // A spoke's on-page direction: a world point a little way along it, through the same projection.
        foreach (var s in pin.Spokes.OrderBy(s => s.Ideal))
        {
            var end = proj.Map(frame.ToWorld(pin.Frame + s.Toward * 5));
            var v = new SKPoint(end.X - at.X, end.Y - at.Y); float l = v.Length; if (l < 1e-3) continue;
            var tip = new SKPoint(at.X + v.X / l * len, at.Y + v.Y / l * len);
            var colour = s.Ideal ? Ink : BandColour(LineBands.Of(s.Cost));
            using (var st = Stroke(colour, s.Ideal ? 2.4f : 1.5f)) { st.StrokeCap = SKStrokeCap.Round; canvas.DrawLine(at, tip, st); }
            // Labels on the best spoke and the dearest each side, so they stay readable at 9 pt.
            bool labelled = s.Ideal || (pin.AngleMatters && (s == pin.Spokes.Where(o => o.Degrees > 0).MaxBy(o => o.Cost) || s == pin.Spokes.Where(o => o.Degrees < 0).MaxBy(o => o.Cost)));
            if (labelled)
            {
                var lab = new SKPoint(at.X + v.X / l * (len + 9), at.Y + v.Y / l * (len + 9) + 4);
                // Kept inside the panel: a pin near the panel's edge would clip its label.
                lab = new SKPoint(Math.Clamp(lab.X, panel.Left + 22, panel.Right - 22), Math.Clamp(lab.Y, panel.Top + 11, panel.Bottom - 3));
                Halo(canvas, s.Label, lab.X, lab.Y, Small, s.Ideal ? f.Bold : f.Regular, s.Ideal ? Ink : colour, SKTextAlign.Center);
            }
        }
        using (var dot = Fill(Ink)) canvas.DrawCircle(at, 2.8f, dot);
        canvas.Restore();
    }

    // ---------- drawing helpers ----------

    static SKPaint Fill(SKColor c) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Fill };
    static SKPaint Stroke(SKColor c, float w) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = w };

    static float Measure(string text, float size, SKTypeface face) { using var font = new SKFont(face, size); return font.MeasureText(text); }

    static void Text(SKCanvas canvas, string text, float x, float y, float size, SKTypeface face, SKColor colour, SKTextAlign align = SKTextAlign.Left)
    {
        using var font = new SKFont(face, size) { Subpixel = true };
        using var p = new SKPaint { Color = colour, IsAntialias = true };
        canvas.DrawText(text, x, y, align, font, p);
    }

    /// <summary>Text with a white halo, so it reads over the map.</summary>
    static void Halo(SKCanvas canvas, string text, float x, float y, float size, SKTypeface face, SKColor colour, SKTextAlign align)
    {
        using var font = new SKFont(face, size) { Subpixel = true };
        using (var halo = new SKPaint { Color = Paper.WithAlpha(230), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 3.2f, StrokeJoin = SKStrokeJoin.Round })
            canvas.DrawText(text, x, y, align, font, halo);
        using var p = new SKPaint { Color = colour, IsAntialias = true };
        canvas.DrawText(text, x, y, align, font, p);
    }

    /// <summary>Word wrap to a width.</summary>
    internal static List<string> Wrap(string text, float size, SKTypeface face, float width)
    {
        using var font = new SKFont(face, size);
        var lines = new List<string>(); var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var test = line.Length == 0 ? word : line + " " + word;
            if (line.Length > 0 && font.MeasureText(test) > width) { lines.Add(line); line = word; }
            else line = test;
        }
        if (line.Length > 0) lines.Add(line);
        return lines;
    }
}
