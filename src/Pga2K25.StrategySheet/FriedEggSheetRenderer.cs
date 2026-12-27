using System.Globalization;
using Pga2K25.CourseFormat;
using Pga2K25.HoleIllustrations;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.StrategySheet;

/// <summary>One numbered note on the Fried Egg strategy sheet: its text and, when it has one, where its disc goes.</summary>
public sealed record SheetNote(int Number, string Kind, string Text, Vec2? Anchor);

/// <summary>
/// 6.4.0, the Fried Egg strategy sheet: an alternate, quieter strategy sheet in the look of a hand-drawn hole sheet. A
/// ruled header (course, hole name, designer; hole, par, yards per tee set), the Fried Egg plate drawn on a yard grid
/// fitted to the hole, spot heights, the scratch player's line, and four or five numbered notes keyed to discs on the
/// drawing, then a ruled Notes area to write on. One player only: Power from the back tee, called Scratch. Every figure
/// in a note is read from <see cref="StrategySheetData"/> or the <see cref="HoleAnalysis"/>; none is typed in.
/// </summary>
public static class FriedEggSheetRenderer
{
    public const string ProductName = "Fried Egg Strategy Sheet";
    public const float PageWidth = FriedEggPlateRenderer.PageWidth, PageHeight = FriedEggPlateRenderer.PageHeight;
    const float PointsPerUnit = 0.72f;
    /// <summary>The plate's art is drawn this far up the page from where the plate puts it, to make room for the notes.</summary>
    const float Lift = -52;
    public static readonly SKRect Grid = new(FriedEggPlateRenderer.ArtZone.Left, FriedEggPlateRenderer.ArtZone.Top + Lift,
        FriedEggPlateRenderer.ArtZone.Right, FriedEggPlateRenderer.ArtZone.Bottom + Lift);
    const int MaxNotes = 5;

    static readonly SKColor Paper = SKColor.Parse("#f8e9b3"), Ink = SKColor.Parse("#2a2820"), GridInk = SKColor.Parse("#6f6a3c"),
        Disc = SKColor.Parse("#7a3a1c"), Muted = SKColor.Parse("#6b665e");
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The hole analysis at the Fried Egg plate's own scale (the same window the plate uses).</summary>
    public static HoleAnalysis Analyze(CourseModel course, Hole hole, IllustrationOptions o)
    {
        var layers = CourseLayers.From(course);
        var yardage = HoleIllustrationBuilder.YardageFor(o, o.Holes);
        var water = course.HasWater ? GreensBook.WaterTracer.Trace(course, yardage.Terrain) : null;
        return HoleIllustrationBuilder.Analyze(course, layers, hole, o, yardage, water);
    }

