using System.Globalization;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.TerrainMap;

/// <summary>A hole as the review needs it: its par, and its line of play from the back tee through the aim points to the green.</summary>
public sealed record SketchHole(int Par, IReadOnlyList<Vec2> Play);

/// <summary>Something the import didn't find that is to be left as it is. <see cref="From"/> and <see cref="To"/>: yards from the back tee along the line of play.</summary>
public sealed record SketchAnswer(int Hole, string About, int From = 0, int To = 0)
{
    public const string NoGreen = "no-green", NoFairway = "no-fairway";
}

/// <summary>
/// One thing to ask about a sheet. <see cref="Shapes"/> holds the shape it is about (several for a hole's doubtful trees);
/// it is empty when something wasn't found, and <see cref="Outline"/> then marks where to look.
/// </summary>
public sealed record SketchQuestion(int Hole, IReadOnlyList<SketchShape> Shapes, string Title, string Text, string Short)
{
    /// <summary>What wasn't found (<see cref="SketchAnswer"/>); null for a question about shapes.</summary>
    public SketchAnswer? Missing { get; init; }
    /// <summary>The ground a missing thing should be on.</summary>
    public IReadOnlyList<Vec2> Outline { get; init; } = [];
    /// <summary>What the shapes were read as.</summary>
    public string Kind => Shapes.Count == 0 ? "" : Shapes[0].Kind;
    public double SquareYards => Shapes.Sum(s => s.SquareYards);
    /// <summary>The same question after the sheets are read again.</summary>
    public string Key => Missing is { } m ? $"{Hole} {m.About} {m.From}" : $"{Hole} {string.Join(' ', Shapes[0].Xz)}";

    /// <summary>The answer that leaves a missing thing as it is; null for a question about shapes, which is answered by saying what they are.</summary>
    public SketchAnswer? Settle() => Missing;

    /// <summary>The same shapes, asked about one at a time.</summary>
    public IEnumerable<SketchQuestion> OneByOne() => Shapes.Select(s => SketchReview.About(Hole, s));
}

/// <param name="Shapes">How many shapes were read off the sheets.</param>
/// <param name="Doubtful">How many of them were guessed at and haven't been answered for.</param>
/// <param name="NotFound">How many things weren't found that a hole should have.</param>
/// <param name="OlderImport">Some sheets were imported before Studio kept what each shape was told by, so not every guess is known.</param>
public sealed record SketchReviewList(int Shapes, int Doubtful, int NotFound, bool OlderImport, IReadOnlyList<SketchQuestion> Questions)
{
    public int Clear => Shapes - Doubtful;
}

/// <summary>
/// The questions worth asking after an import: the shapes whose kind was a guess (<see cref="SketchWhy"/>), and the greens
/// and stretches of fairway that weren't found. What was set by hand, or left on purpose, isn't asked about again.
/// </summary>
public static class SketchReview
{
    /// <summary>A break in the fairway shorter than this (yards) isn't asked about.</summary>
    public const int LeastGap = 50;
    /// <summary>The fairway isn't looked for within this of the green's middle, nor before the first of it from the tee (yards).</summary>
    const int ShortOfGreen = 40;
    /// <summary>How far from the line of play a hole's own fairway still counts as there (metres).</summary>
    const double WideOfLine = 27;
    /// <summary>A hole with no fairway at all is marked from here to the green.</summary>
    const int NoFairwayFrom = 150;

    static readonly HashSet<string> Guesses = [SketchWhy.Wavy, SketchWhy.Narrow, SketchWhy.BesideTree, SketchWhy.Approach, SketchWhy.Plain, SketchWhy.Unknown, SketchWhy.Dot];

    /// <summary>Whether a shape's kind was a guess.</summary>
    public static bool IsDoubtful(SketchShape s)
    {
        if (s.Picked || s.Kind == SketchKinds.Dot) return false;
        if (s.Kind == SketchKinds.Other) return true;
        if (s.Why is not { Length: > 0 } why) return false;
        // Where it is says what it is, however it is drawn.
        if (why[0] is SketchWhy.AtGreen or SketchWhy.AtTee) return false;
        return Guesses.Contains(why[0]) || why.Contains(SketchWhy.Gap) && s.Kind != SketchKinds.Tee || why[0] == SketchWhy.Cross && why.Contains(SketchWhy.Scallops);
    }

