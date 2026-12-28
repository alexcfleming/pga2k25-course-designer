using System.Text.Json.Nodes;
using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using SkiaSharp;

namespace Pga2K25.TeeView;

/// <summary>One hole's view on the sheet of all of them. <paramref name="From"/> is empty from the tee, else the key position stood at.</summary>
public sealed record HoleView(int Number, string Name, int Yards, string From, TeeViewResult Result) : IDisposable
{
    /// <summary>Green showing at best this much counts as nearly hidden.</summary>
    public const double NearlyHidden = 0.12;

    /// <summary>The pencil drawing, at the size the sheet uses it.</summary>
    public SKBitmap? Picture { get; init; }

    int Flags => Result.Flags.Count(f => f.Verdict == Verdict.Seen);

    /// <summary>"4 of 4 flags, 42 to 60% of the green".</summary>
    public string Shows => (Result.Flags.Count == 0 ? "No flags placed" : $"{Flags} of {Result.Flags.Count} flags")
        + ", " + (Result.Green?.ToString() switch { null => "no green built yet", "none" => "no green", "all" => "all of the green", var g => $"{g} of the green" });

    /// <summary>What you would want to see and can't, in a few words; empty when nothing is hidden outright.</summary>
    public string Hidden
    {
        get
        {
            var parts = new List<string>();
            if (Flags < Result.Flags.Count) parts.Add(Flags == 0 ? "no flag shows" : $"{Flags} of {Result.Flags.Count} flags {(Flags == 1 ? "shows" : "show")}");
            if (Result.Green is { } g && g.High < NearlyHidden + 0.005) parts.Add(g.High < 0.005 ? "green hidden" : "green nearly hidden");
            int sand = Result.Hazards.Count(h => h.Piece.Kind == Seen.Bunker && h.Share.Verdict == Verdict.Hidden);
            if (sand > 0) parts.Add($"{sand} bunker{(sand == 1 ? "" : "s")} hidden");
            string all = string.Join(", ", parts);
            return all.Length == 0 ? "" : char.ToUpperInvariant(all[0]) + all[1..];
        }
    }

    public void Dispose() => Picture?.Dispose();
}

/// <summary>Every hole's view from one tee, and on holes with key positions marked, the view from each of those as well.</summary>
/// <param name="TeeText">What the tee is called, or null when the holes have one tee each.</param>
/// <param name="Marked">Hole by hole: the view from the tee again, then from each marked position.</param>
public sealed record AllViews(string CourseName, string? TeeText, TeeViewFile Settings, IReadOnlyList<HoleView> Holes, IReadOnlyList<HoleView> Marked) : IDisposable
{
    /// <summary>
    /// Looks at every hole. <paramref name="fromBack"/> counts tees from the back one, so 0 is each hole's back tee; a hole
    /// with fewer tees is seen from its front one. Reports each hole's number as its view is done.
    /// </summary>
    public static AllViews Look(CourseModel course, JsonObject? description, string sketchFolder, TeeViewFile settings, int fromBack = 0,
        IReadOnlyList<string>? teeNames = null, Func<int, string?>? holeName = null, IProgress<int>? progress = null, CancellationToken stop = default)
    {
        var water = HoleModelBuilder.TraceWater(course);
        var holes = new List<HoleView>(); var marked = new List<HoleView>();
        var order = course.Holes.OrderBy(h => h.Number).ToList();
        try
        {
            foreach (var h in order)
            {
                var sketch = SketchedHole.Load(sketchFolder, h.Number);
                var tee = See(h, new HoleModelOptions { Water = water, TeeIndex = Math.Max(0, h.Tees.Count - 1 - fromBack) }, sketch, settings, "");
                holes.Add(tee);
                var letters = settings.On(h.Number).Where(m => !m.IsPin).ToList();
                if (letters.Count == 0) continue;
                marked.Add(tee);
                // From out there only the green matters: the other letters would clutter the drawing.
                var pins = settings with { Marks = settings.Marks.Where(m => m.IsPin).ToList() };
                foreach (var m in letters) marked.Add(See(h, new HoleModelOptions { Water = water, StandAt = m.At }, sketch, pins, m.Name));
            }
        }
        catch { foreach (var v in holes.Concat(marked)) v.Dispose(); throw; }
        int most = order.Count == 0 ? 0 : order.Max(h => h.Tees.Count);
        return new AllViews(course.Name, TeeViewSheet.TeeText(Math.Max(0, most - 1 - fromBack), most, teeNames), settings, holes, marked);

        HoleView See(Hole h, HoleModelOptions options, SketchedHole? sketch, TeeViewFile set, string from)
        {
            stop.ThrowIfCancellationRequested();
            var m = HoleModelBuilder.Build(course, description, h.Number, options);
            var r = TeeViewCheck.Run(new TeeScene(course, m, sketch, set, water), fixes: false);
            using var drawn = TeeViewPencil.Draw(r, out _);
            var small = drawn.Resize(new SKImageInfo(AllViewsSheet.PictureWide, AllViewsSheet.PictureHigh), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            progress?.Report(h.Number);
            return new HoleView(h.Number, holeName?.Invoke(h.Number) ?? "", from == "" ? m.Tee.Yards : (int)Math.Round(m.GreenFrame.Along), from, r) { Picture = small };
        }
    }

    public void Dispose() { foreach (var v in Holes.Concat(Marked)) v.Dispose(); }
}

/// <summary>All the views on one cream sheet, three across: a red edge where something you would want to see is hidden.</summary>
public static class AllViewsSheet
{
    const string Credit = "Created using Alex Fleming's Course Designer Studio";
    static readonly SKColor Warn = new(0xA3, 0x34, 0x1C), Card = new(0xFB, 0xF9, 0xF4), Edge = new(0xD5, 0xCC, 0xB8), Soft = new(0x4B, 0x46, 0x3E);
    // Laid out in points at two pixels each.
    const float Scale = 2, Wide = 1600, Margin = 40, Gap = 18, CardWide = (Wide - 2 * Margin - 2 * Gap) / 3, PictureTall = CardWide * TeeViewPencil.Height / TeeViewPencil.Width;
    internal const int PictureWide = (int)(CardWide * Scale), PictureHigh = (int)(PictureTall * Scale);

