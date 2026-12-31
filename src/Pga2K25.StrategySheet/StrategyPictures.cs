using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.View3D;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.StrategySheet;

/// <summary>One picture of the set: its title, where it is taken from, and what is drawn over it.</summary>
/// <param name="Plan">The plan flown on it (its line, landing shape and words), if any.</param>
/// <param name="From">Where the shot in starts, and the letter it is known by.</param>
public sealed record StrategyPicture(PictureKind Kind, string Title, string Subtitle, StillView View, StoryPlan? Plan, (Vec2 At, string Letter)? From, Vec2? Target, IReadOnlyList<string> Words);

public enum PictureKind { Tee, ShotIn, Green, Above }

/// <summary>
/// The 3D picture set: portrait stills of the hole in the 3D view, one plan to a picture, with the flight, the landing
/// shape and short handwritten notes, for sharing. The words and lines come from the same <see cref="StrategyStory"/> as
/// the strategy card, so the three never disagree. Inspired by Meh Shots' hole posts.
/// </summary>
public static class StrategyPictures
{
    public const int Width = 1080, Height = 1350;
    const double Yard = HoleAnalysis.Yard;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly SKColor White = SKColors.White, Shade = new(20, 28, 16, 150), Deep = SKColor.Parse("#23402f");

    // ───────────────────────── what to picture ─────────────────────────

