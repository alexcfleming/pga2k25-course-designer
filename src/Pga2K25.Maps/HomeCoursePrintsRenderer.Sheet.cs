using System.Globalization;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>The Home Course Prints map's drawing: the flat colours, the lines of play, then the title and the scorecard.</summary>
public sealed partial class HomeCoursePrintsRenderer
{
    static readonly SKColor Paper = SKColor.Parse("#F3EFE4"), Ink = SKColor.Parse("#2C3A2E"), Quiet = SKColor.Parse("#59614F"),
        LandGreen = SKColor.Parse("#DDE4CB"), FairwayGreen = SKColor.Parse("#AEC68E"), GreenGreen = SKColor.Parse("#83AE62"),
        SandYellow = SKColor.Parse("#E8CF98"), WoodSage = SKColor.Parse("#B6C3A1"), BushSage = SKColor.Parse("#CDD6B6"), WaterBlue = SKColor.Parse("#A9C7D8");

    const float TitleSize = 52, TitleTrack = 5.2f, RowStep = 20, LabelWidth = 112, HoleWidth = 42, SumWidth = 62;

    /// <summary>What stands under the map on one page: the title's lines, the lines under it, and the scorecard's strips.</summary>
    sealed record Sheet(float Top, List<string> Title, List<(string Text, float Size, float Track, float Step)> Under, List<List<Column>> Strips);

    /// <summary>One column of the scorecard: its heading, then the yards from each tee set, then par.</summary>
    sealed record Column(string Head, IReadOnlyList<int> Yards, int Par, bool Sum);

    float StripHeight => (TableTees().Count + 1) * RowStep + 13;
    const float StripStep = 21;

    Sheet SheetFor(SKSize page)
    {
        string name = (_course.Name ?? "").Trim().ToUpperInvariant();
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // One line while it stays under about three fifths of the page; otherwise the break that leaves the shorter longest line.
        List<string> title = Wide(name, _display, TitleSize, TitleTrack) <= page.Width * 0.6f || words.Length < 2 ? [name]
            : Enumerable.Range(1, words.Length - 1).Select(i => new List<string> { string.Join(' ', words[..i]), string.Join(' ', words[i..]) }).MinBy(l => l.Max(s => Wide(s, _display, TitleSize, TitleTrack)))!;

        var under = new List<(string, float, float, float)>();
        string place = string.Join(", ", _o.PlaceLines.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Trim()));
        if (place.Length > 0) under.Add((place.ToUpperInvariant(), 17, 4.6f, 37));
        if (!string.IsNullOrWhiteSpace(_o.Credit))
            under.Add(($"DESIGNED BY {_o.Credit.Trim().ToUpperInvariant()}", place.Length > 0 ? 13 : 17, place.Length > 0 ? 2.6f : 4.6f, place.Length > 0 ? 28 : 37));
        if (FactsLine() is { Length: > 0 } facts) under.Add((facts, 13, 2.6f, under.Count > 0 ? 32 : 34));

