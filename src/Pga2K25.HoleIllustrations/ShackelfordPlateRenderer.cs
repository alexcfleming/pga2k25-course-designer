using System.Globalization;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.HoleIllustrations;

/// <summary>
/// The Shackelford look, inspired by Geoff Shackelford's Grounds for Golf, illustrated by Gil Hanse: a sheet of graph paper with
/// the hole inked up it on 10-yard squares, a contour plan of its green on 10-foot squares, and the hole's key points
/// highlighted on the ground and explained in the empty squares. The squares print as large as the hole lets them; the
/// green plan sits above a par 3 and beside a longer hole. The drawing is a raster at 300 dpi; the words are vectors.
/// </summary>
public sealed class ShackelfordPlateRenderer : IPlateRenderer
{
    public const string StyleCredit = "Style inspired by Geoff Shackelford's Grounds for Golf, illustrated by Gil Hanse";

    /// <summary>The page: 11 × 17 in, in units of 1/100 in.</summary>
    public const float PageW = 1100, PageH = 1700;

    /// <summary>The most the grid may cover (page units).</summary>
    public static readonly SKRect GridZone = new(78, 150, 1060, 1600);

    const float R = PlateLayout.RasterScale;

    internal static readonly SKColor Paper = SKColor.Parse("#f8f8f4"), Ink = SKColor.Parse("#1f1d1a"), Grey = SKColor.Parse("#6b665e"),
        Rule = SKColor.Parse("#c3cccb"), HeavyRule = SKColor.Parse("#93a19f");

    /// <summary>The highlighter's colour, which tells the par.</summary>
    public static SKColor Highlight(int par) => SKColor.Parse(par <= 3 ? "#5CC09E" : par == 4 ? "#E06A3A" : "#A8A2E0");

    readonly IllustrationOptions _o;
    readonly ShackelfordFonts _fonts;

    public ShackelfordPlateRenderer(IllustrationOptions options, IProgress<string>? log = null)
    {
        _o = options;
        _fonts = new ShackelfordFonts(log);
    }

    public SKSize PageSize => new(PageW, PageH);

    public void Dispose() => _fonts.Dispose();

    public Plate Render(HoleAnalysis a, string? holeName = null, WasteShapes? waste = null)
    {
        var marks = _o.KeyPoints.TryGetValue(a.Hole.Number, out var placed) ? placed : [];
        using var sheet = new ShackelfordSheet(a, waste ?? WasteShapes.None, marks, _fonts, _o.SeedOffset);
        var art = sheet.Draw();
        return new Plate
        {
            Analysis = a, Projection = sheet.Layout, RulerTop = (int)Math.Round(sheet.Layout.Length), UnitsPerYard = sheet.Layout.Square / 10, HoleName = holeName,
            Art = SKImage.FromBitmap(art),
            Darkness = (x, y) => { var c = art.GetPixel(x, y); return 1 - (c.Red + c.Green + c.Blue) / (3f * 255); },
        };
    }

    /// <summary>What William Watson's symbols mean, on a sheet that shows them.</summary>
    static string Watson(ShackelfordLayout layout) => (layout.Hollows.Count > 0, layout.Swale is not null) switch
    {
        (true, true) => "Ticks round a hollow point into it. A double line on the green is a swale. Both after William Watson's symbols.",
        (true, false) => "Ticks round a hollow point into it, after William Watson's symbol.",
        (false, true) => "A double line on the green is a swale, after William Watson's symbol.",
        _ => "",
    };

    public void DrawPage(SKCanvas canvas, string courseName, Plate plate)
    {
        var a = plate.Analysis;
        var layout = (ShackelfordLayout)plate.Projection;
        canvas.Clear(Paper);
        canvas.DrawImage(plate.Art, new SKRect(0, 0, PageW, PageH), new SKSamplingOptions(SKFilterMode.Linear));
        foreach (var w in layout.Words) _fonts.Draw(canvas, w);

        void Say(float x, float y, string text, float size, Lettering face = Lettering.Regular, SKTextAlign align = SKTextAlign.Left, bool grey = false, float fit = 0)
        {
            float width = _fonts.Width(text, size, face);
            if (fit > 0 && width > fit) size *= fit / width;
            _fonts.Draw(canvas, new Word(x, y, text, size, face, align, grey, false));
        }

        // Title: the hole's number and name, or the number alone when it has no name.
        var (left, right) = (GridZone.Left, layout.Grid.Right);
        string number = a.Hole.Number.ToString(CultureInfo.InvariantCulture);
        Say(left - 2, 112, number, 76, Lettering.Semibold);
        float x = left + _fonts.Width(number, 76, Lettering.Semibold) + 12;
        float course = Math.Min(330, _fonts.Width(courseName, 22, Lettering.Italic));
        Say(x, 88, string.IsNullOrWhiteSpace(plate.HoleName) ? $"Hole {number}" : plate.HoleName.Trim(), 40, Lettering.Medium, fit: right - course - 24 - x);
        var tees = a.TeeSets.Reverse().ToList();
        string yards = tees.Count == 0 ? $"{a.LengthYards} yards"
            : string.Join(", ", tees.Take(4).Select((t, i) => i == 0 ? $"{t.Yards} yards from {t.Name}" : $"{t.Yards} from {t.Name}"));
        Say(x + 1, 114, $"Par {a.Hole.Par}, {yards}", 17, fit: right - 150 - x);
        Say(right, 88, courseName, 22, Lettering.Italic, SKTextAlign.Right, fit: 330);
        Say(right, 114, "Hole squares 10 yds", 15, align: SKTextAlign.Right, grey: true);

        string symbols = Watson(layout); bool more = symbols != "";
        Say(left, more ? 1617 : 1622, "Yards read straight up the page from the back tee; heights are feet from that tee. Form lines every 3 ft; banks are drawn as rows of short strokes.", 12.5f, grey: true, fit: right - left);
        Say(left, more ? 1632 : 1639, a.Hole.Par <= 3 ? "\"On\" is yards from the front edge along the line of play."
            : "Upright numbers across the fairway are yards to the middle of the green. Italic numbers by a bunker are the carry from the back tee.", 12.5f, grey: true, fit: right - left);
        if (more) Say(left, 1647, symbols, 12.5f, grey: true, fit: right - left);
        string credit = string.IsNullOrWhiteSpace(_o.Credit) ? "" : $"Designed by {_o.Credit.Trim()}, {_o.Year}.  ";
        float note = _fonts.Width(Attribution.Text, 13, Lettering.Italic);
        Say(left, 1664, credit + StyleCredit, 13, Lettering.Italic, fit: right - left - note - 20);
        Say(right, 1664, Attribution.Text, 13, Lettering.Italic, SKTextAlign.Right);
    }
}

