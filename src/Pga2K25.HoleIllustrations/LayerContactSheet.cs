using SkiaSharp;

namespace Pga2K25.HoleIllustrations;

/// <summary>
/// A tuning sheet for one plate: a thumbnail of the art after each band (cumulative), then each band alone (what it
/// changed, shown over plain paper), then the finished page. Built from one render through
/// <see cref="CharcoalPlateRenderer.OnBand"/>, so it costs little more than the plate itself. A developer aid
/// (CLI <c>--layers</c>), not a product.
/// </summary>
public sealed class LayerContactSheet : IDisposable
{
    const int ThumbW = 300, ThumbH = 400, Columns = 7, Gap = 16, Label = 26;
    readonly List<(string Name, SKBitmap Thumb)> _bands = [];
    readonly SKColor _paper;

    public LayerContactSheet(SKColor paper) { _paper = paper; }

    /// <summary>The renderer's band hook: keeps a thumbnail of the raster so far.</summary>
    public void Add(string name, SKImage shot)
    {
        var thumb = new SKBitmap(ThumbW, ThumbH, SKColorType.Rgba8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(thumb))
        using (var paint = new SKPaint { IsAntialias = true })
            canvas.DrawImage(shot, new SKRect(0, 0, ThumbW, ThumbH), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
        _bands.Add((name, thumb));
    }

    /// <summary>What a band changed: its pixels where they differ from the frame before, plain paper elsewhere.</summary>
    SKBitmap Alone(SKBitmap before, SKBitmap after)
    {
        var bmp = new SKBitmap(ThumbW, ThumbH, SKColorType.Rgba8888, SKAlphaType.Premul);
        for (int y = 0; y < ThumbH; y++)
            for (int x = 0; x < ThumbW; x++)
            {
                SKColor a = before.GetPixel(x, y), b = after.GetPixel(x, y);
                int d = Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue);
                bmp.SetPixel(x, y, d > 6 ? b : _paper);
            }
        return bmp;
    }

    /// <summary>Lays the sheet out with the finished page last and writes it as a PNG.</summary>
    public void Save(string path, SKImage page, string title)
    {
        var cumulative = _bands.Select(b => (b.Name, b.Thumb)).ToList();
        var alone = new List<(string, SKBitmap)>();
        for (int i = 1; i < _bands.Count; i++) alone.Add((_bands[i].Name, Alone(_bands[i - 1].Thumb, _bands[i].Thumb)));
        int rowsA = (cumulative.Count + 1 + Columns - 1) / Columns, rowsB = (alone.Count + Columns - 1) / Columns;
        int cellH = ThumbH + Label + Gap, width = Columns * (ThumbW + Gap) + Gap;
        int height = 70 + rowsA * cellH + 50 + rowsB * cellH + Gap;
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        var c = surface.Canvas;
        c.Clear(SKColors.White);
        using var font = new SKFont(SKTypeface.Default, 16);
        using var head = new SKFont(SKTypeface.Default, 24);
        using var ink = new SKPaint { IsAntialias = true, Color = new SKColor(40, 40, 40) };
        using var frame = new SKPaint { Style = SKPaintStyle.Stroke, Color = new SKColor(200, 200, 200) };
        c.DrawText(title + " — cumulative, band by band, then the finished page", Gap, 40, head, ink);

        void Cell(int index, int top, string name, Action<SKRect> draw)
        {
            int col = index % Columns, row = index / Columns;
            var r = new SKRect(Gap + col * (ThumbW + Gap), top + row * cellH, Gap + col * (ThumbW + Gap) + ThumbW, top + row * cellH + ThumbH);
            draw(r);
            c.DrawRect(r, frame);
            c.DrawText($"{index + 1}. {name}", r.Left, r.Bottom + 19, font, ink);
        }
        for (int i = 0; i < cumulative.Count; i++) { var b = cumulative[i]; Cell(i, 60, b.Name, r => c.DrawBitmap(b.Thumb, r)); }
        Cell(cumulative.Count, 60, "page (rulers, lettering)", r =>
        {
            using var p = new SKPaint { IsAntialias = true };
            c.DrawImage(page, r, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), p);
        });
        int topB = 60 + rowsA * cellH + 40;
        c.DrawText("Each band alone (what it added, over plain paper)", Gap, topB - 12, head, ink);
        for (int i = 0; i < alone.Count; i++) { var (name, bmp) = alone[i]; Cell(i, topB, name, r => c.DrawBitmap(bmp, r)); }

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using (var f = File.Create(path)) data.SaveTo(f);
        foreach (var (_, bmp) in alone) bmp.Dispose();
    }

    public void Dispose()
    {
        foreach (var (_, t) in _bands) t.Dispose();
        _bands.Clear();
    }
}