    /// <summary>The pictures a hole gets, in the order they are told: laying back, going for it, the shot in, from above. A par 3 has the tee, the green and above.</summary>
    /// <param name="ground">The 3D view's ground height at a point (m).</param>
    public static IReadOnlyList<StrategyPicture> Choose(StrategyStory s, HoleAnalysis a, Func<Vec2, double> ground)
    {
        var list = new List<StrategyPicture>();
        string sub = $"{s.Course}, hole {s.Hole}, {s.Yards} yds" + (s.Calm ? "" : $", wind {s.Wind}");
        var green = a.GreenOutline ?? a.Greens.FirstOrDefault() ?? [a.Green];
        Spot G(Vec2 p, double up = 0) => Spot.At(p, ground(p) + up);
        var planA = s.Plan("A"); var planB = s.Plan("B");
        if (planA is null) return list;
        var tee = planA.From;

        StrategyPicture Tee(StoryPlan p, string title, IReadOnlyList<string> words)
        {
            // Behind the tee and well above it, high enough to see the fairway laid out.
            var toGreen = (a.Green - tee).Normalized(); double length = (a.Green - tee).Length;
            var focus = p.Ring.Select(q => G(q)).ToList();
            var line = (p.End - tee).Normalized(); double reach = (p.End - tee).Length;
            if (s.Par < 5) focus.AddRange(green.Select(q => G(q)));
            if (s.Par > 3) focus.Add(G(tee + line * (reach * 0.58)));
            var along = s.Par < 5 ? toGreen : line;
            var eyeAt = tee - along * (22 * Yard + length * 0.02) + new Vec2(along.Z, -along.X) * (9 * Yard);   // a little to the right, so the flight curves on the page
            var eye = Spot.At(eyeAt, Math.Max(ground(eyeAt), ground(tee)) + Math.Clamp((s.Par < 5 ? length : reach) * 0.155, 26, 60));
            // Lower on the page until the top of the flight is clear of the title.
            double carry = p.CarryYards > 0 ? p.CarryYards : reach / Yard; var peak = tee + line * (carry * 0.63 * Yard);
            var top = Spot.At(peak, ground(tee) + (ground(p.End) - ground(tee)) * 0.63 + FlightShape.ApexMetres(carry));
            StillView view; float drop = 0;
            do { view = StillView.Fit(eye, focus, new SKRect(110, 400 + drop, 970, 830 + drop), Width, Height); drop += 40; }
            while (drop <= 240 && view.Project(top) is { } t && t.Y < 200);
            return new(PictureKind.Tee, title, sub, view, p, null, null, words);
        }

        StrategyPicture ShotIn(string title, Vec2 ball, string letter, Vec2 target, IReadOnlyList<Vec2> hold, IReadOnlyList<string> words)
        {
            var dir = (target - ball).Normalized(); double length = (target - ball).Length;
            var side = new Vec2(dir.Z, -dir.X);
            // Behind the ball, a little to one side; closer in when that would be among trees, and higher when it still is.
            Vec2 at = default; double up = 0; double back = Math.Clamp(length * 0.75, 30 * Yard, 70 * Yard);
            foreach (double k in new[] { 1, 0.7, 0.45 })
            {
                at = ball - dir * (back * k) + side * (length * 0.16 + 6 * Yard); up = Math.Clamp(length * 0.16, 9, 22);
                if (!a.Vegetation.Any(v => Inside(v, at))) break;
                up = 28;
            }
            var eye = Spot.At(at, Math.Max(ground(at), ground(ball)) + up);
            var focus = hold.Select(q => G(q)).Append(G(ball)).ToList();
            var peak = ball + (target - ball) * 0.63;
            focus.Add(Spot.At(peak, ground(ball) + (ground(target) - ground(ball)) * 0.63 + FlightShape.ApexMetres(length / Yard)));
            return new(PictureKind.ShotIn, title, $"{sub}, from {letter}", StillView.Fit(eye, focus, new SKRect(110, 330, 970, 960), Width, Height), null, (ball, letter), target, words);
        }

        var pin = s.Pins.OrderByDescending(p => p.AngleMatters).ThenBy(p => (p.At - a.Green).Length).Select(p => (Vec2?)p.At).FirstOrDefault() ?? a.Green;
        if (s.Par == 3)
        {
            list.Add(Tee(planA, "From the tee", ["At the green:", .. planA.Lines]));
            var dir = (a.Green - tee).Normalized(); double back = Math.Min((a.Green - tee).Length * 0.6, 62 * Yard);
            var at = a.Green - dir * back; bool trees = a.Vegetation.Any(v => Inside(v, at));
            var focus = green.Select(q => G(q)).ToList(); if (planB is not null) focus.Add(G(planB.End));
            list.Add(new(PictureKind.Green, "At the green", sub, StillView.Fit(Spot.At(at, Math.Max(ground(at), ground(a.Green)) + (trees ? 28 : 17)), focus, new SKRect(130, 480, 950, 880), Width, Height), null, null, null,
                planB is null ? [] : ["Where to miss:", .. planB.Lines]));
        }
        else
        {
            foreach (var p in planB is null ? [planA] : planB.Title == "Lay back" ? new[] { planB, planA } : [planA, planB])
            {
                string title = p.Title switch { "Lay back" => "Laying back", "Go for it" => "Going for it", "Drive it long" => "Driving it long", var t => t };
                list.Add(Tee(p, title, [$"When {char.ToLowerInvariant(title[0])}{title[1..]}:", .. p.Lines, p.Letter == "A" ? "Best average score" : $"Costs {p.Cost.ToString("0.00", Inv)} strokes"]));
            }
            if (s.Second is { } second)
            {
                list.Add(ShotIn("The second shot", second.From, "A", second.Go ? pin : second.To, second.Go ? green : [second.To], [second.Title + ":", .. second.Lines]));
                if (!second.Go) list.Add(ShotIn("The shot in", second.To, "the lay-up", pin, green, s.PinAdvice));
            }
            else if ((planB is { LeavesYards: >= 40 } ? planB : planA) is { LeavesYards: >= 40 } from)
                list.Add(ShotIn("The shot in", from.End, from.Letter, pin, green, [$"From {from.Letter} you have {from.LeavesYards.ToString("0", Inv)} yds left.", .. s.PinAdvice.Take(1)]));
        }
        var over = green.Concat(s.GreenFalls.Select(x => x.To)).ToList();
        if (s.WayIn is { } way) over.Add(way.From);
        if (s.Par == 3 && planB is not null) over.Add(planB.End);
        var play = (a.Green - a.Route[^2]).Normalized();
        list.Add(new(PictureKind.Above, "From above", sub, StillView.Above(over, play, ground(a.Green), 130, new SKRect(150, 330, 930, 1110), Width, Height), null, null, null, []));
        return list;
    }

