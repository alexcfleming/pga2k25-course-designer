using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.YardageBook;

/// <summary>
/// Draws the pocket yardage book's pages in the yardage book's Clubhouse look (Archivo, deep green and gold). The map
/// is the yardage page's own, laid out for a small page; the green is the greens book's.
/// </summary>
public sealed class PocketPageRenderer : IDisposable
{
    const float W = PocketBook.PageWidth, H = PocketBook.PageHeight, M = PocketBook.Margin;
    const string NoHeights = "No heights: the course has no terrain model.";

    static readonly SKColor Ink = SKColor.Parse("#23302a");
    static readonly SKColor Muted = SKColor.Parse("#6b6f68");
    static readonly SKColor Gold = SKColor.Parse("#b07d2b");
    static readonly SKColor DeepGreen = SKColor.Parse("#23402f");
    static readonly SKColor Hairline = SKColor.Parse("#d8d2c5");
    static readonly SKColor Panel = SKColor.Parse("#f6f3ea");
    static readonly SKColor FairwayFill = SKColor.Parse("#e1ead0");
    static readonly SKColor Caution = SKColor.Parse("#a65a2e");

    readonly string _course;
    readonly IReadOnlyList<HoleAnalysis> _holes;
    readonly IReadOnlyList<PocketPage> _pages;
    readonly YardageOptions _o;
    readonly GreensBookRenderer _greens;
    readonly SKTypeface _regular, _bold, _heavy;

    /// <param name="holes">The holes in order, read with <see cref="PocketBook.MapOptions"/> and <see cref="PocketBook.MapAspect"/>, each with its <see cref="HoleAnalysis.Green3D"/>.</param>
    public PocketPageRenderer(string course, IReadOnlyList<HoleAnalysis> holes, YardageOptions options)
    {
        (_course, _holes, _o) = (course, holes, PocketBook.MapOptions(options));
        _pages = PocketBook.Pages(holes.Count);
        _greens = new GreensBookRenderer(new GreensBookOptions { SlopeColours = options.SlopeColours });
        (_regular, _bold, _heavy) = YardagePageRenderer.Faces();
    }

    public void Dispose() { _greens.Dispose(); _regular.Dispose(); _bold.Dispose(); _heavy.Dispose(); }

    /// <summary>Draws one page, numbered from 1, with its top left corner at the canvas's origin.</summary>
    public void Draw(SKCanvas canvas, int number)
    {
        canvas.Save();
        canvas.ClipRect(new SKRect(0, 0, W, H));
        using (var paper = Fill(SKColors.White)) canvas.DrawRect(0, 0, W, H, paper);
        var page = _pages[number - 1];
        switch (page.Kind)
        {
            case PocketPageKind.Cover: DrawCover(canvas); break;
            case PocketPageKind.Map: DrawMapPage(canvas, _holes[page.Hole]); break;
            case PocketPageKind.Green: DrawGreenPage(canvas, _holes[page.Hole]); break;
            case PocketPageKind.Scorecard: DrawScorecard(canvas); break;
            case PocketPageKind.Key: DrawKey(canvas); break;
            case PocketPageKind.Notes: Title(canvas, "Notes"); Lines(canvas, 80, H - 40); break;
            case PocketPageKind.Back: DrawBack(canvas); break;
        }
        if (page.Kind is not (PocketPageKind.Cover or PocketPageKind.Back))
            Text(canvas, number.ToString(), number % 2 == 0 ? M : W - M, H - 14, 7.5f, _regular, Muted, number % 2 == 0 ? SKTextAlign.Left : SKTextAlign.Right);
        canvas.Restore();
    }

    // ───────────────────────────── covers ─────────────────────────────

