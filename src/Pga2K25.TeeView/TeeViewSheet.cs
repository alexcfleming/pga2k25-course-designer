using Pga2K25.HoleSim;
using SkiaSharp;

namespace Pga2K25.TeeView;

/// <summary>The sheet's typeface and colours.</summary>
static class Lora
{
    public static readonly SKColor Cream = new(0xF4, 0xF1, 0xEA), Ink = new(0x1F, 0x1D, 0x1A), Gold = new(0xB0, 0x97, 0x66), Gray = new(0x6B, 0x66, 0x5E),
        Red = new(178, 52, 38), Amber = new(150, 105, 20), Green = new(38, 96, 62);
    static readonly SKFourByteTag Wght = SKFourByteTag.Parse("wght");
    static readonly Lazy<SKTypeface> Regular = new(() => Load("Lora[wght].ttf", 400)), Bold = new(() => Load("Lora[wght].ttf", 700)), Italic = new(() => Load("Lora-Italic[wght].ttf", 400));

    static SKTypeface Load(string file, float weight)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", "lora", file);
        if (!File.Exists(path) || SKTypeface.FromFile(path) is not { } face) return SKTypeface.Default;
        return face.VariationDesignParameters.Any(a => a.Tag == Wght) ? face.Clone([new SKFontVariationPositionCoordinate { Axis = Wght, Value = weight }]) ?? face : face;
    }

    public static SKFont Font(float size, bool bold = false, bool italic = false) => new((italic ? Italic : bold ? Bold : Regular).Value, size) { Subpixel = true };

    /// <summary>Centred text with the paper showing round it.</summary>
    public static void Halo(SKCanvas c, string s, float x, float y, SKFont f, SKColor colour, SKColor paper)
    {
        using var halo = new SKPaint { Color = paper, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 9, StrokeJoin = SKStrokeJoin.Round };
        using var ink = new SKPaint { Color = colour, IsAntialias = true };
        c.DrawText(s, x, y, SKTextAlign.Center, f, halo); c.DrawText(s, x, y, SKTextAlign.Center, f, ink);
    }
}

/// <summary>
/// The tee view check on one page: the pencil drawing, a line for each thing you want to see from the tee, a plan with the
/// sight lines, and what would open the view up.
/// </summary>
public static class TeeViewSheet
{
    const int Wide = 2600, Left = 100, PlanLeft = 1370, PlanWide = 1130;
    const string Credit = "Created using Alex Fleming's Course Designer Studio";

