using SkiaSharp;

namespace Pga2K25.HoleSim;

/// <summary>
/// Pictures of a line grade. Tee shots: the cost of every aim for each club over the five bands, each line as a bar
/// along the top. Approaches: the grid of aims round the pin, each cell coloured by its band, each line lettered.
/// </summary>
public static class LineChartRenderer
{
    public static readonly SKColor BestInk = SKColor.Parse("#2F7A46"), GoodInk = SKColor.Parse("#8FBF72"), QuestionableInk = SKColor.Parse("#E3C35A"),
        CostlyInk = SKColor.Parse("#E08A3C"), BigInk = SKColor.Parse("#B5473A");
    static readonly SKColor Ink = SKColor.Parse("#18211C"), Muted = SKColor.Parse("#6B7068"), Rule = SKColor.Parse("#E1E4DC");

    static SKColor LineInk(int line) => StrategyMapRenderer.LineColours[line % StrategyMapRenderer.LineColours.Length];

    /// <summary>A club's curve takes the colour of the best line played with it, as every other picture draws that line; a club with no line is a grey.</summary>
    static SKColor ClubInk(LineGrade g, IReadOnlyList<string> clubs, string club)
    {
        for (int i = 0; i < g.Lines.Count; i++) if (g.Lines[i].Club == club) return LineInk(i);
        int spare = clubs.Where(c => g.Lines.All(l => l.Club != c)).ToList().IndexOf(club);
        return SKColor.Parse(spare % 2 == 0 ? "#6B7068" : "#9A9F96");
    }

    public static SKColor BandInk(LineBand b) => b switch
    {
        LineBand.Best => BestInk, LineBand.Good => GoodInk, LineBand.Questionable => QuestionableInk, LineBand.Costly => CostlyInk, _ => BigInk,
    };

    public static byte[] RenderPng(LineGrade g, float scale = 2)
    {
        // Club sweeps (par 4 and 5 tee shots) draw as curves; aim grids (approaches, par 3 tee shots) as cells.
        bool tee = g.Candidates.Any(c => c.Club is not ("Approach" or "Tee shot"));
        int w = 640, h = tee ? 320 + 12 * Math.Max(0, g.Lines.Count - 1) : 400;
        using var surface = SKSurface.Create(new SKImageInfo((int)(w * scale), (int)(h * scale)));
        var canvas = surface.Canvas;
        canvas.Scale(scale);
        canvas.Clear(SKColors.White);
        if (tee) DrawTee(canvas, g, w, h); else DrawGrid(canvas, g, w, h);
        using var img = surface.Snapshot();
        using var data = Pga2K25.GreensBook.PngFile.Encode(img);
        return data.ToArray();
    }

    static void DrawTee(SKCanvas canvas, LineGrade g, int w, int h)
    {
        const double maxCost = 0.7;
        float L = 52, R = w - 18, T = 30 + 12 * g.Lines.Count, B = h - 46;
        double a0 = g.Candidates.Min(c => c.Offset.Lat), a1 = g.Candidates.Max(c => c.Offset.Lat);
        float X(double a) => (float)(L + (a - a0) / Math.Max(1, a1 - a0) * (R - L));
        float Y(double c) => (float)(T + Math.Min(Math.Max(c, 0), maxCost) / maxCost * (B - T));
        var bands = new[] { (0.0, LineBands.Best, BestInk), (LineBands.Best, LineBands.Good, GoodInk), (LineBands.Good, LineBands.Questionable, QuestionableInk),
            (LineBands.Questionable, LineBands.Costly, CostlyInk), (LineBands.Costly, maxCost, BigInk) };
        foreach (var (lo, hi, c) in bands) using (var p = Fill(c.WithAlpha(40))) canvas.DrawRect(new SKRect(L, Y(lo), R, Y(hi)), p);
        using (var rule = Stroke(Rule, 1))
            foreach (var v in new[] { 0, LineBands.Good, LineBands.Questionable, LineBands.Costly }) { canvas.DrawLine(L, Y(v), R, Y(v), rule); Text(canvas, v.ToString("0.00"), L - 6, Y(v) + 4, 11, Muted, SKTextAlign.Right); }
        for (double a = Math.Ceiling(a0 / 20) * 20; a <= a1; a += 20) Text(canvas, a > 0 ? $"+{a:0}" : $"{a:0}", X(a), B + 16, 11, Muted, SKTextAlign.Center);
        Text(canvas, "aim, yds left (−) / right (+) of the aim marker", (L + R) / 2, B + 34, 11, Muted, SKTextAlign.Center);
        Text(canvas, "cost", 8, T - 8, 11, Muted, SKTextAlign.Left);

        var clubs = g.Candidates.Select(c => c.Club).Distinct().ToList();
        for (int k = 0; k < clubs.Count; k++)
        {
            var ink = ClubInk(g, clubs, clubs[k]);
            var pts = g.Candidates.Where(c => c.Club == clubs[k]).OrderBy(c => c.Offset.Lat).ToList();
            using var path = new SKPath();
            for (int i = 0; i < pts.Count; i++) { var p = new SKPoint(X(pts[i].Offset.Lat), Y(g.Cost(pts[i]))); if (i == 0) path.MoveTo(p); else path.LineTo(p); }
            using (var s = Stroke(ink, 2.2f)) { if (k > 0) s.PathEffect = SKPathEffect.CreateDash([6, 4], 0); canvas.DrawPath(path, s); }
            var best = pts.MinBy(c => c.Expected)!;
            using (var f = Fill(ink)) canvas.DrawCircle(X(best.Offset.Lat), Y(g.Cost(best)), 4, f);
            Text(canvas, clubs[k], X(best.Offset.Lat) + 7, Y(g.Cost(best)) - 7, 11.5f, ink, SKTextAlign.Left, bold: true);
        }
        // Each line as a bar above the chart, one row per line, in its own colour, lettered at its left end.
        foreach (var (line, row) in g.Lines.Select((l, i) => (l, i)))
        {
            var ink = LineInk(row);
            float x0 = X(line.Members.Min(m => m.Offset.Lat)), x1 = X(line.Members.Max(m => m.Offset.Lat));
            float y = 10 + row * 12;
            using (var f = Fill(ink)) canvas.DrawRoundRect(new SKRect(x0 - 2, y, Math.Max(x1 + 2, x0 + 4), y + 6), 3, 3, f);
            Text(canvas, line.Letter, x0 - 7, y + 7, 10, ink, SKTextAlign.Right, bold: true);
        }
    }