    void DrawCover(SKCanvas canvas)
    {
        using (var frame = Stroke(Gold, 1.4f)) canvas.DrawRect(M, 24, W - 2 * M, H - 48, frame);
        float width = W - 2 * M - 40;
        // The seal where there is one, else the lockup or the mark.
        var logo = _o.Logos?.Get(LogoKind.Seal, LogoTone.Colour) is { Kind: LogoKind.Seal } seal ? seal : _o.Logos?.Get(LogoKind.Lockup, LogoTone.Colour);
        if (logo is { } art) CourseLogoArt.Draw(canvas, art.Image, new SKRect(W / 2 - 150, 120, W / 2 + 150, 440));
        // The mark is the emblem alone, so the course's name goes with it; the other two carry the name themselves.
        if (logo is null) Lines(canvas, _course, W / 2, 330, 34, _heavy, DeepGreen, width);
        else if (logo.Value.Kind == LogoKind.Mark) Text(canvas, _course, W / 2, 480, Fit(_course, 24, _heavy, width, 11), _heavy, DeepGreen, SKTextAlign.Center);
        Text(canvas, "Yardage Book", W / 2, 520, 22, _heavy, DeepGreen, SKTextAlign.Center);
        Text(canvas, $"Par {_holes.Sum(a => a.Hole.Par)}  ·  {_holes.Sum(a => a.LengthYards):N0} yards", W / 2, 542, 11, _regular, Muted, SKTextAlign.Center);
        if (!string.IsNullOrWhiteSpace(_o.Credit)) Text(canvas, _o.Credit, W / 2, 566, Fit(_o.Credit, 10, _bold, width, 6), _bold, DeepGreen, SKTextAlign.Center);
        Text(canvas, Attribution.Text, W / 2, H - 34, 7.5f, _regular, Muted, SKTextAlign.Center);
    }

    void DrawBack(SKCanvas canvas)
    {
        using (var ground = Fill(DeepGreen)) canvas.DrawRect(0, 0, W, H, ground);
        Text(canvas, _course, W / 2, H / 2, Fit(_course, 17, _heavy, W - 2 * M, 9), _heavy, SKColors.White, SKTextAlign.Center);
        Text(canvas, Attribution.Text, W / 2, H / 2 + 20, 8, _regular, SKColors.White.WithAlpha(200), SKTextAlign.Center);
    }

    // ───────────────────────────── a hole's two pages ─────────────────────────────

    void DrawMapPage(SKCanvas canvas, HoleAnalysis a)
    {
        Rule(canvas);
        // Tee yardages from the right, the back tee outermost; the name gets what room is left.
        float right = W - M, k = Math.Min(1, 210 / a.TeeSets.Sum(t => TeeWidth(t) + 16));
        float TeeWidth(TeeSet t) => Math.Max(Measure(t.Name, 8, _regular), Measure(t.Yards.ToString(), 14, _heavy));
        foreach (var t in a.TeeSets.Reverse())
        {
            Text(canvas, t.Yards.ToString(), right, 42, 14 * k, _heavy, Ink, SKTextAlign.Right);
            Text(canvas, t.Name, right, 53, 8 * k, _regular, Muted, SKTextAlign.Right);
            right -= (TeeWidth(t) + 16) * k;
        }
        string number = a.Hole.Number.ToString(), name = _o.Holes?.NameOf(a.Hole.Number) ?? $"Hole {number}";
        Text(canvas, number, M, 54, 32, _heavy, DeepGreen);
        float x = M + Measure(number, 32, _heavy) + 9;
        Clipped(canvas, name, x, 39, 13, _heavy, DeepGreen, right - x);
        Text(canvas, $"Par {a.Hole.Par}", x, 53, 10, _bold, Gold);

        YardageMapLayer.Draw(canvas, a, PocketBook.MapRect, MapOrientation.PlayUp, _o, new MapLayerOptions { Compact = true });
        using (var frame = Stroke(SKColor.Parse("#e6e2d8"), 0.6f)) canvas.DrawRect(PocketBook.MapRect, frame);
        Text(canvas, "Dark = yards from the back tee.  Gold = yards to the green centre.", W / 2, H - 32, 7.5f, _regular, Muted, SKTextAlign.Center);
    }