    static bool Inside(IReadOnlyList<Vec2> ring, Vec2 p)
    {
        bool inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            if (ring[i].Z > p.Z != ring[j].Z > p.Z && p.X < (ring[j].X - ring[i].X) * (p.Z - ring[i].Z) / (ring[j].Z - ring[i].Z) + ring[i].X) inside = !inside;
        return inside;
    }

    // ───────────────────────── drawing over a still ─────────────────────────

    /// <summary>Draws a picture's lines and words over its still (or over nothing, in a test).</summary>
    public static SheetLayout Draw(SKCanvas canvas, StrategyPicture pic, StrategyStory s, HoleAnalysis a, Func<Vec2, double> ground, SKImage? still)
    {
        using var ink = new SketchInk();
        var boxes = new List<(string, SKRect)>();
        var page = new SKRect(0, 0, Width, Height);
        if (still is not null) canvas.DrawImage(still, page, new SKSamplingOptions(SKFilterMode.Linear)); else canvas.Clear(SKColor.Parse("#5b7347"));
        SKPoint? P(Vec2 p, double up = 0.4) => pic.View.Project(Spot.At(p, ground(p) + up));
        List<SKPoint> Ps(IEnumerable<Vec2> pts) => pts.Select(p => P(p)).OfType<SKPoint>().ToList();
        void Text(string t, float x, float y, SKTypeface face, float size, SKTextAlign align = SKTextAlign.Left, float max = Width - 112, float halo = 5) =>
            SketchInk.Text(canvas, t, x, y, size, face, White, align, max, Shade, halo);
        void Line(IReadOnlyList<SKPoint> pts, float width, bool close = false, params float[] dash)
        {
            if (pts.Count < 2) return;
            using var path = SketchInk.Path(pts, close);
            using (var under = SketchInk.Stroke(Shade.WithAlpha(90), width + 3, dash)) canvas.DrawPath(path, under);
            using var over = SketchInk.Stroke(White, width, dash);
            canvas.DrawPath(path, over);
        }
        void Disc(SKPoint at, string text, string box)
        {
            SketchInk.Disc(canvas, at, text, 19, ink.SerifBold, White, Deep, Deep, 3);
            boxes.Add((box, SKRect.Create(at.X - 20, at.Y - 20, 40, 40)));
        }
        void Arrow(StoryArrow x) { if (P(x.From) is { } u && P(x.To) is { } v && SKPoint.Distance(u, v) >= 16) { SketchInk.Arrow(canvas, u, v, Shade.WithAlpha(90), 6, 12); SketchInk.Arrow(canvas, u, v, White, 3, 12); } }

        var room = new NotePlacer(new SKRect(36, 176, Width - 36, 1284), 9) { Near = 62, Reach = 0.0012, MaxCover = 0.7 };
        foreach (var b in a.Bunkers.Where(b => !a.Foreign.Contains(b))) room.Shape(Ps(b), 2, 14);
        foreach (var f in a.Fairways.Where(f => !a.Foreign.Contains(f))) room.Shape(Ps(f), 0.5f);
        var greenRing = Ps(a.GreenOutline ?? [a.Green]);
        room.Shape(greenRing, 3.5f, 14);

        // A flight from the ground at one end to the ground at the other; what is left of the shot rolls, dotted.
        void Flight(Vec2 from, Vec2 land, Vec2 end, string kind)
        {
            double carry = (land - from).Length / Yard, apex = FlightShape.ApexMetres(carry), y0 = ground(from), y1 = ground(land);
            var curve = carry >= FlightShape.FullShotYards ? FlightShape.FullCurve : FlightShape.PitchCurve;
            var pts = new List<SKPoint>();
            for (int i = 0; i + 1 < curve.Length; i++)
                for (int k = 0; k < 4; k++)
                {
                    double t = curve[i][0] + (curve[i + 1][0] - curve[i][0]) * k / 4, h = curve[i][1] + (curve[i + 1][1] - curve[i][1]) * k / 4;
                    if (pic.View.Project(Spot.At(from + (land - from) * t, y0 + (y1 - y0) * t + apex * h)) is { } q) pts.Add(q);
                }
            if (P(land, 0) is { } last) pts.Add(last);
            pts = SketchInk.Smooth(pts);
            Line(pts, 5);
            if ((end - land).Length > 3) Line(Ps(Enumerable.Range(0, 9).Select(i => land + (end - land) * (i / 8.0))), 3, false, 3, 8);
            for (int i = 1; i < pts.Count; i++) room.Line(pts[i - 1], pts[i], 34, 7);
        }

        var kinds = new HashSet<string>(); string[] words = [.. pic.Words]; float wordsTop = 1010;
        switch (pic.Kind)
        {
            case PictureKind.Tee when pic.Plan is { } plan:
            {
                kinds = ["cut", "lean", "tight", "split", "zone", "bunkers", "water", "scrub", "trees", "runoff", "bank", "start"];
                if (s.Par > 3 && plan.Fairway >= 0.3 && a.Fairways.Where(f => !a.Foreign.Contains(f)).FirstOrDefault(f => Inside(f, plan.End)) is { } fairway)
                { var ring = fairway.Select(p => P(p)).ToList(); if (ring.All(p => p is not null)) Line(ring.Select(p => p!.Value).ToList(), 2.6f, true, 9, 8); }
                var landing = SketchInk.Soften(Ps(plan.Ring));
                if (landing.Count >= 3)
                {
                    using var path = SketchInk.Path(landing, true);
                    using (var fill = SketchInk.Fill(White.WithAlpha(48))) canvas.DrawPath(path, fill);
                    Line(landing, 2, true, 9, 8);
                    room.Shape(landing, 1, 8);
                }
                foreach (var x in s.Arrows.Where(x => x.Kind == "fairway")) { Arrow(x); if (P(x.From) is { } u && P(x.To) is { } v) room.Line(u, v, 20, 1.5f); }
                var dir = (plan.End - plan.From).Normalized();
                Flight(plan.From, plan.CarryYards > 0 ? plan.From + dir * (plan.CarryYards * Yard) : plan.End, plan.End, "tee");
                if (P(plan.End) is { } at) { Disc(at, plan.Letter, "end"); room.Dot(at, 32, 5); }
                break;
            }
            case PictureKind.ShotIn when pic.From is { } start && pic.Target is { } target:
            {
                kinds = ["runoff", "bank", "bunkers", "water"];
                Line(greenRing, 3, true);
                Flight(start.At, target, target, "in");
                if (P(start.At) is { } at) { Disc(at, start.Letter.Length == 1 ? start.Letter : "·", "ball"); room.Dot(at, 32, 5); }
                break;
            }
            case PictureKind.Green or PictureKind.Above:
            {
                kinds = ["runoff", "bank", "bunkers", "water"];
                Line(greenRing, 3.5f, true);
                foreach (var x in s.GreenFalls) { Arrow(x); if (P(x.From) is { } u && P(x.To) is { } v) room.Line(u, v, 26, 1.5f); }
                if (pic.Kind == PictureKind.Above && s.WayIn is { } way && P(way.From) is { } w0 && P(way.To) is { } w1)
                { SketchInk.BigArrow(canvas, w0, w1, White, Shade.WithAlpha(60), 4, 20); room.Line(w0, w1, 50, 3); }
                foreach (var p in s.Pins) if (P(p.At) is { } at) { Disc(at, p.Number.ToString(Inv), $"pin {p.Number}"); room.Dot(at, 28, 5); }
                if (s.Par == 3 && s.Plan("B") is { } miss && P(miss.End) is { } b) { Disc(b, "B", "miss"); room.Dot(b, 32, 5); }
                break;
            }
        }

        Text(pic.Title, 56, 96, ink.SerifBold, 58);
        Text(pic.Subtitle, 58, 140, ink.Serif, 29);
        boxes.Add(("title", new SKRect(50, 40, Width - 56, 152)));

        // The plan in words, low on the page on the side the flight leaves clear.
        if (words.Length > 0)
        {
            const float size = 34, line = 34.5f, wide = 490;
            var lines = words.SelectMany((w, i) => SketchInk.Wrap(w, i == 0 ? ink.HandBold : ink.Hand, size, wide).Select(l => (Text: l, Head: i == 0))).ToList();
            wordsTop = Math.Max(930, 1262 - (lines.Count - 1) * line);
            float w = lines.Max(l => SketchInk.Measure(l.Text, size, l.Head ? ink.HandBold : ink.Hand));
            var right = new SKRect(Width - 60 - w, wordsTop - 30, Width - 60, wordsTop + (lines.Count - 1) * line + 12); var left = new SKRect(60, right.Top, 60 + w, right.Bottom);
            var box = room.Cover(left) < room.Cover(right) - 0.02 ? left : right;
            for (int i = 0; i < lines.Count; i++) Text(lines[i].Text, box.Left, wordsTop + i * line, lines[i].Head ? ink.HandBold : ink.Hand, size);
            room.Box(SKRect.Inflate(box, 14, 14), 9);
            boxes.Add(("words", box));
        }

        // What the sand catches is told of plan A's tee shot, so only its picture says it.
        var told = s.Notes.Where(n => kinds.Contains(n.Kind)).Select(n => n.Kind == "bunkers" && pic.Plan?.Letter != "A" ? n with { Text = PlaceOnly(n.Text) } : n).ToList();
        if (pic.Kind == PictureKind.Above && s.WayIn is { } wayIn) told.Insert(0, new StoryNote("way in", $"{s.WayInPins}:\ncome in from here", wayIn.From + (wayIn.To - wayIn.From) * 0.15, 100));
        foreach (var n in room.Place(told, n => P(n.At), t => SketchInk.Measure(t, 37, ink.Hand), 35, pic.Kind == PictureKind.ShotIn ? 2 : 4))
        {
            SketchInk.Note(canvas, n, ink.Hand, 37, 35, White, Shade, 5, 2.8f, 14, n.From.X > n.Box.Right);
            boxes.Add(($"note {n.Kind}", n.Box));
        }
        Text($"Inspired by Meh Shots  ·  {Attribution.Text}", Width - 50, Height - 24, ink.Serif, 17, SKTextAlign.Right, halo: 4);
        return new SheetLayout(boxes);
    }

