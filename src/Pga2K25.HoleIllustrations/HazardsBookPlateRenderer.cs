using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.HoleIllustrations;

/// <summary>
/// The Hazards Book look, inspired by the drawings in Bunkers, Pits &amp; Other Hazards, by Forrest Richardson and Mark Fine:
/// one black pen on white paper inside a triple frame, the hole's name large below it. The rough is stippled and the fairway
/// left bare; banks are rows of short strokes, water is broken level lines, and the biggest bunker in play gets its
/// distances. The drawing is a raster at 300 dpi; the frame and the words are vectors.
/// </summary>
public sealed class HazardsBookPlateRenderer : IPlateRenderer
{
    public const string StyleCredit = "Inspired by the drawings in Bunkers, Pits & Other Hazards, by Forrest Richardson and Mark Fine";

    /// <summary>The frame on the US Letter page (units of 1/100 in).</summary>
    public static readonly SKRect Frame = new(50, 45, 800, 1040);

    /// <summary>The lowest the drawing goes; the title stands under it.</summary>
    public const float ArtBottom = 832;

    internal static readonly SKColor Ink = SKColor.Parse("#2a2722"), Grey = SKColor.Parse("#6b665e");

    readonly IllustrationOptions _o;
    readonly SKTypeface _title, _label, _small;

    public HazardsBookPlateRenderer(IllustrationOptions options, IProgress<string>? log = null)
    {
        _o = options;
        _title = Face("Lora[wght].ttf", 500, log);
        _label = Face("Lora-Italic[wght].ttf", 600, log);
        _small = Face("Lora-Italic[wght].ttf", 400, log);
    }

    static SKTypeface Face(string file, int weight, IProgress<string>? log)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", "lora", file);
        if (File.Exists(path) && SKTypeface.FromFile(path) is { } face) return ScorecardMapRenderer.Weight(face, weight) ?? face;
        log?.Report($"Hole illustrations: {file} isn't bundled; lettering the Hazards Book plates in Georgia.");
        return SKTypeface.FromFamilyName("Georgia");
    }

    public void Dispose() { _title.Dispose(); _label.Dispose(); _small.Dispose(); }

    public Plate Render(HoleAnalysis a, string? holeName = null, WasteShapes? waste = null)
    {
        using var sheet = new HazardsBookSheet(a, waste ?? WasteShapes.None, _label, _o.SeedOffset);
        var art = sheet.Draw();
        return new Plate
        {
            Analysis = a, Projection = sheet.Layout, RulerTop = a.LengthYards, UnitsPerYard = sheet.Layout.PenPerYard / HazardsBookLayout.Pen, HoleName = holeName,
            Art = SKImage.FromBitmap(art),
            Darkness = (x, y) => { var c = art.GetPixel(x, y); return 1 - (c.Red + c.Green + c.Blue) / (3f * 255); },
        };
    }

    public void DrawPage(SKCanvas canvas, string courseName, Plate plate)
    {
        var a = plate.Analysis;
        canvas.Clear(SKColors.White);
        canvas.DrawImage(plate.Art, new SKRect(0, 0, PlateLayout.PageWidth, PlateLayout.PageHeight), new SKSamplingOptions(SKFilterMode.Linear));
        foreach (var (inset, width) in new[] { (1.5f, 2.5f), (7f, 2f), (12.5f, 2.5f) })
        {
            using var rule = InkLines.Stroke(Ink, width);
            rule.StrokeJoin = SKStrokeJoin.Miter;
            var r = Frame; r.Inflate(-inset, -inset);
            canvas.DrawRect(r, rule);
        }

        using (var ink = InkLines.Fill(Ink))
        using (var halo = InkLines.Stroke(SKColors.White, 4.5f))
            foreach (var w in ((HazardsBookLayout)plate.Projection).Words)
            {
                using var font = new SKFont(_label, w.Size) { Subpixel = true };
                foreach (var paint in new[] { halo, ink }) canvas.DrawText(w.Text, w.Centre, w.Baseline, SKTextAlign.Center, font, paint);
            }

        // The hole's name, or the course's when the hole has none.
        string number = $"Hole No. {a.Hole.Number}";
        bool named = !string.IsNullOrWhiteSpace(plate.HoleName);
        SmallCaps(canvas, named ? plate.HoleName!.Trim() : courseName, 882, 42, 5);
        SmallCaps(canvas, named ? $"{number} — {courseName}" : number, 931, 28, 3);
        SmallCaps(canvas, $"{a.LengthYards} Yards, Par-{a.Hole.Par}", 977, 28, 3);

        using var grey = InkLines.Fill(Grey);
        using var small = new SKFont(_small, 10) { Subpixel = true };
        canvas.DrawText(StyleCredit, Frame.Left, 1056, SKTextAlign.Left, small, grey);
        canvas.DrawText(Attribution.Text, Frame.Right, 1056, SKTextAlign.Right, small, grey);
        if (!string.IsNullOrWhiteSpace(_o.Credit)) canvas.DrawText($"Course designed by {_o.Credit.Trim()}, {_o.Year}", Frame.Left, 1071, SKTextAlign.Left, small, grey);
    }

    /// <summary>A centred line in capitals and small capitals, widely spaced, set smaller when it would touch the frame.</summary>
    void SmallCaps(SKCanvas canvas, string text, float baseline, float size, float spacing)
    {
        const float small = 0.76f;
        float room = Frame.Width - 70;
        (float Width, List<(string Text, float X, float Size)> Run) Set(float s)
        {
            float x = 0; var run = new List<(string, float, float)>();
            foreach (var rune in text.EnumerateRunes())
            {
                string c = rune.ToString(), up = c.ToUpperInvariant();
                float z = up == c ? s : s * small;
                using var f = new SKFont(_title, z) { Subpixel = true };
                run.Add((up, x, z));
                x += f.MeasureText(up) + spacing * s / size;
            }
            return (x - spacing * s / size, run);
        }
        var set = Set(size);
        if (set.Width > room) set = Set(size * room / set.Width);
        using var ink = InkLines.Fill(Ink);
        foreach (var (t, x, z) in set.Run)
        {
            using var f = new SKFont(_title, z) { Subpixel = true };
            canvas.DrawText(t, Frame.MidX - set.Width / 2 + x, baseline, SKTextAlign.Left, f, ink);
        }
    }
}