    void DrawGreenPage(SKCanvas canvas, HoleAnalysis a)
    {
        var g = a.Green3D!;
        Rule(canvas);
        Text(canvas, "The green", M, 40, 13, _heavy, DeepGreen);
        double sqFt = g.AreaSquareMetres * GreenSizes.SquareFeetPerSquareMetre;
        var facts = new List<string>();
        if (HoleFacts.From(a).Green is { } size) { facts.Add($"{size.DepthYards} deep"); facts.Add($"{size.WidthYards} wide"); }
        facts.Add(g.OutlineEstimated ? $"about {sqFt:N0} sq ft" : $"{sqFt:N0} sq ft");
        facts.Add($"falls {g.FallInches:0} in.");
        Text(canvas, string.Join("  ·  ", facts), M, 54, 9, _regular, Muted);
        // The greens book's own cautions.
        var cautions = new List<string>();
        if (g.OutlineEstimated) cautions.Add("estimated outline");
        if (g.Warnings.Any(w => w.StartsWith("Implausibly"))) cautions.Add("implausibly steep, check it in the game");
        if (cautions.Count > 0) Text(canvas, string.Join("  ·  ", cautions), W - M, 40, 7.5f, _bold, Caution, SKTextAlign.Right);

        _greens.DrawSmallGreen(canvas, g, new SKRect(M, 66, W - M, 356));
        SlopeLegend(canvas, M, 362, 120);
        Text(canvas, "Approach from the bottom.  Pins: height against the centre.", W - M, 372, 7.5f, _regular, Muted, SKTextAlign.Right);

        DrawShots(canvas, a);
        DrawProfile(canvas, a);

        string[] boxes = a.Hole.Par == 3 ? ["Score", "Putts", "Green hit", "Penalty"] : ["Score", "Putts", "Fairway", "Green hit", "Penalty"];
        const float top = 546, gap = 8;
        float width = (W - 2 * M - gap * (boxes.Length - 1)) / boxes.Length;
        using (var edge = Stroke(DeepGreen, 1.1f))
            for (int i = 0; i < boxes.Length; i++)
            {
                float x = M + i * (width + gap);
                canvas.DrawRoundRect(x, top, width, 48, 3, 3, edge);
                Text(canvas, boxes[i], x + 5, top + 11, 8, _bold, DeepGreen);
            }
        Text(canvas, "Notes", M, top + 66, 8, _bold, DeepGreen);
        using var line = Stroke(Hairline, 0.8f);
        canvas.DrawLine(M + 30, top + 68, W - M, top + 68, line);
        canvas.DrawLine(M, top + 92, W - M, top + 92, line);
    }

    void DrawShots(SKCanvas canvas, HoleAnalysis a)
    {
        const float top = 396;
        bool tee = a.Hole.Par == 3;
        Text(canvas, tee ? "FROM THE TEE" : "INTO THE GREEN", M, top, 8.5f, _heavy, DeepGreen);
        var shots = a.Field is null ? [] : PocketBook.Shots(a);
        if (shots.Count == 0) { Text(canvas, NoHeights, M, top + 24, 8, _regular, Muted); return; }
        Text(canvas, "plays-like yards: 1 yd for every 3 ft of climb or fall", W - M, top, 7.5f, _regular, Muted, SKTextAlign.Right);
        float width = (W - 2 * M - 10 * (shots.Count - 1)) / shots.Count, k = Math.Min(1, width / 100);
        for (int i = 0; i < shots.Count; i++)
        {
            var s = shots[i];
            float x = M + i * (width + 10), mid = x + width / 2;
            using (var panel = Fill(Panel)) canvas.DrawRoundRect(x, top + 7, width, 48, 5, 5, panel);
            Text(canvas, s.Yards.ToString(), mid - 12 * k, top + 31, 17 * k, _bold, Ink, SKTextAlign.Right);
            Text(canvas, "→", mid, top + 30, 11 * k, _regular, Muted, SKTextAlign.Center);
            Text(canvas, s.PlaysLike.ToString(), mid + 12 * k, top + 31, 17 * k, _heavy, Gold);
            string note = tee ? $"{s.From}  ·  {s.Climb}" : s.Climb;
            Text(canvas, note, mid, top + 47, Fit(note, 8.5f, _regular, width - 6, 5), _regular, Muted, SKTextAlign.Center);
        }
    }

    void DrawProfile(SKCanvas canvas, HoleAnalysis a)
    {
        var box = new SKRect(M + 20, 478, W - M, 524);
        Text(canvas, "PROFILE", M, box.Top - 8, 8.5f, _heavy, DeepGreen);
        var fromTee = HoleProfile.Of(a);
        if (fromTee.Count < 2) { Text(canvas, NoHeights, M, box.MidY, 8, _regular, Muted); return; }
        Text(canvas, "feet against the green, back tee to green", W - M, box.Top - 8, 7.5f, _regular, Muted, SKTextAlign.Right);
        // The same 0 ft as the map's spot heights.
        double shift = (a.Field!.Sample(a.BackTee) - a.GreenHeightMetres) / HoleAnalysis.Foot, last = fromTee[^1].Yards;
        var profile = fromTee.Select(p => p with { Feet = p.Feet + shift }).ToList();
        var span = HoleProfile.Span(profile);
        var (line, area) = HoleProfile.Paths(HoleProfile.Points(profile, box, span), box.Bottom);
        using (line) using (area)
        {
            using (var f = Fill(FairwayFill)) canvas.DrawPath(area, f);
            using (var s = Stroke(DeepGreen, 1.3f)) canvas.DrawPath(line, s);
        }
        for (int y = 0; y <= last; y += 100)
            Text(canvas, y.ToString(), box.Left + (float)(box.Width * y / last), box.Bottom + 9, 7, _regular, Muted, y == 0 ? SKTextAlign.Left : SKTextAlign.Center);
        foreach (var (feet, at) in new[] { (span.Low, box.Bottom), (span.High, box.Top + 6) })
            Text(canvas, Signed(feet), box.Left - 4, at, 7, _regular, Muted, SKTextAlign.Right);
    }

