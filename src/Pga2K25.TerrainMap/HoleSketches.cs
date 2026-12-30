using System.Text.Json;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.TerrainMap;

/// <summary>
/// One hole's scanned sketch, tied to the ground: <see cref="Frame"/> holds the world X/Z under the printed map
/// frame's corners (top-left, top-right, bottom-right, bottom-left), so the images stay put if the routing or the
/// map's area changes later. Images are the straightened frame, top-left first.
/// </summary>
public sealed record HoleSketch
{
    public int Hole { get; init; }
    /// <summary>The pencil on a transparent background (PNG).</summary>
    public string Pencil { get; init; } = "";
    /// <summary>The whole straightened scan (JPEG).</summary>
    public string Scan { get; init; } = "";
    /// <summary>The traced lines in world X/Z (<see cref="SketchLines"/>, JSON); empty for sketches imported before tracing.</summary>
    public string Lines { get; init; } = "";
    public string Source { get; init; } = "";
    public int Page { get; init; }
    /// <summary>How well the page matched the hole's sheet (correlation, 0–1).</summary>
    public double Match { get; init; }
    public double[][] Frame { get; init; } = [];
    public DateTime Imported { get; init; }

    public Vec2[] FrameCorners() => Frame.Select(c => new Vec2(c[0], c[1])).ToArray();
}

/// <summary>A hole sheet's traced lines and shapes on the ground. <see cref="SketchLine.Xz"/> is X, Z, X, Z … in metres.</summary>
public sealed record SketchLines
{
    public int Version { get; init; } = 2;
    /// <summary>The darkness below which strokes counted as light; null when the sheet is drawn in one weight.</summary>
    public double? FaintBelow { get; init; }
    public List<SketchLine> Lines { get; init; } = [];
    /// <summary>The closed shapes drawn, largest first. Empty for sheets drawn in pencil, and those imported before shapes were read.</summary>
    public List<SketchShape> Shapes { get; init; } = [];
}

/// <summary>
/// One traced line: X, Z, X, Z … metres. <see cref="Construction"/>: a shot line, aim point, letter or hatching.
/// <see cref="Fine"/>: drawn on the green detail, several times the strip's scale, so it is fine work on the ground.
/// <see cref="Boundary"/>: out of bounds, or the letters that say so (<see cref="OutOfBounds"/>); <see cref="Picked"/> when that was set by hand.
/// </summary>
public sealed record SketchLine(bool Construction, double[] Xz, bool Fine = false, bool Boundary = false, bool Picked = false);

/// <summary>
/// One closed shape, its outline as X, Z, X, Z … metres. <see cref="Kind"/> is one of <see cref="SketchKinds"/>, read from
/// the drawing or, when <see cref="Picked"/>, set by hand. <see cref="Holes"/> and <see cref="Islands"/> are for
/// fairways found across the sheets: the holes it serves, and large patches inside it that aren't fairway.
/// <see cref="Added"/> is one the import left open, closed by a click on the map (<see cref="OpenShapes"/>).
/// </summary>
public sealed record SketchShape(string Kind, double[] Xz, double SquareYards, bool Picked = false, int[]? Holes = null, double[][]? Islands = null, bool Added = false)
{
    /// <summary>What the import told its kind by (<see cref="SketchWhy"/>); null on sheets imported before that was kept.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string[]? Why { get; init; }

    public IEnumerable<Vec2> Points() { for (int i = 0; i + 1 < Xz.Length; i += 2) yield return new Vec2(Xz[i], Xz[i + 1]); }

    public bool Contains(Vec2 p) => Inside(Xz, p) && Islands?.Any(i => Inside(i, p)) != true;

    static bool Inside(double[] xz, Vec2 p)
    {
        bool inside = false;
        for (int i = 0, j = xz.Length - 2; i + 1 < xz.Length; j = i, i += 2)
            if (xz[i + 1] > p.Z != xz[j + 1] > p.Z && p.X < (xz[j] - xz[i]) * (p.Z - xz[i + 1]) / (xz[j + 1] - xz[i + 1]) + xz[i]) inside = !inside;
        return inside;
    }

    public Vec2 Centre() => new(Points().Average(p => p.X), Points().Average(p => p.Z));
}

public sealed record HoleSketchSet
{
    public int Version { get; init; } = 1;
    public List<HoleSketch> Sheets { get; init; } = [];
    /// <summary>The fairways, found from every sheet's lines together, as neighbouring holes may share one.</summary>
    public List<SketchShape> Fairways { get; init; } = [];
    /// <summary>What the import didn't find and is to be left so (<see cref="SketchReview"/>).</summary>
    public List<SketchAnswer> Answers { get; init; } = [];
    /// <summary>What was built otherwise than drawn, and is to stay so.</summary>
    public List<SketchKept> Kept { get; init; } = [];
}

/// <summary>A difference between a hole's sketch and the hole as built that was looked at and left: which kind, and where (world metres).</summary>
public sealed record SketchKept(int Hole, string What, double X, double Z);

/// <summary>What happened to one scanned page; <see cref="Saved"/> when it was imported as <see cref="Hole"/>'s sketch.</summary>
public sealed record ScanResult(string Source, int Page, int? Hole, double Match, string Message, bool Saved = false);

/// <summary>
/// Imports scanned hole sheets with hand sketching on them. Each page's map frame is found and straightened,
/// matched against a fresh render of every hole's sheet (so page order doesn't matter and pages that aren't hole
/// sheets are skipped), and the pencil is separated from the print. Writes "&lt;course&gt; - Sketches/" with a PNG of
/// the pencil and a JPEG of the scan per hole, and sketches.json. Re-importing a hole replaces it.
/// </summary>
public static class HoleSketches
{
    public const string FileName = "sketches.json";
    /// <summary>Saved images, px per point (the frame is straightened at <see cref="SheetScan.PixelsPerPoint"/>).</summary>
    public const int SavedPixelsPerPoint = 2;
    /// <summary>Below this a page is not taken for any hole's sheet.</summary>
    public const double MinMatch = 0.3;
    /// <summary>… or a match down to this that is at least <see cref="StandsOutBy"/> ahead of every other hole's: a pale scan of the right sheet.</summary>
    public const double PaleMatch = 0.2;
    public const double StandsOutBy = 0.1;
    /// <summary>Below this match, the print is taken to show ground reshaped since, and pencil is told from print by its ink.</summary>
    public const double InkBelowMatch = 0.55;
    /// <summary>A page may take its next-best hole when its best is taken, if that one matched within this.</summary>
    public const double NearTie = 0.05;
    /// <summary>… unless it is this far ahead of the next hole: then the print does fit, and only the scan is poor.</summary>
    public const double InkUnlessAheadBy = 0.15;
    /// <summary>When more than this share of the "pencil" a page leaves is contour brown, its print isn't today's.</summary>
    public const double PrintLeftAsPencil = 0.2;
    /// <summary>Matched on route and grid alone, a page must beat its next hole by this.</summary>
    public const double ClearBy = 0.04;
    /// <summary>A page placed by its position in the scan must have matched that hole within this of its best.</summary>
    public const double OrderWithin = 0.12;
    static readonly SKColor Graphite = new(0x26, 0x26, 0x26);
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static string FolderFor(string outputDir, string courseStem) => Path.Combine(outputDir, $"{courseStem} - Sketches");

    public static HoleSketchSet Load(string folder)
    {
        return KeptFile.Read(Path.Combine(folder, FileName), t => JsonSerializer.Deserialize<HoleSketchSet>(t, Json)) ?? new HoleSketchSet();
    }

    public static void Save(string folder, HoleSketchSet set)
    {
        KeptFile.Write(Path.Combine(folder, FileName), JsonSerializer.Serialize(set with { Sheets = set.Sheets.OrderBy(s => s.Hole).ToList() }, Json));
    }

    /// <summary>
    /// Removes a hole's sketch and its images. A fairway goes with the last of its holes; the next import works them
    /// out afresh.
    /// </summary>
    public static void Remove(string folder, int hole)
    {
        var set = Load(folder);
        foreach (var s in set.Sheets.Where(s => s.Hole == hole))
            foreach (var f in new[] { s.Pencil, s.Scan, s.Lines })
                if (f.Length > 0 && File.Exists(Path.Combine(folder, f))) File.Delete(Path.Combine(folder, f));
        Save(folder, set with
        {
            Sheets = set.Sheets.Where(s => s.Hole != hole).ToList(),
            Fairways = set.Fairways.Where(f => f.Holes?.Any(n => n != hole && set.Sheets.Any(s => s.Hole == n)) == true).ToList(),
            Answers = set.Answers.Where(a => a.Hole != hole).ToList(),
            Kept = set.Kept.Where(k => k.Hole != hole).ToList(),
        });
    }

    /// <summary>
    /// Sets what a shape on hole <paramref name="hole"/>'s sheet (0: one of the set's fairways) is, by hand. Kept when the
    /// sheet is imported again. False when the shape is no longer there.
    /// </summary>
    public static bool SetKind(string folder, int hole, SketchShape shape, string kind)
    {
        var set = Load(folder);
        static bool Replace(List<SketchShape> shapes, SketchShape shape, string kind)
        {
            int i = shapes.FindIndex(s => s.Xz.AsSpan().SequenceEqual(shape.Xz));
            if (i < 0) return false;
            shapes[i] = shapes[i] with { Kind = kind, Picked = true };
            return true;
        }
        if (hole == 0)
        {
            if (!Replace(set.Fairways, shape, kind)) return false;
            Save(folder, set);
            return true;
        }
        if (set.Sheets.FirstOrDefault(s => s.Hole == hole) is not { Lines.Length: > 0 } sheet) return false;
        string path = Path.Combine(folder, sheet.Lines);
        if (LoadLines(path) is not { } lines) return false;
        if (!Replace(lines.Shapes, shape, kind))
        {
            // An open shape isn't on the sheet's list until it is said what it is.
            if (!shape.Added) return false;
            lines.Shapes.Add(shape with { Kind = kind, Picked = true });
        }
        WriteLines(path, lines);
        return true;
    }

