using Pga2K25.CourseFormat;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.StrategySheet;

/// <summary>The faces and marks the three strategy drawings share: handwriting, curved arrows, lettered discs, soft landing shapes.</summary>
sealed class SketchInk : IDisposable
{
    public readonly SKTypeface Serif, SerifBold, SerifItalic, Hand, HandBold;

    public SketchInk()
    {
        static SKTypeface? Load(string folder, string file, float weight)
        {
            string f = System.IO.Path.Combine(AppContext.BaseDirectory, "fonts", folder, file);
            if (!File.Exists(f)) return null;
            var face = SKTypeface.FromFile(f);
            const uint Wght = ('w' << 24) | ('g' << 16) | ('h' << 8) | 't';
            if (face is null || !face.VariationDesignParameters.Any(x => x.Tag == Wght)) return face;
            var set = face.Clone([new SKFontVariationPositionCoordinate { Axis = Wght, Value = weight }]);
            if (set is null) return face;
            face.Dispose();
            return set;
        }
        Serif = Load("lora", "Lora[wght].ttf", 400) ?? SKTypeface.FromFamilyName("Georgia");
        SerifBold = Load("lora", "Lora[wght].ttf", 700) ?? SKTypeface.FromFamilyName("Georgia", SKFontStyle.Bold);
        SerifItalic = Load("lora", "Lora-Italic[wght].ttf", 400) ?? SKTypeface.FromFamilyName("Georgia", SKFontStyle.Italic);
        Hand = Load("sketches", "Caveat[wght].ttf", 600) ?? SKTypeface.FromFamilyName("Segoe Print");
        HandBold = Load("sketches", "Caveat[wght].ttf", 700) ?? SKTypeface.FromFamilyName("Segoe Print", SKFontStyle.Bold);
    }

    public void Dispose() { Serif.Dispose(); SerifBold.Dispose(); SerifItalic.Dispose(); Hand.Dispose(); HandBold.Dispose(); }

