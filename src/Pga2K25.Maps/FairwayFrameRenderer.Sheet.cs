using System.Globalization;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>FairwayFrame's page over the ground: the golf, the numbers, the frame, the title, the compass and the scorecard.</summary>
public sealed partial class FairwayFrameRenderer
{
    static readonly SKColor Ink = SKColor.Parse("#33291D"), Quiet = SKColor.Parse("#5B4E38"), Rule = SKColor.Parse("#8C7C5A"), Disc = SKColor.Parse("#DCCCA6"),
        Fairway = SKColor.Parse("#868A5A"), Mow = SKColor.Parse("#5F6340"), Collar = SKColor.Parse("#747A4C"), Green = SKColor.Parse("#5A6040"), GreenEdge = SKColor.Parse("#2F3120"),
        Sand = SKColor.Parse("#CDB177"), SandEdge = SKColor.Parse("#6B5230"), SandDot = SKColor.Parse("#8A6B38"), Water = SKColor.Parse("#7D9192"),
        Tee = SKColor.Parse("#666D45"), TeeEdge = SKColor.Parse("#3A3A26"), Play = SKColor.Parse("#3B3321"), Track = SKColor.Parse("#E6D8B2"), TrackEdge = SKColor.Parse("#7A6C4E");

    const float Margin = 130, CardTop = 2150, CardStep = 32;

    static SKPaint Fill(SKColor c) => new() { IsAntialias = true, Color = c };
    static SKPaint Pen(SKColor c, float width) => new() { IsAntialias = true, Color = c, Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };

    void Say(SKCanvas c, string text, float x, float y, SKTypeface face, float size, SKColor ink, SKTextAlign align, float track = 0, float most = PageW - 2 * Margin) =>
        LayeredWoodRenderer.Text(c, text, x, y, face, size, ink, align, track / size, most);

    // ---- what the lettering says ----------------------------------------------------------------------------------

    string Title => (_course.Name ?? "").Trim().ToUpperInvariant();

