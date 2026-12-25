using System.Globalization;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>The San Isidro map's drawing: the ink, then the title, the boxed distance table, the compass and the scale.</summary>
public sealed partial class SanIsidroRenderer
{
    static readonly SKColor Paper = new(252, 252, 250), Ink = new(22, 21, 20);
    /// <summary>How strongly the fairways' grey covers the paper, out of 255: about a ninth.</summary>
    const byte FairwayStrength = 28;
    const float TitleLeft = 48, TitleSize = 36, TitleStep = 42, LongestTitle = 330, RowStep = 19.5f, ColumnWidth = 176;

    static SKPaint Fill(SKColor c) => new() { IsAntialias = true, Color = c };
    static SKPaint Pen(float width, SKColor? c = null) => new()
    {
        IsAntialias = true, Color = c ?? Ink, Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round,
    };

    public void Draw(SKCanvas canvas)
    {
        DrawGround(canvas);
        DrawPlay(canvas);
        DrawTitle(canvas);
        DrawTable(canvas);
        DrawCompass(canvas);
        Text(canvas, $"SCALE 1 INCH = {FeetPerInch.ToString(CultureInfo.InvariantCulture)} FEET", ScaleBox.Right, ScaleBox.Bottom - 12, _regular, 18, SKTextAlign.Right, 1);
    }

    /// <summary>Everything under the lines of play.</summary>
    void DrawGround(SKCanvas canvas)
    {
        canvas.Clear(Paper);
        using var ink = Fill(Ink); using var paper = Fill(Paper);
        using (var grey = Fill(Ink.WithAlpha(FairwayStrength))) canvas.DrawPath(_fairway, grey);
        canvas.DrawPath(_water, paper);
        // Round-ended points, which a PDF stores far smaller than circles.
        foreach (var (size, dots) in _dots) { using var pen = Pen(size); canvas.DrawPoints(SKPointMode.Points, dots.ToArray(), pen); }
        foreach (var (path, width) in _shore.Concat(_crests)) { using var pen = Pen(width); canvas.DrawPath(path, pen); }
        canvas.DrawPath(_bankInk, ink);

        void Edged(SKPath shape, SKPath spikes, float width) { using var pen = Pen(width); canvas.DrawPath(shape, paper); canvas.DrawPath(shape, pen); canvas.DrawPath(spikes, ink); }
        Edged(_greens, _greenInk, 1.05f);
        Edged(_sand, _sandInk, 0.8f);
        Edged(_bushes, _bushShade, 0.6f);
        Edged(_trees, _treeShade, 0.75f);
        using (var pen = Pen(0.8f)) canvas.DrawPath(_treeTails, pen);

        if (_house is not { } at) return;
        // A crossed square marks the clubhouse. Its size is a sign, not the building's.
        const float s = 8; var box = new SKRect(at.X - s, at.Y - s, at.X + s, at.Y + s);
        canvas.DrawRect(box, paper);
        using (var pen = Pen(1)) canvas.DrawRect(box, pen);
        using (var pen = Pen(0.7f)) { canvas.DrawLine(box.Left, box.Top, box.Right, box.Bottom, pen); canvas.DrawLine(box.Left, box.Bottom, box.Right, box.Top, pen); }
        canvas.DrawRect(new SKRect(at.X - 3, at.Y - 3, at.X + 3, at.Y + 3), ink);
    }

    /// <summary>Lines of play, tees as a bar inside a hook, square flags, and the numbers.</summary>
    void DrawPlay(SKCanvas canvas)
    {
        using var clear = Pen(2.6f, Paper.WithAlpha(150)); using var thin = Pen(0.85f); using var bar = Pen(1.1f); using var paper = Fill(Paper);
        foreach (var (_, line, _) in _play)
        {
            using var b = new SKPathBuilder(); b.AddPoly(line.ToArray(), close: false);
            using var path = b.Detach(); canvas.DrawPath(path, clear); canvas.DrawPath(path, thin);
        }
        foreach (var (number, line, tees) in _play)
        {
            for (int k = 0; k < tees.Count; k++)
            {
                var at = Projection.Map(tees[k]); var on = Unit(line[1] - at); var side = new SKPoint(-on.Y, on.X); float size = k == 0 ? 1 : 0.72f, turn = number % 2 == 0 ? -1 : 1;
                canvas.DrawLine(at.X - side.X * 4 * size, at.Y - side.Y * 4 * size, at.X + side.X * 4 * size, at.Y + side.Y * 4 * size, bar);
                var rnd = new Random(_seed + number * 7 + k);
                using var b = new SKPathBuilder();
                b.AddPoly(Enumerable.Range(0, 14).Select(i =>
                {
                    float a = (-2.2f + 3.45f * i / 13) * turn, r = 7.2f * size * (1 + 0.05f * Bell(rnd));
                    return new SKPoint(at.X - on.X * MathF.Cos(a) * r + side.X * MathF.Sin(a) * r, at.Y - on.Y * MathF.Cos(a) * r + side.Y * MathF.Sin(a) * r);
                }).ToArray(), close: false);
                using var hook = b.Detach(); using var pen = Pen(1.15f * size); canvas.DrawPath(hook, pen);
            }
            var pin = line[^1]; var flag = new SKRect(pin.X, pin.Y - 9.5f, pin.X + 5, pin.Y - 5);
            canvas.DrawLine(pin.X, pin.Y, pin.X, pin.Y - 9.5f, bar);
            canvas.DrawRect(flag, paper);
            using var edge = Pen(0.9f); canvas.DrawRect(flag, edge);
        }
        foreach (var (number, at) in _numbers)
            Text(canvas, number.ToString(CultureInfo.InvariantCulture), at.X, at.Y + 6.2f, _regular, 18, SKTextAlign.Center, 0.4f, halo: 4.5f, bold: 0.3f);
    }