    /// <summary>The folder a course's tee views go in, and a hole's files in it.</summary>
    public static string FolderFor(string outputDir, string courseStem) => Path.Combine(outputDir, $"{courseStem} - Tee Views");
    public static string SheetPath(string folder, int hole, string? tee = null) => Path.Combine(folder, $"Hole_{hole:00} tee view{Suffix(tee)}.png");
    public static string PencilPath(string folder, int hole, string? tee = null) => Path.Combine(folder, $"Hole_{hole:00} tee sketch{Suffix(tee)}.png");
    internal static string Suffix(string? tee) => string.IsNullOrWhiteSpace(tee) ? "" : " (" + string.Concat(tee.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)) + ")";

    /// <summary>Writes the sheet and the drawing on its own; returns the sheet's path.</summary>
    public static string Write(TeeViewResult r, string folder, string? tee = null)
    {
        Directory.CreateDirectory(folder);
        using var pencil = TeeViewPencil.Draw(r, out double stretch); using var sheet = Render(r, pencil, stretch);
        Save(pencil, PencilPath(folder, r.Scene.Hole.Number, tee));
        string path = SheetPath(folder, r.Scene.Hole.Number, tee);
        Save(sheet, path);
        return path;

        static void Save(SKBitmap b, string path)
        {
            using var data = b.Encode(SKEncodedImageFormat.Png, 100); using var f = File.Create(path);
            data.SaveTo(f);
        }
    }

    public static SKBitmap Render(TeeViewResult r, SKBitmap pencil, double stretch)
    {
        // Laid out twice: once to find how tall the page is, then for real.
        int height = 4000;
        using (var probe = new SKBitmap(1, 1)) using (var c = new SKCanvas(probe)) height = Page(c, r, null, stretch, height);
        var page = new SKBitmap(Wide, height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using (var c = new SKCanvas(page)) { c.Clear(Lora.Cream); Page(c, r, pencil, stretch, height); }
        return page;
    }

    /// <summary>What to call a tee, shortest first: its name from the Holes card, else its place among the tees; null on a hole with one tee.</summary>
    public static string? TeeText(int index, int count, IReadOnlyList<string>? names = null)
    {
        if (count < 2) return null;
        if (names is not null && index < names.Count) return names[index].EndsWith("tee", StringComparison.OrdinalIgnoreCase) ? names[index] : names[index] + " tee";
        return index == count - 1 ? "back tee" : index == 0 ? "front tee" : $"tee {index + 1} of {count}";
    }

    static int Page(SKCanvas c, TeeViewResult r, SKBitmap? pencil, double stretch, int height)
    {
        var s = r.Scene; var m = s.Hole;
        using var ink = new SKPaint { Color = Lora.Ink, IsAntialias = true }; using var gray = new SKPaint { Color = Lora.Gray, IsAntialias = true };
        using var title = Lora.Font(64, bold: true); using var sub = Lora.Font(31); using var bold = Lora.Font(31, bold: true); using var head = Lora.Font(33, bold: true);
        using var text = Lora.Font(27); using var note = Lora.Font(27, italic: true); using var small = Lora.Font(26, italic: true); using var foot = Lora.Font(26);

        string name = $"{m.CourseName}, hole {m.Number}";
        float room = Wide - 2 * Left, size = title.MeasureText("View from the tee: " + name);
        if (size > room) title.Size *= room / size;
        c.DrawText("View from the tee: " + name, 90, 124, title, ink);
        string where = $"{(int)Math.Round(m.Frame.ToFrame(m.Green).Along)} yards straight to the green, par {m.Par}{(s.TeeText is { } from ? $", from the {from}" : "")}, "
            + (s.FromSketch ? "as sketched, on the ground in the course file." : "as built in the course file.")
            + $" Camera {s.CameraFeet:0.#} ft up and {s.BackYards * 3:0.#} ft behind the marker.";
        float y = Wrap(c, where, 90, 180, Wide - 180, sub, gray);
        using (var rule = new SKPaint { Color = Lora.Gold, StrokeWidth = 4 }) c.DrawLine(90, y - 14, Wide - 90, y - 14, rule);
        y += 16;
        if (pencil is not null) c.DrawBitmap(pencil, Left, y);
        using (var edge = new SKPaint { Color = Lora.Gray, Style = SKPaintStyle.Stroke, StrokeWidth = 2 }) c.DrawRect(Left, y, TeeViewPencil.Width - 1, TeeViewPencil.Height - 1, edge);
        y += TeeViewPencil.Height + 46;
        c.DrawText($"Red and dashed means hidden from the tee. {(stretch > 1 ? $"Heights are stretched {stretch:0.#} times so the far green can be read." : "Heights are true to scale.")}", Left, y, note, gray);
        y += 62;

        // ── what shows ──
        float top = y, row = y;
        float valueAt = Left + Math.Max(190, r.Rows.Max(x => bold.MeasureText(x.Name)) + 28), textAt = valueAt + Math.Max(170, r.Rows.Max(x => bold.MeasureText(x.Value)) + 32);
        using var hair = new SKPaint { Color = new SKColor(214, 207, 192), StrokeWidth = 1 };
        foreach (var line in r.Rows)
        {
            c.DrawText(line.Name, Left, row, bold, ink);
            using (var colour = new SKPaint { Color = line.Verdict switch { Verdict.Seen => Lora.Green, Verdict.Partly => Lora.Amber, _ => Lora.Red }, IsAntialias = true })
                c.DrawText(line.Value, valueAt, row, bold, colour);
            float end = Wrap(c, line.Text, textAt, row, 1290 - textAt, text, ink);
            row = Math.Max(row + 42, end) + 16;
            c.DrawLine(Left, row - 36, 1290, row - 36, hair);
        }

        // ── the plan, and the ways to open it up ──
        bool blocked = r.Flags.Concat(r.Letters).Any(t => t.Verdict != Verdict.Seen);
        c.DrawText(blocked ? "Where the view is blocked" : "Sight lines from above", PlanLeft, top, head, ink);
        float side = top + 24 + Plan(c, r, top + 24) + 62;
        c.DrawText("What would open it up", PlanLeft, side, head, ink);
        side += 50;
        using var dot = new SKPaint { Color = Lora.Gold, IsAntialias = true };
        foreach (string fix in r.Fixes.Count > 0 ? r.Fixes : ["Nothing needs opening up: every flag" + (r.Letters.Count > 0 ? " and marked position" : "") + " shows."])
        {
            c.DrawCircle(PlanLeft + 9, side - 9, 5, dot);
            side = Wrap(c, fix, PlanLeft + 32, side, PlanWide - 32, text, ink) + 8;
        }

        // ── the small print ──
        float bottom = Math.Max(row, side) + 46;
        string print = (s.PinsPlaced ? r.Letters.Count > 0 ? "Pins and lettered positions were placed by hand. " : "Pins were placed by hand. "
                : "Pins are the course file's" + (r.Letters.Count > 0 ? "; the lettered positions were placed by hand. " : ". "))
            + "Two figures come from two readings of the ground, neither checked in the game. The camera's place is an estimate. Trees count as solid from the ground up"
            + (s.DrawnTrees.Count > 0 ? $", and trees on the sketch are assumed {s.TreeFeet:0} ft tall" : "") + ". Bushes and grasses are left out.";
        bottom = Wrap(c, print, 90, bottom, Wide - 180, small, gray);
        c.DrawText(Credit, 90, bottom + 6, foot, gray);
        return (int)bottom + 56;
    }

    /// <summary>Text in lines no wider than <paramref name="width"/>; returns where the next line would go.</summary>
    internal static float Wrap(SKCanvas c, string s, float x, float y, float width, SKFont f, SKPaint paint)
    {
        string line = "";
        foreach (string word in s.Split(' '))
        {
            if (line != "" && f.MeasureText(line + " " + word) > width) { c.DrawText(line, x, y, f, paint); y += f.Size * 1.35f; line = word; }
            else line = line == "" ? word : line + " " + word;
        }
        c.DrawText(line, x, y, f, paint);
        return y + f.Size * 1.35f;
    }

    /// <summary>The hole from above, played left to right, with a line to each target: green while it is clear, red and dashed past what hides it. Returns its height.</summary>
    static float Plan(SKCanvas c, TeeViewResult r, float top)
    {
        var s = r.Scene; var cam = s.CameraFor(default).At;
        var keep = r.Flags.Concat(r.Letters).Select(t => t.Target.At).Append(default).Append(s.Hole.GreenFrame).Concat(s.Hole.Route)
            .Concat(s.Hazards.Where(h => h.Kind == Seen.Bunker).Select(h => h.Middle)).ToList();
        double a0 = -16, a1 = s.Hole.GreenFrame.Along + 26, l0 = Math.Max(s.LatMin, keep.Min(p => p.Lat) - 42), l1 = Math.Min(s.LatMin + s.Width / TeeScene.Fine, keep.Max(p => p.Lat) + 42);
        double k = Math.Min(PlanWide / (a1 - a0), 470 / (l1 - l0));
        float h = (float)((l1 - l0) * k);
        SKPoint At(FramePoint p) => new((float)(PlanLeft + (p.Along - a0) * k), (float)(top + (p.Lat - l0) * k));

        c.Save();
        c.ClipRect(new SKRect(PlanLeft, top, (float)(PlanLeft + (a1 - a0) * k), top + h));
        foreach (var (kind, colour) in new[] { (Seen.Water, new SKColor(170, 200, 220)), (Seen.Fairway, new SKColor(190, 212, 160)), (Seen.Green, new SKColor(96, 166, 118)), (Seen.Bunker, new SKColor(232, 204, 140)) })
        {
            using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
            foreach (var ring in Contour.Trace(s.Width, s.Height, (x, y) => s[y * s.Width + x] == kind))
                if (ring.Count > 24) b.AddPoly(ring.Select(p => At(new FramePoint(s.LatMin + p.X / (double)TeeScene.Fine, s.AlongMin + p.Y / (double)TeeScene.Fine))).ToArray(), true);
            Fill(b, colour);
        }
        var leaf = new SKColor(128, 150, 112);
        foreach (var patch in s.DrawnTrees) { using var b = new SKPathBuilder(); b.AddPoly(patch.Select(At).ToArray(), true); Fill(b, leaf); }
        using (var tree = new SKPaint { Color = leaf.WithAlpha(190), IsAntialias = true })
            foreach (var t in s.PlantedTrees) c.DrawCircle(At(t.At), (float)(t.RadiusYards * k), tree);
        if (s.DrawnTee is { } tee) { using var b = new SKPathBuilder(); b.AddPoly(tee.Select(At).ToArray(), true); Fill(b, new SKColor(222, 226, 206)); }

        using var small = Lora.Font(24); using var big = Lora.Font(34, bold: true); using var word = Lora.Font(25, italic: true);
        var taken = new List<SKPoint>();
        foreach (var t in r.Flags.Concat(r.Letters))
        {
            bool seen = t.SeenIn(TeeScene.Drawn); var colour = seen ? Lora.Green : Lora.Red;
            var d = t.Target.At - cam; var from = At(default); var to = At(t.Target.At);
            using var pen = new SKPaint { Color = Lora.Green, StrokeWidth = 3, IsAntialias = true };
            if (seen) c.DrawLine(from, to, pen);
            else
            {
                var x = t.Sights[TeeScene.Drawn]; bool trees = x.TreesHide >= x.GroundHides;
                var stop = At(cam + d * ((trees ? x.TreesFrom : x.GroundAt) / d.Length));
                c.DrawLine(from, stop, pen); TeeViewPencil.Dashed(c, [stop, to], Lora.Red, 3, 10, 8);
            }
            using var spot = new SKPaint { Color = colour, IsAntialias = true };
            c.DrawCircle(to, 5, spot);
            bool letter = t.HeightFt == 0; var place = letter ? new SKPoint(to.X + 4, to.Y + 38) : new SKPoint(to.X + 15, to.Y - 7);
            if (taken.Any(q => SKPoint.Distance(q, place) < 20)) place = new SKPoint(to.X + 15, to.Y + 24);
            taken.Add(place); Lora.Halo(c, t.Target.Name, place.X, place.Y, letter ? big : small, colour, Lora.Cream);
        }
        using (var here = new SKPaint { Color = Lora.Ink, IsAntialias = true }) c.DrawCircle(At(default), 7, here);
        c.Restore();
        var teeAt = At(default); Lora.Halo(c, "tee", teeAt.X, teeAt.Y + 56, word, Lora.Ink, Lora.Cream);
        return h;

        void Fill(SKPathBuilder b, SKColor colour)
        {
            using var path = b.Detach(); using var fill = new SKPaint { Color = colour, IsAntialias = true }; using var edge = new SKPaint { Color = Lora.Gray, Style = SKPaintStyle.Stroke, StrokeWidth = 1, IsAntialias = true };
            c.DrawPath(path, fill); c.DrawPath(path, edge);
        }
    }
}

/// <summary>The whole job, for Studio and the command line.</summary>
public static class TeeViews
{
    /// <summary>
    /// Checks a hole's view and writes its sheet and drawing. Uses the hole's sketch when <paramref name="sketchFolder"/> has
    /// one, otherwise the hole as built. Returns the result and the sheet's path.
    /// </summary>
    public static (TeeViewResult Result, string Sheet) Build(CourseFormat.CourseModel course, System.Text.Json.Nodes.JsonObject? description, int hole,
        string sketchFolder, TeeViewFile settings, string folder, int? teeIndex = null, IReadOnlyList<string>? teeNames = null)
    {
        var water = HoleModelBuilder.TraceWater(course);
        var m = HoleModelBuilder.Build(course, description, hole, new HoleModelOptions { TeeIndex = teeIndex, Water = water });
        var r = TeeViewCheck.Run(new TeeScene(course, m, SketchedHole.Load(sketchFolder, hole), settings, water) { TeeText = TeeViewSheet.TeeText(m.TeeIndex, m.Tees.Count, teeNames) });
        return (r, TeeViewSheet.Write(r, folder, r.Scene.TeeText));
    }
}