    public static string PathFor(string folder, string? tee) => Path.Combine(folder, $"All holes tee view{TeeViewSheet.Suffix(tee)}.png");

    /// <summary>Writes the sheet to the course's Tee Views folder; returns its path.</summary>
    public static string Write(AllViews all, string folder)
    {
        Directory.CreateDirectory(folder);
        string path = PathFor(folder, all.TeeText);
        using var sheet = Render(all); using var data = sheet.Encode(SKEncodedImageFormat.Png, 100); using var f = File.Create(path);
        data.SaveTo(f);
        return path;
    }

    public static SKBitmap Render(AllViews all)
    {
        float height;
        using (var probe = new SKBitmap(1, 1)) using (var c = new SKCanvas(probe)) height = Page(c, all);
        var page = new SKBitmap((int)(Wide * Scale), (int)(height * Scale), SKColorType.Rgba8888, SKAlphaType.Opaque);
        using (var c = new SKCanvas(page)) { c.Clear(Lora.Cream); c.Scale(Scale); Page(c, all); }
        return page;
    }

    static float Page(SKCanvas c, AllViews all)
    {
        using var ink = Fill(Lora.Ink); using var soft = Fill(Soft); using var gray = Fill(Lora.Gray);
        using var title = Lora.Font(38, bold: true); using var sub = Lora.Font(19); using var head = Lora.Font(25, bold: true); using var foot = Lora.Font(15.5f); using var credit = Lora.Font(15, italic: true);
        string name = $"{all.CourseName}: every view from the tee";
        float room = Wide - 2 * Margin;
        if (title.MeasureText(name) is var w && w > room) title.Size *= room / w;
        c.DrawText(name, Margin, 66, title, ink);
        int bad = all.Holes.Count(h => h.Hidden != "");
        string intro = $"{(all.Holes.Count == 18 ? "All 18 holes" : all.Holes.Count == 1 ? "The hole" : $"All {all.Holes.Count} holes")}{(all.TeeText is { } t ? $" from the {t}" : "")}. "
            + (bad == 0 ? "Nothing you would want to see is hidden outright." : $"{(bad == 1 ? "A red edge marks the one hole" : $"Red edges mark the {bad} holes")} where something you would want to see is hidden.");
        float y = TeeViewSheet.Wrap(c, intro, Margin, 104, room, sub, soft) + 4;
        y = Cards(c, all.Holes, y, h => (null, h.Shows, h.Hidden));

        if (all.Marked.Count > 0)
        {
            using (var rule = new SKPaint { Color = Lora.Gold, StrokeWidth = 1 }) c.DrawLine(Margin, y + 16, Wide - Margin, y + 16, rule);
            c.DrawText("The same view from the marked positions", Margin, y + 58, head, ink);
            y += 76;
            foreach (var hole in all.Marked.GroupBy(v => v.Number))
                y = Cards(c, hole.ToList(), y, v => (v.From == "" ? $"Hole {v.Number} from the tee, {v.Yards} yds" : $"Hole {v.Number} from {v.From}, {v.Yards} yds to the green", v.Shows, v.Hidden));
        }

        using (var rule = new SKPaint { Color = Lora.Gold, StrokeWidth = 1 }) c.DrawLine(Margin, y + 10, Wide - Margin, y + 10, rule);
        bool drawnTrees = all.Holes.Any(h => h.Result.Scene.DrawnTrees.Count > 0);
        y = TeeViewSheet.Wrap(c, $"A red edge means a flag or bunker is hidden, or {HoleView.NearlyHidden * 100:0}% of the green or less shows. The camera, {all.Settings.CameraFeet:0.#} ft up and {all.Settings.BackFeet:0.#} ft behind the marker, "
            + "is an estimate, and none of this is checked in the game. Two figures come from two readings of the ground. Trees count as solid from the ground up"
            + (drawnTrees ? $", and trees on a sketch are assumed {all.Settings.TreeFeet:0} ft tall" : "") + $". Heights are drawn up to {TeeViewPencil.MostStretch:0.#} times their size.", Margin, y + 36, room, foot, soft);
        c.DrawText(Credit, Margin, y + 6, credit, gray);
        return y + 32;
    }

