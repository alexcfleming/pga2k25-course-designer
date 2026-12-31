using System.Globalization;
using System.Numerics;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>The Aerial map's page: the picture, the hole numbers on it, and the card under it.</summary>
public sealed partial class AerialRenderer
{
    static readonly SKColor Card = SKColor.Parse("#1b2315"), Cream = SKColor.Parse("#f2efdf"), Lime = SKColor.Parse("#d9e08a"), Muted = SKColor.Parse("#b9bda2"), SumTone = SKColor.Parse("#2a3420"),
        NumberInk = SKColor.Parse("#f7f4e4");
    const float NumberRadius = 13.3f, NumberGap = 28.6f, Margin = 30;

    /// <summary>Each number stands behind its back tee on the line of play; ones that would touch are moved apart.</summary>
    List<(int, SKPoint)> Numbers()
    {
        var at = _holes.Select(h =>
        {
            Vector2 tee = Flat(h.BackTee), on = Flat(h.Route[1]) - tee; if (on.Length() > .1f) tee -= Vector2.Normalize(on) * 20;
            var p = Place(new(tee.X, Height(tee) + 4, tee.Y)); return new Vector2(p.X, p.Y);
        }).ToArray();
        for (int pass = 0; pass < 60; pass++)
        {
            for (int a = 0; a < at.Length; a++)
                for (int b = a + 1; b < at.Length; b++)
                {
                    var d = at[b] - at[a]; float l = d.Length(); if (l >= NumberGap) continue;
                    d = l < .01f ? new Vector2(1, 0) : d / l; at[a] -= d * (NumberGap - l) / 2; at[b] += d * (NumberGap - l) / 2;
                }
            const float edge = NumberRadius + 5;
            for (int i = 0; i < at.Length; i++) at[i] = Vector2.Clamp(at[i], new(edge, edge), new(PageW - edge, PictureH - edge));
        }
        return _holes.Select((h, i) => (h.Hole.Number, new SKPoint(at[i].X, at[i].Y))).ToList();
    }

    /// <summary>The card's columns: the holes from the back tees, with Out, In and Total summed from them. Empty without holes.</summary>
    public IReadOnlyList<(string Hole, int Par, int Yards, bool Total)> CardColumns()
    {
        var holes = _course.Holes.OrderBy(h => h.Number).ToList(); var cols = new List<(string, int, int, bool)>(); if (holes.Count == 0) return cols;
        static int Yards(Hole h) => (int)Math.Round(h.TeeSetLength(Math.Max(0, h.Tees.Count - 1)) / 0.9144);
        void Add(IEnumerable<Hole> some) => cols.AddRange(some.Select(h => (h.Number.ToString(CultureInfo.InvariantCulture), h.Par, Yards(h), false)));
        void Sum(string label, IEnumerable<Hole> some) { var l = some.ToList(); cols.Add((label, l.Sum(h => h.Par), l.Sum(Yards), true)); }
        if (holes.Count > 9) { Add(holes.Take(9)); Sum("Out", holes.Take(9)); Add(holes.Skip(9)); Sum("In", holes.Skip(9)); } else Add(holes);
        Sum("Total", holes);
        return cols;
    }

