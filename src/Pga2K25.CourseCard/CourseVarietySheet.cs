using Pga2K25.HoleSim;
using SkiaSharp;

namespace Pga2K25.CourseCard;

/// <summary>
/// The course variety check on one cream page: a card for each pair of holes that feel alike, with both plans at one scale
/// and the five measures, then the course beside others measured the same way.
/// </summary>
/// <remarks>Plans are drawn for the pairs on the page; a hole without one is left blank.</remarks>
public sealed class CourseVarietySheet
{
    public const float Wide = 1600;
    /// <summary>Pairs drawn as cards; any more are listed by number.</summary>
    public const int MostCards = 8;
    const float Margin = 40, Gap = 18, Pad = 15, PerYard = 1.3f, RowTall = 32, LeastComparison = 760;
    const int Behind = 14, Beyond = 18, Fine = 4;
    const string Credit = "Created using Alex Fleming's Course Designer Studio";

    static readonly SKColor Cream = new(0xF4, 0xF1, 0xEA), Ink = new(0x1F, 0x1D, 0x1A), Gold = new(0xB0, 0x97, 0x66), Gray = new(0x6B, 0x66, 0x5E), Soft = new(0x4B, 0x46, 0x3E),
        Pale = new(0x8A, 0x83, 0x75), Paper = new(0xFB, 0xF9, 0xF4), Edge = new(0xD5, 0xCC, 0xB8), Hair = new(0xE3, 0xDC, 0xCB), Red = new(0xA3, 0x34, 0x1C);
    static readonly Dictionary<int, SKColor> ParColours = new() { [3] = new(0x5C, 0xC0, 0x9E), [4] = new(0xE0, 0x6A, 0x3A), [5] = new(0xA8, 0xA2, 0xE0) };
    /// <summary>Plan colours in <see cref="Ground"/> order.</summary>
    static readonly SKColor[] Grounds =
        [new(231, 223, 198), new(201, 205, 160), new(214, 220, 180), new(185, 184, 137), new(120, 170, 210), new(163, 205, 138), new(233, 186, 94), new(56, 145, 76)];