    static string Signed(double feet) => (int)Math.Round(feet) is > 0 and var up ? $"+{up}" : ((int)Math.Round(feet)).ToString();

    // ───────────────────────────── scorecard and key ─────────────────────────────

    void DrawScorecard(SKCanvas canvas)
    {
        Title(canvas, "Scorecard");
        const float row = 26, teeColumn = 38, parRight = 270, scoreLeft = 280, puttsLeft = 338;
        // The back tee first, then the shorter ones, ending just before par. Names fill what is left, or go when it's too little.
        var tees = _holes[0].TeeSets.Select((t, i) => (t.Name, Index: i)).Reverse().Take(5).ToList();
        float TeeRight(int i) => 243 - teeColumn * (tees.Count - 1 - i);
        float nameLeft = M + 26, nameWidth = TeeRight(0) - 34 - nameLeft;
        bool names = nameWidth >= 60 && _holes.Any(a => _o.Holes?.NameOf(a.Hole.Number) is not null);
        int Yards(HoleAnalysis a, int set) => a.TeeSets[Math.Min(set, a.TeeSets.Count - 1)].Yards;

        float y = 68;
        Text(canvas, "Hole", M + 4, y, 8, _bold, Muted);
        for (int i = 0; i < tees.Count; i++) Text(canvas, tees[i].Name, TeeRight(i), y, Fit(tees[i].Name, 8, _bold, teeColumn + (i == 0 ? 4 : -3), 5), _bold, Muted, SKTextAlign.Right);
        Text(canvas, "Par", parRight, y, 8, _bold, Muted, SKTextAlign.Right);
        Text(canvas, "Score", (scoreLeft + puttsLeft) / 2, y, 8, _bold, Muted, SKTextAlign.Center);
        Text(canvas, "Putts", (puttsLeft + W - M) / 2, y, 8, _bold, Muted, SKTextAlign.Center);
        y += 8;

        void Row(string label, string? name, IReadOnlyList<HoleAnalysis> holes, bool total)
        {
            if (total) { using var panel = Fill(Panel); canvas.DrawRect(M, y, W - 2 * M, row, panel); }
            float at = y + 17;
            Text(canvas, label, M + 4, at, 11, _heavy, DeepGreen);
            if (names && name is not null) Clipped(canvas, name, nameLeft, at, 10, _regular, Ink, nameWidth);
            for (int i = 0; i < tees.Count; i++)
                Text(canvas, holes.Sum(h => Yards(h, tees[i].Index)).ToString("N0"), TeeRight(i), at, 10, total ? _heavy : i == 0 ? _bold : _regular, Ink, SKTextAlign.Right);
            Text(canvas, holes.Sum(h => h.Hole.Par).ToString(), parRight, at, 10, total ? _heavy : _regular, Ink, SKTextAlign.Right);
            using var line = Stroke(Hairline, 0.8f);
            canvas.DrawLine(M, y + row, W - M, y + row, line);
            canvas.DrawLine(scoreLeft, y, scoreLeft, y + row, line);
            canvas.DrawLine(puttsLeft, y, puttsLeft, y + row, line);
            y += row;
        }
        void Holes(IEnumerable<HoleAnalysis> set) { foreach (var a in set) Row(a.Hole.Number.ToString(), _o.Holes?.NameOf(a.Hole.Number), [a], total: false); }

        if (_holes.Count == 18)
        {
            var (front, back) = (_holes.Take(9).ToList(), _holes.Skip(9).ToList());
            Holes(front); Row("Out", null, front, total: true);
            Holes(back); Row("In", null, back, total: true);
        }
        else Holes(_holes);
        Row("Total", null, _holes, total: true);
    }

    void DrawKey(SKCanvas canvas)
    {
        Title(canvas, "How to read this book");
        float y = 78;
        void Part(string heading, params string[] lines)
        {
            Text(canvas, heading, M, y, 10.5f, _bold, DeepGreen);
            y += 15;
            foreach (var l in lines) { Text(canvas, l, M, y, 9.5f, _regular, Ink); y += 13.5f; }
            y += 11;
        }
        Part("Hazard numbers", "Dark: yards from the back tee. Gold: yards to the green centre.");
        Part("Widths", "A number in a gold-edged tag is the fairway's width there, in yards.");
        Part("Heights on the map", "Feet above (+) or below (-) the centre of the green.");
        Part("Plays-like yards", "Every 3 ft of climb adds a yard and every 3 ft of fall takes one off.", "Wind, roll and lie aren't included.");
        Part("Slope on the greens", "Arrows point downhill. A heavier arrow means more than 3.3°.");
        SlopeLegend(canvas, M, y - 6, 200);
        y += 34;
        Part("Where the numbers come from", "The ground is modelled from the course design, so check", "critical slopes in the game.");
        Text(canvas, "Notes", M, y + 6, 10.5f, _bold, DeepGreen);
        Lines(canvas, y + 32, H - 40);
    }

