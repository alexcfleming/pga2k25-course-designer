using SkiaSharp;

namespace Pga2K25.CourseCard;

public sealed partial class CourseCardRenderer
{
    /// <summary>The Course Details Card's rows (<see cref="CourseDetails.For"/>); empty for no card.</summary>
    public (IReadOnlyList<DetailRow> Players, IReadOnlyList<DetailRow> Settings) Details { get; init; } = ([], []);

    /// <summary>The fairway and green totals across the foot of the details card; null (or nothing drawn) leaves them off.</summary>
    public TurfAreas? Turf { get; init; }

    /// <summary>
    /// Course details card: the game's course details panel as a player sees it on the left, and the settings behind it
    /// on the right, with the fairway and green totals across the foot. Every figure is from the course file.
    /// </summary>
    public void DrawDetailsPage(SKCanvas canvas)
    {
        var (w, h) = (CardPage.Width, CardPage.Height);
        canvas.Clear(_salt);
        float x0 = (_logo is null ? 0.030f : 0.082f) * w;
        Text(canvas, Title, x0, (1 - 0.955f) * h, 30, _bold, _ink, tracking: 0.32f * 30);
        Text(canvas, "Course details card  ·  what players see before a round, and the settings behind it", x0, (1 - 0.925f) * h, 12.5f, _italic, Muted);
        Text(canvas, "From the course file. The game's Fairways and Greens ratings, Slope and Handicap aren't stored before the course is played, so they're left out.",
            x0, (1 - 0.902f) * h, 9, _serif, Faint);
        var (main, _, halves) = HeaderTotals();
        Text(canvas, main, 0.970f * w, (1 - 0.955f) * h, 14, _bold, _ink, SKTextAlign.Right);
        Text(canvas, $"{ParLine}  ·  {halves}", 0.970f * w, (1 - 0.925f) * h, 10.5f, _serif, Muted, SKTextAlign.Right);
        using (var rule = Stroke(_fog, 1.3f)) canvas.DrawLine(0.024f * w, (1 - 0.884f) * h, 0.970f * w, (1 - 0.884f) * h, rule);
        if (_logo is not null) DrawLogo(canvas, FigRect(0.024f, 0.898f, 0.046f, 0.0674f, CardPage));

        var turf = Turf is { } t && t.FairwayShare is not null ? t : null;
        float foot = turf is null ? 0.08f : 0.215f;   // the columns make room for the totals
        DrawDetailColumn(canvas, FigRect(0.055f, foot, 0.42f, 0.84f - foot, CardPage), "AS PLAYERS SEE IT", Details.Players, big: true);
        DrawDetailColumn(canvas, FigRect(0.535f, foot, 0.435f, 0.84f - foot, CardPage), "SETTINGS BEHIND IT", Details.Settings, big: false);
        if (turf is not null) DrawTurf(canvas, FigRect(0.055f, 0.055f, 0.915f, 0.135f, CardPage), turf);
    }

    static readonly SKColor FairwayTurf = new(0x9D, 0xB3, 0x83), GreenTurf = new(0x4B, 0x77, 0x50);