    static readonly Lazy<SKTypeface> Regular = new(() => Face("Lora[wght].ttf", 400)), Bold = new(() => Face("Lora[wght].ttf", 700)), Italic = new(() => Face("Lora-Italic[wght].ttf", 400));
    static SKTypeface Face(string file, float weight)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", "lora", file);
        if (!File.Exists(path) || SKTypeface.FromFile(path) is not { } face) return SKTypeface.Default;
        var tag = SKFourByteTag.Parse("wght");
        return face.VariationDesignParameters.Any(a => a.Tag == tag) ? face.Clone([new SKFontVariationPositionCoordinate { Axis = tag, Value = weight }]) ?? face : face;
    }

    readonly VarietyCourse _course;
    readonly IReadOnlyList<VarietyCourse> _others;
    readonly Func<int, HoleModel?> _plan;
    readonly List<Card> _cards = [];
    public float Height { get; }

    /// <summary>A pair's card: how many yards its plans run, how far each side of the line they reach.</summary>
    sealed record Card(VarietyPair Pair, int Span, int Half)
    {
        public float Wide => Math.Max(345, Span * PerYard) + 2 * Pad;
        public float Tall => 2 * (2 * Half * PerYard + 8) + 108 + 6 * RowTall - 14;
    }

    public CourseVarietySheet(VarietyCourse course, IReadOnlyList<VarietyCourse> others, Func<int, HoleModel?> plan)
    {
        _course = course; _others = others; _plan = plan;
        _cards.AddRange(course.Pairs.Take(MostCards).Select(p => Size(p, plan(p.A.Number), plan(p.B.Number))));
        using var probe = new SKBitmap(1, 1); using var c = new SKCanvas(probe);
        Height = Draw(c);
    }

    static Card Size(VarietyPair p, HoleModel? a, HoleModel? b)
    {
        var both = new[] { a, b }.OfType<HoleModel>().ToList();
        double far = both.Count == 0 ? p.A.Yards : both.Max(m => m.Route.Max(r => r.Along)), side = both.Count == 0 ? 0 : both.Max(m => (m.Route.Max(r => r.Lat) - m.Route.Min(r => r.Lat)) / 2);
        return new Card(p, Math.Min((int)((Wide - 2 * Margin - 2 * Pad) / PerYard), (int)Math.Ceiling(far) + Behind + Beyond), Math.Max(46, (int)Math.Ceiling(side) + 20));
    }

    public SKBitmap Render(float scale)
    {
        var page = new SKBitmap((int)(Wide * scale), (int)(Height * scale), SKColorType.Rgba8888, SKAlphaType.Opaque);
        using var c = new SKCanvas(page);
        c.Scale(scale); Draw(c);
        return page;
    }

    /// <summary>Draws the page; returns its height.</summary>
    public float Draw(SKCanvas c)
    {
        c.Clear(Cream);
        float room = Wide - 2 * Margin;
        using var title = Font(Bold, 38); using var sub = Font(Regular, 19);
        string name = $"{_course.Name}: course variety";
        if (title.MeasureText(name) is var w && w > room) title.Size *= room / w;
        Text(c, name, Margin, 66, title, Ink);
        int n = _course.Pairs.Count;
        float y = Wrap(c, "Every pair of holes with the same par, compared on five things. " + (n == 0 ? $"None of the {_course.SamePar} pairs feel alike." : $"{n} of the {_course.SamePar} pairs {(n == 1 ? "feels" : "feel")} alike."),
            Margin, 104, room, sub, Soft) + 6;

        // Cards go in the first row with room for them, so short pairs sit beside long ones.
        var rows = new List<List<Card>>();
        foreach (var card in _cards)
            if (rows.FirstOrDefault(r => r.Sum(x => x.Wide + Gap) + card.Wide <= room) is { } row) row.Add(card); else rows.Add([card]);
        float comparison = ComparisonTall;
        bool placed = false;
        foreach (var row in rows)
        {
            float x = Margin, tall = row.Max(k => k.Tall), left = room - row.Sum(k => k.Wide + Gap);
            bool last = row == rows[^1] && left >= LeastComparison;
            if (last) tall = Math.Max(tall, comparison);
            foreach (var card in row) { DrawPair(c, card, x, y, tall); x += card.Wide + Gap; }
            if (last) { DrawComparison(c, x, y, left, tall); placed = true; }
            y += tall + Gap;
        }
        if (!placed) { DrawComparison(c, Margin, y, room, comparison); y += comparison + Gap; }

        if (n > _cards.Count)
        {
            using var more = Font(Regular, 16);
            var rest = _course.Pairs.Skip(_cards.Count).ToList();
            y = Wrap(c, $"Also alike: {string.Join(", ", rest.Take(40).Select(Numbers))}{(rest.Count > 40 ? $" and {rest.Count - 40} more pairs" : "")}.", Margin, y + 14, room, more, Ink) + 4;
        }
        using (var rule = new SKPaint { Color = Gold, StrokeWidth = 1 }) c.DrawLine(Margin, y + 6, Wide - Margin, y + 6, rule);
        using var foot = Font(Regular, 15.5f); using var credit = Font(Italic, 15);
        y = Wrap(c, $"Alike means back tees within {CourseVariety.YardsWithin} yds, the same bend (under {CourseVariety.StraightDegrees}° counts as straight), directions within {CourseVariety.DirectionWithin}°, greens within "
            + $"{CourseVariety.GreenWithin * 100:0}%, and climb or fall within {CourseVariety.RiseWithinFeet} ft. {CourseVariety.Needed} of the 5 make a pair. These limits are a first draft to judge by. "
            + "Bunkers, trees and views are not looked at, so two holes named here can still play differently. Heights come from Studio's model of the ground, not from the game.", Margin, y + 32, room, foot, Soft);
        Text(c, Credit, Margin, y + 6, credit, Gray);
        return y + 32;
    }

    static string Numbers(VarietyPair p) => $"{p.A.Number} and {p.B.Number}";

    // ───────────────────────────── a pair ─────────────────────────────

    void DrawPair(SKCanvas c, Card card, float x, float y, float tall)
    {
        var (a, b) = (card.Pair.A, card.Pair.B);
        Box(c, x, y, card.Wide, tall);
        float left = x + Pad, right = x + card.Wide - Pad;
        using var head = Font(Bold, 23); using var note = Font(Italic, 16); using var text = Font(Regular, 16); using var col = Font(Italic, 15);
        Text(c, Numbers(card.Pair), left, y + 37, head, Ink);
        Text(c, $"alike on {card.Pair.Alike} of {card.Pair.Measures.Count}", right, y + 36, note, Red, SKTextAlign.Right);
        Text(c, string.Join(", ", new[] { a.Name, b.Name }.Where(s => s != "").Append($"par {a.Par}")) is var line ? char.ToUpperInvariant(line[0]) + line[1..] : "", left, y + 62, text, Soft);
        float top = y + 76;
        foreach (var h in new[] { a, b }) { DrawPlan(c, h.Number, new SKRect(left, top, right, top + 2 * card.Half * PerYard), card); top += 2 * card.Half * PerYard + 8; }

        float w = right - left, c1 = left + Math.Min(w * 0.31f, 120), c3 = right - Math.Min(w * 0.17f, 100), c2 = c1 + (c3 - c1) / 2;
        top += 20;
        Text(c, $"Hole {a.Number}", c1, top, col, Soft); Text(c, $"Hole {b.Number}", c2, top, col, Soft);
        foreach (var m in card.Pair.Measures)
        {
            Line(c, left, top + 10, right); top += RowTall;
            var ink = m.Alike ? Ink : Pale; float in1 = 0;
            if (m.Name == "Direction") { Arrow(c, c1 + 8, top - 5, a.Bearing); Arrow(c, c2 + 8, top - 5, b.Bearing); in1 = 23; }
            Text(c, m.Name, left, top, text, m.Alike ? Soft : Pale); Text(c, m.A, c1 + in1, top, text, ink); Text(c, m.B, c2 + in1, top, text, ink);
            Text(c, m.Alike ? "alike" : "differs", c3 + 4, top, m.Alike ? text : note, ink);
        }
    }

    void DrawPlan(SKCanvas c, int hole, SKRect at, Card card)
    {
        using (var native = Fill(Grounds[0])) c.DrawRect(at, native);
        if (_plan(hole) is { } m)
        {
            double mid = Math.Round((m.Route.Max(r => r.Lat) + m.Route.Min(r => r.Lat)) / 2);
            using var ground = Picture(m, card.Span, card.Half, (int)mid); using var image = SKImage.FromBitmap(ground);
            c.DrawImage(image, new SKRect(at.Left, at.Top, at.Left + card.Span * PerYard, at.Bottom), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            SKPoint On(FramePoint p) => new(at.Left + (float)(p.Along + Behind) * PerYard, at.Top + (float)(p.Lat - mid + card.Half) * PerYard);
            var line = m.Route.Select(On).ToArray();
            using (var b = new SKPathBuilder())
            {
                b.AddPoly(line, false);
                using var path = b.Detach(); using var dash = SKPathEffect.CreateDash([5, 4], 0); using var pen = Stroke(Ink, 1.6f); pen.PathEffect = dash;
                c.DrawPath(path, pen);
            }
            using var ink = Fill(Ink); using var white = Fill(SKColors.White); using var ring = Stroke(Ink, 1.6f); using var number = Font(Bold, 13);
            c.DrawCircle(line[0], 11, ink); Text(c, hole.ToString(), line[0].X, line[0].Y + 4.5f, number, SKColors.White, SKTextAlign.Center);
            c.DrawCircle(line[^1], 4, white); c.DrawCircle(line[^1], 4, ring);
        }
        using var edge = Stroke(Edge, 1); c.DrawRect(at, edge);
    }

    /// <summary>The hole from above, tee at the left, each surface's edge smoothed from the one yard cells.</summary>
    static SKBitmap Picture(HoleModel m, int span, int half, int mid)
    {
        const int pad = 4;
        int w = span + 2 * pad, h = 2 * half + 2 * pad, fw = span * Fine, fh = 2 * half * Fine;
        var cells = new Ground[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) cells[y * w + x] = m.Grid.At(new FramePoint(y - pad - half + mid + 0.5, x - pad - Behind + 0.5));
        var pixels = new SKColor[fw * fh]; Array.Fill(pixels, Grounds[0]);
        var mask = new float[w * h]; var blurred = new float[w * h];
        for (int k = 1; k < Grounds.Length; k++)
        {
            if (!cells.Contains((Ground)k)) continue;
            // A 1-2-1 blur each way, then the half-way line between the cells: a drawn edge in place of steps.
            for (int i = 0; i < mask.Length; i++) mask[i] = cells[i] == (Ground)k ? 1 : 0;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) blurred[y * w + x] = (mask[y * w + Math.Max(0, x - 1)] + 2 * mask[y * w + x] + mask[y * w + Math.Min(w - 1, x + 1)]) / 4;
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) mask[y * w + x] = (blurred[Math.Max(0, y - 1) * w + x] + 2 * blurred[y * w + x] + blurred[Math.Min(h - 1, y + 1) * w + x]) / 4;
            }
            int kind = k;
            Parallel.For(0, fh, y =>
            {
                double v = (y + 0.5) / Fine + pad - 0.5; int y0 = (int)v; float ty = (float)(v - y0);
                for (int x = 0; x < fw; x++)
                {
                    double u = (x + 0.5) / Fine + pad - 0.5; int x0 = (int)u; float tx = (float)(u - x0); int i = y0 * w + x0;
                    if ((mask[i] * (1 - tx) + mask[i + 1] * tx) * (1 - ty) + (mask[i + w] * (1 - tx) + mask[i + w + 1] * tx) * ty > 0.5f) pixels[y * fw + x] = Grounds[kind];
                }
            });
        }
        return new SKBitmap(fw, fh, SKColorType.Rgba8888, SKAlphaType.Opaque) { Pixels = pixels };
    }

    static void Arrow(SKCanvas c, float x, float y, int bearing)
    {
        using var pen = Stroke(Ink, 1.8f);
        c.Save(); c.Translate(x, y); c.RotateDegrees(bearing);
        c.DrawLine(0, 8, 0, -7, pen); c.DrawLine(-4, -2, 0, -8, pen); c.DrawLine(4, -2, 0, -8, pen);
        c.Restore();
    }

    // ───────────────────────────── beside other courses ─────────────────────────────

    float ComparisonTall => 108 + (_others.Count + 1) * (57 + 76) + 110;

    void DrawComparison(SKCanvas c, float x, float y, float wide, float tall)
    {
        Box(c, x, y, wide, tall);
        float left = x + Pad, right = x + wide - Pad;
        using var head = Font(Bold, 23); using var text = Font(Regular, 16); using var strong = Font(Bold, 16); using var col = Font(Italic, 15); using var big = Font(Bold, 26);
        Text(c, _others.Count == 0 ? "The course as a whole" : "Against your other courses", left, y + 37, head, Ink);
        Text(c, _others.Count == 0 ? "Pick courses to compare with, and they are measured the same way." : "The courses you picked, measured the same way.", left, y + 62, text, Soft);
        var all = _others.Prepend(_course).ToList();
        float w = right - left, names = Math.Min(w * 0.24f, all.Max(k => strong.MeasureText(k.Name)) + 18), c1 = left + names, c2 = c1 + 98, c3 = right - 216, top = y + 98;
        Text(c, "Pairs alike", c1, top, col, Soft); Text(c, "Which holes", c2, top, col, Soft); Text(c, "Bends", c3, top, col, Soft);
        foreach (var k in all)
        {
            Line(c, left, top + 14, right); top += 57;
            TwoLines(c, k.Name, left, top - 8, names - 10, strong); Text(c, k.Pairs.Count.ToString(), c1, top - 5, big, Ink);
            TwoLines(c, k.Pairs.Count == 0 ? "none" : string.Join(", ", k.Pairs.Select(p => Numbers(p).Replace(' ', '\u00A0'))), c2, top - 8, c3 - c2 - 12, text); Text(c, k.Bends, c3, top - 8, text, Ink);
        }
        Line(c, left, top + 14, right);

        // ── back tees, one dot a hole ──
        top += 46;
        float x0 = left + names + 10, x1 = right - 14;
        int low = all.SelectMany(k => k.Holes).Min(h => h.Yards), high = all.SelectMany(k => k.Holes).Max(h => h.Yards);
        double from = Math.Floor((low - 20) / 50.0) * 50, to = Math.Max(from + 100, Math.Ceiling((high + 20) / 50.0) * 50);
        float X(double yards) => x0 + (float)((yards - from) / (to - from)) * (x1 - x0);
        float key = x0;
        foreach (int par in all.SelectMany(k => k.Holes).Select(h => h.Par).Distinct().Order()) { Dot(c, key + 7, top - 5, par); Text(c, $"Par {par}", key + 20, top, text, Ink); key += 76; }
        float bottom = top + 14 + all.Count * 76;
        using (var grid = Stroke(new SKColor(0xDD, 0xD4, 0xC0), 1))
            for (double k = Math.Ceiling(from / 100) * 100 + 50; k <= to; k += 100) { c.DrawLine(X(k), top + 14, X(k), bottom, grid); Text(c, $"{k:0}", X(k), bottom + 20, text, Soft, SKTextAlign.Center); }
        Text(c, "Yards from the back tee, one dot per hole", (x0 + x1) / 2, bottom + 42, text, Soft, SKTextAlign.Center);
        for (int i = 0; i < all.Count; i++)
        {
            float middle = top + 14 + i * 76 + 38;
            TwoLines(c, all[i].Name, left, middle + 5, names - 4, strong);
            var down = new List<(float X, int Level)>();
            foreach (var h in all[i].Holes.OrderBy(h => h.Yards))
            {
                float at = X(h.Yards); int level = 0;
                while (level < 4 && down.Any(d => d.Level == level && Math.Abs(d.X - at) < 15)) level++;
                down.Add((at, level));
                Dot(c, at, middle + new[] { 0, -15, 15, -30, 30 }[level], h.Par);
            }
        }
    }

    static void Dot(SKCanvas c, float x, float y, int par)
    {
        using var fill = Fill(ParColours.GetValueOrDefault(par, Gray)); using var ring = Stroke(Ink, 1);
        c.DrawCircle(x, y, 7, fill); c.DrawCircle(x, y, 7, ring);
    }

    // ───────────────────────────── drawing ─────────────────────────────

    static SKFont Font(Lazy<SKTypeface> face, float size) => new(face.Value, size) { Subpixel = true };
    static SKPaint Fill(SKColor colour) => new() { Color = colour, IsAntialias = true };
    static SKPaint Stroke(SKColor colour, float width) => new() { Color = colour, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
    static void Text(SKCanvas c, string s, float x, float y, SKFont f, SKColor colour, SKTextAlign align = SKTextAlign.Left) { using var p = Fill(colour); c.DrawText(s, x, y, align, f, p); }
    static void Line(SKCanvas c, float x0, float y, float x1) { using var p = Stroke(Hair, 1); c.DrawLine(x0, y, x1, y, p); }

    static void Box(SKCanvas c, float x, float y, float w, float h)
    {
        using var fill = Fill(Paper); using var edge = Stroke(Edge, 1); var r = new SKRect(x, y, x + w, y + h);
        c.DrawRoundRect(r, 4, 4, fill); c.DrawRoundRect(r, 4, 4, edge);
    }

    static string Fit(string s, SKFont f, float width)
    {
        if (f.MeasureText(s) <= width) return s;
        while (s.Length > 1 && f.MeasureText(s + "…") > width) s = s[..^1].TrimEnd(' ', ',');
        return s + "…";
    }

    /// <summary>Text on one line, or on two round the same middle when it is too long; what still doesn't fit is cut with an ellipsis.</summary>
    static void TwoLines(SKCanvas c, string s, float x, float y, float width, SKFont f)
    {
        if (f.MeasureText(s) <= width) { Text(c, s, x, y, f, Ink); return; }
        var words = s.Split(' '); int n = 1;
        while (n < words.Length && f.MeasureText(string.Join(' ', words.Take(n + 1))) <= width) n++;
        Text(c, Fit(string.Join(' ', words.Take(n)), f, width), x, y - 9, f, Ink); Text(c, Fit(string.Join(' ', words.Skip(n)), f, width), x, y + 11, f, Ink);
    }

    static float Wrap(SKCanvas c, string s, float x, float y, float width, SKFont f, SKColor colour)
    {
        string line = "";
        foreach (string word in s.Split(' '))
            if (line != "" && f.MeasureText(line + " " + word) > width) { Text(c, line, x, y, f, colour); y += f.Size * 1.35f; line = word; }
            else line = line == "" ? word : line + " " + word;
        Text(c, line, x, y, f, colour);
        return y + f.Size * 1.35f;
    }
}