    /// <summary>A bunker note without what plan A does about it: "Bunker left,\n260 to 400 yds".</summary>
    internal static string PlaceOnly(string text) => string.Join('\n', text.Split('\n').TakeWhile((l, i) => i == 0 || !l.StartsWith("A ") && !l.StartsWith("Aim "))).TrimEnd('.', ',');

    // ───────────────────────── making the set ─────────────────────────

    /// <summary>The 3D view's ground height at a point: the page's own rule on the same grid.</summary>
    public static Func<Vec2, double> GroundOf(Scene3D scene) => p =>
    {
        double fx = Math.Clamp((p.X - scene.Origin.X) / scene.Cell, 0, scene.Width - 1.001), fz = Math.Clamp((p.Z - scene.Origin.Z) / scene.Cell, 0, scene.Depth - 1.001);
        int x = (int)fx, z = (int)fz, i = z * scene.Width + x; double tx = fx - x, tz = fz - z; var h = scene.Heights;
        return (h[i] * (1 - tx) + h[i + 1] * tx) * (1 - tz) + (h[i + scene.Width] * (1 - tx) + h[i + scene.Width + 1] * tx) * tz;
    };

    /// <summary>
    /// Writes the set into <paramref name="folder"/> as numbered JPEGs, replacing an earlier set there, and returns their
    /// paths. A hidden Microsoft Edge draws the stills; the folder is only touched once every picture is drawn.
    /// </summary>
    public static async Task<IReadOnlyList<string>> BuildAsync(CourseModel course, StrategyStory s, HoleAnalysis a, string folder, IProgress<string>? progress = null, CancellationToken cancel = default)
    {
        progress?.Report("Building the 3D hole…");
        var options = new View3DOptions { MaxTexture = 8192, MaxPixelsPerMetre = 8 };
        var scene = Scene3D.Build(course, options);
        var ground = GroundOf(scene);
        var pictures = Choose(s, a, ground);
        string scratch = Path.Combine(Path.GetTempPath(), "CourseDesignerStudio", "Strategy pictures", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        try
        {
            string pagePath = Path.Combine(scratch, "hole.html");
            await File.WriteAllTextAsync(pagePath, View3DBuilder.Html(scene, s.Course, options), new UTF8Encoding(false), cancel);
            var made = new List<(string Name, byte[] Jpeg)>();
            await using (var browser = await HiddenBrowser.OpenAsync(Width, Height, 1, "Strategy pictures", "the 3D pictures are made with it", cancel))
            {
                progress?.Report("Opening the 3D view…");
                await browser.SendAsync("Page.navigate", new JsonObject { ["url"] = new Uri(pagePath).AbsoluteUri }, cancel);
                var wait = Stopwatch.StartNew();
                while (!((await browser.EvaluateAsync("!!window.view3d && !document.getElementById('wait')", cancel).WaitAsync(TimeSpan.FromMinutes(2), cancel))?.GetValue<bool>() ?? false))
                {
                    if (wait.Elapsed > TimeSpan.FromMinutes(2)) throw new TimeoutException("The 3D view didn't finish loading in the picture browser.");
                    await Task.Delay(250, cancel);
                }
                foreach (var (pic, i) in pictures.Select((p, i) => (p, i)))
                {
                    progress?.Report($"3D picture {i + 1} of {pictures.Count}: {pic.Title}…");
                    var v = pic.View; static string N(Spot p) => FormattableString.Invariant($"[{p.X:R},{p.Y:R},{p.Z:R}]");
                    // A stuck graphics driver must not leave Studio waiting for ever.
                    string data = (await browser.EvaluateAsync(FormattableString.Invariant($"view3d.still({{ eye: {N(v.Eye)}, look: {N(v.Look)}, fov: {v.Fov:R} }})"), cancel).WaitAsync(TimeSpan.FromMinutes(2), cancel))!.GetValue<string>();
                    using var still = SKImage.FromEncodedData(Convert.FromBase64String(data[(data.IndexOf(',') + 1)..])) ?? throw new InvalidOperationException("The 3D view gave no picture.");
                    using var surface = SKSurface.Create(new SKImageInfo(Width, Height));
                    Draw(surface.Canvas, pic, s, a, ground, still);
                    using var image = surface.Snapshot(); using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 93);
                    made.Add(($"{i + 1} {pic.Title}.jpg", jpeg.ToArray()));
                }
            }
            Directory.CreateDirectory(folder);
            foreach (var old in Directory.EnumerateFiles(folder, "*.jpg").Where(f => StrategySheetFiles.IsSetPicture(Path.GetFileName(f)))) File.Delete(old);
            var paths = new List<string>();
            foreach (var (name, jpeg) in made) { string path = Path.Combine(folder, name); await File.WriteAllBytesAsync(path, jpeg, CancellationToken.None); paths.Add(path); }
            return paths;
        }
        finally { try { Directory.Delete(scratch, true); } catch { } }
    }
}