    /// <summary>The line under the name: the place, then the designer when there is a credit.</summary>
    public string Under()
    {
        var said = new List<string>();
        string place = string.Join(", ", _o.PlaceLines.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Trim()));
        if (place.Length > 0) said.Add(place);
        if (!string.IsNullOrWhiteSpace(_o.Credit)) said.Add($"Designed by {_o.Credit.Trim()}");
        return string.Join("  ·  ", said).ToUpperInvariant();
    }

    static int Yards(Hole h, int set) => (int)Math.Round(h.TeeSetLength(Math.Max(0, set)) / 0.9144);
    static string N(int n) => n.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>One line of the scorecard: an entry a hole, and whether it is added up.</summary>
    public sealed record Row(string Name, IReadOnlyList<string> Cells, IReadOnlyList<int>? Sum);

    /// <summary>The scorecard: par, the longest tees, the shortest when there is more than one set, and the stroke index when it has been worked out.</summary>
    public IReadOnlyList<Row> Card()
    {
        if (_holes.Count == 0) return [];
        var rows = new List<Row>();
        void Add(string name, IEnumerable<int> of) { var v = of.ToList(); rows.Add(new(name.ToUpperInvariant(), v.Select(n => n.ToString(CultureInfo.InvariantCulture)).ToList(), v)); }
        int sets = TeeSets.Count(_course);
        Add("Par", _holes.Select(h => h.Par));
        Add(sets > 1 ? TeeName(sets - 1) : "Yards", _holes.Select(h => Yards(h, sets - 1)));
        if (sets > 1) Add(TeeName(0), _holes.Select(h => Yards(h, 0)));
        if (_o.StrokeIndex is { Count: > 0 } si) rows.Add(new("HCP", _holes.Select(h => si.TryGetValue(h.Number, out int v) ? v.ToString(CultureInfo.InvariantCulture) : "–").ToList(), null));
        return rows;
    }

    string TeeName(int set) => TeeSets.Names(_course, _o.Holes?.Tees)[set].Trim();

    /// <summary>The line over the scorecard: how many holes, par, the longest tees and their yards.</summary>
    public string Totals()
    {
        if (_holes.Count == 0) return "";
        int sets = TeeSets.Count(_course); string tees = "";
        if (sets > 1) { tees = TeeName(sets - 1); tees = (tees.EndsWith("tees", StringComparison.OrdinalIgnoreCase) ? tees : tees + " tees") + "  ·  "; }
        return $"{_holes.Count} hole{(_holes.Count == 1 ? "" : "s")}  ·  par {_holes.Sum(h => h.Par)}  ·  {tees}{N(_holes.Sum(h => Yards(h, sets - 1)))} yards".ToUpperInvariant();
    }

    // ---- drawing --------------------------------------------------------------------------------------------------

    public void Draw(SKCanvas canvas, float pxPerUnit, bool jpegArt = false)
    {
        var box = SKRect.Create(PageW, PageH); var smooth = new SKSamplingOptions(SKCubicResampler.Mitchell);
        using (var ground = Ground(pxPerUnit > 1 ? 2 : 1))
            if (jpegArt)
            {
                // A lossless picture would make the PDF tens of MB.
                using var data = ground.Encode(SKEncodedImageFormat.Jpeg, 88); using var jpeg = SKImage.FromEncodedData(data); canvas.DrawImage(jpeg, box, smooth);
            }
            else canvas.DrawImage(ground, box, smooth);
        DrawGolf(canvas);
        DrawNumbers(canvas);
        DrawFrame(canvas);
        DrawTitle(canvas);
        DrawCompass(canvas);
        DrawCard(canvas);
        Say(canvas, StyleCredit, Margin, 2321, _italic, 19, Quiet, SKTextAlign.Left);
        Say(canvas, Attribution.Text, PageW - Margin, 2321, _italic, 19, Quiet, SKTextAlign.Right);
    }

    static void Wash(SKCanvas c, SKPath shape, SKColor fill, SKColor edge, float width, Action? texture = null)
    {
        if (shape.IsEmpty) return;
        using (var p = Fill(fill)) c.DrawPath(shape, p);
        if (texture is not null) { c.Save(); c.ClipPath(shape, antialias: true); texture(); c.Restore(); }
        using var pen = Pen(edge, width); c.DrawPath(shape, pen);
    }

    void DrawGolf(SKCanvas c)
    {
        foreach (var (colour, width) in new[] { (Track, 3f), (TrackEdge, 1f) })
        {
            using var pen = Pen(colour.WithAlpha(150), width);
            foreach (var track in _tracks) { using var line = Polyline(track); c.DrawPath(line, pen); }
        }
        // A number that had to stand off is tied to its tee by a thin line, under the golf.
        using (var leader = Pen(Line, 1.4f))
            foreach (var (number, play) in _play)
                if (SKPoint.Distance(_numbers[number], play[0]) > DiscRadius + 20.5f) c.DrawLine(play[0], _numbers[number], leader);
        Wash(c, _water, Water, Line, 1.5f);
        Wash(c, _fairways, Fairway, Line, 2, () =>
        {
            // Fine slanting lines, as if mown.
            var box = _fairways.Bounds; using var b = new SKPathBuilder();
            for (float x = box.Left - box.Height; x < box.Right; x += 5.2f) { b.MoveTo(x, box.Bottom); b.LineTo(x + box.Height, box.Top); }
            using var lines = b.Detach(); using var pen = Pen(Mow.WithAlpha(70), 0.8f); c.DrawPath(lines, pen);
        });
        Wash(c, _collars, Collar, Line, 1.5f);
        Wash(c, _sand, Sand, SandEdge, 1.5f, () => { using var dots = Dots(); using var dot = Fill(SandDot.WithAlpha(150)); c.DrawPath(dots, dot); });
        Wash(c, _greens, Green, GreenEdge, 1.7f);
        // Tees that touch join: every pad's outside first, then every pad's inside.
        using (var edge = Fill(TeeEdge)) c.DrawPath(_tees, edge);
        using (var pad = Fill(Tee)) c.DrawPath(_teesInside, pad);
        using var dash = Pen(Play.WithAlpha(225), 1.9f); dash.StrokeCap = SKStrokeCap.Butt; dash.PathEffect = SKPathEffect.CreateDash([9, 7], 0);
        foreach (var (_, play) in _play) { using var line = Polyline(play); c.DrawPath(line, dash); }
    }

    static SKPath Polyline(List<SKPoint> pts) { using var b = new SKPathBuilder(); b.AddPoly([.. pts], close: false); return b.Detach(); }

    /// <summary>The bunkers' stipple: only dots that land on sand, so the PDF stays small.</summary>
    SKPath Dots()
    {
        using var b = new SKPathBuilder(); var box = _sand.Bounds; var sand = PageMask.Of(Page, _sand); int row = 0;
        for (float y = box.Top; y < box.Bottom; y += 2.9f, row++)
            for (float x = box.Left + (row % 2) * 1.7f; x < box.Right; x += 3.4f)
                if (sand.Has(new SKPoint(x, y))) b.AddCircle(x, y, 0.55f);
        return b.Detach();
    }

    void DrawNumbers(SKCanvas c)
    {
        using var ring = Pen(Line, 1.9f); using var disc = Fill(Disc); using var under = Fill(Shadow.WithAlpha(38));
        foreach (var (number, at) in _numbers)
        {
            c.DrawCircle(at.X + 1, at.Y + 2.4f, DiscRadius + 1.2f, under);
            c.DrawCircle(at, DiscRadius, disc); c.DrawCircle(at, DiscRadius, ring);
            Say(c, number.ToString(CultureInfo.InvariantCulture), at.X, at.Y + 7.6f, _medium, 21.5f, Ink, SKTextAlign.Center, -0.3f);
        }
    }

    void DrawFrame(SKCanvas c)
    {
        const float outer = 34, inner = 62, r = 10;
        using (var pen = Pen(Rule, 2.2f)) { pen.StrokeJoin = SKStrokeJoin.Miter; c.DrawRect(new SKRect(outer, outer, PageW - outer, PageH - outer), pen); }
        using (var pen = Pen(Rule, 1.5f)) { pen.StrokeJoin = SKStrokeJoin.Miter; c.DrawRect(new SKRect(inner, inner, PageW - inner, PageH - inner), pen); }
        using var fill = Fill(Disc); using var edge = Pen(Rule, 1.7f);
        foreach (float x in new[] { inner, PageW - inner })
            foreach (float y in new[] { inner, PageH - inner })
            {
                using var b = new SKPathBuilder(); b.AddPoly([new(x - r, y), new(x, y - r), new(x + r, y), new(x, y + r)], close: true);
                using var gem = b.Detach(); c.DrawPath(gem, fill); c.DrawPath(gem, edge);
            }
    }

    void DrawTitle(SKCanvas c)
    {
        Say(c, Title, PageW / 2, 196, _serif, 112, Ink, SKTextAlign.Center, 112 * 0.085f, 1500);
        string under = Under(); if (under.Length == 0) return;
        const float size = 25, track = 5.6f, most = 1180;
        Say(c, under, PageW / 2, 262, _sans, size, Ink, SKTextAlign.Center, track, most);
        float half = LayeredWoodRenderer.Width(under, LayeredWoodRenderer.FaceFor(_sans, under), size, track / size, most) / 2;
        using var rule = Pen(Rule, 1.6f);
        foreach (int side in new[] { -1, 1 }) c.DrawLine(PageW / 2 + side * (half + 38), 253, PageW / 2 + side * (half + 148), 253, rule);
    }

    /// <summary>Eight points, half of each dark, turned to the game's north.</summary>
    void DrawCompass(SKCanvas c)
    {
        var at = CompassSpot; var north = Projection.MapDirection(MapProjection.North); float turn = MathF.Atan2(north.X, -north.Y);
        SKPoint Out(float angle, float far) => new(at.X + far * MathF.Sin(angle), at.Y - far * MathF.Cos(angle));
        using var dark = Fill(Ink); using var pale = Fill(SKColor.Parse("#CBB98F")); using var edge = Pen(Ink, 1);
        foreach (int k in new[] { 1, 3, 5, 7, 0, 2, 4, 6 })
        {
            bool main = k % 2 == 0; float angle = turn + k * MathF.PI / 4;
            foreach (int side in new[] { -1, 1 })
            {
                using var b = new SKPathBuilder(); b.AddPoly([at, Out(angle, main ? 56 : 30), Out(angle + side * MathF.PI / 8, main ? 10 : 8)], close: true);
                using var half = b.Detach(); c.DrawPath(half, side > 0 ? dark : pale); c.DrawPath(half, edge);
            }
        }
        for (int k = 0; k < 4; k++)
        {
            var p = Out(turn + k * MathF.PI / 2, 76);
            Say(c, "NESW"[k].ToString(), p.X, p.Y + 6, k == 0 ? _medium : _sans, k == 0 ? 18 : 15.5f, Ink, SKTextAlign.Center);
        }
    }

    void DrawCard(SKCanvas c)
    {
        var rows = Card(); if (rows.Count == 0) return;
        using var rule = Pen(Rule, 1.4f);
        foreach (float y in new[] { 2026f, 2032f }) c.DrawLine(Margin, y, PageW - Margin, y, rule);
        Say(c, Totals(), PageW / 2, 2092, _sans, 22, Ink, SKTextAlign.Center, 4.2f);

        // Two nines side by side with out and in; nine holes or fewer make one line.
        bool two = _holes.Count > 9; int first = two ? Math.Max(9, (_holes.Count + 1) / 2) : _holes.Count;
        float step = two ? 58 * 9f / first : Math.Min(118, 1180f / first), small = Math.Min(1, step / 58), left = Margin + 172, second = left + first * step + 142, right = PageW - Margin;
        float X(int i) => i < first ? left + i * step : second + (i - first) * step;
        float outAt = left + first * step + 12, inAt = second + first * step + 12;
        void Line(float y, string name, IReadOnlyList<string> cells, IReadOnlyList<int>? sum, bool head, bool strong, SKColor ink)
        {
            Say(c, name, Margin, y, head ? _medium : _sans, 17.5f, head ? Ink : Quiet, SKTextAlign.Left, 2.2f, 138);
            for (int i = 0; i < cells.Count; i++) Say(c, cells[i], X(i), y, head || strong ? _medium : _sans, (head ? 19.5f : 20) * small, ink, SKTextAlign.Center, 0.4f, step);
            if (head)
            {
                if (two) { Say(c, "OUT", outAt, y, _medium, 18, Ink, SKTextAlign.Center, 1.5f); Say(c, "IN", inAt, y, _medium, 18, Ink, SKTextAlign.Center, 1.5f); }
                Say(c, "TOTAL", right, y, _medium, 18, Ink, SKTextAlign.Right, 1.5f);
            }
            else if (sum is not null)
            {
                if (two) { Say(c, N(sum.Take(first).Sum()), outAt, y, _medium, 20, Ink, SKTextAlign.Center); Say(c, N(sum.Skip(first).Sum()), inAt, y, _medium, 20, Ink, SKTextAlign.Center); }
                Say(c, N(sum.Sum()), right, y, _medium, 20, Ink, SKTextAlign.Right);
            }
        }
        float at = CardTop;
        Line(at, "HOLE", _holes.Select(h => h.Number.ToString(CultureInfo.InvariantCulture)).ToList(), null, true, false, Ink);
        for (int i = 0; i < rows.Count; i++) { at += CardStep; Line(at, rows[i].Name, rows[i].Cells, rows[i].Sum, false, i == 1, i < 2 ? Ink : Quiet); }
        if (two) c.DrawLine(second - 50, CardTop - 16, second - 50, at + 6, rule);
    }
}