    static void DrawGrid(SKCanvas canvas, LineGrade g, int w, int h)
    {
        var lats = g.Candidates.Select(c => c.Offset.Lat).Distinct().OrderBy(x => x).ToList();
        var alongs = g.Candidates.Select(c => c.Offset.Along).Distinct().OrderBy(x => x).ToList();
        float cell = Math.Min((w - 120f) / lats.Count, (h - 80f) / alongs.Count);
        float left = (w - cell * lats.Count) / 2, top = 24;
        var letterOf = new Dictionary<LineCandidate, string>();
        foreach (var l in g.Lines) letterOf[l.Best] = l.Letter;
        var inLine = g.Lines.SelectMany(l => l.Members).ToHashSet();
        foreach (var c in g.Candidates)
        {
            int i = lats.IndexOf(c.Offset.Lat), j = alongs.IndexOf(c.Offset.Along);
            // Long aims at the top, so the grid reads like the green seen from the player.
            var r = new SKRect(left + i * cell + 1, top + (alongs.Count - 1 - j) * cell + 1, left + (i + 1) * cell - 1, top + (alongs.Count - j) * cell - 1);
            using (var f = Fill(BandInk(g.Band(c)).WithAlpha(inLine.Contains(c) ? (byte)255 : (byte)150))) canvas.DrawRoundRect(r, 3, 3, f);
            if (letterOf.TryGetValue(c, out var letter))
            {
                using (var ring = Stroke(Ink, 2)) canvas.DrawRoundRect(r, 3, 3, ring);
                Text(canvas, letter, r.MidX, r.MidY + 5, 14, SKColors.White, SKTextAlign.Center, bold: true);
            }
            else Text(canvas, g.Cost(c).ToString("0.00"), r.MidX, r.MidY + 3.5f, Math.Min(10, cell * 0.3f), Ink.WithAlpha(170), SKTextAlign.Center);
        }
        // The pin at the centre aim.
        int pi = lats.FindIndex(x => Math.Abs(x) < 1e-9), pj = alongs.FindIndex(x => Math.Abs(x) < 1e-9);
        if (pi >= 0 && pj >= 0)
        {
            float cx = left + (pi + 0.5f) * cell, cy = top + (alongs.Count - 1 - pj + 0.5f) * cell;
            using var s = Stroke(Ink, 1.5f);
            canvas.DrawLine(cx, cy - cell * 0.42f, cx, cy + cell * 0.42f, s);
            canvas.DrawLine(cx - cell * 0.42f, cy, cx + cell * 0.42f, cy, s);
        }
        float bottom = top + cell * alongs.Count;
        Text(canvas, $"aims every {lats[1] - lats[0]:0} yds: left of the pin ← → right of the pin", w / 2f, bottom + 18, 11, Muted, SKTextAlign.Center);
        Text(canvas, "long ↑", left - 8, top + 12, 11, Muted, SKTextAlign.Right);
        Text(canvas, "short ↓", left - 8, bottom - 4, 11, Muted, SKTextAlign.Right);
        Text(canvas, "+ = the pin · lettered: each line's best aim · numbers: cost in strokes", w / 2f, bottom + 36, 11, Muted, SKTextAlign.Center);
    }

    static SKPaint Fill(SKColor c) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Fill };
    static SKPaint Stroke(SKColor c, float wdt) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = wdt, StrokeCap = SKStrokeCap.Round };

    static void Text(SKCanvas canvas, string s, float x, float y, float size, SKColor c, SKTextAlign align, bool bold = false)
    {
        using var face = SKTypeface.FromFamilyName("Segoe UI", bold ? SKFontStyle.Bold : SKFontStyle.Normal);
        using var font = new SKFont(face, size) { Subpixel = true };
        using var p = new SKPaint { Color = c, IsAntialias = true };
        canvas.DrawText(s, x, y, align, font, p);
    }
}