/// <summary>A word lettered on the drawing: where its middle and baseline are, and the room it takes (page units).</summary>
public sealed record HazardsBookWord(string Text, float Centre, float Baseline, float Size, SKRect Box);

/// <summary>World → page: the back tee to the green runs straight up the page, fitted to the frame.</summary>
public sealed class HazardsBookLayout : IPlateProjection
{
    /// <summary>The drawing is planned in pen units, 200 to the inch: two to a page unit.</summary>
    internal const float Pen = 2;

    readonly Vec2 _tee, _up, _right;
    readonly double _u0;
    readonly float _centre, _base;

    /// <summary>Pen units per yard.</summary>
    public float PenPerYard { get; }

    public IReadOnlyList<HazardsBookWord> Words { get; internal set; } = [];

    internal HazardsBookLayout(HoleAnalysis a, double u0, float centre, float baseline, float penPerYard)
    {
        _tee = a.BackTee; _up = (a.Green - a.BackTee).Normalized(); _right = new Vec2(_up.Z, -_up.X);
        (_u0, _centre, _base, PenPerYard) = (u0, centre, baseline, penPerYard);
    }

    /// <summary>Yards right of the line from the back tee to the green, and along it.</summary>
    internal static (double U, double V) Yards(HoleAnalysis a, Vec2 w)
    {
        var up = (a.Green - a.BackTee).Normalized(); var d = w - a.BackTee;
        return ((d.X * up.Z - d.Z * up.X) / HoleAnalysis.Yard, (d.X * up.X + d.Z * up.Z) / HoleAnalysis.Yard);
    }

    internal SKPoint At(Vec2 w)
    {
        var d = w - _tee;
        double u = (d.X * _right.X + d.Z * _right.Z) / HoleAnalysis.Yard, v = (d.X * _up.X + d.Z * _up.Z) / HoleAnalysis.Yard;
        return new SKPoint(_centre + (float)((u - _u0) * PenPerYard), _base - (float)(v * PenPerYard));
    }

    internal Vec2 World(double x, double y) =>
        _tee + _right * (((x - _centre) / PenPerYard + _u0) * HoleAnalysis.Yard) + _up * ((_base - y) / PenPerYard * HoleAnalysis.Yard);

    public SKPoint Page(Vec2 w) { var p = At(w); return new SKPoint(p.X / Pen, p.Y / Pen); }
    public SKPoint Pixel(Vec2 w) { var p = At(w); return new SKPoint(p.X / Pen * PlateLayout.RasterScale, p.Y / Pen * PlateLayout.RasterScale); }
}
