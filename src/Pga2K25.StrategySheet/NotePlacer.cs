using SkiaSharp;

namespace Pga2K25.StrategySheet;

/// <summary>A note with its place: its box, and the curved arrow from the box to what it speaks of.</summary>
public sealed record PlacedNote(string Kind, IReadOnlyList<string> Lines, SKRect Box, SKPoint From, SKPoint Bend, SKPoint To)
{
    public SKPoint Along(float t) => new((1 - t) * (1 - t) * From.X + 2 * t * (1 - t) * Bend.X + t * t * To.X, (1 - t) * (1 - t) * From.Y + 2 * t * (1 - t) * Bend.Y + t * t * To.Y);
}

/// <summary>
/// Finds room for handwritten notes on a drawing. What matters on the drawing is painted into a cost grid (the green and
/// the lines of play cost most to cover, open ground nothing); each note then takes the cheapest box near its subject,
/// most important first, clear of the notes already there and with an arrow that doesn't run through them. A note with
/// no fair place is left off rather than laid over the green.
/// </summary>
public sealed class NotePlacer
{
    readonly SKRect _area; readonly float _cell; readonly int _w, _h;
    readonly float[] _cost;
    double[]? _sum;

    /// <summary>A box may cover this much cost per square unit on average before the note is left off.</summary>
    public double MaxCover { get; init; } = 0.55;
    /// <summary>What a unit of distance from its subject costs a note.</summary>
    public double Reach { get; init; } = 0.0022;
    /// <summary>Nearer than this a note crowds its subject.</summary>
    public float Near { get; init; } = 34;

    public NotePlacer(SKRect area, float cell = 5)
    {
        _area = area; _cell = cell; _w = (int)Math.Ceiling(area.Width / cell); _h = (int)Math.Ceiling(area.Height / cell);
        _cost = new float[_w * _h];
    }

    void Paint(Action<SKCanvas, SKPaint> draw, float cost, float grow)
    {
        using var bmp = new SKBitmap(_w, _h, SKColorType.Gray8, SKAlphaType.Opaque);
        using (var canvas = new SKCanvas(bmp))
        using (var paint = new SKPaint { Color = SKColors.White, IsAntialias = false, Style = grow > 0 ? SKPaintStyle.StrokeAndFill : SKPaintStyle.Fill, StrokeWidth = grow })
        {
            canvas.Clear(SKColors.Black);
            canvas.Scale(1 / _cell); canvas.Translate(-_area.Left, -_area.Top);
            draw(canvas, paint);
        }
        var px = bmp.GetPixelSpan();
        for (int y = 0; y < _h; y++)
            for (int x = 0; x < _w; x++)
                if (px[y * bmp.RowBytes + x] > 127) _cost[y * _w + x] = Math.Max(_cost[y * _w + x], cost);
        _sum = null;
    }

    /// <summary>A filled shape that costs <paramref name="cost"/> to cover.</summary>
    public void Shape(IReadOnlyList<SKPoint> points, float cost, float grow = 0)
    {
        if (points.Count < 3) return;
        using var b = new SKPathBuilder(); b.MoveTo(points[0]); foreach (var p in points.Skip(1)) b.LineTo(p); b.Close();
        using var path = b.Detach();
        Paint((c, p) => c.DrawPath(path, p), cost, grow);
    }

    public void Line(SKPoint a, SKPoint b, float width, float cost) => Paint((c, p) => { p.Style = SKPaintStyle.Stroke; p.StrokeWidth = width; c.DrawLine(a, b, p); }, cost, 0);
    public void Box(SKRect r, float cost) => Paint((c, p) => c.DrawRect(r, p), cost, 0);
    public void Dot(SKPoint at, float radius, float cost) => Paint((c, p) => c.DrawCircle(at, radius, p), cost, 0);