    // ---- lettering ------------------------------------------------------------------------------------------------

    List<string> _title = [];
    List<(string Text, float Size, float Step)> _underTitle = [];

    SKRect TitleBox { get; set; }
    SKRect TableBox => _holes.Count == 0 ? SKRect.Empty : new(40, PageH - 40 - (Rows * RowStep + (Columns > 1 ? 124.5f : 101)), 40 + Columns * ColumnWidth, PageH - 40);
    static readonly SKRect CompassBox = new(PageW - 190, 40, PageW - 40, 190), ScaleBox = new(PageW - 330, PageH - 80, PageW - 48, PageH - 40);

    /// <summary>The course's name over one or two lines, and the lines under it.</summary>
    void SetTitle()
    {
        string name = (_course.Name ?? "").Trim().ToUpperInvariant(); var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        float Wide(string s, SKTypeface face, float size, float track) { using var font = new SKFont(LayeredWoodRenderer.FaceFor(face, s), size); return font.MeasureText(s) + track * s.Length; }
        // One line when it fits; otherwise the break that leaves the shorter longest line.
        _title = Wide(name, _bold, TitleSize, 1.8f) <= LongestTitle || words.Length < 2 ? [name]
            : Enumerable.Range(1, words.Length - 1).Select(i => new List<string> { string.Join(' ', words[..i]), string.Join(' ', words[i..]) }).MinBy(l => l.Max(s => Wide(s, _bold, TitleSize, 1.8f)))!;
        string place = string.Join(", ", _o.PlaceLines.Where(l => !string.IsNullOrWhiteSpace(l)));
        _underTitle = [(place.Length > 0 ? place : "Plan of the course", 17, 24)];
        if (!string.IsNullOrWhiteSpace(_o.Credit)) _underTitle.Add(($"Designed by {_o.Credit.Trim()}", 13.5f, 19));
        _underTitle.Add((StyleCredit, 13.5f, 19));
        _underTitle.Add((Attribution.Text, 10.5f, 15));
        float right = Math.Max(_title.Max(s => Wide(s, _bold, TitleSize, 1.8f)), _underTitle.Max(l => Wide(l.Text, _regular, l.Size, 0.3f)));
        TitleBox = new SKRect(40, 40, TitleLeft + Math.Min(right, LongestTitle) + 8, 74 + (_title.Count - 1) * TitleStep + 12 + _underTitle.Sum(l => l.Step) + 6);
    }

    void DrawTitle(SKCanvas canvas)
    {
        float y = 74;
        foreach (string line in _title) { Text(canvas, line, TitleLeft, y, _bold, TitleSize, SKTextAlign.Left, 1.8f, most: LongestTitle); y += TitleStep; }
        y += 12 - TitleStep;
        foreach (var (text, size, step) in _underTitle) { y += step; Text(canvas, text, TitleLeft + 2, y, _regular, size, SKTextAlign.Left, 0.3f, most: LongestTitle); }
    }

    int Columns => (_holes.Count + 8) / 9;
    int Rows => Math.Min(9, _holes.Count);

    /// <summary>The table's tee sets: the longest, then the shortest when there is more than one.</summary>
    public IReadOnlyList<string> TableTees()
    {
        var names = TeeSets.Names(_course, _o.Holes?.Tees);
        return names.Count > 1 ? [names[^1], names[0]] : names;
    }

    /// <summary>One row a hole: its number, par and yards from each of <see cref="TableTees"/>.</summary>
    public IReadOnlyList<(int Number, int Par, IReadOnlyList<int> Yards)> TableRows()
    {
        int sets = TeeSets.Count(_course); int[] from = sets > 1 ? [sets - 1, 0] : [0];
        return _holes.Select(h => (h.Number, h.Par, (IReadOnlyList<int>)from.Select(s => (int)Math.Round(h.TeeSetLength(s) / 0.9144)).ToList())).ToList();
    }

