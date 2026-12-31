using System.Globalization;
using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.StrategySheet;

/// <summary>Where the sheet put things, for the collision test: each box with what it is.</summary>
public sealed record SheetLayout(IReadOnlyList<(string Kind, SKRect Box)> Boxes);

/// <summary>
/// The strategy card: Letter landscape at 100 units/in. The yardage map turned so play runs left to right, with plan A,
/// plan B and the Normal player's line, their landing shapes and short notes; under it every tee shot compared as bars,
/// the green with its run-offs and best way in, and what each direction in costs each pin. Every mark is read from the
/// <see cref="StrategyStory"/> or the <see cref="HoleAnalysis"/>; nothing is typed in.
/// </summary>
public static partial class StrategySheetRenderer
{
    public const float PageWidth = 1100, PageHeight = 850;   // 11 × 8.5 in at 100 units/in
    const float Margin = 40, PointsPerUnit = 0.72f;
    public static readonly SKRect MapRect = new(Margin, 92, PageWidth - Margin, 438);
    const float FooterTop = 778;
    /// <summary>The page aspect to analyse the hole with (play right: the map's height over its width).</summary>
    public static double MapAspect => MapRect.Height / MapRect.Width;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static readonly SKColor Paper = SKColor.Parse("#ffffff"), Ink = SKColor.Parse("#23302a"), Muted = SKColor.Parse("#5f635c");
    static readonly SKColor Gold = SKColor.Parse("#b07d2b"), DeepGreen = SKColor.Parse("#23402f"), CardEdge = SKColor.Parse("#d9d4c7");
    static readonly SKColor GreenFill = SKColor.Parse("#86b46e"), GreenEdge = SKColor.Parse("#5d8a49"), BunkerFill = SKColor.Parse("#f3ead3"),
        BunkerEdge = SKColor.Parse("#d9c79b"), WaterFill = SKColor.Parse("#d5e6ee"), ZoneTint = SKColor.Parse("#3c7d6a"), Warn = SKColor.Parse("#9a3b1c");
    static readonly SKColor PlanA = SKColor.Parse("#a8481f"), PlanB = DeepGreen, PlanN = SKColor.Parse("#5a5f8a");
    /// <summary>The bars, in the order of <see cref="StrategyStory.Lies"/>: neighbours stay apart for colour-blind readers.</summary>
    static readonly SKColor[] LieColours = [.. new[] { "#8cbf5a", "#3c7a46", "#dba540", "#84560c", "#3f8fd0", "#b03a2a" }.Select(SKColor.Parse)];
    static SKColor Contrast(SKColor c) => 0.299 * c.Red + 0.587 * c.Green + 0.114 * c.Blue > 140 ? Ink : Paper;

    static SKColor PlanColour(string letter) => letter switch { "A" => PlanA, "B" => PlanB, _ => PlanN };

    /// <summary>Band colours step in lightness as well as hue, so the arc reads in grayscale too.</summary>
    public static SKColor BandColour(LineBand b) => b switch
    {
        LineBand.Best => SKColor.Parse("#23402f"), LineBand.Good => SKColor.Parse("#6f9a5a"), LineBand.Questionable => SKColor.Parse("#d4a640"),
        LineBand.Costly => SKColor.Parse("#c06a32"), _ => SKColor.Parse("#7a3a1c"),
    };

    // 9 pt is 12.5 units at 100 units/in: nothing but the credit is smaller.
    const float Small = 12.5f, Body = 13.5f;

    sealed class Faces : IDisposable
    {
        public readonly SKTypeface Regular, Bold, Heavy;
        public Faces()
        {
            string fonts = Path.Combine(AppContext.BaseDirectory, "fonts", "archivo");
            SKTypeface? Bundled(string file) => File.Exists(Path.Combine(fonts, file)) ? SKTypeface.FromFile(Path.Combine(fonts, file)) : null;
            string family = new[] { "Archivo", "Segoe UI", "Arial" }
                .FirstOrDefault(f => string.Equals(SKTypeface.FromFamilyName(f)?.FamilyName, f, StringComparison.OrdinalIgnoreCase)) ?? SKTypeface.Default.FamilyName;
            Regular = Bundled("Archivo-Regular.ttf") ?? SKTypeface.FromFamilyName(family, SKFontStyle.Normal);
            Bold = Bundled("Archivo-Bold.ttf") ?? SKTypeface.FromFamilyName(family, SKFontStyle.Bold);
            Heavy = Bundled("Archivo-ExtraBold.ttf") ?? SKTypeface.FromFamilyName(family, new SKFontStyle(SKFontStyleWeight.ExtraBold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright));
        }
        public void Dispose() { Regular.Dispose(); Bold.Dispose(); Heavy.Dispose(); }
    }