    /// <summary>Saves that something the import didn't find is to be left so. It stands in for an earlier answer about the same ground.</summary>
    public static void SaveAnswer(string folder, SketchAnswer answer)
    {
        var set = Load(folder);
        Save(folder, set with { Answers = [.. set.Answers.Where(a => a.Hole != answer.Hole || a.About != answer.About || a.To < answer.From || a.From > answer.To), answer] });
    }

    /// <summary>Forgets what was left as built on a hole, so its differences are listed again.</summary>
    public static void PutBack(string folder, int hole)
    {
        var set = Load(folder);
        Save(folder, set with { Kept = set.Kept.Where(k => k.Hole != hole).ToList() });
    }

    /// <summary>Saves that a hole is to stay as built where it differs from its sketch.</summary>
    public static void Keep(string folder, SketchKept kept)
    {
        var set = Load(folder);
        Save(folder, set with { Kept = [.. set.Kept, kept] });
    }

    /// <summary>Sets by hand whether a line on a hole's sheet is out of bounds. False when the line is no longer there.</summary>
    public static bool SetBoundary(string folder, int hole, SketchLine line, bool boundary)
    {
        if (Load(folder).Sheets.FirstOrDefault(s => s.Hole == hole) is not { Lines.Length: > 0 } sheet) return false;
        string path = Path.Combine(folder, sheet.Lines);
        if (LoadLines(path) is not { } lines || lines.Lines.FindIndex(l => l.Xz.AsSpan().SequenceEqual(line.Xz)) is not (>= 0 and var i)) return false;
        lines.Lines[i] = lines.Lines[i] with { Boundary = boundary, Picked = true };
        WriteLines(path, lines);
        return true;
    }

    /// <summary>Finds the fairways again from the saved sheets, after something was set by hand. <paramref name="play"/>: each hole's back tee, aim points and green.</summary>
    public static void FindFairways(string folder, IReadOnlyDictionary<int, IReadOnlyList<Vec2>> play) => Save(folder, WithFairways(Load(folder), folder, play, out _));

    /// <summary>The same, with the lines of play read from the course as it is now.</summary>
    public static void FindFairways(string folder, string coursePath) => FindFairways(folder, PlayOf(Maps.CourseLayers.From(CourseFile.Load(coursePath).ReadModel())));

    /// <summary>Each hole's line of play: back tee, aim points, green.</summary>
    public static Dictionary<int, IReadOnlyList<Vec2>> PlayOf(Maps.CourseLayers layers) =>
        layers.Holes.GroupBy(o => o.Hole.Number).ToDictionary(g => g.Key, g => (IReadOnlyList<Vec2>)[g.First().BackTee, .. g.First().Route]);

    /// <summary>
    /// The out-of-bounds lines marked, greens parted from their approaches, and the fairways found, from every saved sheet
    /// together. A hole with a fairway found so doesn't need the one closed on its own sheet.
    /// </summary>
    static HoleSketchSet WithFairways(HoleSketchSet set, string folder, IReadOnlyDictionary<int, IReadOnlyList<Vec2>> play, out Dictionary<int, SketchLines> sheets)
    {
        var saved = set.Sheets.Where(s => s.Lines.Length > 0).Select(s => (s.Hole, File: Path.Combine(folder, s.Lines), Lines: LoadLines(Path.Combine(folder, s.Lines))))
            .Where(s => s.Lines is not null).ToList();
        sheets = OutOfBounds.Mark(saved.ToDictionary(s => s.Hole, s => s.Lines!));
        foreach (int hole in sheets.Keys.Where(play.ContainsKey).ToList())
            sheets[hole] = SketchFairways.PartGreens(sheets[hole], play[hole], play.Where(p => p.Key != hole).Select(p => p.Value[^1]));
        var fairways = SketchFairways.Find(sheets, play);
        set = set with { Fairways = KeepPicked(fairways, set.Fairways) };
        foreach (var (hole, file, _) in saved)
        {
            sheets[hole].Shapes.RemoveAll(s => !s.Picked && (s is { Kind: SketchKinds.Fairway, SquareYards: >= PenSheet.FairwayYards } && set.Fairways.Any(f => f.Holes!.Contains(hole))
                // A fairway with a wavy edge, taken for trees.
                || s is { Kind: SketchKinds.Tree, SquareYards: >= SheetFairways.LargeTrees } && CoveredBy(s, fairways) > 0.5));
            WriteLines(file, sheets[hole]);
        }
        return set;
    }

    /// <summary>How much of a shape (0–1) lies in these.</summary>
    static double CoveredBy(SketchShape shape, List<SketchShape> by)
    {
        var points = shape.Points().ToList();
        int all = 0, on = 0;
        for (double x = points.Min(p => p.X); x < points.Max(p => p.X); x += 2)
            for (double z = points.Min(p => p.Z); z < points.Max(p => p.Z); z += 2)
                if (new Vec2(x, z) is var at && shape.Contains(at)) { all++; if (by.Any(f => f.Contains(at))) on++; }
        return all == 0 ? 0 : (double)on / all;
    }

    /// <summary>Hole sheet frame straightened at <see cref="SheetScan.PixelsPerPoint"/>.</summary>
    static SKSizeI FrameSize(int k) => new((int)Math.Round(HoleSheet.MapRectPoints.Width * k), (int)Math.Round(HoleSheet.MapRectPoints.Height * k));