    // ───────────────────────────── primitives ─────────────────────────────

    void SlopeLegend(SKCanvas canvas, float x, float y, float width)
    {
        var stops = SlopePalette.StopsOf(_o.SlopeColours);
        using (var shader = SKShader.CreateLinearGradient(new SKPoint(x, 0), new SKPoint(x + width, 0), stops.Select(s => s.Colour).ToArray(),
                   stops.Select(s => (float)(s.Pct / SlopePalette.MaxPct)).ToArray(), SKShaderTileMode.Clamp))
        using (var bar = new SKPaint { Shader = shader, IsAntialias = true })
            canvas.DrawRect(x, y, width, 6, bar);
        Text(canvas, "flat", x, y + 15, 7.5f, _regular, Muted);
        Text(canvas, "4%", x + width / 2, y + 15, 7.5f, _regular, Muted, SKTextAlign.Center);
        Text(canvas, "8%+", x + width, y + 15, 7.5f, _regular, Muted, SKTextAlign.Right);
    }

    static void Rule(SKCanvas canvas) { using var p = Fill(Gold); canvas.DrawRect(M, 20, W - 2 * M, 2.4f, p); }

    void Title(SKCanvas canvas, string text) { Rule(canvas); Text(canvas, text, M, 44, 16, _heavy, DeepGreen); }

    /// <summary>Ruled lines to write on.</summary>
    static void Lines(SKCanvas canvas, float from, float to)
    {
        using var line = Stroke(Hairline, 0.8f);
        for (float y = from; y < to; y += 24) canvas.DrawLine(M, y, W - M, y, line);
    }

    /// <summary>Words wrapped and centred on <paramref name="middle"/>, shrunk only when one word is too long for a line.</summary>
    static void Lines(SKCanvas canvas, string text, float x, float middle, float size, SKTypeface face, SKColor colour, float width)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        size = words.Select(w => Fit(w, size, face, width, 8)).DefaultIfEmpty(size).Min();
        var lines = new List<string>();
        foreach (var word in words)
            if (lines.Count > 0 && Measure($"{lines[^1]} {word}", size, face) <= width) lines[^1] += " " + word; else lines.Add(word);
        for (int i = 0; i < lines.Count; i++) Text(canvas, lines[i], x, middle + (i - (lines.Count - 1) / 2f) * size * 1.2f, size, face, colour, SKTextAlign.Center);
    }

    /// <summary>One line in <paramref name="width"/>: smaller if it must be, then cut short with an ellipsis.</summary>
    static void Clipped(SKCanvas canvas, string text, float x, float y, float size, SKTypeface face, SKColor colour, float width)
    {
        size = Fit(text, size, face, width, size * 0.7f);
        string shown = text;
        while (shown.Length > 1 && Measure(shown, size, face) > width) shown = shown.TrimEnd('…')[..^1].TrimEnd() + "…";
        Text(canvas, shown, x, y, size, face, colour);
    }

    /// <summary>The largest size up to <paramref name="size"/> that fits, but no smaller than <paramref name="least"/>.</summary>
    static float Fit(string text, float size, SKTypeface face, float width, float least) =>
        Math.Max(least, Math.Min(size, size * width / Math.Max(1, Measure(text, size, face))));

    static SKPaint Fill(SKColor c) => new() { Color = c, IsAntialias = true };
    static SKPaint Stroke(SKColor c, float w) => new() { Color = c, StrokeWidth = w, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeJoin = SKStrokeJoin.Round };

    static float Measure(string text, float size, SKTypeface face)
    {
        using var font = new SKFont(face, size);
        return font.MeasureText(text);
    }

    static void Text(SKCanvas canvas, string text, float x, float y, float size, SKTypeface face, SKColor colour, SKTextAlign align = SKTextAlign.Left)
    {
        using var font = new SKFont(face, size) { Subpixel = true };
        using var paint = Fill(colour);
        canvas.DrawText(text, x, y, align, font, paint);
    }
}