    public static void WritePdf(string path, StrategyStory s, HoleAnalysis a, YardageOptions o, DateTime when)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var stream = File.Create(path);
        using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
        {
            Title = $"{s.Course} — Hole {s.Hole} strategy card", Creator = "PGA 2K25 Course Designer", Subject = $"Hole {s.Hole}, {s.Wind}",
            RasterDpi = 300, EncodingQuality = 100, Creation = when, Modified = when,
        });
        var canvas = doc.BeginPage(PageWidth * PointsPerUnit, PageHeight * PointsPerUnit);
        canvas.Scale(PointsPerUnit);
        Draw(canvas, s, a, o);
        doc.EndPage();
        doc.Close();
    }

    public static byte[] RenderPng(StrategyStory s, HoleAnalysis a, YardageOptions o, float scale = 3)
    {
        using var surface = SKSurface.Create(new SKImageInfo((int)(PageWidth * scale), (int)(PageHeight * scale)));
        surface.Canvas.Scale(scale);
        Draw(surface.Canvas, s, a, o);
        using var image = surface.Snapshot();
        using var data = Pga2K25.GreensBook.PngFile.Encode(image);
        return data.ToArray();
    }

    public static SheetLayout Draw(SKCanvas canvas, StrategyStory s, HoleAnalysis a, YardageOptions o)
    {
        using var f = new Faces();
        var boxes = new List<(string, SKRect)>();
        canvas.Clear(Paper);
        boxes.Add(("header", Header(canvas, f, s, o)));
        boxes.Add(("map", MapRect));
        boxes.AddRange(Map(canvas, f, s, a, o));
        boxes.Add(("shots", Shots(canvas, f, s)));
        boxes.Add(("green", Green(canvas, f, s, a)));
        boxes.Add(("coming in", ComingIn(canvas, f, s)));
        boxes.Add(("footer", Footer(canvas, f, s)));
        return new SheetLayout(boxes);
    }

    static SKRect Header(SKCanvas canvas, Faces f, StrategyStory s, YardageOptions o)
    {
        using (var rule = Stroke(Gold, 2.2f)) canvas.DrawLine(Margin, 38, PageWidth - Margin, 38, rule);
        string name = string.Join(" ", s.Course.ToUpperInvariant().Select(c => c.ToString())).Replace("   ", "  ");
        SketchInk.Text(canvas, name, Margin, 63, 19, f.Heavy, DeepGreen, max: 600);
        string hole = o.Holes?.NameOf(s.Hole) is { } n ? $"Hole {s.Hole}  ·  {n}" : $"Hole {s.Hole}";
        SketchInk.Text(canvas, $"{hole}  ·  Par {s.Par}  ·  {s.Yards} yds" + (s.Calm ? "  ·  calm" : ""), Margin, 82, Body, f.Bold, Ink, max: 600);
        float right = PageWidth - Margin;
        if (s.Estimates) Text(canvas, "Some settings are estimates: not yet confirmed in the game", right, 82, Small, f.Regular, Warn, SKTextAlign.Right);
        if (!s.Calm)
        {
            string wind = $"Wind: {s.Wind}"; float w = Measure(wind, 16, f.Heavy) + 20;
            var r = new SKRect(right - w, 43, right, 67);
            using (var fill = Fill(SKColor.Parse("#e6efe2"))) canvas.DrawRoundRect(r, 12, 12, fill);
            Text(canvas, wind, r.MidX, 60.5f, 16, f.Heavy, DeepGreen, SKTextAlign.Center);
        }
        return new SKRect(Margin, 36, right, 88);
    }

    static List<(string, SKRect)> Map(SKCanvas canvas, Faces f, StrategyStory s, HoleAnalysis a, YardageOptions o)
    {
        var boxes = new List<(string, SKRect)>();
        var proj = YardageMapLayer.Draw(canvas, a, MapRect, MapOrientation.PlayRight, o,
            new MapLayerOptions { SpotHeights = false, TeeArcs = false, TeeNames = false, Padding = 1.04 });
        SKPoint P(Vec2 w) => proj.Map(w);
        List<SKPoint> Ps(IEnumerable<Vec2> w) => w.Select(P).ToList();
        canvas.Save();
        canvas.ClipRect(MapRect);
        var room = new NotePlacer(MapRect);
        room.Box(new SKRect(MapRect.Left, MapRect.Top, MapRect.Right, MapRect.Top + 20), 2);   // the distances along the top
        foreach (var shape in a.Fairways) room.Shape(Ps(shape), 0.6f);
        foreach (var shape in a.Bunkers) room.Shape(Ps(shape), 2, 6);
        if (a.GreenOutline is { } outline) room.Shape(Ps(outline), 4, 10);
        foreach (var at in a.BunkerLabels.Select(l => l.Point).Concat(a.Widths.Select(w => w.Centre)).Concat(a.AimPoints.Select(x => x.Point))) room.Dot(P(at), 22, 3);

        // Fairway that plays easier for some pins, tinted.
        foreach (var z in s.Zones)
        {
            using var b = new SKPathBuilder();
            foreach (var q in z.Squares.Where(q => q.Count >= 3)) { b.MoveTo(P(q[0])); foreach (var c in q.Skip(1)) b.LineTo(P(c)); b.Close(); }
            using var path = b.Detach(); path.FillType = SKPathFillType.Winding;
            using var fill = Fill(ZoneTint.WithAlpha(56));
            canvas.DrawPath(path, fill);
        }

        foreach (var p in s.Plans.Reverse())
        {
            if (p.Ring.Count < 3) continue;
            var ring = SketchInk.Soften(Ps(p.Ring)); var c = PlanColour(p.Letter);
            using var path = SketchInk.Path(ring, true);
            using (var fill = Fill(c.WithAlpha(30))) canvas.DrawPath(path, fill);
            using (var edge = SketchInk.Stroke(c, 1.4f, 5, 4)) canvas.DrawPath(path, edge);
            room.Shape(ring, 0.8f);
        }
        foreach (var p in s.Plans.Reverse().Where(p => p.Ring.Count >= 3))
        {
            var (from, end) = (P(p.From), P(p.End));
            using (var under = SketchInk.Stroke(Paper.WithAlpha(150), 5)) canvas.DrawLine(from, end, under);
            using (var line = p.Letter == "N" ? SketchInk.Stroke(PlanColour("N"), 2.4f, 8, 6) : SketchInk.Stroke(PlanColour(p.Letter), 3)) canvas.DrawLine(from, end, line);
            room.Line(from, end, 14, 3);
            using (var dot = Fill(Paper)) canvas.DrawCircle(from, 4.2f, dot);
            using (var ring = Stroke(Ink, 1.6f)) canvas.DrawCircle(from, 4.2f, ring);
            room.Dot(from, 12, 3);
        }
        if (s.Second is { } second)
        {
            var (from, to) = (P(second.From), P(second.To));
            using (var line = SketchInk.Stroke(PlanA, 1.8f, 2, 5)) canvas.DrawLine(from, to, line);
            room.Line(from, to, 10, 1.5f);
        }
        foreach (var arrow in s.Arrows) { var (u, v) = (P(arrow.From), P(arrow.To)); SketchInk.Arrow(canvas, u, v, Ink, 1.5f, 6.5f); room.Line(u, v, 14, 1.6f); }
        foreach (var pin in s.Pins) using (var dot = Fill(Ink)) canvas.DrawCircle(P(pin.At), 3, dot);
        var discs = new List<SKPoint>();
        foreach (var p in s.Plans)
        {
            // A keeps its place; the others step aside until they are clear.
            var at = P(p.End);
            for (int k = 0; k < 4; k++) foreach (var q in discs) at = SketchInk.Apart(q, at, 25) is var (_, v) && SKPoint.Distance(q, at) < 25 ? new SKPoint(v.X + (v.X - at.X), v.Y + (v.Y - at.Y)) : at;
            discs.Add(at);
        }
        for (int i = s.Plans.Count - 1; i >= 0; i--)
        {
            Letter(canvas, f, discs[i], s.Plans[i].Letter, 11.5f);
            room.Dot(discs[i], 19, 5);
            boxes.Add(($"plan {s.Plans[i].Letter}", SKRect.Create(discs[i].X - 12, discs[i].Y - 12, 24, 24)));
        }

        // Who starts where, then the notes on the ground.
        var tee = s.Plan("A") ?? s.Plans[0];
        var who = new StoryNote("tees", s.PowerTee == s.NormalTee ? $"Both players\nfrom {s.PowerTee}" : $"Power, from {s.PowerTee}\nNormal, from {s.NormalTee}", tee.From, 0);
        var notes = room.Place(s.Notes.Where(n => n.Kind != "profile").Take(5).Append(who), n => P(n.At), t => Measure(t, 13, f.Bold), 16, 6);
        foreach (var n in notes)
        {
            SketchInk.Note(canvas, n, f.Bold, 13, 16, Ink, Paper, 4, 1.3f, 7);
            boxes.Add(($"note {n.Kind}", n.Box));
        }
        canvas.Restore();
        return boxes;
    }

    static void Letter(SKCanvas canvas, Faces f, SKPoint at, string letter, float radius)
    {
        using (var fill = Fill(PlanColour(letter))) canvas.DrawCircle(at, radius, fill);
        using (var ring = Stroke(Paper, 1.6f)) canvas.DrawCircle(at, radius, ring);
        Text(canvas, letter, at.X, at.Y + radius * 0.42f, radius * 1.2f, f.Heavy, Paper, SKTextAlign.Center);
    }

    // ---------- every tee shot compared ----------

    static SKRect Shots(SKCanvas canvas, Faces f, StrategyStory s)
    {
        const float right = 622, bar = 190, wide = 300, top = 452;
        bool three = s.Par == 3;
        var names = three ? StrategyStory.ParThreeLies : StrategyStory.Lies;
        Text(canvas, three ? "The shot at each pin" : "Tee shots compared", Margin, 466, 16, f.Heavy, DeepGreen);
        // Only the ground some shot finds is in the key.
        var used = Enumerable.Range(0, names.Length).Where(k => s.Rows.Any(r => r.Shares[k] >= 0.005)).ToList();
        float total = used.Sum(k => 17 + Measure(names[k], Small, f.Regular) + 11) - 11, kx = Math.Min(230, 500 - total);
        kx = Math.Max(kx, 206);
        foreach (int k in used)
        {
            using (var sw = Fill(LieColours[k])) canvas.DrawRect(kx, 455, 12, 12, sw);
            Text(canvas, names[k], kx + 17, 466, Small, f.Regular, Muted); kx += 28 + Measure(names[k], Small, f.Regular);
        }

        // What it comes down to, at the foot; the rows share what is left.
        var said = new List<(string Text, SKTypeface Face)>();
        for (int i = 0; i < s.Takeaways.Count; i++)
        {
            var face = i == 0 ? f.Bold : f.Regular; var lines = Wrap(s.Takeaways[i], Body, face, right - Margin);
            if (said.Count + lines.Count > 4) break;
            said.AddRange(lines.Select(l => (l, face)));
        }
        float foot = 768 - (said.Count - 1) * 17.5f;
        var players = s.Rows.Select(r => r.Player).Distinct().ToList();
        float head = 23, pitch = Math.Min(26, (foot - 20 - 474 - players.Count * head) / s.Rows.Count), h = pitch - 6;
        float y = 474; bool first = true;
        foreach (var player in players)
        {
            bool power = player == "power";
            y += head;
            Text(canvas, power ? $"Power, from {s.PowerTee}, {s.Yards} yds" : $"Normal, from {s.NormalTee}, {s.NormalYards} yds", Margin, y - 6, Small, f.Bold, Ink);
            if (first)
            {
                if (!three) Text(canvas, "Leaves", 554, y - 6, Small, f.Regular, Muted, SKTextAlign.Right);
                Text(canvas, three ? "Harder by" : "Costs", right, y - 6, Small, f.Regular, Muted, SKTextAlign.Right);
                first = false;
            }
            foreach (var r in s.Rows.Where(r => r.Player == player))
            {
                float mid = y + h / 2, text = mid + 4.7f;
                if (r.Letter.Length > 0) Letter(canvas, f, new SKPoint(Margin + 10, mid), r.Letter, 9.5f);
                SketchInk.Text(canvas, r.Label, r.Letter.Length > 0 || !three ? 68 : Margin, text, 13, r.Letter.Length > 0 ? f.Bold : f.Regular, Ink, max: r.Letter.Length > 0 || !three ? 116 : 144);
                double sum = r.Shares.Sum(); float x = bar;
                for (int k = 0; k < r.Shares.Count && sum > 0; k++)
                {
                    float w = (float)(r.Shares[k] / sum * wide);
                    if (w < 1.5f) continue;
                    using (var fill = Fill(LieColours[k])) canvas.DrawRect(x, y, w - 1.5f, h, fill);
                    string share = $"{(r.Shares[k] * 100).ToString("0", Inv)}%";
                    if (w >= Measure(share, Small, f.Bold) + 5) Text(canvas, share, x + (w - 1.5f) / 2, text, Small, f.Bold, Contrast(LieColours[k]), SKTextAlign.Center);
                    x += w;
                }
                if (r.LeavesYards is { } leaves && !three) Text(canvas, $"{leaves.ToString("0", Inv)} yds", 554, text, 13, f.Regular, Ink, SKTextAlign.Right);
                bool best = r.Cost < 0.005;
                Text(canvas, best ? three ? "easiest" : "best" : $"+{r.Cost.ToString("0.00", Inv)}", right, text, 13, f.Bold, best ? DeepGreen : Ink, SKTextAlign.Right);
                y += pitch;
            }
        }
        float ty = foot;
        foreach (var (t, face) in said) { Text(canvas, t, Margin, ty, Body, face, Ink); ty += 17.5f; }
        return new SKRect(Margin, top, right, 772);
    }

    // ---------- the green ----------

    static SKRect Green(SKCanvas canvas, Faces f, StrategyStory s, HoleAnalysis a)
    {
        var box = new SKRect(656, 452, 892, 754);
        var map = new GreenCloseUp(a, box, 12);
        canvas.Save();
        using (var clip = new SKPathBuilder()) { clip.AddRoundRect(new SKRoundRect(box, 4)); using var path = clip.Detach(); canvas.ClipPath(path, antialias: true); }
        canvas.DrawColor(SKColor.Parse("#f3efe2"));
        void Shapes(IEnumerable<IReadOnlyList<Vec2>> shapes, string fill, string? edge, float width)
        {
            foreach (var shape in shapes.Where(x => x.Count >= 3))
            {
                using var path = SketchInk.Path(map.Map(shape), true);
                using (var p = Fill(SKColor.Parse(fill))) canvas.DrawPath(path, p);
                if (edge is not null) using (var e = Stroke(SKColor.Parse(edge), width)) canvas.DrawPath(path, e);
            }
        }
        Shapes(a.Rough, "#e6eed8", null, 0); Shapes(a.Fairways, "#cfdfb8", "#a9c191", 0.8f); Shapes(a.Water, "#cfe2ec", "#8fb4c8", 1);
        if (a.GreenOutline is { } g) Shapes([g], "#9cc386", "#5d8a49", 1.4f);
        Shapes(a.Bunkers, "#f0dfb4", "#c4a868", 1.2f);
        foreach (var arrow in s.GreenFalls) SketchInk.Arrow(canvas, map.Map(arrow.From), map.Map(arrow.To), Ink, 1.4f, 6);
        if (s.WayIn is { } way) SketchInk.BigArrow(canvas, map.Map(way.From), map.Map(way.To), DeepGreen, Paper, 1.4f, 8);
        foreach (var p in s.Pins) Number(canvas, f, map.Map(p.At), p.Number, 10);
        canvas.Restore();
        using (var frame = Stroke(CardEdge, 1)) canvas.DrawRoundRect(box, 4, 4, frame);
        Text(canvas, "Seen from the way in", box.MidX, box.Bottom + 15, Small, f.Regular, Muted, SKTextAlign.Center);
        return new SKRect(box.Left, box.Top, box.Right, 772);
    }

    static void Number(SKCanvas canvas, Faces f, SKPoint at, int n, float radius)
    {
        using (var fill = Fill(Ink)) canvas.DrawCircle(at, radius, fill);
        using (var ring = Stroke(Paper, 1.4f)) canvas.DrawCircle(at, radius, ring);
        Text(canvas, n.ToString(Inv), at.X, at.Y + radius * 0.43f, radius * 1.22f, f.Heavy, Paper, SKTextAlign.Center);
    }

    // ---------- coming in ----------

    static SKRect ComingIn(SKCanvas canvas, Faces f, StrategyStory s)
    {
        const float x = 908, right = 1060, w = right - x;
        var area = new SKRect(x, 452, right, 772);
        bool three = s.Par == 3;
        Text(canvas, three ? "The green" : "Coming in", x, 466, 16, f.Heavy, DeepGreen);
        Text(canvas, s.GreenSize.Replace(" deep", " yds deep"), x, 486, Small, f.Regular, Muted);
        float y = 512;
        int cells = s.Pins.Count == 0 ? 0 : s.Pins.Max(p => p.Costs.Count);
        if (!three && cells >= 3)
        {
            float x0 = x + 32, step = (right - x0) / cells;
            Text(canvas, "From left", x0, 508, Small, f.Regular, Muted); Text(canvas, "right", right - 1, 508, Small, f.Regular, Muted, SKTextAlign.Right);
            y = 516;
            float row = s.Pins.Count > 4 ? 24 : 28;
            // The pins that care most come first.
            foreach (var p in s.Pins.OrderByDescending(p => p.AngleMatters).ThenByDescending(p => p.WorstCost))
            {
                Number(canvas, f, new SKPoint(x + 10, y + 10), p.Number, 9.5f);
                for (int i = 0; i < p.Costs.Count; i++) using (var c = Fill(BandColour(LineBands.Of(p.Costs[i])))) canvas.DrawRect(x0 + i * step, y, step - 1.2f, 20, c);
                y += row;
            }
            y += 6;
            // The key: only the steps on the page.
            float kx = x;
            string[] upTo = ["to 0.03", "0.15", "0.30", "0.60", "more"];
            foreach (var b in s.Pins.SelectMany(p => p.Costs).Select(LineBands.Of).Distinct().OrderBy(b => b))
            {
                string label = upTo[(int)b]; float lw = 14 + Measure(label, Small, f.Regular);
                if (kx + lw > right) { kx = x; y += 17; }
                using (var sw = Fill(BandColour(b))) canvas.DrawRect(kx, y, 11, 11, sw);
                Text(canvas, label, kx + 14, y + 10, Small, f.Regular, Muted); kx += lw + 8;
            }
            y += 34;
        }
        float size = 13; List<string> lines;
        do { lines = s.PinAdvice.SelectMany(t => Wrap(t, size, f.Bold, w)).ToList(); size -= 0.5f; } while (lines.Count * (size + 3.5f) > area.Bottom - y + size && size >= 11);
        size += 0.5f;
        foreach (var l in lines) { Text(canvas, l, x, y, size, f.Bold, Ink); y += size + 3; }
        return area;
    }

    // ---------- footer ----------

    static SKRect Footer(SKCanvas canvas, Faces f, StrategyStory s)
    {
        using (var rule = Stroke(Gold, 1.4f)) canvas.DrawLine(Margin, FooterTop, PageWidth - Margin, FooterTop, rule);
        string ground = s.FlatGround ? ", on flat ground outside the green" : "";
        var read = s.Par == 3
            ? $"The dashed shapes hold 80% of the shots, all pins together, and A and N sit at their middles. B is the side to miss on. Harder by is the extra strokes that pin takes against the easiest{ground}. Distances in yards, heights in feet."
            : $"Lines end at the middle of the landing zone, and each dashed shape holds 80% of the shots. Costs are average strokes lost against that player's best tee shot, over {(s.Pins.Count == 1 ? "the pin" : $"all {(s.Pins.Count == 4 ? "four" : s.Pins.Count.ToString(Inv))} pins")}{ground}. Coming in is measured from 150 yds, 45° left to 45° right.";
        float y = FooterTop + 18;
        foreach (var line in Wrap(read, Small, f.Regular, PageWidth - 2 * Margin)) { Text(canvas, line, Margin, y, Small, f.Regular, Muted); y += 15; }
        Text(canvas, $"Inspired by Meh Shots  ·  {Attribution.Text}", Margin, 832, 11, f.Regular, Muted);
        return new SKRect(Margin, FooterTop, PageWidth - Margin, 836);
    }
}