    public static List<ScanResult> Import(string coursePath, IReadOnlyList<string> scanFiles, string folder, HoleSheetOptions options,
        IProgress<string>? log = null, string? printedSheets = null)
    {
        var course = CourseFile.Load(coursePath).ReadModel();
        if (course.Holes.Count == 0) throw new InvalidOperationException("The course has no holes, so there are no hole sheets to match.");
        var layers = Maps.CourseLayers.From(course);
        int k = SheetScan.PixelsPerPoint;
        var size = FrameSize(k);
        var page = new SKSize(HoleSheet.PageWidth, HoleSheet.PageHeight);

        // 1. Find and straighten each page's frame.
        var results = new List<ScanResult>();
        var pages = new List<(ScanPage Page, SKBitmap Rect, FrameFit Fit, (SheetCode Code, bool UpsideDown)? Code)>();
        foreach (var file in scanFiles)
            foreach (var p in ScanPages.Load(file))
            {
                using var scan = p.Bitmap;
                var fit = SheetScan.FindFrame(scan, page, HoleSheet.MapRectPoints);
                if (fit is null)
                {
                    results.Add(new ScanResult(p.File, p.Page, null, 0, "no hole-sheet map frame found"));
                    log?.Report($"{Path.GetFileName(p.File)} p{p.Page}: no hole-sheet map frame found, skipped.");
                    continue;
                }
                pages.Add((p, SheetScan.Rectify(scan, fit.Corners, size), fit, SheetCode.Read(scan, fit)));
            }
        if (pages.Count == 0) return results;
        // 2. A page with a code on it says which hole it is and where its map sits; the rest are matched by their looks.
        var matched = new List<Matched>();
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4) };
        var codes = new (SheetCode Code, bool UpsideDown, int HoleIndex, string Note)?[pages.Count];
        for (int pi = 0; pi < pages.Count; pi++)
        {
            if (pages[pi].Code is not { } c) continue;
            var (index, note) = HoleOf(c.Code, course, layers, options);
            if (index is { } at) codes[pi] = (c.Code, c.UpsideDown, at, note);
            else log?.Report($"{Path.GetFileName(pages[pi].Page.File)} p{pages[pi].Page.Page}: {note}");
        }
        int coded = codes.Count(c => c is not null);
        if (coded > 0) log?.Report($"Read the printed code on {coded} of {pages.Count} page(s).");
        var byCode = new Matched?[pages.Count];
        Parallel.For(0, pages.Count, parallel, pi =>
        {
            if (codes[pi] is { } c) byCode[pi] = MatchByCode(pi, pages[pi].Rect, c.Code, c.HoleIndex, c.UpsideDown, course, layers, options, size, printedSheets);
        });
        for (int pi = 0; pi < pages.Count; pi++)
            if (byCode[pi] is { } m)
            {
                matched.Add(m);
                log?.Report($"{Path.GetFileName(pages[pi].Page.File)} p{pages[pi].Page.Page}: hole {course.Holes[m.HoleIndex].Number}, by its printed code{(m.Flip ? ", upside down" : "")}{codes[pi]!.Value.Note}" +
                            $"{(m.ByInk ? "; the ground has been reshaped since it was printed" : "")}.");
            }
        if (coded < pages.Count)
            matched.AddRange(MatchByLooks(course, layers, options, size, pages, Enumerable.Range(0, pages.Count).Where(pi => byCode[pi] is null).ToList(),
                matched.Select(m => m.HoleIndex).ToHashSet(), printedSheets, results, parallel, log));

        // 3. Separate the pencil and save.
        var set = Load(folder);
        Directory.CreateDirectory(folder);
        // Drawn in pen on a colour scan: read by its ink, at a finer scale, green detail and all. The slow part, so several at once.
        var penned = new SketchLines?[pages.Count];
        Parallel.ForEach(matched.GroupBy(m => m.HoleIndex).Select(g => g.MaxBy(m => m.Score)!), parallel, m =>
            penned[m.Page] = ReadIfPen(pages[m.Page].Page, pages[m.Page].Fit, m, course, layers, folder, printedSheets));
        var saved = new HashSet<int>();
        foreach (var m in matched.OrderByDescending(m => m.Score))
        {
            var (p, rect, _, _) = pages[m.Page];
            var hole = course.Holes[m.HoleIndex];
            if (!saved.Add(hole.Number))
            {
                results.Add(new ScanResult(p.File, p.Page, hole.Number, m.Score, $"another page matched hole {hole.Number} better; skipped"));
                continue;
            }
            string stem = $"Hole_{hole.Number:00}";
            var layout = HoleSheet.LayoutFor(layers, hole, m.Options);
            var corners = layout.FrameCorners();
            var scanRect = rect;
            var norm = m.Norm;
            var before = set.Sheets.FirstOrDefault(s => s.Hole == hole.Number) is { Lines.Length: > 0 } old ? LoadLines(Path.Combine(folder, old.Lines)) : null;
            void Keep(SketchLines lines, string message)
            {
                lines = KeepPicked(lines, before);
                WriteLines(Path.Combine(folder, stem + " lines.json"), lines);
                set.Sheets.RemoveAll(s => s.Hole == hole.Number);
                set.Sheets.Add(new HoleSketch
                {
                    Hole = hole.Number, Pencil = stem + " pencil.png", Scan = stem + " scan.jpg", Lines = stem + " lines.json",
                    Source = Path.GetFileName(p.File), Page = p.Page, Match = Math.Round(m.Score, 3),
                    Frame = corners.Select(c => new[] { Math.Round(c.X, 3), Math.Round(c.Z, 3) }).ToArray(),
                    Imported = DateTime.Now,
                });
                results.Add(new ScanResult(p.File, p.Page, hole.Number, m.Score, message, Saved: true));
            }

            if (penned[m.Page] is { } drawn)
            {
                Keep(drawn, $"hole {hole.Number}, {drawn.Lines.Count} lines");
                log?.Report($"Hole {hole.Number}: read as pen.");
                continue;
            }
            if (m.Flip)
            {
                scanRect = Rotate180(rect);
                norm = SheetScan.PaperNormalised(scanRect);
            }
            // The print moved onto the scan's, tile by tile, where the paper wasn't flat.
            // A page that matches its sheet poorly was printed from ground that has been reshaped since: today's
            // contours can't explain the printed ones (and would cut the pencil where they cross it), so the sheet is
            // compared without its contours and strokes are told from print by their ink instead.
            bool byInk = m.ByInk;
            var rgbaPixels = scanRect.GetPixelSpan().ToArray();
            // Without its contours a sheet is lined up with the scan's black ink alone (its brown taken out too).
            byte[] AlignedBare() => SheetScan.AlignTo(WithoutBrown(scanRect, 20), m.Sheet.Bare, size.Width, size.Height);
            var reference = byInk ? AlignedBare() : SheetScan.AlignTo(norm, m.Sheet.Norm, size.Width, size.Height);
            var score = SheetScan.PencilScore(scanRect, norm, reference);
            if (!byInk)
            {
                double left = SketchTracer.BrownShare(score, norm, rgbaPixels, size.Width, size.Height);
                if (left > PrintLeftAsPencil)
                {
                    byInk = true;
                    log?.Report($"Hole {course.Holes[m.HoleIndex].Number}: its printed contours aren't today's (the ground has been reshaped since it was printed), so pencil is told from print by its ink.");
                    reference = AlignedBare();
                    score = SheetScan.PencilScore(scanRect, norm, reference);
                }
            }
            // Only pencil on the map strip is on the ground; writing in the notes column stays on the paper. The
            // frame line itself is kept out: the alignment can move it.
            var strip = m.Sheet.Kind == HoleSheetLayout.Strip ? HoleSheet.Within(layout.StripPoints, new SKRect(0, 0, size.Width, size.Height))
                : new SKRect(0, 0, size.Width, size.Height);
            strip.Inflate(-SheetScan.AlignReach, -SheetScan.AlignReach);
            MaskOutside(score, size, strip);
            var traced = SketchTracer.Trace(score, norm, size.Width, size.Height, out double? faintBelow, byInk ? rgbaPixels : null,
                ((int)strip.Left, (int)strip.Top, (int)strip.Right - 1, (int)strip.Bottom - 1));
            if (byInk)
            {
                // What is left of the printed route (black, so its ink doesn't give it away) runs along the route.
                var onPage = layout.Projection(new SKRect(0, 0, size.Width, size.Height));
                var route = layers.Holes.Single(h => h.Hole.Number == hole.Number).Route.Prepend(layout.BackTee).Select(q => onPage.Map(q)).ToList();
                traced.RemoveAll(t => ShareNear(route, t.Points, 2 * SheetScan.PixelsPerPoint) >= 0.7);
                KeepNear(score, size, traced);
            }
            var alpha = SheetScan.PencilAlpha(score, size.Width, size.Height);
            SavePencil(Path.Combine(folder, stem + " pencil.png"), alpha, size, k);
            SaveScan(Path.Combine(folder, stem + " scan.jpg"), scanRect, k);
            if (m.Flip) scanRect.Dispose();

            int firm = traced.Count(t => !t.Construction), faint = traced.Count - firm;
            Keep(OnGround(traced, faintBelow, corners, size),
                $"hole {hole.Number}, {firm} line{(firm == 1 ? "" : "s")}" + (faint > 0 ? $" and {faint} construction mark{(faint == 1 ? "" : "s")} (shot lines, aim points, hatching)" : ""));
        }
        foreach (var (_, rect, _, _) in pages) rect.Dispose();
        set = WithFairways(set, folder, PlayOf(layers), out var onGround);
        for (int i = 0; i < results.Count; i++)
            if (results[i] is { Saved: true, Hole: { } hole } r && onGround.GetValueOrDefault(hole) is { Shapes.Count: > 0 } lines)
                results[i] = r with { Message = $"hole {hole}: {Describe(lines, set.Fairways.Where(f => f.Holes!.Contains(hole)), hole)}" };
        Save(folder, set);
        log?.Report($"Sketches for {saved.Count} hole(s) saved: {folder}");
        return results.OrderBy(r => r.Source, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Page).ToList();
    }

    /// <summary>The page's drawing, its pencil and scan pictures saved, when it was drawn in pen; null for pencil, which is read another way.</summary>
    static SketchLines? ReadIfPen(ScanPage page, FrameFit fit, Matched m, CourseModel course, Maps.CourseLayers layers, string folder, string? printedSheets)
    {
        var hole = course.Holes[m.HoleIndex];
        string stem = $"Hole_{hole.Number:00}";
        const int fine = PenSheet.PixelsPerPoint;
        var fineSize = FrameSize(fine);
        var (print, sheet) = RenderFrame(course, layers, hole, m.Options, m.Datum, m.Sea, fine);
        using var fresh = print;
        using var built = m.Sheet.Built ? BuiltFrame(Path.Combine(printedSheets!, $"Hole_{m.Options.AsPrinted?.Hole ?? hole.Number:00}.png"), fineSize) : null;
        using var whole = SKBitmap.Decode(page.Encoded);
        using var straight = SheetScan.Rectify(whole, fit.Corners, fineSize);
        using var turned = m.Flip ? Rotate180(straight) : null;
        var pen = PenSheet.Read(turned ?? straight, built ?? fresh, contoursAsPrinted: !m.ByInk);
        if (!pen.IsPen) return null;
        var corners = HoleSheet.LayoutFor(layers, hole, m.Options).FrameCorners();
        var lines = ReadPen(pen, sheet, corners, layers.Holes.Where(o => o.Route.Count > 0).Select(o => o.Route[^1]), course.Holes.SelectMany(o => o.Tees));
        SavePencil(Path.Combine(folder, stem + " pencil.png"), pen.Ink.Select(i => i ? (byte)255 : (byte)0).ToArray(), fineSize, fine,
            HoleSheet.Within(sheet.StripPoints, new SKRect(0, 0, fineSize.Width, fineSize.Height)));
        SaveScan(Path.Combine(folder, stem + " scan.jpg"), turned ?? straight, fine);
        return lines;
    }

    /// <summary>A page and the hole it is, with the sheet it is read against: that sheet's options, 0 ft and whether that is the sea.</summary>
    sealed record Matched(int Page, int HoleIndex, double Score, bool Flip, byte[] Norm, bool ByInk, Candidate Sheet, HoleSheetOptions Options, double Datum, bool Sea);

    /// <summary>
    /// The hole a printed code belongs to now, and what to say about it: the hole it names; or, when the holes have been
    /// renumbered since, the one whose tee and green are where the sheet has them; or none, when the sheet is another course's.
    /// </summary>
    static (int? HoleIndex, string Note) HoleOf(SheetCode code, CourseModel course, Maps.CourseLayers layers, HoleSheetOptions options)
    {
        // The green as the sheet had it: straight up the page, short of the ground shown beyond it.
        var printed = code.Layout();
        var green = printed.BackTee + printed.Forward * (printed.Along.To - options.MetresBeyondGreen);
        var play = Enumerable.Range(0, course.Holes.Count).Select(i =>
        {
            var hole = course.Holes[i];
            return (Index: i, hole.Number, Off: Math.Max(Vec2.Distance(layers.Holes.Single(h => h.Hole.Number == hole.Number).BackTee, code.BackTee),
                Vec2.Distance(hole.GreenAnchor, green)));
        }).ToList();
        var named = play.Where(h => h.Number == code.Hole).Select(h => ((int Index, int Number, double Off)?)h).FirstOrDefault();
        if (named is { Off: < SameHoleWithin } same)
            return (same.Index, same.Off < MovedBeyond ? "" : "; its tee or green has moved a little since it was printed, so the drawing is where it was drawn");
        var near = play.MinBy(h => h.Off);
        if (near.Off < SameHoleWithin) return (near.Index, $" (printed as hole {code.Hole}, and renumbered since)");
        if (named is { } moved && code.Course == SheetCode.HashOf(course.Name))
            return (moved.Index, "; the hole has been rerouted since it was printed, so the drawing is where it was drawn, and some of the printed route may show in it");
        return (null, "its printed code is for another course, or a hole this one no longer has; matching it by its looks instead.");
    }

    /// <summary>A hole within this (m) of where a printed code has its tee and green is the same hole.</summary>
    const double SameHoleWithin = 40;
    /// <summary>… and beyond this it is worth saying that it moved.</summary>
    const double MovedBeyond = 2;

    /// <summary>A page placed by its code: its sheet drawn again as it was printed, to tell the drawing from the print.</summary>
    static Matched MatchByCode(int page, SKBitmap rect, SheetCode code, int holeIndex, bool upsideDown, CourseModel course, Maps.CourseLayers layers,
        HoleSheetOptions options, SKSizeI size, string? printedSheets)
    {
        var hole = course.Holes[holeIndex];
        var asPrinted = options with { Layout = HoleSheetLayout.Strip, GreenInsetYards = code.InsetYards, AsPrinted = code };
        using var turned = upsideDown ? Rotate180(rect) : null;
        var norm = SheetScan.PaperNormalised(turned ?? rect);
        var thumb = SheetScan.Thumbnail(norm, size.Width, size.Height);
        double Alike(float[] sheet, double share) => SheetScan.CorrelationLeft(thumb, sheet, size.Width / 6, (int)(share * (size.Width / 6)));

        var (fresh, _) = Render(course, layers, hole, asPrinted, code.DatumMetres, code.SeaLevel, size, null);
        var sheet = new Candidate(fresh.Norm, fresh.Thumb, false, HoleSheetLayout.Strip, 0, code.InsetYards, fresh.Bare, fresh.InkThumb, fresh.StripShare);
        double score = Alike(fresh.Thumb, fresh.StripShare);
        if (HasOutOfBounds(layers, hole, asPrinted))
        {
            var marked = WithOutOfBounds(asPrinted, true);
            var (old, _) = Render(course, layers, hole, marked, code.DatumMetres, code.SeaLevel, size, null);
            if (ShowsOutOfBounds(norm, old.Norm, fresh.Norm, size))
            {
                (asPrinted, fresh) = (marked, old);
                sheet = sheet with { Norm = old.Norm, Thumb = old.Thumb, Bare = old.Bare, InkThumb = old.InkThumb, OutOfBounds = true };
                score = Alike(old.Thumb, old.StripShare);
            }
        }
        // The build's own picture of the sheet, when its code is the same, shows the ground as it was then.
        string built = printedSheets is null ? "" : Path.Combine(printedSheets, $"Hole_{code.Hole:00}.png");
        if (File.Exists(built) && CodeOfBuilt(built) == code && BuiltSheet(built, size) is { } b && Alike(b.Thumb, fresh.StripShare) is var asBuilt && asBuilt > score)
        {
            score = asBuilt;
            sheet = sheet with { Norm = b.Norm, Thumb = b.Thumb, Built = true, Bare = b.Bare, InkThumb = b.InkThumb };
        }
        // Do the printed contours still fit the ground? The sheet then matches better with its contours than without them.
        // A little is enough: contours that don't fit are caught again by the brown ink they leave.
        bool byInk = score < InkBelowMatch
            && score < Alike(SheetScan.Thumbnail(sheet.Bare, size.Width, size.Height), fresh.StripShare) + ContoursFitBy;
        // The page's own (unturned) norm, as the other way of matching leaves it.
        return new Matched(page, holeIndex, score, upsideDown, upsideDown ? SheetScan.PaperNormalised(rect) : norm, byInk, sheet, asPrinted, code.DatumMetres, code.SeaLevel);
    }

    /// <summary>A coded page that matches its sheet poorly still fits its contours when the sheet without them matches worse by this.</summary>
    const double ContoursFitBy = 0.03;

    /// <summary>The code on a sheet picture from the Hole sheets build.</summary>
    static SheetCode? CodeOfBuilt(string png)
    {
        using var bmp = SKBitmap.Decode(png);
        if (bmp is null) return null;
        float s = bmp.Width / HoleSheet.PageWidth;
        var r = HoleSheet.MapRectPoints;
        return SheetCode.Read(bmp, new FrameFit([new(r.Left * s, r.Top * s), new(r.Right * s, r.Top * s), new(r.Right * s, r.Bottom * s), new(r.Left * s, r.Bottom * s)], 1))?.Code;
    }

    /// <summary>
    /// Matches pages without a code (<paramref name="mine"/>: which of <paramref name="pages"/>), such as sheets printed before 7.2,
    /// to the holes not yet <paramref name="taken"/>, by comparing each with every hole's sheet.
    /// </summary>
    static List<Matched> MatchByLooks(CourseModel course, Maps.CourseLayers layers, HoleSheetOptions options, SKSizeI size,
        List<(ScanPage Page, SKBitmap Rect, FrameFit Fit, (SheetCode Code, bool UpsideDown)? Code)> pages, List<int> mine, HashSet<int> taken,
        string? printedSheets, List<ScanResult> results, ParallelOptions parallel, IProgress<string>? log)
    {
        log?.Report($"Rendering {course.Holes.Count} hole sheets to match {mine.Count} page(s) against…");

        // 1. Each hole's sheet as it would print now, normalised the same way as the scans; and, when the Hole sheets
        //    build's PNGs are given, the sheet as last built, which is usually what was printed. Where the ground has
        //    changed since, only the built sheet still explains the printed contours.
        //    Sheets printed before 2.5 used the full-width layout, and strip sheets printed before 3.2 have no green
        //    inset, so each hole is rendered each of those ways.
        var (datum, sea) = HoleSheetBuilder.PlotDatum(course, options);
        (HoleSheetLayout Kind, double Inset)[] kinds = new[]
        {
            (HoleSheetLayout.Strip, options.GreenInsetYards), (HoleSheetLayout.Strip, 0.0), (HoleSheetLayout.FullWidth, 0.0),
        }.Distinct().ToArray();
        HoleSheetOptions As((HoleSheetLayout Kind, double Inset) k) => options with { Layout = k.Kind, GreenInsetYards = k.Inset };
        int n = course.Holes.Count;
        var references = new Reference[n * kinds.Length];
        Parallel.For(0, references.Length, parallel, j =>
        {
            int i = j % n;
            references[j] = Render(course, layers, course.Holes[i], As(kinds[j / n]), datum, sea, size);
            if (j < n) log?.Report($"Rendered hole {course.Holes[i].Number}'s sheet.");
        });
        // Per hole, the sheets to compare a page against. A built sheet is in whichever layout its fresh render looks more like.
        var candidates = new List<Candidate>[n];
        for (int i = 0; i < n; i++)
        {
            candidates[i] = kinds.Select((k, t) => new Candidate(references[t * n + i].Norm, references[t * n + i].Thumb, false, k.Kind, 0, k.Inset, references[t * n + i].Bare, references[t * n + i].InkThumb, references[t * n + i].StripShare)).ToList();
            if (printedSheets is not null && BuiltSheet(Path.Combine(printedSheets, $"Hole_{course.Holes[i].Number:00}.png"), size) is { } b)
            {
                int like = Enumerable.Range(0, kinds.Length).MaxBy(t => SheetScan.Correlation(b.Thumb, references[t * n + i].Thumb));
                candidates[i].Add(new Candidate(b.Norm, b.Thumb, true, kinds[like].Kind, 0, kinds[like].Inset, b.Bare, b.InkThumb, references[like * n + i].StripShare));
            }
        }
        // Sheets printed before 8.1 show the course's out-of-bounds areas; where there are any, each layout is drawn with them too.
        var marks = Enumerable.Range(0, n).Where(i => HasOutOfBounds(layers, course.Holes[i], options)).SelectMany(i => kinds.Select(k => (Hole: i, Kind: k))).ToArray();
        var marked = new Reference[marks.Length];
        Parallel.For(0, marks.Length, parallel, j => marked[j] = Render(course, layers, course.Holes[marks[j].Hole], WithOutOfBounds(As(marks[j].Kind), true), datum, sea, size));
        for (int j = 0; j < marks.Length; j++)
            candidates[marks[j].Hole].Add(new Candidate(marked[j].Norm, marked[j].Thumb, false, marks[j].Kind.Kind, 0, marks[j].Kind.Inset, marked[j].Bare, marked[j].InkThumb, marked[j].StripShare) { OutOfBounds = true });
        var pageNorms = new byte[pages.Count][];
        var pageThumbs = new float[pages.Count][];
        var pageInk = new float[pages.Count][];
        foreach (int pi in mine)
        {
            pageNorms[pi] = SheetScan.PaperNormalised(pages[pi].Rect);
            pageThumbs[pi] = SheetScan.Thumbnail(pageNorms[pi], size.Width, size.Height);
            pageInk[pi] = InkThumb(pages[pi].Rect, pageNorms[pi]);
        }
        // On a strip sheet only the map strip is compared: the notes column holds handwriting, and headings that change
        // with the hole's par.
        int thumbW = size.Width / 6, inkW = size.Width / 12;
        double Alike(float[] page, Candidate c, bool ink, bool flip) => SheetScan.CorrelationLeft(page, ink ? c.InkThumb : c.Thumb,
            ink ? inkW : thumbW, (int)(c.StripShare * (ink ? inkW : thumbW)), flip);

        // A page's closest sheet (either way up), and the closest of any other hole's.
        ((int Hole, double Score, bool Flip, Candidate Sheet) Best, double RunnerUp) Closest(int pi)
        {
            var scores = Enumerable.Range(0, n)
                .SelectMany(i => candidates[i].SelectMany(c => new[]
                {
                    (Hole: i, Score: Alike(pageThumbs[pi], c, false, false), Flip: false, Sheet: c),
                    (Hole: i, Score: Alike(pageThumbs[pi], c, false, true), Flip: true, Sheet: c),
                }))
                .OrderByDescending(x => x.Score).ToList();
            var best = scores[0];
            return (best, scores.FirstOrDefault(x => x.Hole != best.Hole).Score);
        }

        // A page's best sheet per hole, best hole first.
        List<(int Hole, double Score, bool Flip, Candidate Sheet)> Ranked(int pi, bool byInk)
        {
            var look = byInk ? pageInk[pi] : pageThumbs[pi];
            return Enumerable.Range(0, n).Select(i => candidates[i].SelectMany(c => new[]
                {
                    (Hole: i, Score: Alike(look, c, byInk, false), Flip: false, Sheet: c),
                    (Hole: i, Score: Alike(look, c, byInk, true), Flip: true, Sheet: c),
                }).MaxBy(x => x.Score))
                .OrderByDescending(x => x.Score).ToList();
        }

        // The same hole's sheet with or without its out-of-bounds line, whichever the page has: a line that only clips a
        // corner hardly moves the match, but would be read as drawn.
        (int Hole, double Score, bool Flip, Candidate Sheet) AsMarked((int Hole, double Score, bool Flip, Candidate Sheet) best, int pi)
        {
            var c = best.Sheet;
            if (c.Built || candidates[best.Hole].FirstOrDefault(o => !o.Built && o.OutOfBounds != c.OutOfBounds && o.Kind == c.Kind && o.InsetYards == c.InsetYards && o.ShiftFeet == c.ShiftFeet) is not { } other) return best;
            var (with, without) = c.OutOfBounds ? (c, other) : (other, c);
            using var upright = best.Flip ? Rotate180(pages[pi].Rect) : null;
            bool shows = ShowsOutOfBounds(upright is null ? pageNorms[pi] : SheetScan.PaperNormalised(upright), with.Norm, without.Norm, size);
            return shows == c.OutOfBounds ? best : best with { Sheet = other };
        }

        // 2. The heights on a sheet are measured from the plot's lowest point, which moves when the ground there is
        //    reworked (or the terrain model improves), shifting every printed contour off today's. Per scan file, the
        //    best-matched page finds how far its print's heights are off, within one index-contour period, and every
        //    hole is rendered that way too. Sea-level heights don't move.
        if (!sea)
            foreach (var file in mine.Select(pi => pages[pi].Page.File).Distinct())
            {
                var filePages = mine.Where(pi => pages[pi].Page.File == file).ToList();
                var (lead, leadBest) = filePages.Select(pi => (pi, Closest(pi).Best)).MaxBy(x => x.Best.Score);
                using var upright = leadBest.Flip ? Rotate180(pages[lead].Rect) : null;
                var leadScan = upright ?? pages[lead].Rect;
                var fit = FitDatum(course, layers, course.Holes[leadBest.Hole], WithOutOfBounds(As((leadBest.Sheet.Kind, leadBest.Sheet.InsetYards)), leadBest.Sheet.OutOfBounds), datum, size,
                    leadScan, upright is null ? pageNorms[lead] : SheetScan.PaperNormalised(upright), parallel);
                if (Math.Abs(fit.Shift) < 0.05 || fit.Score < fit.AtZero + 0.02) continue;
                if (candidates.Any(cs => cs.Any(c => Math.Abs(c.ShiftFeet - fit.Shift) < 0.05))) continue;   // another file's print
                log?.Report($"{Path.GetFileName(file)}: the printed heights read {Math.Abs(fit.Shift):0.0} ft {(fit.Shift > 0 ? "lower" : "higher")} than " +
                            $"today's (the plot's lowest point has moved since it was printed); matching the contours as printed.");
                var used = filePages.SelectMany(pi => Closest(pi).Best.Sheet is var c && c.OutOfBounds ? new[] { (c.Kind, c.InsetYards, true), (c.Kind, c.InsetYards, false) } : [(c.Kind, c.InsetYards, false)]).Distinct().ToArray();
                var shifted = new Reference[n * used.Length];
                Parallel.For(0, shifted.Length, parallel, j =>
                    shifted[j] = Render(course, layers, course.Holes[j % n], WithOutOfBounds(As((used[j / n].Item1, used[j / n].Item2)), used[j / n].Item3), datum + fit.Shift / TerrainSurvey.FeetPerMetre, sea, size));
                for (int j = 0; j < shifted.Length; j++)
                    candidates[j % n].Add(new Candidate(shifted[j].Norm, shifted[j].Thumb, false, used[j / n].Item1, fit.Shift, used[j / n].Item2, shifted[j].Bare, shifted[j].InkThumb, shifted[j].StripShare) { OutOfBounds = used[j / n].Item3 });
            }

        // 3. Match each page to a hole (either way up). A page that matches nothing well was printed from ground that
        //    has been reshaped since, so it is matched again on what a sheet shows whatever its ground: the route, its
        //    ticks and numbers and the grid's labels. Each hole takes its best page; a page that loses its hole to a
        //    better one takes its next choice only when that was nearly as good (two holes that look alike).
        var matched = new List<Matched>();
        var byInkPage = new bool[pages.Count];
        var ranked = new List<(int Hole, double Score, bool Flip, Candidate Sheet)>[pages.Count];
        foreach (int pi in mine)
        {
            var (near, runner) = Closest(pi);
            byInkPage[pi] = near.Score < InkBelowMatch && near.Score < runner + InkUnlessAheadBy;
            ranked[pi] = Ranked(pi, byInkPage[pi]);
        }
        var holeOf = Enumerable.Repeat(-1, pages.Count).ToArray();
        var byOrder = new bool[pages.Count];
        // Matched on route and grid alone, two straight holes of a length look alike: such a page must beat its
        // next hole clearly.
        bool Matches(int pi, int r) => ranked[pi][r].Score >= MinMatch || ranked[pi][r].Score >= PaleMatch
            && ranked[pi].Where((_, o) => o != r).All(o => o.Score <= ranked[pi][r].Score - StandsOutBy);
        bool Clear(int pi, int r) => !byInkPage[pi] || ranked[pi].Where((_, o) => o != r).All(o => o.Score <= ranked[pi][r].Score - ClearBy);
        foreach (var (pi, r) in mine
                     .SelectMany(pi => ranked[pi].Select((x, r) => (pi, r, x.Score)))
                     .Where(x => Matches(x.pi, x.r) && x.Score >= ranked[x.pi][0].Score - NearTie && Clear(x.pi, x.r))
                     .OrderByDescending(x => x.Score).Select(x => (x.pi, x.r)))
            if (holeOf[pi] < 0 && taken.Add(ranked[pi][r].Hole)) holeOf[pi] = r;
        // Sheets are usually scanned as a stack: a page without a hole, or out of turn, goes by its place in its file.
        foreach (var file in mine.Select(pi => pages[pi].Page.File).Distinct())
        {
            var stack = mine.Where(pi => pages[pi].Page.File == file).ToList();
            var scores = stack.Select(pi => { var s = new double[n]; foreach (var x in ranked[pi]) s[x.Hole] = x.Score; return s; }).ToArray();
            var had = stack.Select(pi => holeOf[pi] < 0 ? -1 : ranked[pi][holeOf[pi]].Hole).ToArray();
            var placed = PageOrder.Place(scores, had, stack.Select(pi => pages[pi].Page.Page).ToArray(), taken.Except(had).ToHashSet());
            taken.ExceptWith(had);
            for (int i = 0; i < stack.Count; i++)
            {
                if (placed[i].Hole >= 0) taken.Add(placed[i].Hole);
                if (!placed[i].ByOrder) continue;
                holeOf[stack[i]] = ranked[stack[i]].FindIndex(x => x.Hole == placed[i].Hole);
                byOrder[stack[i]] = true;
            }
        }
        foreach (int pi in mine)
        {
            var p = pages[pi].Page;
            var first = ranked[pi][0];
            int number = course.Holes[first.Hole].Number;
            if (holeOf[pi] < 0 && !Matches(pi, 0))
            {
                results.Add(new ScanResult(p.File, p.Page, null, first.Score, $"doesn't match any hole's sheet (closest hole {number}, {first.Score:0.00})"));
                log?.Report($"{Path.GetFileName(p.File)} p{p.Page}: doesn't match any hole's sheet (closest hole {number}, {first.Score:0.00}), skipped.");
                continue;
            }
            if (holeOf[pi] < 0)
            {
                // Matched on route and grid, a page that lost its hole to a better page is more likely a hole whose
                // routing has changed since it was printed than a second copy.
                string why = !taken.Contains(first.Hole)
                    ? $"could be hole {number} or hole {course.Holes[ranked[pi][1].Hole].Number} ({first.Score:0.00} and {ranked[pi][1].Score:0.00}); scan it with its neighbours in hole order to place it"
                    : byInkPage[pi]
                        ? $"can't be placed: it looks most like hole {number}, which another page matched better. Its own hole's routing has probably changed since it was printed"
                        : $"another page matched hole {number} better";
                results.Add(new ScanResult(p.File, p.Page, number, first.Score, why + "; skipped"));
                log?.Report($"{Path.GetFileName(p.File)} p{p.Page}: {why}, skipped.");
                continue;
            }
            var best = AsMarked(ranked[pi][holeOf[pi]], pi);
            number = course.Holes[best.Hole].Number;
            double runnerUp = ranked[pi].Where((_, r) => r != holeOf[pi]).Select(x => x.Score).DefaultIfEmpty(0).Max();
            log?.Report($"{Path.GetFileName(p.File)} p{p.Page}: hole {number} ({best.Score:0.00}, next best {runnerUp:0.00}" +
                        $"{(best.Flip ? ", upside down" : "")}{(best.Sheet.Built ? ", against the built sheet" : "")}" +
                        $"{(best.Sheet.Kind == HoleSheetLayout.FullWidth ? ", a pre-2.5 full-width sheet" : "")}" +
                        $"{(best.Sheet.ShiftFeet != 0 ? $", contours as printed {Math.Abs(best.Sheet.ShiftFeet):0.0} ft {(best.Sheet.ShiftFeet > 0 ? "lower" : "higher")}" : "")}" +
                        $"{(byInkPage[pi] ? ", matched on its route and grid: the ground has been reshaped since it was printed" : "")}" +
                        $"{(byOrder[pi] ? "; placed by its position in the scan, so check its fit: the hole's routing may have changed since it was printed" : "")}).");
            matched.Add(new Matched(pi, best.Hole, best.Score, best.Flip, pageNorms[pi], byInkPage[pi], best.Sheet,
                WithOutOfBounds(As((best.Sheet.Kind, best.Sheet.InsetYards)), best.Sheet.OutOfBounds), datum + best.Sheet.ShiftFeet / TerrainSurvey.FeetPerMetre, sea));
        }
        return matched;
    }

    /// <summary>A sheet rendered to compare pages with: its map frame normalised, and a thumbnail of that.</summary>
    sealed record Reference(byte[] Norm, float[] Thumb, byte[] Bare, float[] InkThumb, double StripShare);

    /// <summary>
    /// A sheet a page may be: rendered now or the build's PNG (<paramref name="Built"/>), in a layout, with its heights
    /// <paramref name="ShiftFeet"/> lower than today's (the datum raised that much), with a green inset of
    /// <paramref name="InsetYards"/> (0: none, as strip sheets printed before 3.2). <paramref name="StripShare"/>: how much of
    /// the frame's width is map.
    /// </summary>
    sealed record Candidate(byte[] Norm, float[] Thumb, bool Built, HoleSheetLayout Kind, double ShiftFeet, double InsetYards, byte[] Bare, float[] InkThumb, double StripShare)
    {
        /// <summary>Drawn with the course's out-of-bounds areas, as sheets printed before 8.1 were (<see cref="TerrainMapOptions.ShowOutOfBounds"/>).</summary>
        public bool OutOfBounds { get; init; }
    }

    static HoleSheetOptions WithOutOfBounds(HoleSheetOptions options, bool shown) => options with { Map = options.Map with { ShowOutOfBounds = shown } };

    /// <summary>Whether any of the course's out-of-bounds areas may show on a hole's sheet.</summary>
    static bool HasOutOfBounds(Maps.CourseLayers layers, Hole hole, HoleSheetOptions options)
    {
        if (!options.Map.ShowFeatures || layers.OutOfBounds.Count == 0) return false;
        var c = HoleSheet.LayoutFor(layers, hole, options).FrameCorners();
        double x0 = c.Min(p => p.X), x1 = c.Max(p => p.X), z0 = c.Min(p => p.Z), z1 = c.Max(p => p.Z);
        return layers.OutOfBounds.Any(o => o.Count > 2 && o.Min(p => p.X) < x1 && o.Max(p => p.X) > x0 && o.Min(p => p.Z) < z1 && o.Max(p => p.Z) > z0);
    }

    /// <summary>
    /// Whether a page (upright, normalised) was printed with the out-of-bounds line: the scan is dark along most of what
    /// <paramref name="with"/>, the sheet drawn with it, has and <paramref name="without"/> doesn't.
    /// </summary>
    static bool ShowsOutOfBounds(byte[] page, byte[] with, byte[] without, SKSizeI size)
    {
        int w = size.Width, h = size.Height, line = 0, inked = 0;
        // A marker sheet: the line alone, moved onto the page with the rest of the print.
        var there = SheetScan.AlignTo(page, with, w, h);
        var plain = SheetScan.AlignTo(page, without, w, h);
        for (int y = 2; y < h - 2; y++)
        for (int x = 2; x < w - 2; x++)
        {
            int i = y * w + x;
            if (there[i] > 120 || plain[i] < 215) continue;
            line++;
            int darkest = 255;
            for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) darkest = Math.Min(darkest, page[i + dy * w + dx]);
            if (darkest < 130) inked++;
        }
        return line > 60 && inked > 0.6 * line;
    }

    static Reference Render(CourseModel course, Maps.CourseLayers layers, Hole hole, HoleSheetOptions options, double datum, bool sea, SKSizeI size) =>
        Render(course, layers, hole, options, datum, sea, size, null).Reference;

    /// <summary>A hole's sheet rendered at <see cref="SheetScan.PixelsPerPoint"/>, its map frame normalised as a scan is.</summary>
    static (Reference Reference, HoleSheet Sheet) Render(CourseModel course, Maps.CourseLayers layers, Hole hole, HoleSheetOptions options,
        double datum, bool sea, SKSizeI size, HoleSheet? sameGround)
    {
        var (frame, sheet) = RenderFrame(course, layers, hole, options, datum, sea, SheetScan.PixelsPerPoint, sameGround);
        using var rgba = frame;
        var norm = SheetScan.PaperNormalised(rgba);
        return (new Reference(norm, SheetScan.Thumbnail(norm, size.Width, size.Height), WithoutBrown(rgba), InkThumb(rgba, norm),
            sheet.StripPoints.Width / HoleSheet.MapRectPoints.Width), sheet);
    }

    /// <summary>A hole's sheet rendered at <paramref name="k"/> px per point, cut to its map frame.</summary>
    static (SKBitmap Frame, HoleSheet Sheet) RenderFrame(CourseModel course, Maps.CourseLayers layers, Hole hole, HoleSheetOptions options,
        double datum, bool sea, int k, HoleSheet? sameGround = null)
    {
        var size = FrameSize(k);
        var renderOptions = options with { Dpi = 72.0 * k };
        var sheet = HoleSheet.Build(course, layers, hole, renderOptions, datum, sea, sameGround);
        using var renderer = new HoleSheetRenderer(renderOptions);
        var full = renderer.PixelSize;
        using var surface = SKSurface.Create(new SKImageInfo(full.Width, full.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        renderer.Draw(surface.Canvas, course.Name, sheet);
        var r = HoleSheet.MapRectPoints;
        using var image = surface.Snapshot(new SKRectI((int)Math.Round(r.Left * k), (int)Math.Round(r.Top * k),
            (int)Math.Round(r.Left * k) + size.Width, (int)Math.Round(r.Top * k) + size.Height));
        using var bmp = SKBitmap.FromImage(image);
        return (SheetScan.ToRgba(bmp), sheet);
    }

    /// <summary>
    /// How far a printed sheet's heights are off today's: the shift (ft, positive when the print reads lower) that
    /// best explains the straightened page <paramref name="scan"/> (upright, normalised as <paramref name="scanNormalised"/>),
    /// searched within one index-contour period around today's. Contours repeat every period, so only the labels
    /// tell whole periods apart. Quarter-interval steps are compared by thumbnail; then sixteenths round the best
    /// by how much of the print would be left as pencil, at full size and after <see cref="SheetScan.AlignTo"/>.
    /// <see cref="Score"/> and <see cref="AtZero"/> are the thumbnail match at the shift and at today's heights.
    /// </summary>
    internal static (double Shift, double Score, double AtZero) FitDatum(CourseModel course, Maps.CourseLayers layers, Hole hole,
        HoleSheetOptions options, double datum, SKSizeI size, SKBitmap scan, byte[] scanNormalised, ParallelOptions parallel)
    {
        var thumb = SheetScan.Thumbnail(scanNormalised, size.Width, size.Height);
        var (today, ground) = Render(course, layers, hole, options, datum, false, size, null);
        double interval = ground.Survey.IntervalFeet;
        int every = Math.Max(1, ground.Survey.IndexEvery);
        var renders = new Dictionary<double, Reference> { [0] = today };
        void RenderAll(IEnumerable<double> shifts)
        {
            var todo = shifts.Select(s => Math.Round(s, 4)).Where(s => !renders.ContainsKey(s)).Distinct().ToArray();
            var made = new Reference[todo.Length];
            Parallel.For(0, todo.Length, parallel, j =>
                made[j] = Render(course, layers, hole, options, datum + todo[j] / TerrainSurvey.FeetPerMetre, false, size, ground).Reference);
            for (int j = 0; j < todo.Length; j++) renders[todo[j]] = made[j];
        }
        double Match(double s) => SheetScan.Correlation(thumb, renders[s].Thumb);

        RenderAll(Enumerable.Range(0, 4 * every).Select(j => -interval * every / 2 + j * interval / 4));
        double coarse = renders.Keys.MaxBy(Match);
        var fine = Enumerable.Range(-4, 9).Select(j => Math.Round(coarse + j * interval / 16, 4)).ToArray();
        RenderAll(fine);
        var left = new double[fine.Length];
        Parallel.For(0, fine.Length, parallel, j =>
            left[j] = SheetScan.PencilScore(scan, scanNormalised, SheetScan.AlignTo(scanNormalised, renders[fine[j]].Norm, size.Width, size.Height)).Sum());
        double best = fine[Array.IndexOf(left, left.Min())];
        return (best, Match(best), Match(0));
    }

    /// <summary>The sheet normalised with its brown ink (contours and their labels) taken out.</summary>
    internal static byte[] WithoutBrown(SKBitmap rgba, int warmerThan = 40)
    {
        using var bare = rgba.Copy();
        var px = bare.GetPixelSpan();
        for (int i = 0; i < px.Length; i += 4)
            if (px[i] - px[i + 2] > warmerThan) px[i] = px[i + 1] = px[i + 2] = 255;
        return SheetScan.PaperNormalised(bare);
    }

    /// <summary>
    /// A thumbnail of only the dark, neutral ink (the route, its ticks and numbers, the grid's labels; on a scan, the
    /// pencil too): what a sheet shows whatever shape its ground was in when it was printed.
    /// </summary>
    static float[] InkThumb(SKBitmap rgba, byte[] norm)
    {
        var px = rgba.GetPixelSpan();
        var ink = new byte[norm.Length];
        for (int i = 0; i < ink.Length; i++)
            ink[i] = 255 - norm[i] > 110 && px[4 * i] - px[4 * i + 2] <= 13 ? (byte)0 : (byte)255;
        return SheetScan.Thumbnail(ink, rgba.Width, rgba.Height, 12);
    }

    /// <summary>A built hole sheet PNG's frame at the straightened size, normalised; null when there isn't one.</summary>
    static (byte[] Norm, float[] Thumb, byte[] Bare, float[] InkThumb)? BuiltSheet(string path, SKSizeI size)
    {
        using var frame = BuiltFrame(path, size);
        if (frame is null) return null;
        var norm = SheetScan.PaperNormalised(frame);
        return (norm, SheetScan.Thumbnail(norm, size.Width, size.Height), WithoutBrown(frame), InkThumb(frame, norm));
    }

    static SKBitmap? BuiltFrame(string path, SKSizeI size)
    {
        if (!File.Exists(path)) return null;
        using var png = SKBitmap.Decode(path);
        if (png is null) return null;
        // The PNG is the whole Letter page at its own dpi.
        float u = png.Width / HoleSheet.PageWidth;
        var r = HoleSheet.MapRectPoints;
        var frame = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var c = new SKCanvas(frame);
        using var image = SKImage.FromBitmap(png);
        c.DrawImage(image, new SKRect(r.Left * u, r.Top * u, r.Right * u, r.Bottom * u), new SKRect(0, 0, size.Width, size.Height),
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), null);
        return frame;
    }

    public static SketchLines? LoadLines(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            // Imports up to 7.9.0 could save one shape several times over.
            return JsonSerializer.Deserialize<SketchLines>(File.ReadAllText(path), Json) is not { } lines ? null : lines with
            {
                Shapes = lines.Shapes.GroupBy(s => string.Join(' ', s.Xz)).Select(g => g.FirstOrDefault(s => s.Picked) ?? g.First()).ToList(),
            };
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Traced lines from straightened-frame pixels to world X/Z through the frame's corners.</summary>
    static SketchLines OnGround(List<TracedLine> traced, double? faintBelow, Vec2[] corners, SKSizeI size)
    {
        var ground = new Ground(corners, new SKRect(0, 0, size.Width, size.Height));
        return new SketchLines { FaintBelow = faintBelow, Lines = traced.Select(t => new SketchLine(t.Construction, ground.Xz(t.Points))).ToList() };
    }

    internal static void WriteLines(string path, SketchLines lines) =>
        File.WriteAllText(path, JsonSerializer.Serialize(lines, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));

    /// <summary>
    /// A rectangle of the straightened sheet tied to the ground by the world points under its corners (top-left,
    /// top-right, bottom-right, bottom-left).
    /// </summary>
    sealed class Ground(Vec2[] corners, SKRect at)
    {
        readonly Vec2 _c0 = corners[0], _ex = corners[1] - corners[0], _ey = corners[3] - corners[0];

        public Vec2 World(float x, float y) => _c0 + _ex * ((x - at.Left) / at.Width) + _ey * ((y - at.Top) / at.Height);

        public (float X, float Y) Pixel(Vec2 w)
        {
            var d = w - _c0;
            double u = (d.X * _ex.X + d.Z * _ex.Z) / (_ex.X * _ex.X + _ex.Z * _ex.Z), v = (d.X * _ey.X + d.Z * _ey.Z) / (_ey.X * _ey.X + _ey.Z * _ey.Z);
            return ((float)(at.Left + u * at.Width), (float)(at.Top + v * at.Height));
        }

        public double PixelsPerYard => at.Width / Math.Sqrt(_ex.X * _ex.X + _ex.Z * _ex.Z) / TerrainSurvey.YardsPerMetre;

        public double[] Xz(IEnumerable<(float X, float Y)> points) => points.SelectMany(p =>
        {
            var w = World(p.X, p.Y);
            return new[] { Math.Round(w.X, 2), Math.Round(w.Z, 2) };
        }).ToArray();
    }

    /// <summary>
    /// A pen sheet's drawing on the ground: the strip's, and the green detail's laid over it in place of what the strip
    /// shows there (the detail is the same ground drawn several times larger). The strip's shapes are judged with the
    /// detail's lines in place, so a fairway that runs into the green closes.
    /// </summary>
    static SketchLines ReadPen(PenSheet pen, HoleSheet sheet, Vec2[] frameCorners, IEnumerable<Vec2> greens, IEnumerable<Vec2> tees)
    {
        var frame = new SKRect(0, 0, pen.Width, pen.Height);
        var ground = new Ground(frameCorners, frame);
        static SKRectI Inside(SKRect r) => new((int)r.Left + 9, (int)r.Top + 9, (int)r.Right - 9, (int)r.Bottom - 9);
        var strip = pen.Cut(Inside(HoleSheet.Within(sheet.StripPoints, frame)));
        var lines = new List<SketchLine>();
        var shapes = new List<SketchShape>();
        SKPoint P((float X, float Y) q) => new(q.X, q.Y);

        Func<float, float, bool>? onDetail = null;
        var stripped = strip;
        if (sheet.Green is { } g)
        {
            var square = HoleSheet.Within(g.Points, frame);
            var close = new Ground([g.Window[3], g.Window[2], g.Window[1], g.Window[0]], square);
            var part = pen.Cut(Inside(square));
            var (detail, dots) = part.Lines(null, tidy: false);
            // A stray mark isn't a drawing of the green.
            if (detail.Where(l => !l.Mark).Sum(l => l.Points.Count) >= 12)
            {
                lines.AddRange(detail.Select(l => new SketchLine(false, close.Xz(l.Points), Fine: true)));
                shapes.AddRange(dots.Concat(part.GreenShapes(new PenPlace(close.PixelsPerYard, default, P(close.Pixel(sheet.Routing.GreenSiteCentre)), [], [])))
                    .Select(s => new SketchShape(s.Kind, close.Xz(s.Outline), Math.Round(s.SquareYards)) { Why = s.Why }));
                var a = ground.Pixel(g.Window[3]); var b = ground.Pixel(g.Window[1]);
                onDetail = (x, y) => x > a.X && x < b.X && y > a.Y && y < b.Y;
                stripped = strip.With(detail.Where(l => !l.Mark).SelectMany(l => Dense(l.Points.Select(q => ground.Pixel(close.World(q.X, q.Y))).ToList())), onDetail);
            }
        }
        var place = new PenPlace(ground.PixelsPerYard, P(ground.Pixel(sheet.BackTee)), P(ground.Pixel(sheet.Routing.GreenSiteCentre)), greens.Select(g => P(ground.Pixel(g))).ToList(), tees.Select(t => P(ground.Pixel(t))).ToList());
        var (drawn, stripDots) = strip.Lines(onDetail, tidy: true);
        lines.AddRange(drawn.Select(l => new SketchLine(false, ground.Xz(l.Points))));
        double OnDetail(PenShape s) => onDetail is null ? 0 : (double)s.Outline.Count(q => onDetail(q.X, q.Y)) / s.Outline.Count;
        var fromStrip = stripDots.Concat(stripped.StripShapes(place, findGreen: !shapes.Any(q => q.Kind == SketchKinds.Green)))
            .Where(s => s.Kind == SketchKinds.Fairway || OnDetail(s) < 0.5).ToList();
        // A bunker or tree on the ground the detail shows, but not drawn again there, is still on the strip.
        if (onDetail is not null)
            fromStrip.AddRange(strip.StripShapes(place, findGreen: false, onlySure: true).Where(s => OnDetail(s) > 0));
        foreach (var s in fromStrip)
        {
            var shape = new SketchShape(s.Kind, ground.Xz(s.Outline), Math.Round(s.SquareYards)) { Why = s.Why };
            if (OnDetail(s) > 0 && s.Kind is SketchKinds.Bunker or SketchKinds.Tree
                && shapes.Any(o => o.Kind is SketchKinds.Bunker or SketchKinds.Tree && (Vec2.Distance(o.Centre(), shape.Centre()) < 8 || o.Contains(shape.Centre()) || shape.Contains(o.Centre())))) continue;
            shapes.Add(shape);
        }
        return new SketchLines { Lines = lines, Shapes = shapes.OrderByDescending(s => s.SquareYards).ToList() };
    }

    /// <summary>A line's points with no gap over a pixel.</summary>
    static IEnumerable<(float X, float Y)> Dense(IReadOnlyList<(float X, float Y)> line)
    {
        for (int i = 0; i + 1 < line.Count; i++)
        {
            float dx = line[i + 1].X - line[i].X, dy = line[i + 1].Y - line[i].Y;
            int steps = Math.Max(1, (int)MathF.Ceiling(MathF.Sqrt(dx * dx + dy * dy)));
            for (int s = 0; s <= steps; s++) yield return (line[i].X + dx * s / steps, line[i].Y + dy * s / steps);
        }
    }

    /// <summary>What was set by hand on the sheet being replaced, put on the same lines and shapes drawn again.</summary>
    internal static SketchLines KeepPicked(SketchLines lines, SketchLines? before)
    {
        var picked = before?.Lines.Where(l => l.Picked).Select(l => (Line: l, Points: OutOfBounds.Along(OutOfBounds.Points(l.Xz), 2).ToList())).ToList() ?? [];
        SketchLine Same(SketchLine l)
        {
            if (l.Construction || l.Fine || l.Xz.Length < 4) return l;
            var points = OutOfBounds.Along(OutOfBounds.Points(l.Xz), 2).ToList();
            foreach (var (was, along) in picked)
                if (points.Count < 2 * along.Count && along.Count < 2 * points.Count && points.Count(p => along.Any(q => Vec2.Distance(p, q) < 4)) > 0.8 * points.Count)
                    return l with { Boundary = was.Boundary, Picked = true };
            return l;
        }
        return lines with { Lines = picked.Count == 0 ? lines.Lines : lines.Lines.Select(Same).ToList(), Shapes = KeepPicked(lines.Shapes, before?.Shapes) };
    }

    /// <summary>What was set by hand on the sheet being replaced, put on the same shapes drawn again (centres within 6 m, sizes alike).</summary>
    static List<SketchShape> KeepPicked(List<SketchShape> shapes, IEnumerable<SketchShape>? before)
    {
        var picked = before?.Where(b => b.Picked).ToList() ?? [];
        var kept = shapes.Select(s => picked.FirstOrDefault(b => Vec2.Distance(b.Centre(), s.Centre()) < 6 && b.SquareYards < 1.5 * s.SquareYards && s.SquareYards < 1.5 * b.SquareYards)
            is { } b ? s with { Kind = b.Kind, Picked = true } : s).ToList();
        // A shape closed by hand is still open on the sheet, so nothing drawn again stands for it.
        kept.AddRange(picked.Where(b => b.Added && b.Kind != SketchKinds.Other && !kept.Any(s => s.Kind != SketchKinds.Dot && Vec2.Distance(b.Centre(), s.Centre()) < 6 && b.SquareYards < 3 * s.SquareYards && s.SquareYards < 3 * b.SquareYards)));
        return kept;
    }

    /// <summary>"fairway shared with hole 9, 1 green, 3 bunkers …" for an import's report.</summary>
    static string Describe(SketchLines sheet, IEnumerable<SketchShape> fairways, int hole)
    {
        var said = fairways.Select(f => f.Holes!.Where(n => n != hole).ToList()).Select(o => o.Count == 0 ? "fairway"
            : $"fairway shared with {(o.Count == 1 ? "hole" : "holes")} {string.Join(" and ", o)}").Distinct().ToList();
        void Count(string kind, string one, string many)
        {
            if (sheet.Shapes.Count(s => s.Kind == kind) is var c and > 0) said.Add($"{c} {(c == 1 ? one : many)}");
        }
        if (said.Count == 0) Count(SketchKinds.Fairway, "fairway", "fairways");
        Count(SketchKinds.Green, "green", "greens");
        Count(SketchKinds.Bunker, "bunker", "bunkers");
        Count(SketchKinds.Tree, "tree shape", "tree shapes");
        Count(SketchKinds.Tee, "tee", "tees");
        if (said.Count == 0) said.Add($"{sheet.Lines.Count} lines");
        return string.Join(", ", said) + (sheet.Lines.Any(l => l.Fine) ? ", with its green detail" : "");
    }

    /// <summary>Clears the pencil score outside <paramref name="keep"/> (straightened-frame pixels), a little inside its edge where the frame line is.</summary>
    static void MaskOutside(float[] score, SKSizeI size, SKRect keep)
    {
        int x0 = (int)Math.Ceiling(keep.Left) + 2, x1 = (int)Math.Floor(keep.Right) - 2;
        int y0 = (int)Math.Ceiling(keep.Top) + 2, y1 = (int)Math.Floor(keep.Bottom) - 2;
        for (int y = 0; y < size.Height; y++)
        for (int x = 0; x < size.Width; x++)
            if (x < x0 || x > x1 || y < y0 || y > y1) score[y * size.Width + x] = 0;
    }

    /// <summary>How much of a line's length (0–1) runs within <paramref name="within"/> of <paramref name="along"/>.</summary>
    static double ShareNear(List<SKPoint> along, IReadOnlyList<(float X, float Y)> line, float within)
    {
        double total = 0, near = 0;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            float dx = line[i + 1].X - line[i].X, dy = line[i + 1].Y - line[i].Y, len = MathF.Sqrt(dx * dx + dy * dy);
            int steps = Math.Max(1, (int)(len / 2));
            for (int k = 0; k < steps; k++)
            {
                float t = (k + 0.5f) / steps;
                total += len / steps;
                if (NearPolyline(along, line[i].X + t * dx, line[i].Y + t * dy, within)) near += len / steps;
            }
        }
        return total > 0 ? near / total : 0;
    }

    static bool NearPolyline(List<SKPoint> line, float x, float y, float within)
    {
        for (int i = 0; i + 1 < line.Count; i++)
        {
            float ax = line[i].X, ay = line[i].Y, dx = line[i + 1].X - ax, dy = line[i + 1].Y - ay;
            float len2 = dx * dx + dy * dy, t = len2 < 1e-6f ? 0 : Math.Clamp(((x - ax) * dx + (y - ay) * dy) / len2, 0, 1);
            float ex = x - ax - t * dx, ey = y - ay - t * dy;
            if (ex * ex + ey * ey <= within * within) return true;
        }
        return false;
    }

    /// <summary>Clears the pencil score further than 2 pt from any traced line.</summary>
    static void KeepNear(float[] score, SKSizeI size, List<TracedLine> lines)
    {
        using var mask = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Alpha8, SKAlphaType.Premul));
        using (var c = new SKCanvas(mask))
        {
            c.Clear(SKColors.Transparent);
            using var pen = new SKPaint { Color = SKColors.Black, StrokeWidth = 4 * SheetScan.PixelsPerPoint, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
            foreach (var l in lines)
            {
                using var path = new SKPath();
                path.MoveTo(l.Points[0].X, l.Points[0].Y);
                foreach (var q in l.Points.Skip(1)) path.LineTo(q.X, q.Y);
                c.DrawPath(path, pen);
            }
        }
        var a = mask.GetPixelSpan();
        for (int i = 0; i < score.Length; i++) if (a[i] == 0) score[i] = 0;
    }

    static SKBitmap Rotate180(SKBitmap b)
    {
        var r = new SKBitmap(b.Info);
        using var c = new SKCanvas(r);
        c.RotateDegrees(180, b.Width / 2f, b.Height / 2f);
        c.DrawBitmap(b, 0, 0);
        return r;
    }

    static void SavePencil(string path, byte[] alpha, SKSizeI size, int k, SKRect? only = null)
    {
        if (only is { } keep)
            for (int i = 0; i < alpha.Length; i++) if (!keep.Contains(i % size.Width, i / size.Width)) alpha[i] = 0;
        using var full = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        var px = full.GetPixelSpan();
        for (int i = 0; i < alpha.Length; i++)
        {
            px[4 * i] = Graphite.Red; px[4 * i + 1] = Graphite.Green; px[4 * i + 2] = Graphite.Blue; px[4 * i + 3] = alpha[i];
        }
        Encode(path, full, k, SKEncodedImageFormat.Png, 100);
    }

    static void SaveScan(string path, SKBitmap rect, int k) => Encode(path, rect, k, SKEncodedImageFormat.Jpeg, 85);

    static void Encode(string path, SKBitmap full, int k, SKEncodedImageFormat format, int quality)
    {
        var s = SavedPixelsPerPoint;
        var info = new SKImageInfo(full.Width * s / k, full.Height * s / k, full.ColorType, full.AlphaType);
        using var small = full.Resize(info, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var image = SKImage.FromBitmap(small);
        using var data = image.Encode(format, quality);
        using var f = File.Create(path);
        data.SaveTo(f);
    }
}