    /// <summary>The questions about a course's saved sketches.</summary>
    public static SketchReviewList Load(string folder, CourseModel course)
    {
        var set = HoleSketches.Load(folder);
        var sheets = set.Sheets.Where(s => s.Lines.Length > 0).Select(s => (s.Hole, Lines: HoleSketches.LoadLines(Path.Combine(folder, s.Lines)))).Where(s => s.Lines is not null).ToDictionary(s => s.Hole, s => s.Lines!);
        return For(set, sheets, HolesOf(course));
    }

    public static IReadOnlyDictionary<int, SketchHole> HolesOf(CourseModel course) =>
        course.Holes.Where(h => h.Route.Count >= 2).ToDictionary(h => h.Number, h => new SketchHole(h.Par, [h.Tees.Count > 0 ? h.Tees[^1] : h.Route[0], .. h.Route.Skip(1)]));

    public static SketchReviewList For(HoleSketchSet set, IReadOnlyDictionary<int, SketchLines> sheets, IReadOnlyDictionary<int, SketchHole> holes)
    {
        int shapes = 0, doubtful = 0;
        bool older = false;
        var asked = new List<SketchQuestion>();
        var missing = new List<SketchQuestion>();
        foreach (var (hole, sheet) in sheets.OrderBy(s => s.Key))
        {
            var drawn = sheet.Shapes.Where(s => s.Kind != SketchKinds.Dot).ToList();
            if (drawn.Count == 0 && sheet.Lines.Count == 0 && set.Fairways.Count == 0) continue;
            older |= drawn.Any(s => s is { Why: null, Picked: false, Added: false });
            var unsure = drawn.Where(IsDoubtful).ToList();
            shapes += drawn.Count;
            doubtful += unsure.Count;
            asked.AddRange(unsure.Where(s => s.Kind != SketchKinds.Tree).Select(s => About(hole, s)));
            if (unsure.Where(s => s.Kind == SketchKinds.Tree).OrderByDescending(s => s.SquareYards).ToList() is { Count: > 0 } trees)
                asked.Add(trees.Count == 1 ? About(hole, trees[0]) : new SketchQuestion(hole, trees, $"Hole {hole}: are these {trees.Count} shapes trees?",
                    $"{Yards(trees.Sum(t => t.SquareYards))} between them. {string.Join(" ", trees.SelectMany(t => Reasons(t, several: true)).Distinct())}", $"{trees.Count} tree shapes?"));
            if (holes.TryGetValue(hole, out var h) && h.Play.Count >= 2) missing.AddRange(NotFound(hole, h, drawn, set));
        }
        return new SketchReviewList(shapes, doubtful, missing.Count, older, [.. asked.OrderByDescending(q => q.SquareYards), .. missing]);
    }

