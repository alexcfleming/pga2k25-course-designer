using System.Globalization;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>The Compass Plaque's engraving: what is cut into the bronze and what stands up from it, each drawn as a mask.</summary>
public sealed partial class CompassPlaqueRenderer
{
    const float TitleTrack = 0.04f, TitleLead = 1.02f, SubSize = 0.54f, MakerSize = 18, CaptionSize = 14, CaptionEdge = 34, CaptionLine = 1172;

    /// <summary>Lettering placed on the bronze: its lines, and the box round them.</summary>
    public sealed record Block(IReadOnlyList<string> Lines, float Size, SKRect Box);

    /// <summary>The course's name over its par and yards, then the designer over the year; null when there is nothing to say.</summary>
    public Block? Title { get; private set; }
    public Block? Maker { get; private set; }
    string _sub = "";

    /// <summary>Par and yards from the longest tees; empty on a course with no holes.</summary>
    public string Totals() => Card() is { Count: > 0 } c ? string.Create(CultureInfo.InvariantCulture, $"PAR {c.Sum(h => h.Par)}  ·  {c.Sum(h => h.Yards):N0} YARDS") : "";

    // ---- finding room for the lettering ---------------------------------------------------------------------------

    /// <summary>The name goes where it is largest without covering anything; the designer where little is covered, away from the name.</summary>
    void PlaceLettering()
    {
        const int cell = 4, across = (int)PageSide / cell;
        var busy = new double[across * across];
        void Add(Action<SKCanvas> draw, double weight) { var m = Mask(draw, 1f / cell, out int row); for (int y = 0; y < across; y++) for (int x = 0; x < across; x++) busy[y * across + x] += m[y * row + x] / 255.0 * weight; }
        Add(CutRose, 1.6); Add(CutCourse, 1.2); Add(RaiseDiscs, 4); Add(RaiseFlag, 4); Add(CutCross, 2); Add(RaiseLand, 0.02);
        Add(c => { using var edge = Pen(9); c.Save(); ClipToFace(c, 7); c.DrawPath(_land, edge); c.Restore(); }, 0.5);
        var sum = new double[(across + 1) * (across + 1)];
        for (int y = 0; y < across; y++) for (int x = 0; x < across; x++) sum[(y + 1) * (across + 1) + x + 1] = busy[y * across + x] + sum[y * (across + 1) + x + 1] + sum[(y + 1) * (across + 1) + x] - sum[y * (across + 1) + x];

        var taken = new List<SKRect> { SKRect.Create(Middle - 28, Middle - Ring, 56, 62) };
        (double Cover, double Cost, SKRect Box) Best(float w, float h, Func<SKPoint, double> taste)
        {
            (double, double Cost, SKRect) best = (double.MaxValue, double.MaxValue, SKRect.Create(Middle - w / 2, Middle + Ring / 2, w, h));
            for (float y = Middle - Ring; y <= Middle + Ring - h; y += cell)
                for (float x = Middle - Ring; x <= Middle + Ring - w; x += cell)
                {
                    float dx = Math.Max(Math.Abs(x - Middle), Math.Abs(x + w - Middle)), dy = Math.Max(Math.Abs(y - Middle), Math.Abs(y + h - Middle));
                    if (dx * dx + dy * dy > (Ring - 14) * (Ring - 14)) continue;
                    var box = SKRect.Create(x, y, w, h);
                    if (taken.Any(t => SKRect.Inflate(t, 12, 12).IntersectsWith(box))) continue;
                    int x0 = (int)((x - 7) / cell), x1 = (int)((x + w + 7) / cell), y0 = (int)((y - 7) / cell), y1 = (int)((y + h + 7) / cell);
                    double cover = sum[y1 * (across + 1) + x1] - sum[y0 * (across + 1) + x1] - sum[y1 * (across + 1) + x0] + sum[y0 * (across + 1) + x0];
                    double cost = cover + taste(new SKPoint(box.MidX, box.MidY));
                    if (cost < best.Cost) best = (cover, cost, box);
                }
            return best;
        }

        string name = (string.IsNullOrWhiteSpace(_o.Title) ? _course.Name ?? "" : _o.Title).Trim().ToUpperInvariant(); _sub = Totals();
        var ways = Wraps(name);
        if (ways.Count == 0 && _sub.Length > 0) ways.Add([]);
        for (int size = 44; size >= 16 && Title is null && ways.Count > 0; size--)
        {
            (double Cover, double Cost, SKRect Box, List<string> Lines)? best = null;
            foreach (var lines in ways)
            {
                float w = lines.Select(l => Wide(l, _bold, size, TitleTrack)).Append(Wide(_sub, _semi, size * SubSize, TitleTrack)).Max();
                var spot = Best(w, lines.Count * size * TitleLead + size * (_sub.Length > 0 ? 0.72f : 0.1f), p => SKPoint.Distance(p, Centre) * 0.002);
                if (best is null || spot.Cost < best.Value.Cost) best = (spot.Cover, spot.Cost, spot.Box, lines);
            }
            if (best!.Value.Cover < 1.5 || size == 16) Title = new Block(best.Value.Lines, size, best.Value.Box);
        }
        if (Title is not null) taken.Add(Title.Box);

        if (string.IsNullOrWhiteSpace(_o.Credit)) return;
        List<string> maker = [_o.Credit.Trim(), (_o.Year ?? DateTime.Now.Year).ToString(CultureInfo.InvariantCulture)];
        float across2 = maker.Max(l => Wide(l, _semi, MakerSize, 0)), fit = Math.Min(1, 300 / across2);
        var from = Title is { } t ? new SKPoint(t.Box.MidX, t.Box.MidY) : Centre;
        Maker = new Block(maker, MakerSize * fit, Best(across2 * fit, 40 * fit, p => 0.01 * SKPoint.Distance(p, Centre) - 0.012 * SKPoint.Distance(p, from)).Box);
    }