    /// <summary>The numbered notes, in print order: tees, the scratch line, the biggest decisions, the green.</summary>
    public static IReadOnlyList<SheetNote> Notes(StrategySheetData d, HoleAnalysis a)
    {
        var notes = new List<(string Kind, string Text, Vec2? At)>();
        var scratch = d.Power;

        // Tees: the spread of the tee sets, and how the back tee sits against the scratch landing.
        var tees = a.TeeSets.OrderBy(t => t.Yards).ToList();
        string teeText = tees.Count > 1
            ? $"Tees {tees[0].Yards}–{tees[^1].Yards} yds, {tees.Count} sets spread over {tees[^1].Yards - tees[0].Yards} yds."
            : $"One tee, {a.LengthYards} yds.";
        var land = scratch.World(scratch.Landing);
        if (a.Field is { } field && tees.Count > 0)
        {
            // A par 3 is measured against the green; longer holes against where the scratch drive finishes.
            var against = a.Hole.Par == 3 ? a.Green : land;
            double atFt = (field.Sample(against) - a.GreenHeightMetres) / HoleAnalysis.Foot, rise = tees[^1].ElevationFt - atFt;
            string what = a.Hole.Par == 3 ? "green" : "scratch landing";
            if (Math.Abs(rise) >= 2)
                teeText += $" The back tee is {Math.Abs(rise):0} ft {(rise > 0 ? "above" : "below")} the {what}.";
        }
        notes.Add(("tees", teeText, a.BackTee));

        // The scratch line: where the best tee shot finishes, and how far that leaves.
        double toGreen = (a.Green - land).Length / HoleAnalysis.Yard;
        if (a.Hole.Par > 3)
            notes.Add(("line", $"Scratch line: {Sentence(scratch.BestText)} Lands about {scratch.LandingYards:0} yds out, {toGreen:0} to the green centre.", land));

        // The biggest decisions for the scratch player (or the hole), by strokes at stake.
        var greenGuard = d.Decisions.FirstOrDefault(x => x.Kind == DecisionKind.GreenGuard);
        // A par 3 has no fairway to choose a side of: only what guards the green counts there.
        foreach (var dec in d.Decisions.Where(x => x.Player is null || x.Player == scratch.Id).Where(x => x != greenGuard)
                     .Where(x => a.Hole.Par > 3 || x.Kind == DecisionKind.GreenGuard)
                     .OrderByDescending(x => x.Stake).Take(MaxNotes - 2 - (a.Hole.Par > 3 ? 1 : 0)))
            notes.Add((dec.Kind.ToString(), $"{Scratchify(dec.Text, scratch.Name)} Worth {dec.Stake.ToString("0.00", Inv)} strokes.", dec.Anchor));
        if (notes.Count == (a.Hole.Par > 3 ? 2 : 1) && d.NoDecision is { } none) notes.Add(("none", Sentence(none), null));

        // The pin where the angle in matters most (one the green note doesn't already speak for).
        var guarded = greenGuard is null ? null : d.Pins.FirstOrDefault(x => greenGuard.Text.StartsWith($"Pin {x.Number} ", StringComparison.Ordinal));
        if (d.Pins.Where(x => x.AngleMatters && x != guarded).MaxBy(x => x.WrongSideCost ?? x.Spread) is { } pin && notes.Count < MaxNotes - 1)
            notes.Add(("pin", $"Pin {pin.Number} ({pin.Name.ToLowerInvariant()}): {Sentence(pin.Direction)} {Sentence(pin.WrongSide)}".TrimEnd(), pin.World));

        // The green: its depth, then the costliest wrong side if there is one.
        string greenText = $"Green {a.GreenDepthYards} yds deep, front {a.GreenFrontYards} and back {a.GreenBackYards} from the back tee.";
        if (greenGuard is not null) greenText += $" {greenGuard.Text} Worth {greenGuard.Stake.ToString("0.00", Inv)} strokes.";
        notes.Add(("green", greenText, a.Green));

        return notes.Take(MaxNotes).Select((n, i) => new SheetNote(i + 1, n.Kind, n.Text, n.At)).ToList();
    }