    static IEnumerable<SketchQuestion> NotFound(int number, SketchHole hole, List<SketchShape> drawn, HoleSketchSet set)
    {
        var pin = hole.Play[^1];
        if (!drawn.Any(s => s.Kind == SketchKinds.Green && (s.Contains(pin) || Vec2.Distance(s.Centre(), pin) * TerrainSurvey.YardsPerMetre < ShortOfGreen))
            && !set.Answers.Any(a => a.Hole == number && a.About == SketchAnswer.NoGreen))
        {
            var round = Enumerable.Range(0, 40).Select(i => i * Math.PI / 20).Select(t => pin + new Vec2(Math.Cos(t), Math.Sin(t)) * 17).ToList();
            var over = drawn.Concat(set.Fairways).Where(s => s.Contains(pin)).OrderBy(s => s.SquareYards).FirstOrDefault();
            yield return new SketchQuestion(number, [], $"Hole {number}: no green found",
                over is null ? "No closed shape was found round the pin. Draw the green round your pen line, or leave it."
                    : $"The ground round the pin was read as {Name(over.Kind)}. Draw the green round your pen line, or leave it.", "no green found")
                { Missing = new(number, SketchAnswer.NoGreen), Outline = round };
        }
        if (hole.Par <= 3) yield break;

        var fairways = set.Fairways.Concat(drawn).Where(s => s.Kind is SketchKinds.Fairway or SketchKinds.Green).ToList();
        var line = Along(hole.Play).ToList();
        // On the fairway where it is under the line of play or close beside it, as the line cuts the inside of a bend;
        // the hole's own may bend wider, round a rough or a hazard on the line.
        bool Beside(SketchShape f, Vec2 at, Vec2 side, double off) => f.Contains(at + side * off) || f.Contains(at - side * off);
        var on = line.Select(p => fairways.Any(f => f.Contains(p.At) || Beside(f, p.At, p.Side, 9)
            || f.Holes?.Contains(number) == true && (Beside(f, p.At, p.Side, 18) || Beside(f, p.At, p.Side, WideOfLine)))).ToList();
        int end = line.FindLastIndex(p => p.Yards <= line[^1].Yards - ShortOfGreen), first = on.IndexOf(true);
        bool none = first < 0 || first >= end;
        if (none) first = Math.Max(0, line.FindIndex(p => p.Yards >= NoFairwayFrom));
        for (int i = first; i <= end; i++)
        {
            if (on[i]) continue;
            int from = i;
            while (i <= end && !on[i]) i++;
            int a = Round(line[none ? from : from - 1].Yards), b = Round(line[Math.Min(i, line.Count - 1)].Yards);
            if (b - a < LeastGap || set.Answers.Any(s => s.Hole == number && s.About == SketchAnswer.NoFairway && s.From <= a + 10 && s.To >= b - 10)) continue;
            var stretch = line.Where(p => p.Yards >= a && p.Yards <= b).ToList();
            yield return new SketchQuestion(number, [], none ? $"Hole {number}: no fairway found" : $"Hole {number}: no fairway, {a} to {b} yds",
                "Is this rough on purpose, or is an edge missing? Draw the fairway round your pen lines, or leave it.", none ? "no fairway found" : $"no fairway, {a} to {b} yds")
                { Missing = new(number, SketchAnswer.NoFairway, a, b), Outline = [.. stretch.Select(p => p.At + p.Side * 20), .. Enumerable.Reverse(stretch).Select(p => p.At - p.Side * 20)] };
        }
    }

    static int Round(double yards) => (int)(5 * Math.Round(yards / 5));

    /// <summary>Points every 5 yards along a line of play, each with the direction square to it.</summary>
    static IEnumerable<(double Yards, Vec2 At, Vec2 Side)> Along(IReadOnlyList<Vec2> play)
    {
        const double step = 5;
        double before = 0, next = 0;
        for (int i = 0; i + 1 < play.Count; i++)
        {
            double length = Vec2.Distance(play[i], play[i + 1]) * TerrainSurvey.YardsPerMetre;
            if (length < 1e-6) continue;
            var d = (play[i + 1] - play[i]) * (1 / Vec2.Distance(play[i], play[i + 1]));
            for (; next <= before + length + 1e-6; next += step)
                yield return (next, play[i] + (play[i + 1] - play[i]) * ((next - before) / length), new Vec2(-d.Z, d.X));
            before += length;
        }
    }

    // ───────────────────────────── words ─────────────────────────────

    internal static SketchQuestion About(int hole, SketchShape s) => new(hole, [s], $"Hole {hole}: what is this shape?",
        string.Join(" ", new[] { $"{Yards(s.SquareYards)}, {(s.Kind == SketchKinds.Other ? "and nothing to say what it is" : $"read as {A(s.Kind)}")}." }.Concat(Reasons(s))),
        s.Kind == SketchKinds.Other ? $"{Yards(s.SquareYards)}, no kind" : $"{Name(s.Kind)}, {Yards(s.SquareYards)}?");

    static string Yards(double v) => v.ToString("#,0", CultureInfo.InvariantCulture) + " sq yds";
    static string Name(string kind) => kind.ToLowerInvariant();
    static string A(string kind) => kind == SketchKinds.Tree ? "trees" : kind == SketchKinds.Water ? "water" : "a " + Name(kind);

