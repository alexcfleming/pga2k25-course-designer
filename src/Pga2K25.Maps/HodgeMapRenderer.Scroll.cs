using System.Globalization;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>The Hodge Map's furniture: the title scroll, the table of distances, the compass, the scale and the frame.</summary>
public sealed partial class HodgeMapRenderer
{
    const float TableSize = 25, TableLine = 30;

    static string N(int n) => n.ToString("N0", CultureInfo.InvariantCulture);

    // ---- the distances, set as the original sets them: a paragraph that turns into a column ------------------------

    /// <summary>Draws the table from its top left corner, or only measures it when there is no canvas. Returns its height.</summary>
    float DrawTable(SKCanvas? c, float left, float top)
    {
        if (_holes.Count == 0) return 0;
        float y = top + 24, right = left + TableW, par = right - 112, name = left + 74;
        void Put(string text, float x, SKTextAlign align, SKTypeface? face = null, float size = TableSize, float track = 0, float most = TableW) { if (c is not null) Say(c, text, x, y, face ?? _serif, size, align, track, most); }

        void Paragraph(string text)
        {
            const float indent = 26; float space = Wide("n n", _serif, TableSize) - Wide("nn", _serif, TableSize); var line = new List<string>(); bool first = true;
            float Words() => line.Sum(w => Wide(w, _serif, TableSize));
            void Flush(bool last)
            {
                float from = first ? indent : 0, gap = last || line.Count < 2 ? space : (TableW - from - Words()) / (line.Count - 1), x = left + from;
                foreach (var w in line) { Put(w, x, SKTextAlign.Left); x += Wide(w, _serif, TableSize) + gap; }
                y += TableLine; first = false; line.Clear();
            }
            foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Count > 0 && Words() + Wide(word, _serif, TableSize) + space * line.Count > TableW - (first ? indent : 0)) Flush(false);
                line.Add(word);
            }
            Flush(true);
        }

        void Total(string label, IEnumerable<Distance> of)
        {
            var rows = of.ToList();
            if (c is not null) { using var rule = Pen(Ink, 1.4f); c.DrawLine(right - 64, y - 21, right, y - 21, rule); c.DrawLine(par - 32, y - 21, par, y - 21, rule); }
            y += 5;
            Put(label, name, SKTextAlign.Left, _italic); Put(N(rows.Sum(r => r.Par)), par, SKTextAlign.Right); Put(N(rows.Sum(r => r.Yards)), right, SKTextAlign.Right);
            y += TableLine + 4;
        }

        Paragraph(KeyNote()); Paragraph(DistancesNote());
        y += 8; Put("Par.", par, SKTextAlign.Right, size: 23); Put("Yds.", right, SKTextAlign.Right, size: 23); y += 30;
        var all = Table();
        for (int i = 0; i < all.Count; i++)
        {
            var d = all[i]; float most = par - 44 - name;
            Put(d.Number.ToString(CultureInfo.InvariantCulture), left + 46, SKTextAlign.Right);
            Put(d.Name, name, SKTextAlign.Left, track: 0.3f, most: most);
            for (float x = left + MathF.Ceiling((74 + Math.Min(most, Wide(d.Name, _serif, TableSize, 0.3f)) + 20) / 40) * 40; x < par - 44; x += 40) Put(".", x, SKTextAlign.Left);
            Put(d.Par.ToString(CultureInfo.InvariantCulture), par, SKTextAlign.Right); Put(d.Yards.ToString(CultureInfo.InvariantCulture), right, SKTextAlign.Right);
            y += TableLine - 1.5f;
            if (i == 8 && all.Count > 9) Total("Going out", all.Take(9));
        }
        Total(all.Count > 9 ? "Coming home" : "In all", all.Count > 9 ? all.Skip(9) : all);
        y += 2; Paragraph(Closing());
        return y - TableLine + 8 - top;
    }

    // ---- the title scroll -----------------------------------------------------------------------------------------

    /// <summary>The course's name on one line when it is short enough, or on two of about the same length.</summary>
    string[] TitleLines()
    {
        string name = (_course.Name ?? "").Trim(); var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2 || Wide(name, _black, 92, 1) <= 356) return [name];
        return Enumerable.Range(1, words.Length - 1).Select(i => new[] { string.Join(' ', words[..i]), string.Join(' ', words[i..]) }).MinBy(l => l.Max(s => Wide(s, _black, 78, 1)))!;
    }

    void DrawScroll(SKCanvas c)
    {
        c.Save(); c.Translate(ScrollBox.MidX, ScrollBox.Top);
        using var ink = Pen(Ink, 2.5f); using var faint = Pen(Ink, 1, 150); using var solid = Fill(Ink);
        // Each run is a start, then a curve by its two handles and its end.
        void Curve(SKPaint pen, params float[] p)
        {
            using var b = new SKPathBuilder(); b.MoveTo(p[0], p[1]);
            for (int i = 2; i + 5 < p.Length; i += 6) b.CubicTo(p[i], p[i + 1], p[i + 2], p[i + 3], p[i + 4], p[i + 5]);
            using var path = b.Detach(); c.DrawPath(path, pen);
        }
        Curve(ink, -165, 14, 60, 18, 140, 24, 236, 40);
        Curve(ink, -165, 14, -226, 92, -234, 220, -246, 330, -252, 430, -258, 480, -272, 520);
        Curve(ink, 212, 104, 200, 230, 204, 330, 176, 450, 166, 520, 130, 570, 104, 604);
        Curve(ink, 104, 604, 0, 600, -150, 600, -246, 602);
        Curve(ink, 236, 40, 286, 50, 282, 112, 244, 116, 214, 116, 206, 86, 226, 76, 248, 70, 254, 96, 238, 98);
        Curve(ink, 236, 40, 214, 52, 210, 80, 212, 104);
        Curve(ink, 226, 76, 218, 72, 214, 70, 214, 70);
        Curve(ink, 238, 98, 228, 100, 214, 96, 212, 96);
        Curve(ink, -272, 520, -306, 530, -312, 596, -268, 602, -236, 602, -228, 560, -252, 552, -274, 548, -280, 574, -264, 578);
        Curve(ink, -252, 552, -262, 530, -266, 524, -272, 520);
        Curve(ink, -246, 602, -240, 602, -262, 603, -268, 602);
        for (int k = 0; k < 9; k++) c.DrawLine(-262 + k * 2.6f, 604 - k * 0.2f, -240 + k * 2.2f, 586 - k * 2.6f, faint);
        for (int k = 0; k < 8; k++) c.DrawLine(226 + k * 4, 112 - k * 0.5f, 222 + k * 3, 104 - k * 1.2f, faint);

        Say(c, "PLAN", -8, 138, _bold, 56, track: 20);
        foreach (int s in new[] { -1, 1 })
        {
            float x = -8 + s * 116;
            Curl(c, x, 118, s, 1, 48); Curl(c, x + s * 6, 128, s, -1, 24, 1.4f, 0.6f, 1.2f); Curl(c, -10 + s * 3, 72, s, -1, 44, 1.6f, 0.25f); Curl(c, -10 + s * 30, 82, s, 1, 24, 1.4f, 0.8f, 1.2f);
        }
        using (var stem = Pen(Ink, 2.2f)) Curve(stem, -10, 70, -26, 98, 4, 124, -10, 162);
        Say(c, "OF THE", -16, 204, _bold, 33, track: 5);
        foreach (int s in new[] { -1, 1 }) Curl(c, -16 + s * 82, 194, s, 1, 30, 1.5f, 0.8f, 1.3f);

        using (var fat = FatLetters("GOLFING COURSE", -22, 278, 374))
        {
            using (var tint = Fill(Ink, 150)) c.DrawPath(fat, tint);
            c.Save(); c.ClipPath(fat, antialias: true);
            using (var line = Pen(Ink, 1.15f)) for (float y = 226; y < 284; y += 2.5f) c.DrawLine(-260, y, 220, y, line);
            c.Restore();
            using var edge = Pen(Ink, 1.5f); c.DrawPath(fat, edge);
        }
        Say(c, "OVER", -32, 334, _bold, 29, track: 5);
        foreach (int s in new[] { -1, 1 }) { Curl(c, -32 + s * 62, 322, s, 1, 40); Curl(c, -32 + s * 72, 332, s, -1, 24, 1.4f, 0.5f, 1.2f); Curl(c, -32 + s * 124, 324, s, -1, 24, 1.4f, 0.5f, 1.1f); }

        var title = TitleLines(); bool two = title.Length > 1;
        for (int i = 0; i < title.Length; i++) if (title[i].Length > 0) Say(c, title[i], -36 - i * 6, (two ? 412 : 440) + i * 72, _black, two ? 78 : 92, track: 1, most: 356);

        float rule = two ? 514 : 486;
        using (var a = Pen(Ink, 1.4f)) c.DrawLine(-160, rule, 48, rule, a);
        using (var a = Pen(Ink, 1.1f)) c.DrawLine(-130, rule + 5, 18, rule + 5, a);
        using (var a = Pen(Ink, 1.5f)) foreach (var (dx, dy) in new[] { (0f, -8f), (0, 13), (-9, 2.5f), (9, 2.5f) }) c.DrawCircle(-56 + dx, rule + dy, 3.6f, a);
        c.DrawCircle(-56, rule + 2.5f, 2.4f, solid);
        foreach (float x in new[] { -160f, 48, -105, -7 }) c.DrawCircle(x, rule, 2.6f, solid);

        var small = SmallTitles(); bool both = small.Count > 1;
        for (int i = 0; i < small.Count; i++) Say(c, small[i], -44, rule + (both ? 40 + i * 27 : 46), _italic, both ? 23 : 26, track: 0.4f, most: 350);
        c.Restore();
    }

    /// <summary>A flourish: a stem that winds into a spiral and ends in a dot.</summary>
    static void Curl(SKCanvas c, float x, float y, int across, int down, float size, float turns = 1.7f, float stem = 1, float width = 1.5f)
    {
        float r = size * 0.42f, middle = size * (0.55f + 0.5f * stem); var line = new List<SKPoint>();
        SKPoint Wind(float t) { float s = r * (1 - 0.86f * MathF.Pow(t, 0.8f)), a = MathF.PI / 2 - t * turns * 2 * MathF.PI; return new(middle + s * MathF.Cos(a), s * MathF.Sin(a)); }
        SKPoint first = new(0, -r * 0.2f), bend = new(middle * 0.45f, r * 1.05f), join = Wind(0);
        for (int i = 0; i < 15; i++) { float u = i / 15f, v = 1 - u; line.Add(new(v * v * first.X + 2 * u * v * bend.X + u * u * join.X, v * v * first.Y + 2 * u * v * bend.Y + u * u * join.Y)); }
        for (int i = 0; i < 80; i++) line.Add(Wind(i / 79f));
        var placed = line.Select(p => new SKPoint(x + p.X * across, y + p.Y * down)).ToList();
        using var path = Smooth(placed, false); using var pen = Pen(Ink, width, 225); using var dot = Fill(Ink, 225);
        c.DrawPath(path, pen); c.DrawCircle(placed[^1], width * 1.5f, dot);
    }

    /// <summary>Heavy capitals as outlines, squeezed to fit.</summary>
    SKPath FatLetters(string text, float middle, float y, float most)
    {
        const float gap = 2; using var font = new SKFont(_fat, 62) { Subpixel = true };
        float natural = text.Sum(k => font.MeasureText(k.ToString())), squeeze = Math.Min(0.8f, (most - gap * (text.Length - 1)) / natural); font.ScaleX = squeeze;
        float x = middle - (natural * squeeze + gap * (text.Length - 1)) / 2; using var b = new SKPathBuilder();
        foreach (char k in text) { using var letter = font.GetTextPath(k.ToString(), new SKPoint(x, y)); if (letter is { IsEmpty: false }) b.AddPath(letter); x += font.MeasureText(k.ToString()) + gap; }
        return b.Detach();
    }

    // ---- compass, scale and frame ---------------------------------------------------------------------------------

    /// <summary>A long fine cross under a fleur-de-lis that points north.</summary>
    void DrawCompass(SKCanvas c)
    {
        var north = Projection.MapDirection(MapProjection.North);
        c.Save(); c.Translate(_compass.X, _compass.Y); c.RotateDegrees(MathF.Atan2(north.X, -north.Y) * 180 / MathF.PI); c.Scale(_compassSize);
        using (var pen = Pen(Ink, 2)) { c.DrawLine(0, -120, 0, 170, pen); c.DrawLine(-88, 0, 88, 0, pen); }
        using var ink = Fill(Ink);
        void Leaf(params float[] p)
        {
            using var b = new SKPathBuilder(); b.MoveTo(p[0], p[1]);
            for (int i = 2; i + 5 < p.Length; i += 6) b.CubicTo(p[i], p[i + 1], p[i + 2], p[i + 3], p[i + 4], p[i + 5]);
            b.Close(); using var path = b.Detach(); c.DrawPath(path, ink);
        }
        Leaf(0, -202, -7, -186, -15, -172, -9, -154, -7, -147, -3, -142, -3, -132, 3, -132, 3, -132, 3, -132, 3, -142, 7, -147, 9, -154, 15, -172, 7, -186, 0, -202);
        foreach (int side in new[] { -1, 1 })
        {
            c.Save(); c.Scale(side, 1);
            Leaf(5, -133, 8, -152, 16, -170, 27, -166, 36, -162, 33, -148, 24, -150, 29, -154, 26, -160, 21, -157, 14, -152, 12, -142, 9, -133);
            Leaf(4, -126, 8, -116, 16, -108, 21, -114, 23, -119, 17, -121, 15, -117, 13, -117, 10, -121, 8, -126);
            c.Restore();
        }
        c.DrawRoundRect(-14, -133, 28, 7, 3, 3, ink);
        c.Restore();
    }

    /// <summary>A scale of yards along the foot, where the golfing ground leaves room.</summary>
    void DrawScale(SKCanvas c)
    {
        int unit = new[] { 100, 200, 500, 1000 }.First(n => n == 1000 || U(n * 0.9144) >= 60);
        float u = (float)U(unit * 0.9144), y = NeatLine.Bottom - 34; int count = Math.Clamp((int)(900 / u) - 1, 3, 6); float length = u * (count + 1);
        float Blocked(float x) { int n = 0; for (float t = x - 110; t < x + length + 80; t += 12) if (_groundMask.DistanceTo(new SKPoint(t, y - 10)) < 20 || _names.Values.Concat(_numbers.Values).Any(b => b.Contains(t, y - 18))) n++; return n; }
        float from = NeatLine.Left + 150, last = NeatLine.Right - length - 110, best = from, least = float.MaxValue;
        for (float x = from; x <= last; x += 10) { float cost = Blocked(x); if (cost < least) (least, best) = (cost, x); if (least == 0) break; }
        Say(c, "Scale of", best - 32, y + 2, _serif, 19, SKTextAlign.Right);
        using var pen = Pen(Ink, 1.5f); c.DrawLine(best, y, best + length, y, pen);
        for (int k = -2; k <= count * 2; k++)
        {
            if (k > 0 && k % 2 != 0) continue;
            float x = best + u + k * u / 2; c.DrawLine(x, y - 7, x, y + (k % 2 == 0 ? 4 : 0), pen); Say(c, N(Math.Abs(k) * unit / 2), x, y - 12, _serif, 17);
        }
        Say(c, "Yards.", best + length + 14, y + 2, _serif, 19, SKTextAlign.Left);
    }

    void DrawFrame(SKCanvas c)
    {
        using (var neat = Pen(Ink, 1.7f)) c.DrawRect(NeatLine, neat);
        foreach (var (inset, width) in new[] { (40f, 5.5f), (49, 2.4f), (56, 2.4f) }) { using var rule = Pen(Ink, width); rule.StrokeJoin = SKStrokeJoin.Miter; c.DrawRect(new SKRect(inset, inset, PageW - inset, PageH - inset), rule); }
        Say(c, StyleCredit, NeatLine.Left + 4, NeatLine.Bottom + 27, _italic, 19, SKTextAlign.Left);
        Say(c, Attribution.Text, NeatLine.Right - 4, NeatLine.Bottom + 27, _italic, 19, SKTextAlign.Right);
    }
}
