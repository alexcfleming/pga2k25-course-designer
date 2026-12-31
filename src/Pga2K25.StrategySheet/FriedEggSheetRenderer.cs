using System.Globalization;
using Pga2K25.CourseFormat;
using Pga2K25.HoleIllustrations;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.StrategySheet;

/// <summary>
/// The Fried Egg strategy sheet: a hole sheet in ink on yellow paper, with the notes written beside what they speak of. A
/// ruled header, the Fried Egg plate on a yard grid with the ground's height along its foot, plan A and plan B as lines
/// with their landing shapes, short handwritten notes with curved arrows, small arrows where the ground falls, then the two
/// plans spelled out, a close-up of the green and room to write. The scratch player only (Power from the back tee).
/// Everything on it is read from the <see cref="StrategyStory"/> or the <see cref="HoleAnalysis"/>; none is typed in.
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
    const int MaxNotes = 6;
    const float NoteSize = 22, NoteLine = 20.5f;

    static readonly SKColor Paper = SKColor.Parse("#f8e9b3"), Ink = SKColor.Parse("#2a2820"), GridInk = SKColor.Parse("#6f6a3c"),
        Rust = SKColor.Parse("#9a3b1c"), Deep = SKColor.Parse("#23402f"), HeightInk = SKColor.Parse("#5d5836"), Muted = SKColor.Parse("#6b665e");
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The hole analysis at the Fried Egg plate's own scale (the same window the plate uses).</summary>
    public static HoleAnalysis Analyze(CourseModel course, Hole hole, IllustrationOptions o)
    {
        var layers = CourseLayers.From(course);
        var yardage = HoleIllustrationBuilder.YardageFor(o, o.Holes);
        var water = course.HasWater ? GreensBook.WaterTracer.Trace(course, yardage.Terrain) : null;
        return HoleIllustrationBuilder.Analyze(course, layers, hole, o, yardage, water);
    }

    // ───────────────────────── output ─────────────────────────

    public static void WritePdf(string path, StrategyStory s, HoleAnalysis a, IllustrationOptions o, string courseName)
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
        Draw(canvas, s, a, o, courseName, plate);
        doc.EndPage();
        doc.Close();
    }

    public static byte[] RenderPng(StrategyStory s, HoleAnalysis a, IllustrationOptions o, string courseName, float scale = 3)
    {
        using var renderer = new FriedEggPlateRenderer(o);
        using var plate = renderer.Render(a, o.Holes?.NameOf(a.Hole.Number));
        using var surface = SKSurface.Create(new SKImageInfo((int)(PageWidth * scale), (int)(PageHeight * scale)));
        surface.Canvas.Scale(scale);
        Draw(surface.Canvas, s, a, o, courseName, plate);
        using var img = surface.Snapshot();
        using var data = Pga2K25.GreensBook.PngFile.Encode(img);
        return data.ToArray();
    }

    /// <summary>Draws the whole sheet on a canvas in page units (1/100 in).</summary>
    public static SheetLayout Draw(SKCanvas canvas, StrategyStory s, HoleAnalysis a, IllustrationOptions o, string courseName, Plate plate)
    {
        var boxes = new List<(string, SKRect)>();
        using var ink = new SketchInk();
        canvas.Clear(Paper);
        var proj = (FriedEggPlateRenderer.LandscapeProjection)plate.Projection;
        SKPoint P(Vec2 w) { var p = proj.Page(w); return new SKPoint(p.X, p.Y + Lift); }
        float upy = (float)(proj.UnitsPerMetre * HoleAnalysis.Yard);
        using var rule = SketchInk.Stroke(Ink, 1.1f);
        void Text(string t, float x, float y, SKTypeface face, float size, SKTextAlign align, SKColor colour, float max = 640) => SketchInk.Text(canvas, t, x, y, size, face, colour, align, max);

        // Header: three ruled lines a side.
        float[] lines = [72, 108, 144];
        foreach (var y in lines) { canvas.DrawLine(60, y, 700, y, rule); canvas.DrawLine(800, y, 1440, y, rule); }
        Text(courseName, 690, lines[0] - 9, ink.SerifBold, 22, SKTextAlign.Right, Ink);
        if (o.Holes?.NameOf(a.Hole.Number) is { } name && !string.IsNullOrWhiteSpace(name)) Text(name.Trim(), 690, lines[1] - 9, ink.SerifItalic, 19, SKTextAlign.Right, Ink);
        string who = string.IsNullOrWhiteSpace(o.Credit) ? $"{o.Year}" : $"Designed by {o.Credit} · {o.Year}";
        Text(who, 690, lines[2] - 9, ink.Serif, 17, SKTextAlign.Right, Ink);
        Text($"Hole {a.Hole.Number}", 1430, lines[0] - 9, ink.SerifBold, 22, SKTextAlign.Right, Ink);
        Text($"Par {a.Hole.Par}" + (s.Calm ? "" : $"  ·  wind {s.Wind}"), 1430, lines[1] - 9, ink.Serif, 19, SKTextAlign.Right, Ink);
        Text(string.Join("  ·  ", a.TeeSets.OrderByDescending(t => t.Yards).Select(t => $"{t.Name} {t.Yards}")) + " yds", 1430, lines[2] - 9, ink.Serif, 17, SKTextAlign.Right, Ink);
        boxes.Add(("header", new SKRect(60, 40, 1440, 150)));

        // The art, lifted to sit in the grid.
        using (var paint = new SKPaint { IsAntialias = true })
            canvas.DrawImage(plate.Art, Grid, new SKSamplingOptions(SKFilterMode.Linear), paint);

        // The yard grid, fitted to the hole: 10-yd squares, 50-yd majors, measured from the back tee and the line of play.
        float x0 = P(a.BackTee).X, yMid = Grid.MidY;
        using (var minor = new SKPaint { IsAntialias = true, Color = GridInk.WithAlpha(38), Style = SKPaintStyle.Stroke, StrokeWidth = 0.5f })
        using (var major = new SKPaint { IsAntialias = true, Color = GridInk.WithAlpha(90), Style = SKPaintStyle.Stroke, StrokeWidth = 0.9f })
        {
            float step = 10 * upy;
            int kLo = (int)Math.Floor((Grid.Left - x0) / step), kHi = (int)Math.Ceiling((Grid.Right - x0) / step);
            for (int k = kLo; k <= kHi; k++) { float x = x0 + k * step; if (x >= Grid.Left && x <= Grid.Right) canvas.DrawLine(x, Grid.Top, x, Grid.Bottom, k % 5 == 0 ? major : minor); }
            int jLo = (int)Math.Floor((Grid.Top - yMid) / step), jHi = (int)Math.Ceiling((Grid.Bottom - yMid) / step);
            for (int j = jLo; j <= jHi; j++) { float y = yMid + j * step; if (y >= Grid.Top && y <= Grid.Bottom) canvas.DrawLine(Grid.Left, y, Grid.Right, y, j % 5 == 0 ? major : minor); }
            canvas.DrawRect(Grid, major);
        }
        int label = 50 * upy >= 70 ? 50 : 100;
        for (int yd = 0; x0 + yd * upy <= Grid.Right - 20; yd += label) Text($"{yd} yds", x0 + yd * upy, Grid.Top - 9, ink.Serif, 13, SKTextAlign.Center, Ink);
        boxes.Add(("grid", Grid));

        // The ground's height along the foot of the grid, feet from the back tee.
        float foot = Grid.Bottom - 9;
        var heights = s.Heights.Where(h => h.Yards % label == 0).ToList();
        if (heights.Count > 0) Text("ground from the tee", x0 + label * upy - 34, foot, ink.SerifItalic, 13, SKTextAlign.Right, HeightInk);
        foreach (var (yd, ft) in heights) Text(Math.Round(ft) == 0 ? "level" : $"{(ft > 0 ? "+" : "−")}{Math.Abs(ft):0} ft", x0 + yd * upy, foot, ink.SerifItalic, 13, SKTextAlign.Center, HeightInk);

        var room = new NotePlacer(Grid);
        room.Box(new SKRect(Grid.Left, Grid.Bottom - 26, Grid.Right, Grid.Bottom), 3);
        foreach (var f in a.Fairways.Where(f => !a.Foreign.Contains(f))) room.Shape(f.Select(P).ToList(), 0.7f);
        foreach (var b in a.Bunkers.Where(b => !a.Foreign.Contains(b))) room.Shape(b.Select(P).ToList(), 2, 6);
        if (a.GreenOutline is { } outline) room.Shape(outline.Select(P).ToList(), 4, 10);
        foreach (var v in a.Vegetation) room.Shape(v.Select(P).ToList(), 0.8f, 8);
        foreach (var t in a.TeeSets) room.Dot(P(t.Tee), 14, 2);

        // The plans: landing shapes, lines, then the lettered discs, which sit clear of each other.
        var power = s.Plans.Where(p => p.Letter is "A" or "B").ToList();
        SKColor Colour(string letter) => letter == "A" ? Rust : Deep;
        foreach (var p in power.AsEnumerable().Reverse())
        {
            if (p.Ring.Count < 3) continue;
            var ring = SketchInk.Soften(p.Ring.Select(P).ToList());
            using var path = SketchInk.Path(ring, true);
            using (var fill = SketchInk.Fill(Colour(p.Letter).WithAlpha(34))) canvas.DrawPath(path, fill);
            using (var edge = SketchInk.Stroke(Colour(p.Letter), 1.6f, 6, 5)) canvas.DrawPath(path, edge);
            room.Shape(ring, 0.8f);
        }
        var second = s.Second;
        foreach (var p in power.Where(p => p.Ring.Count >= 3).Reverse())
        {
            var (from, end) = (P(p.From), P(p.End));
            using (var line = SketchInk.Stroke(Colour(p.Letter), 2.4f)) canvas.DrawLine(from, end, line);
            room.Line(from, end, 14, 3);
            if (s.Par == 3) continue;
            var on = p.Letter == "A" && second is { Go: false } ? P(second.To) : P(a.Green);
            using (var line = SketchInk.Stroke(Colour(p.Letter), 1.4f, 2, 5)) canvas.DrawLine(end, on, line);
            room.Line(end, on, 10, 1.2f);
        }
        foreach (var arrow in s.Arrows) { var (f, t) = (P(arrow.From), P(arrow.To)); SketchInk.Arrow(canvas, f, t, Ink, 1.7f, 8); room.Line(f, t, 14, 1.6f); }
        var ends = power.Select(p => P(p.End)).ToList();
        if (ends.Count == 2) { var (u, v) = SketchInk.Apart(ends[0], ends[1], 29); ends = [u, v]; }
        for (int i = 0; i < power.Count; i++)
        {
            SketchInk.Disc(canvas, ends[i], power[i].Letter, 12.5f, ink.SerifBold, Paper, Colour(power[i].Letter), Colour(power[i].Letter), 2.2f);
            room.Dot(ends[i], 20, 5);
            boxes.Add(($"plan {power[i].Letter}", SKRect.Create(ends[i].X - 13, ends[i].Y - 13, 26, 26)));
        }

        // Seal, bottom right of the grid, if the course has one.
        if (o.Logos?.Get(LogoKind.Seal, LogoTone.Ink)?.Image is { } seal)
        {
            var at = new SKRect(Grid.Right - 62, Grid.Bottom - 84, Grid.Right - 8, Grid.Bottom - 30);
            GreensBook.CourseLogoArt.Draw(canvas, seal, at); room.Box(at, 5);
        }

        // The handwritten notes, each beside what it speaks of.
        var notes = room.Place(s.Notes, n => P(n.At), t => SketchInk.Measure(t, NoteSize, ink.Hand), NoteLine, MaxNotes);
        foreach (var n in notes)
        {
            SketchInk.Note(canvas, n, ink.Hand, NoteSize, NoteLine, Ink, Paper.WithAlpha(225), 5, 1.5f, 9, n.From.X > n.Box.MidX + 40 && n.From.X > n.Box.Right);
            boxes.Add(($"note {n.Kind}", n.Box));
        }

        // Below: the plans in words, ruled.
        float top = Grid.Bottom + 34;
        void Panel(float x, string letter, SKColor colour, string title, string aside, IReadOnlyList<string> rows)
        {
            SketchInk.Disc(canvas, new SKPoint(x + 14, top), letter, 13, ink.SerifBold, Paper, colour, colour, 2.2f);
            Text(title, x + 38, top + 6, ink.SerifBold, 19, SKTextAlign.Left, colour, 240);
            Text(aside, x + 400, top + 6, ink.SerifItalic, 14, SKTextAlign.Right, Ink, 150);
            for (int i = 0; i < 4; i++)
            {
                float y = top + 37 + i * 27;
                canvas.DrawLine(x, y + 7, x + 400, y + 7, rule);
                if (i < rows.Count) Text(rows[i], x + 4, y, ink.Hand, 22, SKTextAlign.Left, Ink, 392);
            }
            boxes.Add(($"panel {letter}", new SKRect(x, top - 16, x + 400, top + 37 + 3 * 27 + 8)));
        }
        static string Cost(StoryPlan p) => p.Letter == "A" ? "best score" : $"costs {p.Cost.ToString("0.00", Inv)} strokes";
        if (s.Plan("A") is { } planA) Panel(60, "A", Rust, planA.Title, s.Par == 3 ? "" : Cost(planA), planA.Lines);
        if (s.Plan("B") is { } planB) Panel(500, "B", Deep, planB.Title, s.Par == 3 ? "" : Cost(planB), planB.Lines);
        else if (second is not null) Panel(500, "2", Deep, second.Title, "from A", second.Lines);
        else if (s.Plan("N") is { } planN) Panel(500, "N", Deep, "Normal player", $"from {s.NormalTee}, {s.NormalYards} yds", planN.Lines);

        // Notes: room to write.
        Text("Notes", 60, 928, ink.SerifBold, 15, SKTextAlign.Left, Ink);
        using (var fine = SketchInk.Stroke(Ink, 0.9f)) foreach (float y in new[] { 934f, 960f }) canvas.DrawLine(120, y, 900, y, fine);

        // The green, play up the page.
        var inset = new SKRect(940, Grid.Bottom + 15, 1240, Grid.Bottom + 239);
        CloseUp(canvas, ink, s, a, inset);
        boxes.Add(("green", inset));
        Text("The green", 1258, top + 1, ink.SerifBold, 19, SKTextAlign.Left, Ink);
        // Written as large as it fits.
        float size = 21; var advice = new List<string>();
        for (; size >= 15; size -= 1)
        {
            advice = [.. SketchInk.Wrap(s.GreenSize, ink.Hand, size, 184), .. s.PinAdvice.SelectMany(p => (s.Par == 3 ? [] : new[] { "" }).Concat(SketchInk.Wrap(p, ink.Hand, size, 184)))];
            if ((s.Par > 3 || advice.Count == 1 + s.PinAdvice.Count) && advice.Sum(l => l == "" ? size * 0.55f : size * 0.98f) <= 196) break;
        }
        float ty = top + 27;
        foreach (var l in advice) { if (l == "") { ty += size * 0.55f; continue; } Text(l, 1258, ty, ink.Hand, size, SKTextAlign.Left, Ink); ty += size * 0.98f; }
        boxes.Add(("advice", new SKRect(1258, top - 16, 1442, ty)));

        Text($"Inspired by Fried Egg Golf and Meh Shots  ·  {Attribution.Text}", 1440, PageHeight - 12, ink.SerifItalic, 9, SKTextAlign.Right, Muted);
        return new SheetLayout(boxes);
    }

    static void CloseUp(SKCanvas canvas, SketchInk ink, StrategyStory s, HoleAnalysis a, SKRect box)
    {
        var map = new GreenCloseUp(a, box, 13);
        canvas.Save(); canvas.ClipRect(box);
        void Shapes(IEnumerable<IReadOnlyList<Vec2>> shapes, string fill, float width)
        {
            foreach (var shape in shapes.Where(x => x.Count >= 3))
            {
                using var path = SketchInk.Path(map.Map(shape), true);
                using (var f = SketchInk.Fill(SKColor.Parse(fill))) canvas.DrawPath(path, f);
                using (var e = SketchInk.Stroke(Ink, width)) canvas.DrawPath(path, e);
            }
        }
        Shapes(a.Rough, "#c0c489", 0.8f); Shapes(a.Fairways, "#a3a962", 1); Shapes(a.Water, "#9fb9b4", 1);
        if (a.GreenOutline is { } g) Shapes([g], "#c9d597", 1.6f);
        Shapes(a.Bunkers, "#e3a63b", 1.2f);
        foreach (var arrow in s.GreenFalls) SketchInk.Arrow(canvas, map.Map(arrow.From), map.Map(arrow.To), Ink, 1.6f, 7);
        if (s.WayIn is { } way) SketchInk.BigArrow(canvas, map.Map(way.From), map.Map(way.To), Deep, Paper, 1.4f, 8);
        foreach (var p in s.Pins) SketchInk.Disc(canvas, map.Map(p.At), p.Number.ToString(Inv), 9.5f, ink.SerifBold, Ink, Ink, Paper, 0.1f);
        canvas.Restore();
        using var frame = new SKPaint { IsAntialias = true, Color = GridInk.WithAlpha(150), Style = SKPaintStyle.Stroke, StrokeWidth = 0.9f };
        canvas.DrawRect(box, frame);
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