    void DrawTable(SKCanvas canvas)
    {
        if (_holes.Count == 0) return;
        var box = TableBox; using (var pen = Pen(1.3f)) canvas.DrawRect(box, pen);
        var tees = TableTees(); var rows = TableRows();
        void Centred(string s, float x, float y, SKTypeface face, float size, float bold = 0, float most = 60) => Text(canvas, s, x, y, face, size, SKTextAlign.Center, 0.1f, halo: 7, bold: bold, most: most);
        Text(canvas, "HOLE DISTANCES", box.MidX, box.Top + 31, _regular, Columns > 1 ? 18 : 15, SKTextAlign.Center, 1.2f, halo: 5, most: box.Width - 16);
        float[] x = tees.Count > 1 ? [22, 54, 98, 148] : [28, 76, 132];
        for (int c = 0; c < Columns; c++)
        {
            float left = box.Left + 2 + c * ColumnWidth; var part = rows.Skip(c * 9).Take(9).ToList();
            Centred("No", left + x[0], box.Top + 56, _regular, 10.5f); Centred("Par", left + x[1], box.Top + 56, _regular, 10.5f);
            for (int t = 0; t < tees.Count; t++) Centred(tees[t], left + x[2 + t], box.Top + 56, _regular, 10.5f, most: 47);
            void Row(float y, string first, IEnumerable<int> rest, SKTypeface face, float size, float bold)
            {
                Centred(first, left + x[0], y, face, size);
                foreach (var (v, i) in rest.Select((v, i) => (v, i))) Centred(v.ToString(CultureInfo.InvariantCulture), left + x[1 + i], y, _figures, 16.5f, bold);
            }
            for (int i = 0; i < part.Count; i++) Row(box.Top + 80 + i * RowStep, part[i].Number.ToString(CultureInfo.InvariantCulture), part[i].Yards.Prepend(part[i].Par), _figures, 16.5f, 0);
            if (Columns > 1) Row(box.Top + 84 + 9 * RowStep, c == 0 ? "Out" : "In", Enumerable.Range(0, tees.Count).Select(t => part.Sum(r => r.Yards[t])).Prepend(part.Sum(r => r.Par)), _bold, 12, 0.3f);
        }
        string total = string.Join("   ", tees.Select((t, i) => $"{t} {rows.Sum(r => r.Yards[i]).ToString("N0", CultureInfo.InvariantCulture)}").Prepend($"Total  par {rows.Sum(r => r.Par)}"));
        Text(canvas, total, box.MidX, box.Bottom - 12, _regular, 12.5f, SKTextAlign.Center, 0.2f, halo: 7, most: box.Width - 16);
    }

    /// <summary>Sixteen thin rays, the longest to the game's north.</summary>
    void DrawCompass(SKCanvas canvas)
    {
        var at = new SKPoint(CompassBox.MidX, CompassBox.MidY); var north = Projection.MapDirection(MapProjection.North);
        using var ink = Fill(Ink); using var paper = Fill(Paper);
        for (int i = 0; i < 16; i++)
        {
            float a = i * MathF.PI / 8, reach = i == 0 ? 62 : i % 4 == 0 ? 42 : i % 2 == 0 ? 36 : 27;
            var way = new SKPoint(north.X * MathF.Cos(a) - north.Y * MathF.Sin(a), north.X * MathF.Sin(a) + north.Y * MathF.Cos(a));
            using var b = new SKPathBuilder();
            b.AddPoly([new(at.X - way.Y * 2.6f, at.Y + way.X * 2.6f), new(at.X + way.X * reach, at.Y + way.Y * reach), new(at.X + way.Y * 2.6f, at.Y - way.X * 2.6f)], close: true);
            using var ray = b.Detach(); canvas.DrawPath(ray, ink);
            if (i % 4 == 0) Text(canvas, "NESW"[i / 4].ToString(), at.X + way.X * (reach + 12), at.Y + way.Y * (reach + 12) + 5, _regular, 15, SKTextAlign.Center, 0, bold: 0.2f);
        }
        canvas.DrawCircle(at, 2.4f, paper);
    }

    /// <summary>Lettering spaced by <paramref name="track"/> units, on a paper halo where dots would run into it. Shrinks to fit <paramref name="most"/>.</summary>
    static void Text(SKCanvas canvas, string text, float x, float y, SKTypeface face, float size, SKTextAlign align, float track, float halo = 0, float bold = 0, float most = float.MaxValue)
    {
        if (text.Length == 0) return;
        using var font = new SKFont(LayeredWoodRenderer.FaceFor(face, text), size) { Subpixel = true };
        var letters = text.EnumerateRunes().Select(r => r.ToString()).ToList();
        float Wide() => letters.Sum(s => font.MeasureText(s) + track) - track;
        float all = Wide();
        if (all > most) { font.Size = size * most / all; track *= most / all; all = Wide(); }
        x -= align == SKTextAlign.Center ? all / 2 : align == SKTextAlign.Right ? all : 0;
        void Set(SKPaint paint) { float at = x; foreach (var s in letters) { canvas.DrawText(s, at, y, SKTextAlign.Left, font, paint); at += font.MeasureText(s) + track; } }
        if (halo > 0) { using var clear = Pen(halo, Paper); Set(clear); }
        using var ink = Fill(Ink);
        if (bold > 0) { ink.Style = SKPaintStyle.StrokeAndFill; ink.StrokeWidth = bold; }
        Set(ink);
    }
}