    /// <summary>The name on one line, and on two and three where it has the words, each split as evenly as it goes.</summary>
    static List<List<string>> Wraps(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries); var ways = new List<List<string>>();
        for (int n = 1; n <= Math.Min(3, words.Length); n++)
        {
            List<string>? best = null;
            void Try(List<string> done, int from)
            {
                if (done.Count == n - 1) { List<string> all = [.. done, string.Join(' ', words[from..])]; if (best is null || all.Max(l => l.Length) < best.Max(l => l.Length)) best = all; return; }
                for (int i = from + 1; i <= words.Length - (n - 1 - done.Count); i++) Try([.. done, string.Join(' ', words[from..i])], i);
            }
            Try([], 0);
            ways.Add(best!);
        }
        return ways;
    }

    static float Wide(string text, SKTypeface face, float size, float track) => text.Length == 0 ? 0 : LayeredWoodRenderer.Width(text, LayeredWoodRenderer.FaceFor(face, text), size, track, float.MaxValue);

    // ---- masks ----------------------------------------------------------------------------------------------------

    static SKPaint Solid() => new() { IsAntialias = true, Color = SKColors.White };
    static SKPaint Pen(float width) => new() { IsAntialias = true, Color = SKColors.White, Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeJoin = SKStrokeJoin.Round };
    static void Letter(SKCanvas c, string text, float x, float y, SKTypeface face, float size, float track = 0, float most = 2000) =>
        LayeredWoodRenderer.Text(c, text, x, y, face, size, SKColors.White, SKTextAlign.Center, track, most);

    /// <summary>A layer in white on black, <paramref name="scale"/> pixels to a page unit.</summary>
    static byte[] Mask(Action<SKCanvas> draw, float scale, out int row)
    {
        int side = (int)MathF.Round(PageSide * scale);
        using var map = new SKBitmap(new SKImageInfo(side, side, SKColorType.Gray8, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(map)) { canvas.Clear(SKColors.Black); canvas.Scale(scale); draw(canvas); }
        row = map.RowBytes;
        return map.GetPixelSpan().ToArray();
    }

    static void ClipToFace(SKCanvas c, float inside)
    {
        using var b = new SKPathBuilder(); b.AddCircle(Middle, Middle, Ring - inside); using var face = b.Detach(); c.ClipPath(face, antialias: true);
    }

    void RaiseLand(SKCanvas c) { c.Save(); ClipToFace(c, 7); using var fill = Solid(); c.DrawPath(_land, fill); c.Restore(); }

    void CutCourse(SKCanvas c)
    {
        c.Save(); ClipToFace(c, 6);
        using (var pen = Pen(1.25f)) c.DrawPath(_mown, pen);
        using (var pen = Pen(1.6f)) c.DrawPath(_greens, pen);
        using (var pen = Pen(1)) c.DrawPath(_sand, pen);
        using (var pen = Pen(1.25f))
            foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2))
                foreach (var tee in h.Hole.Tees)
                {
                    SKPoint at = Projection.Map(tee), on = Projection.Map(h.Route[1]) - at;
                    c.Save(); c.Translate(at); c.RotateRadians(MathF.Atan2(on.Y, on.X)); c.DrawRect(new SKRect(-5.5f, -2.6f, 5.5f, 2.6f), pen); c.Restore();
                }
        c.Restore();
    }

    void CutRose(SKCanvas c)
    {
        using var line = Pen(1.75f); using var fill = Solid();
        foreach (var r in Rose)
        {
            SKPoint tip = Out(r.Way, r.Length), back = Out(r.Way, r.Length - 21), side = new(-r.Way.Y * 4.3f, r.Way.X * 4.3f);
            c.DrawLine(Out(r.Way, -r.Tail), back, line);
            using var b = new SKPathBuilder(); b.AddPoly([tip, back + side, back - side], close: true); using var head = b.Detach(); c.DrawPath(head, fill);
        }
    }

    static void CutCross(SKCanvas c)
    {
        using var pen = Pen(1.1f);
        c.DrawLine(Middle, Middle - Ring + 58, Middle, Middle + Ring - 9, pen); c.DrawLine(Middle - Ring + 9, Middle, Middle + Ring - 9, Middle, pen);
    }

    void RaiseDiscs(SKCanvas c) { using var fill = Solid(); foreach (var r in Rose) c.DrawCircle(r.NumberAt, NumberRadius, fill); }

    void CutNumbers(SKCanvas c)
    {
        using var ring = Pen(1.25f);
        foreach (var r in Rose) { c.DrawCircle(r.NumberAt, NumberRadius - 1.9f, ring); Letter(c, r.Number.ToString("00", CultureInfo.InvariantCulture), r.NumberAt.X, r.NumberAt.Y + 4.6f, _bold, 13, most: 18); }
    }

    /// <summary>A flag at the last hole's green, made shorter where the rim is close.</summary>
    void RaiseFlag(SKCanvas c)
    {
        if (_holes.Count == 0) return;
        var at = Projection.Map(_holes[^1].Route[^1]);
        float size = new[] { 1f, 0.85f, 0.7f }.FirstOrDefault(s => SKPoint.Distance(new SKPoint(at.X + 18 * s, at.Y - 68 * s), Centre) < Ring - 6, 0.55f);
        c.Save(); c.Translate(at); c.Scale(size); using var fill = Solid();
        using (var b = new SKPathBuilder()) { b.AddPoly([new(-2.6f, 0), new(13, -62), new(18, -62), new(2.6f, 0)], close: true); using var pole = b.Detach(); c.DrawPath(pole, fill); }
        using (var b = new SKPathBuilder())
        {
            b.MoveTo(18.5f, -64); b.CubicTo(8, -70, -2, -54, -17, -59); b.LineTo(-12, -49); b.LineTo(-21, -38); b.CubicTo(-8, -33, 2, -46, 13.5f, -42); b.Close();
            using var cloth = b.Detach(); c.DrawPath(cloth, fill);
        }
        c.Restore();
    }

    void RaiseLetters(SKCanvas c)
    {
        Letter(c, "N", Middle, Middle - Ring + 47, _bold, 50);
        if (Title is { } t)
        {
            float y = t.Box.Top;
            foreach (string line in t.Lines) { y += t.Size; Letter(c, line, t.Box.MidX, y - 4, _bold, t.Size, TitleTrack); }
            Letter(c, _sub, t.Box.MidX, y + t.Size * 0.66f, _semi, t.Size * SubSize, TitleTrack);
        }
        if (Maker is { } m) for (int i = 0; i < m.Lines.Count; i++) Letter(c, m.Lines[i], m.Box.MidX, m.Box.Top + m.Size * (0.9f + 1.17f * i), _semi, m.Size);
    }

    /// <summary>The scorecard: a cell a hole round the rim, clockwise from north, turned to read upright in the lower half.</summary>
    void RaiseCard(SKCanvas c)
    {
        var card = Card(); if (card.Count == 0) return;
        float each = 360f / card.Count, fit = Math.Min(1, 18f / card.Count), mid = (Ring + Radius - 12) / 2 + 1, room = 2 * MathF.PI * mid / card.Count - 14;
        for (int i = 0; i < card.Count; i++)
        {
            float turn = (i + 0.5f) * each; bool low = turn > 90 && turn < 270; float at = Middle + (low ? mid : -mid);
            c.Save(); c.RotateDegrees(low ? turn + 180 : turn, Middle, Middle);
            Letter(c, card[i].Number.ToString(CultureInfo.InvariantCulture), Middle, at - fit, _bold, 25 * fit, most: room);
            Letter(c, string.Create(CultureInfo.InvariantCulture, $"PAR {card[i].Par} · {card[i].Yards}"), Middle, at + 19 * fit, _semi, 16.5f * fit, 0.018f, room);
            c.Restore();
        }
    }

    void CutCardLines(SKCanvas c)
    {
        if (_holes.Count < 2) return;
        using var pen = Pen(1.3f);
        for (int i = 0; i < _holes.Count; i++) { float a = i * MathF.Tau / _holes.Count; var way = new SKPoint(MathF.Sin(a), -MathF.Cos(a)); c.DrawLine(Out(way, Ring + 9), Out(way, Radius - 19), pen); }
    }

    // ---- the page -------------------------------------------------------------------------------------------------

    public void Draw(SKCanvas canvas, float pxPerUnit, bool jpegArt = false)
    {
        var art = Cast(pxPerUnit); var box = SKRect.Create(PageSide, PageSide); var smooth = new SKSamplingOptions(SKCubicResampler.Mitchell);
        if (jpegArt)
        {
            // A lossless picture would make the PDF tens of MB.
            using var data = art.Encode(SKEncodedImageFormat.Jpeg, 92); using var jpeg = SKImage.FromEncodedData(data); canvas.DrawImage(jpeg, box, smooth);
        }
        else canvas.DrawImage(art, box, smooth);
        LayeredWoodRenderer.Text(canvas, StyleCredit, CaptionEdge, CaptionLine, _semi, CaptionSize, CaptionInk, SKTextAlign.Left);
        LayeredWoodRenderer.Text(canvas, Attribution.Text, PageSide - CaptionEdge, CaptionLine, _semi, CaptionSize, CaptionInk, SKTextAlign.Right);
    }
}