    /// <summary>What covering a box would cost, on average over it.</summary>
    public double Cover(SKRect r)
    {
        if (_sum is null)
        {
            _sum = new double[(_w + 1) * (_h + 1)];
            for (int y = 0; y < _h; y++) { double row = 0; for (int x = 0; x < _w; x++) { row += _cost[y * _w + x]; _sum[(y + 1) * (_w + 1) + x + 1] = _sum[y * (_w + 1) + x + 1] + row; } }
        }
        int x0 = Math.Clamp((int)((r.Left - _area.Left) / _cell), 0, _w), x1 = Math.Clamp((int)Math.Ceiling((r.Right - _area.Left) / _cell), 0, _w);
        int y0 = Math.Clamp((int)((r.Top - _area.Top) / _cell), 0, _h), y1 = Math.Clamp((int)Math.Ceiling((r.Bottom - _area.Top) / _cell), 0, _h);
        int n = (x1 - x0) * (y1 - y0);
        return n <= 0 ? 0 : (_sum[y1 * (_w + 1) + x1] - _sum[y0 * (_w + 1) + x1] - _sum[y1 * (_w + 1) + x0] + _sum[y0 * (_w + 1) + x0]) / n;
    }

    /// <summary>Places up to <paramref name="max"/> notes in the order given. <paramref name="at"/> is a note's subject on the page, null when it is off the drawing.</summary>
    public IReadOnlyList<PlacedNote> Place(IEnumerable<StoryNote> notes, Func<StoryNote, SKPoint?> at, Func<string, float> measure, float lineHeight, int max)
    {
        var placed = new List<PlacedNote>();
        foreach (var note in notes)
        {
            if (placed.Count >= max) break;
            if (at(note) is not { } to || !SKRect.Inflate(_area, -4, -4).Contains(to)) continue;
            var lines = note.Text.Split('\n');
            var size = new SKSize(lines.Max(measure), lines.Length * lineHeight);
            if (Best(size, to, placed) is not { } best) continue;
            placed.Add(new PlacedNote(note.Kind, lines, best.Box, best.From, best.Bend, to));
        }
        return placed;
    }

    (SKRect Box, SKPoint From, SKPoint Bend)? Best(SKSize size, SKPoint to, List<PlacedNote> placed)
    {
        (SKRect, SKPoint, SKPoint)? best = null; double low = double.MaxValue;
        const float pad = 10, step = 10;
        for (float y = _area.Top + pad; y + size.Height <= _area.Bottom - pad; y += step)
            for (float x = _area.Left + pad; x + size.Width <= _area.Right - pad; x += step)
            {
                var box = SKRect.Create(x, y, size.Width, size.Height);
                var room = SKRect.Inflate(box, 12, 8);
                if (placed.Any(p => p.Box.IntersectsWith(room) || Enumerable.Range(0, 21).Any(k => room.Contains(p.Along(k / 20f))))) continue;
                double cover = Cover(SKRect.Inflate(box, 4, 3));
                if (cover > MaxCover) continue;
                float dx = Math.Max(Math.Max(box.Left - to.X, to.X - box.Right), 0), dy = Math.Max(Math.Max(box.Top - to.Y, to.Y - box.Bottom), 0);
                double dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist < Near) continue;
                double score = cover * 2 + dist * Reach;
                if (score >= low) continue;
                // An arrow leaves from the side of the box that faces the subject.
                var from = dy >= dx * 0.5f
                    ? new SKPoint(Math.Clamp(to.X, box.Left + size.Width * 0.25f, box.Right - size.Width * 0.25f), to.Y > box.Bottom ? box.Bottom + 3 : box.Top - 3)
                    : new SKPoint(to.X > box.Right ? box.Right + 6 : box.Left - 6, box.MidY);
                foreach (float bend in new[] { 0.16f, -0.16f })
                {
                    var mid = new SKPoint((from.X + to.X) / 2 - (to.Y - from.Y) * bend, (from.Y + to.Y) / 2 + (to.X - from.X) * bend);
                    var note = new PlacedNote("", [], box, from, mid, to);
                    double run = 0; bool clash = false;
                    for (int i = 1; i < 16 && !clash; i++)
                    {
                        var p = note.Along(i / 16f);
                        if (!_area.Contains(p) || (i > 2 && box.Contains(p)) || placed.Any(o => SKRect.Inflate(o.Box, 8, 7).Contains(p))) clash = true;
                        else if (i < 13) run += Cover(SKRect.Create(p.X - 3, p.Y - 3, 6, 6)) / 16;
                        if (!clash && placed.Any(o => Enumerable.Range(0, 11).Any(k => SKPoint.Distance(o.Along(k / 10f), p) < 9))) run += 0.4;
                    }
                    if (clash) continue;
                    double total = score + run * 1.2;
                    if (total < low) { low = total; best = (box, from, mid); }
                }
            }
        return best;
    }
}
