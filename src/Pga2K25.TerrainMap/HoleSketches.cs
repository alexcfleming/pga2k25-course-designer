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
/// </summary>
public sealed record SketchLine(bool Construction, double[] Xz, bool Fine = false);

/// <summary>
/// One closed shape, its outline as X, Z, X, Z … metres. <see cref="Kind"/> is one of <see cref="SketchKinds"/>, read from
/// the drawing or, when <see cref="Picked"/>, set by hand. <see cref="Holes"/> and <see cref="Islands"/> are for
/// fairways found across the sheets: the holes it serves, and large patches inside it that aren't fairway.
/// </summary>
public sealed record SketchShape(string Kind, double[] Xz, double SquareYards, bool Picked = false, int[]? Holes = null, double[][]? Islands = null)
{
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
}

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
        string path = Path.Combine(folder, FileName);
        if (!File.Exists(path)) return new HoleSketchSet();
        try { return JsonSerializer.Deserialize<HoleSketchSet>(File.ReadAllText(path), Json) ?? new HoleSketchSet(); }
        catch (JsonException) { return new HoleSketchSet(); }
    }

    public static void Save(string folder, HoleSketchSet set)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, FileName), JsonSerializer.Serialize(set with { Sheets = set.Sheets.OrderBy(s => s.Hole).ToList() }, Json));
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
        if (LoadLines(path) is not { } lines || !Replace(lines.Shapes, shape, kind)) return false;
        WriteLines(path, lines);
        return true;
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
        var pages = new List<(ScanPage Page, SKBitmap Rect, FrameFit Fit)>();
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
                pages.Add((p, SheetScan.Rectify(scan, fit.Corners, size), fit));
            }
        if (pages.Count == 0) return results;
        log?.Report($"Found the map frame on {pages.Count} page(s); rendering {course.Holes.Count} hole sheets to match them against…");

        // 2. Each hole's sheet as it would print now, normalised the same way as the scans; and, when the Hole sheets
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
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4) };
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
        var pageNorms = new byte[pages.Count][];
        var pageThumbs = new float[pages.Count][];
        var pageInk = new float[pages.Count][];
        for (int pi = 0; pi < pages.Count; pi++)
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
            var mine = byInk ? pageInk[pi] : pageThumbs[pi];
            return Enumerable.Range(0, n).Select(i => candidates[i].SelectMany(c => new[]
                {
                    (Hole: i, Score: Alike(mine, c, byInk, false), Flip: false, Sheet: c),
                    (Hole: i, Score: Alike(mine, c, byInk, true), Flip: true, Sheet: c),
                }).MaxBy(x => x.Score))
                .OrderByDescending(x => x.Score).ToList();
        }

        // 3. The heights on a sheet are measured from the plot's lowest point, which moves when the ground there is
        //    reworked (or the terrain model improves), shifting every printed contour off today's. Per scan file, the
        //    best-matched page finds how far its print's heights are off, within one index-contour period, and every
        //    hole is rendered that way too. Sea-level heights don't move.
        if (!sea)
            foreach (var file in pages.Select(p => p.Page.File).Distinct())
            {
                var filePages = Enumerable.Range(0, pages.Count).Where(pi => pages[pi].Page.File == file).ToList();
                var (lead, leadBest) = filePages.Select(pi => (pi, Closest(pi).Best)).MaxBy(x => x.Best.Score);
                using var upright = leadBest.Flip ? Rotate180(pages[lead].Rect) : null;
                var leadScan = upright ?? pages[lead].Rect;
                var fit = FitDatum(course, layers, course.Holes[leadBest.Hole], As((leadBest.Sheet.Kind, leadBest.Sheet.InsetYards)), datum, size,
                    leadScan, upright is null ? pageNorms[lead] : SheetScan.PaperNormalised(upright), parallel);
                if (Math.Abs(fit.Shift) < 0.05 || fit.Score < fit.AtZero + 0.02) continue;
                if (candidates.Any(cs => cs.Any(c => Math.Abs(c.ShiftFeet - fit.Shift) < 0.05))) continue;   // another file's print
                log?.Report($"{Path.GetFileName(file)}: the printed heights read {Math.Abs(fit.Shift):0.0} ft {(fit.Shift > 0 ? "lower" : "higher")} than " +
                            $"today's (the plot's lowest point has moved since it was printed); matching the contours as printed.");
                var used = filePages.Select(pi => (Closest(pi).Best.Sheet.Kind, Closest(pi).Best.Sheet.InsetYards)).Distinct().ToArray();
                var shifted = new Reference[n * used.Length];
                Parallel.For(0, shifted.Length, parallel, j =>
                    shifted[j] = Render(course, layers, course.Holes[j % n], As(used[j / n]), datum + fit.Shift / TerrainSurvey.FeetPerMetre, sea, size));
                for (int j = 0; j < shifted.Length; j++)
                    candidates[j % n].Add(new Candidate(shifted[j].Norm, shifted[j].Thumb, false, used[j / n].Item1, fit.Shift, used[j / n].Item2, shifted[j].Bare, shifted[j].InkThumb, shifted[j].StripShare));
            }

        // 4. Match each page to a hole (either way up). A page that matches nothing well was printed from ground that
        //    has been reshaped since, so it is matched again on what a sheet shows whatever its ground: the route, its
        //    ticks and numbers and the grid's labels. Each hole takes its best page; a page that loses its hole to a
        //    better one takes its next choice only when that was nearly as good (two holes that look alike).
        var matched = new List<(int Page, int HoleIndex, double Score, bool Flip, byte[] Norm, byte[] Reference, bool Built, HoleSheetLayout Kind, byte[] Bare, bool ByInk, Candidate Sheet)>();
        var byInkPage = new bool[pages.Count];
        var ranked = new List<(int Hole, double Score, bool Flip, Candidate Sheet)>[pages.Count];
        for (int pi = 0; pi < pages.Count; pi++)
        {
            var (near, runner) = Closest(pi);
            byInkPage[pi] = near.Score < InkBelowMatch && near.Score < runner + InkUnlessAheadBy;
            ranked[pi] = Ranked(pi, byInkPage[pi]);
        }
        var holeOf = Enumerable.Repeat(-1, pages.Count).ToArray();
        var byOrder = new bool[pages.Count];
        var taken = new HashSet<int>();
        // Matched on route and grid alone, two straight holes of a length look alike: such a page must beat its
        // next hole clearly.
        bool Matches(int pi, int r) => ranked[pi][r].Score >= MinMatch || ranked[pi][r].Score >= PaleMatch
            && ranked[pi].Where((_, o) => o != r).All(o => o.Score <= ranked[pi][r].Score - StandsOutBy);
        bool Clear(int pi, int r) => !byInkPage[pi] || ranked[pi].Where((_, o) => o != r).All(o => o.Score <= ranked[pi][r].Score - ClearBy);
        foreach (var (pi, r) in Enumerable.Range(0, pages.Count)
                     .SelectMany(pi => ranked[pi].Select((x, r) => (pi, r, x.Score)))
                     .Where(x => Matches(x.pi, x.r) && x.Score >= ranked[x.pi][0].Score - NearTie && Clear(x.pi, x.r))
                     .OrderByDescending(x => x.Score).Select(x => (x.pi, x.r)))
            if (holeOf[pi] < 0 && taken.Add(ranked[pi][r].Hole)) holeOf[pi] = r;
        // Sheets are usually scanned as a stack. Where a file's matched pages run in hole order, a page still without
        // a hole takes the one its place gives, when that hole is free and matched it nearly as well as any.
        foreach (var file in pages.Select(p => p.Page.File).Distinct())
        {
            var mine = Enumerable.Range(0, pages.Count).Where(pi => pages[pi].Page.File == file).ToList();
            var steps = mine.Where(pi => holeOf[pi] >= 0).GroupBy(pi => course.Holes[ranked[pi][holeOf[pi]].Hole].Number - pages[pi].Page.Page)
                .OrderByDescending(g => g.Count()).FirstOrDefault();
            int known = mine.Count(pi => holeOf[pi] >= 0);
            if (steps is null || steps.Count() < 3 || steps.Count() < 0.8 * known) continue;
            foreach (int pi in mine.Where(pi => holeOf[pi] < 0))
            {
                int r = ranked[pi].FindIndex(x => course.Holes[x.Hole].Number == pages[pi].Page.Page + steps.Key);
                if (r < 0 || !Matches(pi, r) || ranked[pi][r].Score < ranked[pi][0].Score - OrderWithin) continue;
                if (taken.Add(ranked[pi][r].Hole)) { holeOf[pi] = r; byOrder[pi] = true; }
            }
        }
        for (int pi = 0; pi < pages.Count; pi++)
        {
            var (p, _, _) = pages[pi];
            var first = ranked[pi][0];
            int number = course.Holes[first.Hole].Number;
            if (!Matches(pi, 0))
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
            var best = ranked[pi][holeOf[pi]];
            number = course.Holes[best.Hole].Number;
            double runnerUp = ranked[pi].Where((_, r) => r != holeOf[pi]).Select(x => x.Score).DefaultIfEmpty(0).Max();
            log?.Report($"{Path.GetFileName(p.File)} p{p.Page}: hole {number} ({best.Score:0.00}, next best {runnerUp:0.00}" +
                        $"{(best.Flip ? ", upside down" : "")}{(best.Sheet.Built ? ", against the built sheet" : "")}" +
                        $"{(best.Sheet.Kind == HoleSheetLayout.FullWidth ? ", a pre-2.5 full-width sheet" : "")}" +
                        $"{(best.Sheet.ShiftFeet != 0 ? $", contours as printed {Math.Abs(best.Sheet.ShiftFeet):0.0} ft {(best.Sheet.ShiftFeet > 0 ? "lower" : "higher")}" : "")}" +
                        $"{(byInkPage[pi] ? ", matched on its route and grid: the ground has been reshaped since it was printed" : "")}" +
                        $"{(byOrder[pi] ? "; placed by its position in the scan, so check its fit: the hole's routing may have changed since it was printed" : "")}).");
            matched.Add((pi, best.Hole, best.Score, best.Flip, pageNorms[pi], best.Sheet.Norm, best.Sheet.Built, best.Sheet.Kind, best.Sheet.Bare, byInkPage[pi], best.Sheet));
        }

        // 5. Separate the pencil and save.
        var set = Load(folder);
        Directory.CreateDirectory(folder);
        var saved = new HashSet<int>();
        foreach (var m in matched.OrderByDescending(m => m.Score))
        {
            var (p, rect, fit) = pages[m.Page];
            var hole = course.Holes[m.HoleIndex];
            if (!saved.Add(hole.Number))
            {
                results.Add(new ScanResult(p.File, p.Page, hole.Number, m.Score, $"another page matched hole {hole.Number} better; skipped"));
                continue;
            }
            var scanRect = rect;
            var norm = m.Norm;
            if (m.Flip)
            {
                scanRect = Rotate180(rect);
                norm = SheetScan.PaperNormalised(scanRect);
            }
            string stem = $"Hole_{hole.Number:00}";
            var layout = HoleSheet.LayoutFor(layers, hole, options with { Layout = m.Kind });
            var corners = layout.FrameCorners();
            var before = set.Sheets.FirstOrDefault(s => s.Hole == hole.Number) is { Lines.Length: > 0 } old ? LoadLines(Path.Combine(folder, old.Lines)) : null;
            void Keep(SketchLines lines, string message)
            {
                lines = lines with { Shapes = KeepPicked(lines.Shapes, before?.Shapes) };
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

            // Drawn in pen on a colour scan: read by its ink, at a finer scale, green detail and all.
            {
                int fine = PenSheet.PixelsPerPoint;
                var fineSize = FrameSize(fine);
                var (print, sheet) = RenderFrame(course, layers, hole, As((m.Kind, m.Sheet.InsetYards)), datum + m.Sheet.ShiftFeet / TerrainSurvey.FeetPerMetre, sea, fine);
                using var fresh = print;
                using var built = m.Built ? BuiltFrame(Path.Combine(printedSheets!, $"Hole_{hole.Number:00}.png"), fineSize) : null;
                using var whole = SKBitmap.Decode(p.Encoded);
                using var straight = SheetScan.Rectify(whole, fit.Corners, fineSize);
                using var turned = m.Flip ? Rotate180(straight) : null;
                var pen = PenSheet.Read(turned ?? straight, built ?? fresh, contoursAsPrinted: !m.ByInk);
                if (pen.IsPen)
                {
                    var lines = ReadPen(pen, sheet, corners, layers.Holes.Where(o => o.Route.Count > 0).Select(o => o.Route[^1]));
                    SavePencil(Path.Combine(folder, stem + " pencil.png"), pen.Ink.Select(i => i ? (byte)255 : (byte)0).ToArray(), fineSize, fine,
                        HoleSheet.Within(sheet.StripPoints, new SKRect(0, 0, fineSize.Width, fineSize.Height)));
                    SaveScan(Path.Combine(folder, stem + " scan.jpg"), turned ?? straight, fine);
                    if (m.Flip) scanRect.Dispose();
                    Keep(lines, $"hole {hole.Number}, {lines.Lines.Count} lines");
                    log?.Report($"Hole {hole.Number}: read as pen.");
                    continue;
                }
            }
            // The print moved onto the scan's, tile by tile, where the paper wasn't flat.
            // A page that matches its sheet poorly was printed from ground that has been reshaped since: today's
            // contours can't explain the printed ones (and would cut the pencil where they cross it), so the sheet is
            // compared without its contours and strokes are told from print by their ink instead.
            bool byInk = m.ByInk;
            var rgbaPixels = scanRect.GetPixelSpan().ToArray();
            // Without its contours a sheet is lined up with the scan's black ink alone (its brown taken out too).
            byte[] AlignedBare() => SheetScan.AlignTo(WithoutBrown(scanRect, 20), m.Bare, size.Width, size.Height);
            var reference = byInk ? AlignedBare() : SheetScan.AlignTo(norm, m.Reference, size.Width, size.Height);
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
            var strip = m.Kind == HoleSheetLayout.Strip ? HoleSheet.Within(layout.StripPoints, new SKRect(0, 0, size.Width, size.Height))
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
        foreach (var (p, rect, _) in pages) rect.Dispose();
        // The fairways, from every sheet together. A hole with one of these doesn't need the one closed on its own sheet.
        var onGround = set.Sheets.Where(s => s.Lines.Length > 0).Select(s => (s.Hole, File: Path.Combine(folder, s.Lines), Lines: LoadLines(Path.Combine(folder, s.Lines))))
            .Where(s => s.Lines is not null).ToList();
        var play = layers.Holes.GroupBy(o => o.Hole.Number).ToDictionary(g => g.Key, g => (IReadOnlyList<Vec2>)[g.First().BackTee, .. g.First().Route]);
        set = set with { Fairways = KeepPicked(SketchFairways.Find(onGround.ToDictionary(s => s.Hole, s => s.Lines!), play), set.Fairways) };
        foreach (var (hole, file, lines) in onGround)
            if (set.Fairways.Any(f => f.Holes!.Contains(hole)) && lines!.Shapes.RemoveAll(s => s is { Kind: SketchKinds.Fairway, Picked: false, SquareYards: >= PenSheet.FairwayYards }) > 0)
                WriteLines(file, lines);
        for (int i = 0; i < results.Count; i++)
            if (results[i] is { Saved: true, Hole: { } hole } r && onGround.FirstOrDefault(s => s.Hole == hole).Lines is { Shapes.Count: > 0 } lines)
                results[i] = r with { Message = $"hole {hole}: {Describe(lines, set.Fairways.Where(f => f.Holes!.Contains(hole)), hole)}" };
        Save(folder, set);
        log?.Report($"Sketches for {saved.Count} hole(s) saved: {folder}");
        return results.OrderBy(r => r.Source, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Page).ToList();
    }

    /// <summary>A sheet rendered to compare pages with: its map frame normalised, and a thumbnail of that.</summary>
    sealed record Reference(byte[] Norm, float[] Thumb, byte[] Bare, float[] InkThumb, double StripShare);

    /// <summary>
    /// A sheet a page may be: rendered now or the build's PNG (<paramref name="Built"/>), in a layout, with its heights
    /// <paramref name="ShiftFeet"/> lower than today's (the datum raised that much), with a green inset of
    /// <paramref name="InsetYards"/> (0: none, as strip sheets printed before 3.2). <paramref name="StripShare"/>: how much of
    /// the frame's width is map.
    /// </summary>
    sealed record Candidate(byte[] Norm, float[] Thumb, bool Built, HoleSheetLayout Kind, double ShiftFeet, double InsetYards, byte[] Bare, float[] InkThumb, double StripShare);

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
        try { return JsonSerializer.Deserialize<SketchLines>(File.ReadAllText(path), Json); }
        catch (JsonException) { return null; }
    }

    /// <summary>Traced lines from straightened-frame pixels to world X/Z through the frame's corners.</summary>
    static SketchLines OnGround(List<TracedLine> traced, double? faintBelow, Vec2[] corners, SKSizeI size)
    {
        var ground = new Ground(corners, new SKRect(0, 0, size.Width, size.Height));
        return new SketchLines { FaintBelow = faintBelow, Lines = traced.Select(t => new SketchLine(t.Construction, ground.Xz(t.Points))).ToList() };
    }

    static void WriteLines(string path, SketchLines lines) =>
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
    static SketchLines ReadPen(PenSheet pen, HoleSheet sheet, Vec2[] frameCorners, IEnumerable<Vec2> greens)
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
                shapes.AddRange(dots.Concat(part.GreenShapes(new PenPlace(close.PixelsPerYard, default, P(close.Pixel(sheet.Routing.GreenSiteCentre)), [])))
                    .Select(s => new SketchShape(s.Kind, close.Xz(s.Outline), Math.Round(s.SquareYards))));
                var a = ground.Pixel(g.Window[3]); var b = ground.Pixel(g.Window[1]);
                onDetail = (x, y) => x > a.X && x < b.X && y > a.Y && y < b.Y;
                stripped = strip.With(detail.Where(l => !l.Mark).SelectMany(l => Dense(l.Points.Select(q => ground.Pixel(close.World(q.X, q.Y))).ToList())), onDetail);
            }
        }
        var place = new PenPlace(ground.PixelsPerYard, P(ground.Pixel(sheet.BackTee)), P(ground.Pixel(sheet.Routing.GreenSiteCentre)), greens.Select(g => P(ground.Pixel(g))).ToList());
        var (drawn, stripDots) = strip.Lines(onDetail, tidy: true);
        lines.AddRange(drawn.Select(l => new SketchLine(false, ground.Xz(l.Points))));
        foreach (var s in stripDots.Concat(stripped.StripShapes(place, findGreen: !shapes.Any(q => q.Kind == SketchKinds.Green))))
        {
            var centre = (X: s.Outline.Average(q => q.X), Y: s.Outline.Average(q => q.Y));
            if (s.Kind != SketchKinds.Fairway && onDetail?.Invoke(centre.X, centre.Y) == true) continue;
            shapes.Add(new SketchShape(s.Kind, ground.Xz(s.Outline), Math.Round(s.SquareYards)));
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

    /// <summary>What was set by hand on the sheet being replaced, put on the same shapes drawn again (centres within 6 m, sizes alike).</summary>
    static List<SketchShape> KeepPicked(List<SketchShape> shapes, IEnumerable<SketchShape>? before)
    {
        var picked = before?.Where(b => b.Picked).ToList() ?? [];
        return shapes.Select(s => picked.FirstOrDefault(b => Vec2.Distance(b.Centre(), s.Centre()) < 6 && b.SquareYards < 1.5 * s.SquareYards && s.SquareYards < 1.5 * b.SquareYards)
            is { } b ? s with { Kind = b.Kind, Picked = true } : s).ToList();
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