    public static SKPaint Fill(SKColor c) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Fill };
    public static SKPaint Stroke(SKColor c, float w, params float[] dash)
    {
        var p = new SKPaint { Color = c, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = w, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
        if (dash.Length > 0) p.PathEffect = SKPathEffect.CreateDash(dash, 0);
        return p;
    }

    public static float Measure(string text, float size, SKTypeface face) { using var f = new SKFont(face, size); return f.MeasureText(text); }

    /// <summary>One line of text, shrunk to <paramref name="max"/> when it is longer; <paramref name="halo"/> draws a border round the letters so they read over the drawing.</summary>
    public static void Text(SKCanvas canvas, string text, float x, float y, float size, SKTypeface face, SKColor colour, SKTextAlign align = SKTextAlign.Left, float max = float.MaxValue, SKColor? halo = null, float haloWidth = 5)
    {
        using var font = new SKFont(face, size) { Subpixel = true };
        float w = font.MeasureText(text);
        if (w > max) font.Size = size * max / w;
        if (halo is { } h)
        {
            using var edge = Stroke(h, haloWidth);
            canvas.DrawText(text, x, y, align, font, edge);
        }
        using var ink = Fill(colour);
        canvas.DrawText(text, x, y, align, font, ink);
    }

    public static SKPath Path(IReadOnlyList<SKPoint> pts, bool close)
    {
        using var b = new SKPathBuilder();
        for (int i = 0; i < pts.Count; i++) if (i == 0) b.MoveTo(pts[0]); else b.LineTo(pts[i]);
        if (close) b.Close();
        return b.Detach();
    }

    /// <summary>A closed shape with its corners rounded off, as a hand would draw it.</summary>
    public static IReadOnlyList<SKPoint> Soften(IReadOnlyList<SKPoint> pts, int times = 3)
    {
        for (int k = 0; k < times && pts.Count >= 3; k++)
        {
            var next = new List<SKPoint>(pts.Count * 2);
            for (int i = 0; i < pts.Count; i++)
            {
                var (a, b) = (pts[i], pts[(i + 1) % pts.Count]);
                next.Add(new SKPoint(a.X * .75f + b.X * .25f, a.Y * .75f + b.Y * .25f)); next.Add(new SKPoint(a.X * .25f + b.X * .75f, a.Y * .25f + b.Y * .75f));
            }
            pts = next;
        }
        return pts;
    }

    /// <summary>An open line with its corners rounded off, its ends kept.</summary>
    public static List<SKPoint> Smooth(List<SKPoint> pts, int times = 2)
    {
        for (int k = 0; k < times && pts.Count >= 3; k++)
        {
            var next = new List<SKPoint>(pts.Count * 2) { pts[0] };
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                var (a, b) = (pts[i], pts[i + 1]);
                next.Add(new SKPoint(a.X * .75f + b.X * .25f, a.Y * .75f + b.Y * .25f)); next.Add(new SKPoint(a.X * .25f + b.X * .75f, a.Y * .25f + b.Y * .75f));
            }
            next.Add(pts[^1]); pts = next;
        }
        return pts;
    }

    static void Head(SKCanvas canvas, SKPoint before, SKPoint tip, SKPaint paint, float size)
    {
        double t = Math.Atan2(tip.Y - before.Y, tip.X - before.X);
        foreach (double k in new[] { 0.5, -0.5 }) canvas.DrawLine(tip, new SKPoint((float)(tip.X - size * Math.Cos(t + k)), (float)(tip.Y - size * Math.Sin(t + k))), paint);
    }

    public static void Arrow(SKCanvas canvas, SKPoint a, SKPoint b, SKColor colour, float width, float head)
    {
        using var p = Stroke(colour, width);
        canvas.DrawLine(a, b, p); Head(canvas, a, b, p, head);
    }

    /// <summary>A hollow arrow, for the way in.</summary>
    public static void BigArrow(SKCanvas canvas, SKPoint a, SKPoint b, SKColor edge, SKColor fill, float width, float half)
    {
        var v = b - a; float l = v.Length; if (l < 1) return;
        var u = new SKPoint(v.X / l, v.Y / l); float k = Math.Min(half * 2.4f, l * 0.6f);
        SKPoint At(float t, float o) => new(a.X + u.X * t - u.Y * o, a.Y + u.Y * t + u.X * o);
        using var path = Path([At(0, -half / 2), At(l - k, -half / 2), At(l - k, -half * 1.3f), b, At(l - k, half * 1.3f), At(l - k, half / 2), At(0, half / 2)], true);
        using (var f = Fill(fill)) canvas.DrawPath(path, f);
        using var s = Stroke(edge, width);
        canvas.DrawPath(path, s);
    }

    /// <summary>A placed note: its words and its curved arrow.</summary>
    public static void Note(SKCanvas canvas, PlacedNote n, SKTypeface face, float size, float lineHeight, SKColor colour, SKColor halo, float haloWidth, float width, float head, bool right = false)
    {
        using (var p = Stroke(colour, width))
        {
            var pts = Enumerable.Range(0, 21).Select(i => n.Along(i / 20f)).ToList();
            using (var under = Stroke(halo, width + haloWidth * 0.6f)) using (var path = Path(pts, false)) canvas.DrawPath(path, under);
            using (var path = Path(pts, false)) canvas.DrawPath(path, p);
            Head(canvas, pts[^3], n.To, p, head);
        }
        for (int i = 0; i < n.Lines.Count; i++)
            Text(canvas, n.Lines[i], right ? n.Box.Right : n.Box.Left, n.Box.Top + lineHeight * (i + 0.78f), size, face, colour, right ? SKTextAlign.Right : SKTextAlign.Left, halo: halo, haloWidth: haloWidth);
    }

    public static void Disc(SKCanvas canvas, SKPoint at, string text, float radius, SKTypeface face, SKColor fill, SKColor edge, SKColor ink, float edgeWidth = 2)
    {
        using (var f = Fill(fill)) canvas.DrawCircle(at, radius, f);
        using (var e = Stroke(edge, edgeWidth)) canvas.DrawCircle(at, radius, e);
        Text(canvas, text, at.X, at.Y + radius * 0.43f, radius * 1.26f, face, ink, SKTextAlign.Center);
    }

    /// <summary>Two discs that would touch, moved apart along the line between them.</summary>
    public static (SKPoint, SKPoint) Apart(SKPoint a, SKPoint b, float gap)
    {
        var v = b - a; float l = v.Length;
        if (l >= gap) return (a, b);
        var u = l < 0.5f ? new SKPoint(0, 1) : new SKPoint(v.X / l, v.Y / l); float push = (gap - l) / 2;
        return (new SKPoint(a.X - u.X * push, a.Y - u.Y * push), new SKPoint(b.X + u.X * push, b.Y + u.Y * push));
    }

    public static List<string> Wrap(string text, SKTypeface face, float size, float width)
    {
        using var font = new SKFont(face, size);
        return FriedEggSheetRenderer.Wrap(text, font, width);
    }
}

/// <summary>The green seen from above with play running up the page: the close-up on both sheets.</summary>
sealed class GreenCloseUp
{
    readonly Vec2 _g, _up, _right; readonly SKPoint _mid; readonly double _scale;

    public GreenCloseUp(HoleAnalysis a, SKRect box, double marginYards)
    {
        var from = a.Route[^2]; _g = a.Green; _up = (a.Green - from).Normalized(); _right = new Vec2(_up.Z, -_up.X);
        var ring = a.GreenOutline ?? a.Greens.FirstOrDefault() ?? [a.Green];
        double X(Vec2 p) => (p.X - _g.X) * _right.X + (p.Z - _g.Z) * _right.Z; double Y(Vec2 p) => (p.X - _g.X) * _up.X + (p.Z - _g.Z) * _up.Z;
        double x0 = ring.Min(X), x1 = ring.Max(X), y0 = ring.Min(Y), y1 = ring.Max(Y), pad = marginYards * HoleAnalysis.Yard;
        _scale = Math.Min(box.Width / (x1 - x0 + 2 * pad), box.Height / (y1 - y0 + 2 * pad));
        _mid = new SKPoint((float)(box.MidX - (x0 + x1) / 2 * _scale), (float)(box.MidY + (y0 + y1) / 2 * _scale));
    }

    public SKPoint Map(Vec2 p) => new((float)(_mid.X + ((p.X - _g.X) * _right.X + (p.Z - _g.Z) * _right.Z) * _scale), (float)(_mid.Y - ((p.X - _g.X) * _up.X + (p.Z - _g.Z) * _up.Z) * _scale));
    public IReadOnlyList<SKPoint> Map(IEnumerable<Vec2> pts) => pts.Select(Map).ToList();
}