    static string Sentence(string s) { s = s.Trim(); return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..] + (s.EndsWith('.') ? "" : "."); }

    static string Scratchify(string text, string powerName) =>
        Sentence(text.StartsWith(powerName + " ", StringComparison.Ordinal) ? "Scratch " + text[(powerName.Length + 1)..] : text);

    // ───────────────────────── output ─────────────────────────

    public static void WritePdf(string path, StrategySheetData d, HoleAnalysis a, IllustrationOptions o, string courseName)
    {
        using var renderer = new FriedEggPlateRenderer(o);
        using var plate = renderer.Render(a, o.Holes?.NameOf(a.Hole.Number));
        using var stream = File.Create(path);
        using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
        {
            Title = $"{courseName} — {ProductName} — Hole {a.Hole.Number}", Author = o.Credit, Creator = "PGA 2K25 Course Designer", RasterDpi = 300, EncodingQuality = 100,
        });
        var canvas = doc.BeginPage(PageWidth * PointsPerUnit, PageHeight * PointsPerUnit);
        canvas.Scale(PointsPerUnit);
        Draw(canvas, d, a, o, courseName, plate);
        doc.EndPage();
        doc.Close();
    }

    public static byte[] RenderPng(StrategySheetData d, HoleAnalysis a, IllustrationOptions o, string courseName, float scale = 3)
    {
        using var renderer = new FriedEggPlateRenderer(o);
        using var plate = renderer.Render(a, o.Holes?.NameOf(a.Hole.Number));
        using var surface = SKSurface.Create(new SKImageInfo((int)(PageWidth * scale), (int)(PageHeight * scale)));
        surface.Canvas.Scale(scale);
        Draw(surface.Canvas, d, a, o, courseName, plate);
        using var img = surface.Snapshot();
        using var data = Pga2K25.GreensBook.PngFile.Encode(img);
        return data.ToArray();
    }

    sealed class Faces : IDisposable
    {
        public readonly SKTypeface Regular, Bold, Italic;
        public Faces()
        {
            string dir = Path.Combine(AppContext.BaseDirectory, "fonts", "lora");
            SKTypeface? Load(string file, float weight)
            {
                string f = Path.Combine(dir, file);
                if (!File.Exists(f)) return null;
                var face = SKTypeface.FromFile(f);
                const uint Wght = ('w' << 24) | ('g' << 16) | ('h' << 8) | 't';
                if (face is null || !face.VariationDesignParameters.Any(x => x.Tag == Wght)) return face;
                var set = face.Clone([new SKFontVariationPositionCoordinate { Axis = Wght, Value = weight }]);
                if (set is null) return face;
                face.Dispose();
                return set;
            }
            Regular = Load("Lora[wght].ttf", 400) ?? SKTypeface.FromFamilyName("Georgia");
            Bold = Load("Lora[wght].ttf", 700) ?? SKTypeface.FromFamilyName("Georgia", SKFontStyle.Bold);
            Italic = Load("Lora-Italic[wght].ttf", 400) ?? SKTypeface.FromFamilyName("Georgia", SKFontStyle.Italic);
        }
        public void Dispose() { Regular.Dispose(); Bold.Dispose(); Italic.Dispose(); }
    }

    /// <summary>Draws the whole sheet on a canvas in page units (1/100 in).</summary>
    public static SheetLayout Draw(SKCanvas canvas, StrategySheetData d, HoleAnalysis a, IllustrationOptions o, string courseName, Plate plate)
    {
        var boxes = new List<(string, SKRect)>();
        using var faces = new Faces();
        canvas.Clear(Paper);
        var proj = (FriedEggPlateRenderer.LandscapeProjection)plate.Projection;
        SKPoint P(Vec2 w) { var p = proj.Page(w); return new SKPoint(p.X, p.Y + Lift); }
        float upy = (float)(proj.UnitsPerMetre * HoleAnalysis.Yard);

        using var ink = new SKPaint { IsAntialias = true, Color = Ink };
        using var muted = new SKPaint { IsAntialias = true, Color = Muted };
        using var rule = new SKPaint { IsAntialias = true, Color = Ink, Style = SKPaintStyle.Stroke, StrokeWidth = 1.1f };
        void Text(string t, float x, float y, SKTypeface face, float size, SKTextAlign align, SKPaint paint, float max = 640)
        {
            using var f = new SKFont(face, size) { Subpixel = true };
            float w = f.MeasureText(t);
            if (w > max) f.Size = size * max / w;
            canvas.DrawText(t, x, y, align, f, paint);
        }

        // Header: three ruled lines a side.
        float[] lines = [72, 108, 144];
        foreach (var y in lines) { canvas.DrawLine(60, y, 700, y, rule); canvas.DrawLine(800, y, 1440, y, rule); }
        Text(courseName, 690, lines[0] - 9, faces.Bold, 22, SKTextAlign.Right, ink);
        if (o.Holes?.NameOf(a.Hole.Number) is { } name && !string.IsNullOrWhiteSpace(name)) Text(name.Trim(), 690, lines[1] - 9, faces.Italic, 19, SKTextAlign.Right, ink);
        string who = string.IsNullOrWhiteSpace(o.Credit) ? $"{o.Year}" : $"Designed by {o.Credit} · {o.Year}";
        Text(who, 690, lines[2] - 9, faces.Regular, 17, SKTextAlign.Right, ink);
        Text($"Hole {a.Hole.Number}", 1430, lines[0] - 9, faces.Bold, 22, SKTextAlign.Right, ink);
        Text($"Par {a.Hole.Par}", 1430, lines[1] - 9, faces.Regular, 19, SKTextAlign.Right, ink);
        Text(string.Join("  ·  ", a.TeeSets.OrderByDescending(t => t.Yards).Select(t => $"{t.Name} {t.Yards}")) + " yds", 1430, lines[2] - 9, faces.Regular, 17, SKTextAlign.Right, ink);
        boxes.Add(("header", new SKRect(60, 40, 1440, 150)));

        // The art, lifted to sit in the grid.
        using (var paint = new SKPaint { IsAntialias = true })
            canvas.DrawImage(plate.Art, Grid, new SKSamplingOptions(SKFilterMode.Linear), paint);

        // The yard grid, fitted to the hole: 10-yd squares, 50-yd majors, measured from the back tee and the line of play.
        float x0 = P(a.BackTee).X, yMid = Grid.MidY;
        using (var minor = new SKPaint { IsAntialias = true, Color = GridInk.WithAlpha(48), Style = SKPaintStyle.Stroke, StrokeWidth = 0.5f })
        using (var major = new SKPaint { IsAntialias = true, Color = GridInk.WithAlpha(110), Style = SKPaintStyle.Stroke, StrokeWidth = 0.9f })
        {
            float step = 10 * upy;
            int kLo = (int)Math.Floor((Grid.Left - x0) / step), kHi = (int)Math.Ceiling((Grid.Right - x0) / step);
            for (int k = kLo; k <= kHi; k++) { float x = x0 + k * step; if (x >= Grid.Left && x <= Grid.Right) canvas.DrawLine(x, Grid.Top, x, Grid.Bottom, k % 5 == 0 ? major : minor); }
            int jLo = (int)Math.Floor((Grid.Top - yMid) / step), jHi = (int)Math.Ceiling((Grid.Bottom - yMid) / step);
            for (int j = jLo; j <= jHi; j++) { float y = yMid + j * step; if (y >= Grid.Top && y <= Grid.Bottom) canvas.DrawLine(Grid.Left, y, Grid.Right, y, j % 5 == 0 ? major : minor); }
            canvas.DrawRect(Grid, major);
            int label = 50 * upy >= 70 ? 50 : 100;
            for (int yd = 0; x0 + yd * upy <= Grid.Right - 20; yd += label)
                Text($"{yd} yds", x0 + yd * upy, Grid.Top - 9, faces.Regular, 13, SKTextAlign.Center, ink);
        }
        boxes.Add(("grid", Grid));

        // Spot heights: feet from the back tee along the line of play.
        var backFt = a.TeeSets.Count > 0 ? a.TeeSets[^1].ElevationFt : 0;
        foreach (var s in a.Spots)
        {
            var p = P(s.Point);
            if (!Grid.Contains(p)) continue;
            using (var tick = new SKPaint { IsAntialias = true, Color = Ink.WithAlpha(150), Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f })
                canvas.DrawLine(p.X, p.Y + 3, p.X, p.Y + 8, tick);
            double ft = s.Feet - backFt;
            Text($"{(ft >= 0 ? "+" : "−")}{Math.Abs(ft):0} ft", p.X, p.Y + 20, faces.Italic, 13, SKTextAlign.Center, ink);
        }

        // The scratch line: back tee → landing → green, dashed, with the landing marked.
        var scratch = d.Power;
        var landing = P(scratch.World(scratch.Landing));
        using (var dash = new SKPaint { IsAntialias = true, Color = Ink.WithAlpha(200), Style = SKPaintStyle.Stroke, StrokeWidth = 1.3f, PathEffect = SKPathEffect.CreateDash([7, 5], 0) })
        using (var line = new SKPath())
        {
            line.MoveTo(P(a.BackTee));
            if (a.Hole.Par > 3) line.LineTo(landing);
            line.LineTo(P(a.Green));
            canvas.DrawPath(line, dash);
        }
        if (a.Hole.Par > 3)
        {
            using var dot = new SKPaint { IsAntialias = true, Color = Ink };
            canvas.DrawCircle(landing, 3.2f, dot);
        }

        // Numbered discs on the drawing.
        var notes = Notes(d, a);
        var placed = new List<SKRect>();
        using (var fill = new SKPaint { IsAntialias = true, Color = Paper })
        using (var edge = new SKPaint { IsAntialias = true, Color = Disc, Style = SKPaintStyle.Stroke, StrokeWidth = 2f })
        using (var num = new SKPaint { IsAntialias = true, Color = Disc })
            foreach (var n in notes)
            {
                if (n.Anchor is not { } at) continue;
                var p = P(at);
                var c = new SKPoint(Math.Clamp(p.X, Grid.Left + 18, Grid.Right - 18), Math.Clamp(p.Y - 24, Grid.Top + 18, Grid.Bottom - 18));
                for (int tries = 0; tries < 8 && placed.Any(r => r.IntersectsWith(SKRect.Create(c.X - 14, c.Y - 14, 28, 28))); tries++) c.Y -= 30;
                var box = SKRect.Create(c.X - 14, c.Y - 14, 28, 28);
                placed.Add(box);
                canvas.DrawCircle(c, 13, fill);
                canvas.DrawCircle(c, 13, edge);
                Text(n.Number.ToString(Inv), c.X, c.Y + 5.5f, faces.Bold, 16, SKTextAlign.Center, num);
                boxes.Add(($"disc {n.Number}", box));
            }

        // Seal, bottom right of the grid, if the course has one.
        if (o.Logos?.Get(LogoKind.Seal, LogoTone.Ink)?.Image is { } seal)
            GreensBook.CourseLogoArt.Draw(canvas, seal, new SKRect(Grid.Right - 62, Grid.Bottom - 62, Grid.Right - 8, Grid.Bottom - 8));

        // The numbered notes, ruled, in two columns.
        float top = Grid.Bottom + 34, lh = 27, colW = 650;
        float[] cols = [60, 790];
        using var noteFont = new SKFont(faces.Regular, 14.5f) { Subpixel = true };
        const int RowsPerCol = 4;
        // Flow the notes down the left column, then the right; a long set steps the type down until it fits.
        List<(string Text, int Col, int Row)> Flow()
        {
            var flowed = new List<(string, int, int)>();
            int col = 0, row = 0;
            foreach (var n in notes)
            {
                var wrapped = Wrap($"{n.Number} · {n.Text}", noteFont, colW - 16);
                if (row + wrapped.Count > RowsPerCol && col == 0) { col = 1; row = 0; }
                foreach (var (l, i) in wrapped.Select((l, i) => (l, i))) flowed.Add((i == 0 ? l : "     " + l, col, row++));
            }
            return flowed;
        }
        var rows = Flow();
        while (rows.Any(x => x.Row >= RowsPerCol) && noteFont.Size > 11) { noteFont.Size -= 0.5f; rows = Flow(); }
        for (int c = 0; c < 2; c++)
            for (int r = 0; r < RowsPerCol; r++) canvas.DrawLine(cols[c], top + r * lh + 6, cols[c] + colW, top + r * lh + 6, rule);
        foreach (var (t, c, r) in rows.Where(x => x.Row < RowsPerCol)) canvas.DrawText(t, cols[c] + 8, top + r * lh, SKTextAlign.Left, noteFont, ink);
        boxes.Add(("notes", new SKRect(60, top - 18, 1440, top + RowsPerCol * lh)));

        // The Notes area: ruled lines to write on.
        float notesTop = top + RowsPerCol * lh + 22;
        Text("Notes:", 60, notesTop, faces.Bold, 15, SKTextAlign.Left, ink);
        for (float y = notesTop + 6; y <= PageHeight - 30; y += 26) canvas.DrawLine(120, y, 1440, y, rule);

        Text($"{FriedEggPlateRenderer.StyleCredit}  ·  {Attribution.Text}", 1440, PageHeight - 12, faces.Italic, 9, SKTextAlign.Right, muted);
        return new SheetLayout(boxes);
    }

    /// <summary>Greedy word wrap at a width in page units.</summary>
    public static List<string> Wrap(string text, SKFont font, float width)
    {
        var lines = new List<string>();
        var line = "";
        foreach (var w in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var t = line.Length == 0 ? w : line + " " + w;
            if (font.MeasureText(t) > width && line.Length > 0) { lines.Add(line); line = w; } else line = t;
        }
        if (line.Length > 0) lines.Add(line);
        return lines;
    }
}