    /// <summary>The views as cards, three to a row; returns the bottom of the last row.</summary>
    static float Cards(SKCanvas c, IReadOnlyList<HoleView> views, float y, Func<HoleView, (string? Title, string Shows, string Hidden)> words)
    {
        using var ink = Fill(Lora.Ink); using var gray = Fill(Lora.Gray); using var warn = Fill(Warn); using var paper = Fill(Card);
        using var name = Lora.Font(19); using var bold = Lora.Font(19, bold: true); using var yards = Lora.Font(16, italic: true); using var text = Lora.Font(16); using var strong = Lora.Font(16, bold: true);
        const float tall = PictureTall + 92;
        for (int i = 0; i < views.Count; i++)
        {
            var v = views[i]; var (title, shows, hidden) = words(v);
            float x = Margin + i % 3 * (CardWide + Gap), top = y + i / 3 * (tall + Gap);
            using var box = new SKRoundRect(new SKRect(x, top, x + CardWide, top + tall), 4);
            c.DrawRoundRect(box, paper);
            if (v.Picture is { } p) { using var image = SKImage.FromBitmap(p); c.DrawImage(image, new SKRect(x, top, x + CardWide, top + PictureTall), new SKSamplingOptions(SKFilterMode.Linear)); }
            float at = x + 13, line = top + PictureTall + 26;
            if (title is not null) c.DrawText(title, at, line, bold, ink);
            else
            {
                string far = $"{v.Yards} yds"; float end = x + CardWide - 13;
                c.DrawText(v.Number.ToString(), at, line, bold, ink); c.DrawText(far, end, line, SKTextAlign.Right, yards, ink);
                float from = at + bold.MeasureText(v.Number.ToString()) + 6;
                c.DrawText(Fit(v.Name, name, end - yards.MeasureText(far) - 12 - from), from, line, name, ink);
            }
            c.DrawText(shows, at, line + 25, text, ink);
            if (hidden == "") c.DrawText("Nothing hidden outright", at, line + 49, text, gray);
            else
            {
                using (var mark = new SKPathBuilder()) { mark.AddPoly([new(at, line + 48), new(at + 11, line + 48), new(at + 5.5f, line + 38)], true); using var tri = mark.Detach(); c.DrawPath(tri, warn); }
                c.DrawText(Fit(hidden, strong, CardWide - 45), at + 17, line + 49, strong, warn);
            }
            using var edge = new SKPaint { Color = hidden == "" ? Edge : Warn, Style = SKPaintStyle.Stroke, StrokeWidth = hidden == "" ? 1 : 2, IsAntialias = true };
            c.DrawRoundRect(box, edge);
        }
        return y + (views.Count + 2) / 3 * (tall + Gap);
    }

    static string Fit(string s, SKFont f, float width)
    {
        if (f.MeasureText(s) <= width) return s;
        while (s.Length > 1 && f.MeasureText(s + "…") > width) s = s[..^1].TrimEnd();
        return s + "…";
    }

    static SKPaint Fill(SKColor colour) => new() { Color = colour, IsAntialias = true };
}