    static IEnumerable<string> Reasons(SketchShape s, bool several = false)
    {
        var why = s.Why ?? [];
        if (why.Contains(SketchWhy.Cross)) yield return "The marks inside look like a cross, which means sand.";
        if (why.Contains(SketchWhy.Scallops) && (why.Contains(SketchWhy.Cross) || !several)) yield return "The edge looks scalloped, which means trees.";
        string? said = why.FirstOrDefault() switch
        {
            SketchWhy.Mark => "There is a mark inside that may be a cross.",
            SketchWhy.InMound => "It is inside a larger outline, as bunkers cut in one mound are.",
            SketchWhy.RoundOthers => "Other shapes take up much of the inside, so it may be a mound.",
            SketchWhy.Wavy => several ? "Some have an edge that is only a little wavy." : "The edge is a little wavy, but not clearly scalloped.",
            SketchWhy.Narrow => "It is long and narrow, with no cross in it.",
            SketchWhy.BesideTree => several ? "Some are plain, but sit beside a tree of their own size." : "It is plain, but sits beside a tree of its own size.",
            SketchWhy.Dot => several ? "Some have a dot inside, like a trunk." : "There is a dot inside, like a trunk.",
            SketchWhy.Approach => "It is a plain shape near the line of play, close to the green.",
            SketchWhy.Plain => "It is a plain outline by the green, with no cross in it.",
            SketchWhy.FairwaySize => "It is large enough to be a fairway.",
            _ => null,
        };
        if (said is not null) yield return said;
        if (why.Contains(SketchWhy.Gap)) yield return several ? "Some outlines had a gap, which was closed." : why.Length > 1 && said is null ? "The outline also had a gap, which was closed." : "The outline had a gap, which was closed.";
    }

    // ───────────────────────────── the pen drawing beside the question ─────────────────────────────

    /// <summary>
    /// The part of a hole's scan a question is about, with what it asks about outlined, as a PNG <paramref name="width"/> by
    /// <paramref name="height"/>; null when the scan is gone.
    /// </summary>
    public static byte[]? Picture(string folder, HoleSketch sheet, SketchQuestion question, int width, int height)
    {
        string path = Path.Combine(folder, sheet.Scan);
        if (sheet.Frame.Length != 4 || sheet.Scan.Length == 0 || !File.Exists(path)) return null;
        using var scan = SKBitmap.Decode(path);
        if (scan is null) return null;
        var c = sheet.FrameCorners();
        Vec2 ex = c[1] - c[0], ey = c[3] - c[0];
        SKPoint At(Vec2 w)
        {
            var d = w - c[0];
            return new((float)((d.X * ex.X + d.Z * ex.Z) / (ex.X * ex.X + ex.Z * ex.Z) * scan.Width), (float)((d.X * ey.X + d.Z * ey.Z) / (ey.X * ey.X + ey.Z * ey.Z) * scan.Height));
        }
        var outlines = (question.Shapes.Count > 0 ? question.Shapes.Select(s => s.Points().Select(At).ToArray()) : [question.Outline.Select(At).ToArray()]).Where(o => o.Length > 2).ToList();
        if (outlines.Count == 0) return null;
        const float margin = 26;
        float x0 = outlines.Min(o => o.Min(p => p.X)) - margin, x1 = outlines.Max(o => o.Max(p => p.X)) + margin;
        float y0 = outlines.Min(o => o.Min(p => p.Y)) - margin, y1 = outlines.Max(o => o.Max(p => p.Y)) + margin;
        float scale = Math.Min(Math.Min(width / (x1 - x0), height / (y1 - y0)), 4);
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);
        canvas.Translate(width / 2f, height / 2f);
        canvas.Scale(scale);
        canvas.Translate(-(x0 + x1) / 2, -(y0 + y1) / 2);
        using (var image = SKImage.FromBitmap(scan)) canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKCubicResampler.Mitchell));
        using var fill = new SKPaint { Color = new SKColor(0xE9, 0xB9, 0x5F, 90), IsAntialias = true };
        using var edge = new SKPaint { Color = new SKColor(0xD2, 0x48, 0x0C), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width / 160f / scale, StrokeJoin = SKStrokeJoin.Round };
        foreach (var o in outlines)
        {
            using var builder = new SKPathBuilder();
            builder.AddPoly(o, true);
            using var shape = builder.Detach();
            canvas.DrawPath(shape, fill);
            canvas.DrawPath(shape, edge);
        }
        using var drawn = surface.Snapshot();
        using var data = drawn.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