    /// <summary>The small lines under the course's name.</summary>
    public IReadOnlyList<string> Credits()
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(_o.Credit)) lines.Add("Designed by " + _o.Credit.Trim());
        lines.Add(StyleCredit); lines.Add(Attribution.Text);
        return lines;
    }

    public void Draw(SKCanvas canvas, float pxPerUnit, bool jpegArt = false)
    {
        canvas.Clear(Card);
        var art = Art(pxPerUnit); var box = new SKRect(0, 0, PageW, PictureH); var smooth = new SKSamplingOptions(SKCubicResampler.Mitchell); using var plain = new SKPaint();
        if (jpegArt)
        {
            // A lossless picture would make the PDF tens of MB.
            using var data = art.Encode(SKEncodedImageFormat.Jpeg, 92); using var jpeg = SKImage.FromEncodedData(data); canvas.DrawImage(jpeg, box, smooth, plain);
        }
        else canvas.DrawImage(art, box, smooth, plain);

        using (var disc = new SKPaint { IsAntialias = true, Color = Card.WithAlpha(224) })
            foreach (var (hole, at) in NumberSpots.OrderBy(n => n.At.Y))
            {
                canvas.DrawCircle(at, NumberRadius, disc);
                Text(canvas, hole.ToString(CultureInfo.InvariantCulture), at.X, at.Y + 5.6f, _bold, 16, NumberInk, SKTextAlign.Center);
            }
        DrawCard(canvas);
    }

    void DrawCard(SKCanvas canvas)
    {
        using var fill = new SKPaint { IsAntialias = true, Color = Card }; canvas.DrawRect(0, PictureH, PageW, PageH - PictureH, fill);
        var cols = CardColumns(); float words = cols.Count == 0 ? PageW - 2 * Margin : 392;
        string name = string.IsNullOrWhiteSpace(_o.Title) ? (_course.Name ?? "").Trim() : _o.Title.Trim(); var credits = Credits(); float lift = (credits.Count - 2) * 7;
        Text(canvas, name, Margin, 1008 - lift, _bold, 35, Cream, SKTextAlign.Left, words);
        if (cols.Count > 0) Text(canvas, string.Create(CultureInfo.InvariantCulture, $"Par {cols[^1].Par}, {cols[^1].Yards:N0} yards"), Margin, 1037 - lift, _semi, 18, Lime, SKTextAlign.Left, words);
        float y = 1059 - lift; foreach (string line in credits) { Text(canvas, line, Margin, y, _text, 11.3f, Muted, SKTextAlign.Left, words); y += 14.8f; }
        if (cols.Count == 0) return;

        // A course of nine or fewer keeps the usual column width and leaves the right of the card empty.
        const float left = 455, right = PageW - Margin, label = 85; float each = Math.Min((right - left - label) / cols.Sum(c => c.Total ? 1.49f : 1), 62), x = left + label;
        const float hole = 999, par = 1035, yards = 1069;
        foreach (var c in cols.Where(c => c.Total).Select(c => c.Hole).ToList())
        {
            int i = cols.ToList().FindIndex(k => k.Hole == c); float a = left + label + cols.Take(i).Sum(k => (k.Total ? 1.49f : 1) * each);
            fill.Color = SumTone; canvas.DrawRect(a, 974, 1.49f * each + (i < cols.Count - 1 && cols[i + 1].Total ? .5f : 0), 107, fill);
        }
        Text(canvas, "Hole", left, hole, _bold, 18.5f, Muted, SKTextAlign.Left); Text(canvas, "Par", left, par, _text, 17, Muted, SKTextAlign.Left); Text(canvas, "Yards", left, yards, _text, 17, Muted, SKTextAlign.Left);
        foreach (var c in cols)
        {
            float w = (c.Total ? 1.49f : 1) * each, mid = x + w / 2; var face = c.Total ? _bold : _text; x += w;
            Text(canvas, c.Hole, mid, hole, _bold, 18.5f, Cream, SKTextAlign.Center, w - 4);
            Text(canvas, c.Par.ToString(CultureInfo.InvariantCulture), mid, par, face, 17, Cream, SKTextAlign.Center, w - 4);
            Text(canvas, c.Yards.ToString("N0", CultureInfo.InvariantCulture), mid, yards, face, 17, Cream, SKTextAlign.Center, w - 4);
        }
    }

    /// <summary>One line of lettering. Shrinks to fit <paramref name="most"/>.</summary>
    static void Text(SKCanvas canvas, string text, float x, float y, SKTypeface face, float size, SKColor colour, SKTextAlign align, float most = float.MaxValue)
    {
        if (text.Length == 0) return;
        using var font = new SKFont(LayeredWoodRenderer.FaceFor(face, text), size) { Subpixel = true }; font.Size *= Math.Min(1, most / font.MeasureText(text));
        using var ink = new SKPaint { IsAntialias = true, Color = colour }; canvas.DrawText(text, x, y, align, font, ink);
    }
}