        var strips = Strips(page.Width > page.Height);
        float tall = 38 + 62 + (title.Count - 1) * 60 + under.Sum(u => u.Item4) + (strips.Count > 0 ? 37 + strips.Count * StripHeight + (strips.Count - 1) * StripStep : 16);
        return new Sheet(page.Height - (page.Width > page.Height ? 107 : 88) - tall, title, under, strips);
    }

    string FactsLine() => _holes.Count == 0 ? "" : string.Create(CultureInfo.InvariantCulture,
        $"{_holes.Count} {(_holes.Count == 1 ? "HOLE" : "HOLES")}  ·  PAR {_holes.Sum(h => h.Par)}  ·  {TableRows().Sum(r => r.Yards[0]):N0} YARDS");

    // ---- the scorecard --------------------------------------------------------------------------------------------

    /// <summary>The scorecard's tee sets: the longest, then the shortest when there is more than one.</summary>
    public IReadOnlyList<string> TableTees()
    {
        var names = TeeSets.Names(_course, _o.Holes?.Tees);
        return names.Count > 1 ? [names[^1], names[0]] : names;
    }

    /// <summary>One entry a hole: its number, par and yards from each of <see cref="TableTees"/>.</summary>
    public IReadOnlyList<(int Number, int Par, IReadOnlyList<int> Yards)> TableRows()
    {
        int sets = TeeSets.Count(_course); int[] from = sets > 1 ? [sets - 1, 0] : [0];
        return _holes.Select(h => (h.Number, h.Par, (IReadOnlyList<int>)from.Select(s => (int)Math.Round(h.TeeSetLength(s) / 0.9144)).ToList())).ToList();
    }

    /// <summary>A strip of nine holes on an upright page and of eighteen on a wide one, with out, in and total summed from the holes.</summary>
    List<List<Column>> Strips(bool wide)
    {
        var rows = TableRows(); var nines = rows.Chunk(9).ToList(); var strips = new List<List<Column>>();
        Column Sum(string head, IEnumerable<(int, int Par, IReadOnlyList<int> Yards)> of)
        {
            var part = of.ToList();
            return new(head, Enumerable.Range(0, part[0].Yards.Count).Select(t => part.Sum(r => r.Yards[t])).ToList(), part.Sum(r => r.Par), true);
        }
        for (int n = 0; n < nines.Count; n++)
        {
            var columns = nines[n].Select(r => new Column(r.Number.ToString(CultureInfo.InvariantCulture), r.Yards, r.Par, false)).ToList();
            if (nines.Count > 1) columns.Add(Sum(n == 0 ? "OUT" : n == 1 ? "IN" : "", nines[n]));
            if (n == nines.Count - 1) columns.Add(Sum("TOTAL", rows));
            if (wide && n % 2 == 1) strips[^1].AddRange(columns); else strips.Add(columns);
        }
        return strips;
    }

    void DrawStrip(SKCanvas canvas, List<Column> columns, float width, float top)
    {
        var tees = TableTees(); float left = Page.Width / 2 - width / 2;
        using (var rule = Pen(Ink, 1.1f)) canvas.DrawLine(left, top + 7.5f, left + width, top + 7.5f, rule);
        string[] labels = ["HOLE", .. tees.Select(t => t.ToUpperInvariant()), "PAR"];
        for (int r = 0; r < labels.Length; r++)
        {
            float y = top + r * RowStep + (r > 0 ? 4 : 0), x = left + LabelWidth;
            Text(canvas, labels[r], left, y, r == 0 ? _semibold : _medium, 10.5f, r == 0 ? Ink : Quiet, SKTextAlign.Left, 1.4f, most: LabelWidth - 8);
            foreach (var c in columns)
            {
                string value = r == 0 ? c.Head : (r <= tees.Count ? c.Yards[r - 1] : c.Par).ToString("N0", CultureInfo.InvariantCulture);
                float w = c.Sum ? SumWidth : HoleWidth;
                Text(canvas, value, x + w / 2, y, r == 0 || c.Sum ? _semibold : _regular, 11.5f, r == 0 || c.Sum ? Ink : Quiet, SKTextAlign.Center, 0, most: w - 2);
                x += w;
            }
        }
        using var foot = Pen(SKColor.Parse("#A9AD9C"), 0.7f);
        canvas.DrawLine(left, top + StripHeight, left + width, top + StripHeight, foot);
    }

    // ---- drawing --------------------------------------------------------------------------------------------------

    static SKPaint Fill(SKColor c) => new() { IsAntialias = true, Color = c };
    static SKPaint Pen(SKColor c, float width) => new()
    {
        IsAntialias = true, Color = c, Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round,
    };

    public void Draw(SKCanvas canvas)
    {
        canvas.Clear(Paper);
        DrawGround(canvas);
        DrawPlay(canvas);
        using (var frame = Pen(SKColor.Parse("#5E6659"), 1.1f)) canvas.DrawRect(new SKRect(38, 38, Page.Width - 38, Page.Height - 38), frame);
        DrawSheet(canvas);
    }

    void DrawGround(SKCanvas canvas)
    {
        void Shape(SKPath path, SKColor fill, string? edge = null, float width = 0.8f)
        {
            using (var paint = Fill(fill)) canvas.DrawPath(path, paint);
            if (edge is null) return;
            using var pen = Pen(SKColor.Parse(edge), width); canvas.DrawPath(path, pen);
        }
        Shape(_land, LandGreen);
        Shape(_sea, WaterBlue, "#8FB0C2");
        Shape(_bushes, BushSage);
        Shape(_trees, WoodSage, "#A5B391", 0.6f);
        if (_o.ShowPaths)
        {
            canvas.Save(); canvas.ClipPath(_land, SKClipOperation.Intersect, true);
            using var track = Pen(SKColor.Parse("#C6BBA2"), 1.7f);
            foreach (var p in _layers.TrimToPlay(_layers.Paths.Concat(_layers.Roads), _o.PathReachMetres)) { using var line = Projection.Path(p.Points, false); canvas.DrawPath(line, track); }
            canvas.Restore();
        }
        Shape(_fairways, FairwayGreen, "#97B277", 0.9f);
        Shape(_water, WaterBlue, "#8FB0C2");
        Shape(_tees, SKColor.Parse("#97BB74"), "#82A661", 0.7f);
        Shape(_greens, GreenGreen, "#6D974F", 0.9f);
        Shape(_sand, SandYellow, "#CDAE6F");
    }

    void DrawPlay(SKCanvas canvas)
    {
        using var dashes = SKPathEffect.CreateDash([7, 3.6f], 0);
        using (var pen = Pen(Ink, 1.35f))
        {
            pen.PathEffect = dashes; pen.StrokeCap = SKStrokeCap.Butt;
            foreach (var (number, line) in _play)
            {
                using var b = new SKPathBuilder(); b.AddPoly([_numbers[number], .. line.Skip(1)], close: false);
                using var path = b.Detach(); canvas.DrawPath(path, pen);
            }
        }
        using var ring = Fill(Paper); using var disc = Fill(Ink);
        foreach (var (number, at) in _numbers)
        {
            canvas.DrawCircle(at, BadgeRadius + 1.6f, ring); canvas.DrawCircle(at, BadgeRadius, disc);
            Text(canvas, number.ToString(CultureInfo.InvariantCulture), at.X, at.Y + 3.9f, _semibold, 11, SKColors.White, SKTextAlign.Center, 0);
        }
    }

    void DrawSheet(SKCanvas canvas)
    {
        var sheet = SheetFor(Page); float mid = Page.Width / 2, y = sheet.Top + 38;
        using (var rule = Pen(Ink, 1.4f)) canvas.DrawLine(mid - 38, y, mid + 38, y, rule);
        for (int i = 0; i < sheet.Title.Count; i++) { y += i == 0 ? 62 : 60; Text(canvas, sheet.Title[i], mid, y, _display, TitleSize, Ink, SKTextAlign.Center, TitleTrack, most: Page.Width - 180); }
        foreach (var (text, size, track, step) in sheet.Under) { y += step; Text(canvas, text, mid, y, _regular, size, Quiet, SKTextAlign.Center, track, most: Page.Width - 180); }
        if (sheet.Strips.Count > 0)
        {
            float width = LabelWidth + sheet.Strips.Max(s => s.Sum(c => c.Sum ? SumWidth : HoleWidth));
            y += 37;
            foreach (var strip in sheet.Strips) { DrawStrip(canvas, strip, width, y); y += StripHeight + StripStep; }
        }

        // North arrow, turned to the game's north.
        var north = Projection.MapDirection(MapProjection.North); var at = new SKPoint(Page.Width - 84, 96);
        SKPoint Turned(float x, float up) => new(at.X + north.X * up - north.Y * x, at.Y + north.Y * up + north.X * x);
        using (var b = new SKPathBuilder())
        {
            b.AddPoly([Turned(0, 17), Turned(9, -13), Turned(0, -7), Turned(-9, -13)], close: true);
            using var arrow = b.Detach(); using var ink = Fill(Ink); canvas.DrawPath(arrow, ink);
        }
        Text(canvas, "N", at.X, at.Y + 35, _semibold, 12, Ink, SKTextAlign.Center, 0);

        int yards = U(91.44) > 90 ? 100 : 200; float bar = (float)U(yards * 0.9144), foot = Page.Height - 62;
        using (var pen = Pen(Ink, 2)) canvas.DrawLine(74, foot, 74 + bar, foot, pen);
        Text(canvas, "0", 74, foot - 8, _regular, 10.5f, Quiet, SKTextAlign.Left, 0);
        Text(canvas, $"{yards} YD", 74 + bar, foot - 8, _regular, 10.5f, Quiet, SKTextAlign.Right, 0);
        Text(canvas, StyleCredit, Page.Width - 74, foot - 14, _regular, 9.5f, Quiet, SKTextAlign.Right, 0);
        Text(canvas, Attribution.Text, Page.Width - 74, foot, _regular, 9.5f, Quiet, SKTextAlign.Right, 0);
    }

    static float Wide(string text, SKTypeface face, float size, float track)
    {
        using var font = new SKFont(LayeredWoodRenderer.FaceFor(face, text), size);
        return text.EnumerateRunes().Sum(r => font.MeasureText(r.ToString()) + track) - track;
    }

    /// <summary>Lettering spaced by <paramref name="track"/> units. Shrinks to fit <paramref name="most"/>.</summary>
    static void Text(SKCanvas canvas, string text, float x, float y, SKTypeface face, float size, SKColor colour, SKTextAlign align, float track, float most = float.MaxValue)
    {
        if (text.Length == 0) return;
        float all = Wide(text, face, size, track);
        if (all > most) { size *= most / all; track *= most / all; all = Wide(text, face, size, track); }
        x -= align == SKTextAlign.Center ? all / 2 : align == SKTextAlign.Right ? all : 0;
        using var font = new SKFont(LayeredWoodRenderer.FaceFor(face, text), size) { Subpixel = true }; using var paint = Fill(colour);
        foreach (string letter in text.EnumerateRunes().Select(r => r.ToString())) { canvas.DrawText(letter, x, y, SKTextAlign.Left, font, paint); x += font.MeasureText(letter) + track; }
    }
}