/// <summary>The sheet's faces: Lora in four cuts for what is printed, Architects Daughter for what is written on the ground.</summary>
public enum Lettering { Regular, Medium, Semibold, Bold, Italic, SemiboldItalic, Hand }

/// <summary>A line of lettering on the page, in page units.</summary>
/// <param name="Halo">Paper behind the letters, so ruled lines and ink don't run through them.</param>
public sealed record Word(float X, float Y, string Text, float Size, Lettering Face = Lettering.Regular, SKTextAlign Align = SKTextAlign.Left, bool IsGrey = false, bool Halo = true);

sealed class ShackelfordFonts : IDisposable
{
    readonly Dictionary<Lettering, SKTypeface> _faces = [];

    public ShackelfordFonts(IProgress<string>? log)
    {
        foreach (var (face, file, weight) in new[]
        {
            (Lettering.Regular, "Lora[wght].ttf", 400), (Lettering.Medium, "Lora[wght].ttf", 500), (Lettering.Semibold, "Lora[wght].ttf", 600), (Lettering.Bold, "Lora[wght].ttf", 700),
            (Lettering.Italic, "Lora-Italic[wght].ttf", 400), (Lettering.SemiboldItalic, "Lora-Italic[wght].ttf", 600),
        })
            _faces[face] = Load("lora", file, "Georgia", weight, log);
        _faces[Lettering.Hand] = Load("sketches", "ArchitectsDaughter-Regular.ttf", "Segoe Print", 0, log);
    }

    static SKTypeface Load(string folder, string file, string fallback, int weight, IProgress<string>? log)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", folder, file);
        if (File.Exists(path) && SKTypeface.FromFile(path) is { } face)
        {
            return weight == 0 ? face : ScorecardMapRenderer.Weight(face, weight) ?? face;
        }
        log?.Report($"Hole illustrations: {file} isn't bundled; lettering the Shackelford sheets in {fallback}.");
        return SKTypeface.FromFamilyName(fallback);
    }

    SKFont Font(float size, Lettering face) => new(_faces[face], size) { Subpixel = true };

    public float Width(string text, float size, Lettering face) { using var f = Font(size, face); return f.MeasureText(text) + Apart(text, face, size).Sum(); }

    /// <summary>Room added after each letter: the written face runs its digits together, so an 11 read as a single stroke.</summary>
    static float[] Apart(string text, Lettering face, float size) =>
        text.Select((c, i) => face == Lettering.Hand && char.IsDigit(c) && i + 1 < text.Length && char.IsDigit(text[i + 1]) ? size * 0.2f : 0).ToArray();

    public void Draw(SKCanvas canvas, Word w)
    {
        using var font = Font(w.Size, w.Face);
        if (w.Halo)
        {
            using var halo = InkLines.Stroke(ShackelfordPlateRenderer.Paper, 5);
            Text(halo);
        }
        using var ink = InkLines.Fill(w.IsGrey ? ShackelfordPlateRenderer.Grey : ShackelfordPlateRenderer.Ink);
        Text(ink);

        void Text(SKPaint paint)
        {
            var apart = Apart(w.Text, w.Face, w.Size);
            if (apart.Sum() == 0) { canvas.DrawText(w.Text, w.X, w.Y, w.Align, font, paint); return; }
            float x = w.X - (w.Align == SKTextAlign.Left ? 0 : Width(w.Text, w.Size, w.Face) * (w.Align == SKTextAlign.Center ? 0.5f : 1));
            for (int i = 0; i < w.Text.Length; i++) { string c = w.Text[i].ToString(); canvas.DrawText(c, x, w.Y, SKTextAlign.Left, font, paint); x += font.MeasureText(c) + apart[i]; }
        }
    }

    public void Dispose() { foreach (var f in _faces.Values.Distinct()) f.Dispose(); }
}