    /// <summary>
    /// The fairway and green totals in square feet, square yards and acres, with each one's share of the two together
    /// and a bar split the same way. With only one of them drawn there is nothing to compare, so no shares and no bar.
    /// </summary>
    void DrawTurf(SKCanvas canvas, SKRect r, TurfAreas t)
    {
        Text(canvas, "FAIRWAYS AND GREENS", r.Left, r.Top + 10, 9, _serif, Muted, tracking: 1.2f);
        using (var rule = Stroke(_fog, 1)) canvas.DrawLine(r.Left, r.Top + 22, r.Right, r.Top + 22, rule);

        bool both = t.GreensPerFairway is not null;
        float y = r.Top + 46;
        void Side(string label, double squareFeet, double? share, SKColor colour, float x, SKTextAlign align)
        {
            string value = squareFeet > 0 ? $"{Math.Round(squareFeet / 100) * 100:N0} sq ft" : "none drawn";
            if (both && share is double s) value += $"  ·  {s * 100:0.0}%";
            string note = squareFeet > 0 ? $"{Math.Round(squareFeet / 9 / 10) * 10:N0} sq yd  ·  {squareFeet / 43560:0.0} acres" : "";
            float labelW = Measure(label, 11, _serif), valueW = Measure(value, 19, _bold), sw = 10;
            float left = align == SKTextAlign.Left ? x : x - (sw + 8 + labelW + 16 + valueW);
            using (var f = Fill(colour)) canvas.DrawRect(left, y - 9, sw, 10, f);
            Text(canvas, label, left + sw + 8, y, 11, _serif, Muted);
            Text(canvas, value, left + sw + 8 + labelW + 16, y, 19, _bold, _ink);
            Text(canvas, note, left + sw + 8 + labelW + 16, y + 15.5f, 9.5f, _italic, Faint);
        }
        Side("Fairways", t.FairwaySquareFeet, t.FairwayShare, FairwayTurf, r.Left, SKTextAlign.Left);
        Side("Greens", t.GreenSquareFeet, 1 - t.FairwayShare, GreenTurf, r.Right, SKTextAlign.Right);

        if (both)
        {
            var bar = new SKRect(r.Left, y + 26, r.Right, y + 38);
            float split = bar.Left + bar.Width * (float)t.FairwayShare!.Value;
            using (var f = Fill(FairwayTurf)) canvas.DrawRect(bar.Left, bar.Top, split - bar.Left, bar.Height, f);
            using (var f = Fill(GreenTurf)) canvas.DrawRect(split, bar.Top, bar.Right - split, bar.Height, f);
        }
        Text(canvas, TurfNote(t), r.Left, y + (both ? 52 : 34), 9, _italic, Faint);
    }

    /// <summary>The small line under the totals: the ratio, what was left out, and any greens not drawn yet.</summary>
    public static string TurfNote(TurfAreas t)
    {
        var parts = new List<string>();
        if (t.GreensPerFairway is double ratio) parts.Add($"Percentages are of the two together; {ratio * 100:0.0} sq ft of green for every 100 of fairway.");
        if (t.FairwaySquareMetres > 0) parts.Add("Greens and sand inside a fairway aren't counted as fairway.");
        if (t.DrawnGreens < t.Holes) parts.Add($"Greens drawn so far: {t.DrawnGreens} of {t.Holes}.");
        return string.Join("  ", parts);
    }

    void DrawDetailColumn(SKCanvas canvas, SKRect r, string heading, IReadOnlyList<DetailRow> rows, bool big)
    {
        Text(canvas, heading, r.Left, r.Top + 10, 9, _serif, Muted, tracking: 1.2f);
        float y = r.Top + 22;
        using (var rule = Stroke(_fog, 1)) canvas.DrawLine(r.Left, y, r.Right, y, rule);
        float labelW = 0.30f * r.Width, valueSize = big ? 19 : 13.5f, noteSize = big ? 9.5f : 9f;
        float rowH = Math.Min(big ? 70 : 62, (r.Height - 30) / Math.Max(1, rows.Count));
        foreach (var row in rows)
        {
            float baseLine = y + rowH * 0.48f;
            Text(canvas, row.Label, r.Left, baseLine, 11, _serif, Muted);
            var (value, size) = FitLine(row.Value, valueSize, valueSize * 0.6f, r.Width - labelW, big ? _bold : _serif);
            Text(canvas, value, r.Left + labelW, baseLine, size, big ? _bold : _serif, _ink);
            if (row.Note is { Length: > 0 } note)
            {
                var (fit, ns) = FitLine(note, noteSize, 7, r.Width - labelW, _italic);
                Text(canvas, fit, r.Left + labelW, baseLine + noteSize + 6, ns, _italic, Faint);
            }
            y += rowH;
            using var line = Stroke(_fog.WithAlpha(120), 0.6f);
            canvas.DrawLine(r.Left, y, r.Right, y, line);
        }
    }
}
