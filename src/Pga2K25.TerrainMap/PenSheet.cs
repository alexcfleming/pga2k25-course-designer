using SkiaSharp;

namespace Pga2K25.TerrainMap;

/// <summary>What a drawn shape is. <see cref="Other"/> is a closed shape nothing could be told about.</summary>
public static class SketchKinds
{
    public const string Fairway = "Fairway", Green = "Green", Bunker = "Bunker", Tree = "Trees", Tee = "Tee", Water = "Water", Other = "Other";
    /// <summary>A small filled dot (an aim point, a pin position): drawn in ink, not a surface.</summary>
    public const string Dot = "Dot";
    /// <summary>The kinds a person can pick.</summary>
    public static readonly string[] All = [Fairway, Green, Bunker, Tree, Tee, Water, Other];
}

/// <summary>What a shape's kind was told by, saved with it so that Studio can ask about the ones it guessed at (<see cref="SketchReview"/>).</summary>
public static class SketchWhy
{
    /// <summary>Told by where it is: round the green site, round a tee, a large shape along the hole, one with bunkers cut in it.</summary>
    public const string AtGreen = "at-green", AtTee = "at-tee", FairwaySize = "fairway-size", RoundOthers = "round-others", InMound = "in-mound";
    /// <summary>Told by how it is drawn: a cross in it, some mark in it, a scalloped edge, a dot in it, a plain box by the tee.</summary>
    public const string Cross = "cross", Mark = "mark", Scallops = "scallops", Dot = "dot", Box = "box";
    /// <summary>Guesses: an edge that is only a little wavy, long and narrow, beside a tree, near a short hole's green, a plain outline by the green, nothing to go by.</summary>
    public const string Wavy = "wavy", Narrow = "narrow", BesideTree = "beside-tree", Approach = "approach", Plain = "plain", Unknown = "unknown";
    /// <summary>The outline had a gap, which was closed.</summary>
    public const string Gap = "gap";
}

/// <summary>A traced line in straightened pixels; <see cref="Mark"/> for letters, arrows, hatching and the like.</summary>
public sealed record PenLine(IReadOnlyList<(float X, float Y)> Points, bool Mark);

/// <summary>
/// A closed shape in straightened pixels: its outline and what it looks to be (<see cref="SketchKinds"/>).
/// </summary>
public sealed record PenShape(string Kind, IReadOnlyList<(float X, float Y)> Outline, double SquareYards)
{
    /// <summary>What it was told by (<see cref="SketchWhy"/>).</summary>
    public string[] Why { get; init; } = [];
}

/// <summary>What a part of a sheet (its map strip or its green detail) needs known about it to judge its shapes, in pixels of that part.</summary>
public sealed record PenPlace(double PixelsPerYard, SKPoint Tee, SKPoint Green, IReadOnlyList<SKPoint> Greens, IReadOnlyList<SKPoint> Tees);

/// <summary>
/// Reads a sheet drawn in pen (or firm, dark pencil) and scanned in colour. Pen is nearly black, which neither the
/// contours (brown, or pale once a phone scanner has whitened the paper) nor the relief shading is, so it is told from
/// the print by its ink, and the printed black (route, ticks, labels, frame) is taken out where the sheet's render says
/// it is. That holds up where comparing brightness with the render doesn't: scanners raise contrast.
/// Sizes are for a frame straightened at <see cref="PixelsPerPoint"/>.
/// </summary>
public sealed class PenSheet
{
    /// <summary>Straightened resolution, px per point (288 dpi): about a phone scan's own, so letters and dots keep their shape.</summary>
    public const int PixelsPerPoint = 4;
    /// <summary>A closed shape at least this big, along the hole, is a fairway (square yards).</summary>
    public const double FairwayYards = 2000;

    /// <summary>Ink at least this dark (255 − paper-normalised brightness) at a stroke's middle is pen.</summary>
    const int PenDark = 200;
    const int Faint = 95, Firm = 165;
    /// <summary>Ink this much warmer (red over blue) than the paper is a printed contour, wherever it lies, unless it is as dark as pen.</summary>
    const int ContourWarmth = 18;
    /// <summary>A sheet is a pen sheet when this share of its hand-drawn ink is as dark as pen.</summary>
    const double PenShare = 0.5;

    readonly int _w, _h;
    readonly byte[] _dark;
    readonly bool[] _ink, _soft, _pale;

    public int Width => _w;
    public int Height => _h;
    /// <summary>The hand-drawn ink, with everything printed taken out.</summary>
    public bool[] Ink => _ink;
    /// <summary>Whether the sheet was drawn in pen; if not, its ink here isn't to be relied on.</summary>
    public bool IsPen { get; }

    PenSheet(int w, int h, byte[] dark, bool[] ink, bool[] soft, bool[] pale, bool isPen) => (_w, _h, _dark, _ink, _soft, _pale, IsPen) = (w, h, dark, ink, soft, pale, isPen);

    /// <summary>
    /// The pen on <paramref name="scan"/>, both it and <paramref name="print"/> (the sheet as printed) being the frame
    /// at <see cref="PixelsPerPoint"/>. With <paramref name="contoursAsPrinted"/> false the ground was reshaped after
    /// printing, so the render's contours say nothing about where the scan's are.
    /// </summary>
    public static PenSheet Read(SKBitmap scan, SKBitmap print, bool contoursAsPrinted)
    {
        int w = print.Width, h = print.Height, n = w * h;
        var printNorm = SheetScan.PaperNormalised(print);
        // Lined up on everything printed, or on the black alone where the contours have moved.
        using var flat = contoursAsPrinted ? Flatten(scan, SheetScan.PaperNormalised(scan), printNorm, w, h)
            : Flatten(scan, HoleSketches.WithoutBrown(scan, 20), HoleSketches.WithoutBrown(print), w, h);
        var norm = SheetScan.PaperNormalised(flat);
        var dark = new byte[n];
        for (int i = 0; i < n; i++) dark[i] = (byte)(255 - norm[i]);

        // Printed black, grey and green, and printed brown, each a little wide (a pixel or two of misfit).
        var p = print.GetPixelSpan();
        double paperWarm = MedianWarmth(p, printNorm);
        var black = new bool[n];
        var brown = new bool[n];
        for (int i = 0; i < n; i++)
        {
            int r = p[4 * i], g = p[4 * i + 1], b = p[4 * i + 2], d = 255 - printNorm[i];
            black[i] = (d > 105 && r - b < 30) || (d > 60 && g - r > 25);
            brown[i] = d > 30 && r - b > paperWarm + 22;
        }
        black = Dilate(black, w, h, 4);
        brown = contoursAsPrinted ? Dilate(brown, w, h, 4) : new bool[n];

        var core = MaxFilter3(dark, w, h);
        var s = flat.GetPixelSpan();
        var ink = new bool[n];
        double scanWarm = MedianWarmth(s, norm);
        for (int y = 1; y < h - 1; y++)
        for (int x = 1; x < w - 1; x++)
        {
            int i = y * w + x;
            if (dark[i] <= Faint || black[i]) continue;
            int r = 0, g = 0, b = 0;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int j = 4 * (i + dy * w + dx);
                r += s[j]; g += s[j + 1]; b += s[j + 2];
            }
            // Neutral: neither contour brown, water blue nor the green site's ring.
            ink[i] = Math.Abs(r - b) < 38 * 9 && g - Math.Max(r, b) < 14 * 9
                // A contour the scanner darkened. Its colour gives it away when the ground, and so the contour, has moved since printing.
                && (r - b < (scanWarm + ContourWarmth) * 9 || core[i] >= PenDark + 5);
        }
        // A pen that skipped or ran dry: too pale to be called ink, but grey, where the contours are warmer than the paper.
        var pale = new bool[n];
        for (int y = 1; y < h - 1; y++)
        for (int x = 1; x < w - 1; x++)
        {
            int i = y * w + x;
            if (dark[i] < 60 || black[i] || brown[i]) continue;
            int warm = 0;
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) { int j = 4 * (i + dy * w + dx); warm += s[j] - s[j + 2]; }
            pale[i] = warm < (scanWarm + 8) * 9;
        }
        // Whole blobs that are firm somewhere, whatever they are drawn with.
        var blobs = Blobs(ink, w, h);
        foreach (var blob in blobs)
        {
            int firm = blob.Count(i => dark[i] > Firm);
            if (blob.Count < 38 || firm < 0.25 * blob.Count) foreach (int i in blob) ink[i] = false;
        }
        // On a printed contour only ink as dark as pen was drawn. The rest mustn't vote on pen or pencil either: a sheet with
        // little drawn on it holds more contour than pen.
        for (int i = 0; i < n; i++) if (ink[i] && brown[i] && core[i] < PenDark + 5) ink[i] = false;
        int all = 0, pen = 0;
        var middle = (bool[])ink.Clone();
        SketchTracer.Thin(middle, w, h);
        for (int i = 0; i < n; i++) if (middle[i]) { all++; if (core[i] > PenDark) pen++; }
        bool isPen = all > 0 && pen >= PenShare * all;

        // Only pen from here: most of each stroke must be as dark as pen.
        var soft = (bool[])ink.Clone();
        SketchTracer.Close(ink, w, h);
        middle = (bool[])ink.Clone();
        SketchTracer.Thin(middle, w, h);
        foreach (var blob in Blobs(ink, w, h))
        {
            int length = 0, penned = 0;
            foreach (int i in blob) if (middle[i]) { length++; if (core[i] > PenDark) penned++; }
            if (blob.Count < 42 || penned < 0.55 * length || blob.Count < 3.4 * length) foreach (int i in blob) ink[i] = false;
        }
        return new PenSheet(w, h, dark, ink, soft, pale, isPen);
    }

    /// <summary>One part of the sheet (the map strip or the green detail), its strokes joined where the print had cut them.</summary>
    public Part Cut(SKRectI box)
    {
        box = SKRectI.Intersect(box, new SKRectI(0, 0, _w, _h));
        int w = box.Width, h = box.Height;
        var ink = new bool[w * h];
        var soft = new bool[w * h];
        var pale = new bool[w * h];
        var dark = new byte[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int i = (y + box.Top) * _w + x + box.Left;
            ink[y * w + x] = _ink[i];
            soft[y * w + x] = _ink[i] || _soft[i];
            pale[y * w + x] = soft[y * w + x] || _pale[i];
            dark[y * w + x] = _dark[i];
        }
        return new Part(box, Join(ink, dark, w, h), ink, dark, soft, pale);
    }

    /// <summary>The ink of a part of the sheet. Coordinates handed out are the whole frame's.</summary>
    public sealed class Part(SKRectI box, bool[] ink, bool[] unjoined, byte[]? dark = null, bool[]? soft = null, bool[]? pale = null)
    {
        public SKRectI Box { get; } = box;
        public bool[] Ink { get; } = ink;
        public bool IsBlank => !Ink.Contains(true);
        int W => Box.Width;
        int H => Box.Height;

        /// <summary>
        /// The strokes as smooth lines, and the dots as shapes. Strokes inside <paramref name="except"/> are left out:
        /// on the strip, the ground the green detail shows larger. Little scraps go too when <paramref name="tidy"/>.
        /// </summary>
        public (List<PenLine> Lines, List<PenShape> Dots) Lines(Func<float, float, bool>? except, bool tidy)
        {
            int w = W, h = H;
            var lines = new List<PenLine>();
            var dots = new List<PenShape>();
            var mask = (bool[])Ink.Clone();
            if (except is not null)
                for (int i = 0; i < mask.Length; i++) if (mask[i] && except(i % w + Box.Left, i / w + Box.Top)) mask[i] = false;
            var mark = new bool[mask.Length];
            foreach (var blob in Blobs(mask, w, h))
            {
                var (x0, y0, x1, y1) = Bounds(blob, w);
                int bw = x1 - x0 + 1, bh = y1 - y0 + 1, big = Math.Max(bw, bh), small = Math.Min(bw, bh);
                bool dot = blob.Count is > 55 and < 650 && blob.Count > 0.55 * bw * bh && big < 2.2 * small;
                if (dot)
                {
                    dots.Add(new PenShape(SketchKinds.Dot, Offset(Outline(blob, w, h)), 0));
                    foreach (int i in blob) mask[i] = false;
                }
                else if (big < (tidy ? 25 : 8)) foreach (int i in blob) mask[i] = false;
                else if (big < 90) foreach (int i in blob) mark[i] = true;
            }
            SketchTracer.Thin(mask, w, h);
            foreach (var stroke in SketchTracer.Strokes(mask, w, h))
            {
                // Spurs thinning leaves on a thick line.
                bool isMark = mark[stroke[stroke.Count / 2]];
                if (stroke.Count < (isMark ? 5 : 9)) continue;
                lines.Add(new PenLine(Offset(SketchTracer.Smooth(stroke, w)), isMark));
            }
            return (lines, dots);
        }

        List<(float X, float Y)> Offset(List<(float X, float Y)> pts) => pts.Select(p => (p.X + Box.Left, p.Y + Box.Top)).ToList();

        /// <summary>A copy with more ink: points of the whole frame, each a dab 3 px across.</summary>
        public Part With(IEnumerable<(float X, float Y)> points, Func<float, float, bool>? instead = null)
        {
            var dabs = points.ToList();
            bool[] Redrawn(bool[] of)
            {
                var ink = (bool[])of.Clone();
                if (instead is not null)
                    for (int i = 0; i < ink.Length; i++) if (ink[i] && instead(i % W + Box.Left, i / W + Box.Top)) ink[i] = false;
                foreach (var (px, py) in dabs)
                {
                    int x = (int)Math.Round(px) - Box.Left, y = (int)Math.Round(py) - Box.Top;
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (x + dx >= 0 && y + dy >= 0 && x + dx < W && y + dy < H) ink[(y + dy) * W + x + dx] = true;
                }
                return ink;
            }
            return new Part(Box, Join(Redrawn(Ink), null, W, H), Redrawn(unjoined), null, soft is null ? null : Redrawn(soft));
        }

        /// <summary>The closed shapes of the green detail: the green, and the bunkers and trees round it.</summary>
        public List<PenShape> GreenShapes(PenPlace place)
        {
            var found = Closed(place.PixelsPerYard, 25, inked: 15, faint: pale);
            // A pot bunker is smaller than anything else drawn here but the loop of a letter, which holds nothing.
            static bool Enough(Region r) => r.Yards >= 25 || r.IsX;
            static bool Small(Region r) => r.Yards < 25 && r.HoldsInk && r.Solid > 0.88 && r.Aspect < 2;
            // The green is the largest closed shape near the middle of the square.
            var centre = new SKPoint(place.Green.X - Box.Left, place.Green.Y - Box.Top);
            bool IsGreen(Region r) => r.Yards >= 250 && !r.Ring && SKPoint.Distance(r.Centre, centre) < 17 * place.PixelsPerYard;
            var green = found.Where(IsGreen).MaxBy(r => r.Yards) ?? Gappy(Ink, place.PixelsPerYard, 2.8, IsGreen)
                ?? (soft is null ? null : Gappy(soft, place.PixelsPerYard, 2.8, IsGreen))
                ?? (pale is null ? null : Gappy(pale, place.PixelsPerYard, 2.8, IsGreen));
            if (green is not null && !found.Contains(green)) found.Add(green);
            (string Kind, string Why) Judge(Region r) =>
                r == green ? (SketchKinds.Green, SketchWhy.AtGreen)
                : r.IsX ? (SketchKinds.Bunker, SketchWhy.Cross)
                : r.Rough > 1.13 && r.Aspect < 2.5 || r.IsScalloped ? (SketchKinds.Tree, SketchWhy.Scallops)
                : r.Yards > 250 || r.Marks > 3 || r.Mended && !r.HasCross && !Small(r) && (r.Aspect < 2.5 || r.Solid < 0.8) ? (SketchKinds.Other, SketchWhy.Unknown)
                : (SketchKinds.Bunker, r.HasCross ? SketchWhy.Mark : SketchWhy.Plain);
            return found.Where(r => r == green || !r.Ring && !IsSliver(r, found) && (Enough(r) || Small(r)))
                .Select(r => { var (kind, why) = Judge(r); return new PenShape(kind, Offset(r.Outline), r.Yards) { Why = AllOf(why, r) }; }).ToList();
        }

        /// <summary>What a shape was judged by, and what else its drawing says: scallops with a cross in them, a gap that was closed.</summary>
        static string[] AllOf(string why, Region r) =>
            [why, .. r.IsScalloped && why != SketchWhy.Scallops ? [SketchWhy.Scallops] : Array.Empty<string>(), .. r.Mended ? [SketchWhy.Gap] : Array.Empty<string>()];

        /// <summary>A shape whose outline has gaps, up to <paramref name="yards"/> across: the smallest closing that makes one that will do.</summary>
        Region? Gappy(bool[] ink, double k, double yards, Func<Region, bool> wanted)
        {
            for (double gap = 0.4; gap < 1.01; gap += 0.2)
                if (Regions(ink, W, H, k, Math.Max(4, (int)(gap * yards * k / 2))).Where(wanted).MaxBy(r => r.Yards) is { } found) return found;
            return null;
        }

        /// <summary>
        /// Every closed shape, those whose outline was left a little open (or was cut by the print it crosses) included.
        /// Loose ends are led on to the ends they face (<see cref="Mend"/>), over short breaks first, and a shape that
        /// closes is taken when nearly all of its outline was drawn.
        /// </summary>
        List<Region> Closed(double k, double least, double inked = double.MaxValue, bool[]? faint = null)
        {
            var found = new List<Region>();
            bool Enough(Region r) => r.Yards >= least || r.IsX && r.Yards >= 0.4 * least || r.Yards >= inked && r.HoldsInk;
            void Add(List<Region> regions, bool[] near, bool mended)
            {
                foreach (var r in regions)
                {
                    if (!Enough(r) || mended && (r.Yards > 1500 || r.Solid < 0.7)) continue;
                    // The middle of a shape that curls round it lies outside: that one is known by having the same middle.
                    int same = found.FindIndex(o => (o.Contains(r.Centre) || SKPoint.Distance(o.Centre, r.Centre) < 8 && !r.Contains(r.Centre)) && o.Yards < 1.5 * r.Yards && r.Yards < 1.5 * o.Yards);
                    if (same >= 0)
                    {
                        // The same shape again: what can be told about it adds up.
                        var o = found[same];
                        var whole = r.Yards > 1.1 * o.Yards && r.Solid >= o.Solid && r.Solid > 0.85 && (!mended || Drawn(r.Outline, near) >= 0.75) ? r with { Bites = Math.Max(o.Bites, r.Bites), Rough = Math.Max(o.Rough, r.Rough), Mended = mended } : o;
                        found[same] = whole with { IsX = o.IsX || r.IsX, HasCross = o.HasCross || r.IsX, HasDot = o.HasDot || r.HasDot };
                        continue;
                    }
                    // Half a shape, cut off by its own X, gives way to the whole one.
                    var halves = r.IsX ? found.Where(o => !o.IsX && o.Yards < r.Yards && r.Contains(o.Centre)).ToList() : [];
                    if (halves.Count is 1 or 2 && r.Solid > 0.8 && r.Yards < 700 && Drawn(r.Outline, near) >= 0.75 && !found.Any(o => o.Contains(r.Centre) && o.Yards > r.Yards && r.IsPartOf(o)))
                    {
                        found.RemoveAll(halves.Contains);
                        found.Add(r with { Mended = mended });
                        continue;
                    }
                    if (found.Any(o => o.Contains(r.Centre) && o.Yards > r.Yards && r.IsPartOf(o) || r.Contains(o.Centre) && o.IsPartOf(r) && !o.Ring)) continue;
                    if (!mended || Drawn(r.Outline, near) >= 0.75) found.Add(r with { Mended = mended });
                }
            }
            // An X, a dot or a letter in a small shape all but fills it, or touches its edge, and would hide it: shapes are
            // looked for without them too.
            var drawn = Dilate(Ink, W, H, 4);
            var bare = WithoutMarks(unjoined, W, H);
            var plain = Join(bare, dark, W, H);
            var clean = Join(WithoutSpurs(bare, W, H), dark, W, H);
            var joined = Join(WithoutMarks(Ink, W, H), null, W, H);
            var ways = new List<(Func<bool[]> Walls, bool[] Near, bool Mended)> { (() => Ink, drawn, false), (() => plain, drawn, false), (() => clean, drawn, false) };
            foreach (int reach in new[] { 12, 20, 30, 44 })
                foreach (var from in new[] { plain, clean, joined }) ways.Add((() => Mend(from, W, H, reach), drawn, true));
            // Last, with the strokes too pale to be sure of.
            if (soft is not null) ways.Add((() => Mend(WithoutSpurs(WithoutMarks(soft, W, H), W, H), W, H, 24), Dilate(soft, W, H, 4), true));
            if (faint is not null) ways.Add((() => Mend(WithoutMarks(faint, W, H), W, H, 24), Dilate(faint, W, H, 4), true));
            foreach (var (regions, near, mended) in ways.AsParallel().AsOrdered().Select(w => (Regions(w.Walls(), W, H, k, marksIn: unjoined), w.Near, w.Mended)).ToList())
                Add(regions, near, mended);
            // One shape can still have been found twice, once with its X cut out of it.
            foreach (var r in found.Where(r => r.IsX).ToList())
                found.RemoveAll(o => o != r && !o.IsX && o.Yards < r.Yards && o.Yards > 0.3 * r.Yards && o.Outline.All(q => r.Contains(new(q.X, q.Y)) || Away(q, r.Outline) < 8));
            // A shape with others drawn in it (bunkers cut in one mound) is the ground round them.
            return found.Select(r =>
            {
                if (r.Ring) return r;
                if (Inside(r).Sum(o => o.Yards) > 0.25 * r.Yards) return r with { Ring = true };
                // One the printed route runs through, or whose bunkers touch, has an outline that winds in between them.
                if (r.Solid > 0.8 || r.Yards > 1500) return r;
                var round = r with { Outline = Hull(r.Outline) };
                return Inside(round).Count() >= 2 && Inside(round).Sum(o => o.Yards) > 0.25 * r.Yards ? round with { Ring = true } : r;
            }).ToList();
            IEnumerable<Region> Inside(Region r) => found.Where(o => o != r && o.Yards < 0.8 * r.Yards && r.Contains(o.Centre));
        }

        /// <summary>How much of an outline (0–1) runs along the ink.</summary>
        double Drawn(List<(float X, float Y)> outline, bool[] near)
        {
            int all = 0, on = 0;
            for (int i = 0; i < outline.Count; i++)
            {
                var (ax, ay) = outline[i]; var (bx, by) = outline[(i + 1) % outline.Count];
                int steps = Math.Max(1, (int)Math.Max(Math.Abs(bx - ax), Math.Abs(by - ay)));
                for (int s = 0; s < steps; s++)
                {
                    int x = Math.Clamp((int)(ax + (bx - ax) * s / steps), 0, W - 1), y = Math.Clamp((int)(ay + (by - ay) * s / steps), 0, H - 1);
                    all++;
                    if (near[y * W + x]) on++;
                }
            }
            return all == 0 ? 0 : (double)on / all;
        }

        /// <summary>The thin gap between a bunker or a green and a line drawn round it, closed at both ends: not a shape of its own.</summary>
        static bool IsSliver(Region r, List<Region> all)
        {
            if (r.HasCross || r.HasDot) return false;
            int near = r.Outline.Count(p => all.Any(o => o != r && !o.Ring && o.Yards > r.Yards && o.Outline.Any(q => (q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y) < 14 * 14)));
            return r.Solid < 0.8 && near > 0.3 * r.Outline.Count || near > 0.45 * r.Outline.Count && r.Aspect > 3;
        }

        /// <summary>The least a patch of paper on the strip can be to be looked at (square yards): the inside of a small tree.</summary>
        const double Smallest = 20;

        /// <summary>
        /// Shapes the edge of the strip cuts through, with an X in them: the strip's edge closes them. Without the X there
        /// would be no telling a shape from any two lines that run off the paper. (A neighbour's green is whole on its own sheet.)
        /// </summary>
        List<Region> AtEdge(double k, List<Region> known)
        {
            var walls = Join(WithoutMarks(unjoined, W, H), dark, W, H);
            var near = Dilate(Ink, W, H, 4);
            const int edge = 3;
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                if (x < edge || y < edge || x >= W - edge || y >= H - edge) walls[y * W + x] = near[y * W + x] = true;
            bool AtRim((float X, float Y) p) => p.X < edge + 8 || p.Y < edge + 8 || p.X > W - edge - 9 || p.Y > H - edge - 9;
            return Regions(walls, W, H, k, marksIn: unjoined).Where(r => (r.IsX || r.HasCross && r.Marks <= 3 && r.Solid > 0.9) && r.Yards is >= 40 and < 1500 && r.Solid > 0.8 && r.Aspect < 6
                && r.Outline.Any(AtRim) && Drawn(r.Outline, near) > 0.9
                && !known.Any(o => o.Contains(r.Centre) || r.Contains(o.Centre))).ToList();
        }

        /// <summary>
        /// The closed shapes of the map strip. A cross marks a bunker and a scalloped edge trees, as is usual on a
        /// sketch; a plain box by the tee is a tee; the large shape along the hole is a fairway
        /// (<see cref="SketchFairways"/> finds those drawn open, or shared). With <paramref name="onlySure"/>, only bunkers with
        /// an X in them and scalloped trees.
        /// </summary>
        public List<PenShape> StripShapes(PenPlace place, bool findGreen, bool onlySure = false)
        {
            double k = place.PixelsPerYard;
            SKPoint tee = new(place.Tee.X - Box.Left, place.Tee.Y - Box.Top), green = new(place.Green.X - Box.Left, place.Green.Y - Box.Top);
            var up = green - tee;
            double length = Math.Max(1, up.Length);
            double Along(SKPoint p) => ((p.X - tee.X) * up.X + (p.Y - tee.Y) * up.Y) / length;
            double Aside(SKPoint p) => Math.Abs((p.X - tee.X) * up.Y - (p.Y - tee.Y) * up.X) / length;
            var greens = place.Greens.Select(g => new SKPoint(g.X - Box.Left, g.Y - Box.Top)).ToList();
            var regions = Closed(k, Smallest);
            if (!onlySure) regions.AddRange(AtEdge(k, regions).Where(r => !greens.Any(r.Contains)));
            bool IsFairway(Region r) => !r.Mended && !r.Contains(tee) && r.Yards >= FairwayYards && Along(r.Centre) > 0.15 * length;

            bool IsGreen(Region r) => r.Contains(green) && r.Yards is > 150 and < 1500;
            if (findGreen && !regions.Any(IsGreen) && Gappy(Ink, k, 9, IsGreen) is { } gappy) regions.Add(gappy);
            var tees = place.Tees.Select(t => new SKPoint(t.X - Box.Left, t.Y - Box.Top)).ToList();

            var rings = regions.Where(r => r.Ring && r.Yards < 1500).ToList();
            var judged = new List<(string Kind, Region Region, string Why)>();
            foreach (var r in regions)
            {
                double along = Along(r.Centre);
                string kind, why;
                if (r.Yards < 40 && !r.IsX) { judged.Add((SketchKinds.Other, r, SketchWhy.Unknown)); continue; }        // only ever one more tree in a row
                if (r.Yards is > 150 and < 1500 && greens.Any(r.Contains)) (kind, why) = (SketchKinds.Green, SketchWhy.AtGreen);
                else if (r.Contains(tee)) (kind, why) = (r.Yards < FairwayYards ? SketchKinds.Tee : SketchKinds.Other, SketchWhy.AtTee);
                else if (IsFairway(r)) (kind, why) = (SketchKinds.Fairway, SketchWhy.FairwaySize);
                else if (r.IsX && !r.Ring && !r.IsSmallTree) (kind, why) = (SketchKinds.Bunker, SketchWhy.Cross);  // a plain X says so, whatever the edge
                else if (r.Yards is > 100 and < 1500 && r.Solid > 0.88 && tees.Any(r.Contains)) (kind, why) = (SketchKinds.Tee, SketchWhy.AtTee);  // a neighbour's
                else if (r.Ring) (kind, why) = (SketchKinds.Other, SketchWhy.RoundOthers);  // the lip round a bunker
                else if (IsSliver(r, regions)) continue;
                else if (r.Rough > 1.17 && r.Aspect < 2 && r.Solid > 0.76 || r.IsScalloped || r.IsX && r.IsSmallTree) (kind, why) = (SketchKinds.Tree, SketchWhy.Scallops);
                else if (r.HasCross && r.Marks <= 3 && r.Solid > 0.75) (kind, why) = (SketchKinds.Bunker, SketchWhy.Mark);
                else if (rings.Any(o => o.Contains(r.Centre))) (kind, why) = (SketchKinds.Bunker, SketchWhy.InMound);  // bunkers cut in one mound
                else if (along < 0.42 * length && r.Yards > 150 && r.Rough < 1.07 && r.Solid > 0.92) (kind, why) = (SketchKinds.Tee, SketchWhy.Box);
                else if (r.HasDot && r.Aspect < 2.5 && r.Yards < 700) (kind, why) = (SketchKinds.Tree, SketchWhy.Dot);
                else if (r.Rough > 1.04 && r.Solid > 0.86 && r.Aspect < 2 && r.Yards < 700) (kind, why) = (SketchKinds.Tree, SketchWhy.Wavy);
                else if (r.Aspect > 2 && r.Yards < 650 && (r.Yards >= 100 || r.Marks == 1) && !r.Mended && r.Solid > 0.75) (kind, why) = (SketchKinds.Bunker, SketchWhy.Narrow);
                else if (!r.Mended && r.Yards > 500 && along > 0.5 * length && Aside(r.Centre) < 35 * k) (kind, why) = (SketchKinds.Fairway, SketchWhy.Approach);  // a short hole's approach
                else (kind, why) = (SketchKinds.Other, SketchWhy.Unknown);
                if (onlySure && !(kind == SketchKinds.Bunker && r.IsX) && !(kind == SketchKinds.Tree && r.IsScalloped)) continue;
                judged.Add((kind, r, why));
            }
            // Trees come in rows and clumps: a shape nothing could be told about, beside a tree its own size, is one more.
            for (bool more = !onlySure; more;)
            {
                int at = judged.FindIndex(u => u.Kind == SketchKinds.Other && !u.Region.Ring && u.Region.Yards < 400 && u.Region.Aspect < 2 && (u.Region.Yards >= 40 || !u.Region.Mended) && judged.Any(t =>
                    t.Kind == SketchKinds.Tree && (Alike(t.Region.Yards, u.Region.Yards) || u.Region.Yards < 100 && Alike(t.Region.FarYards, u.Region.FarYards, 3))
                    && !t.Region.Contains(u.Region.Centre) && !u.Region.Contains(t.Region.Centre)
                    && SKPoint.Distance(t.Region.Centre, u.Region.Centre) < 2.1 * k * Math.Sqrt(Math.Max(t.Region.Yards, u.Region.Yards < 100 ? t.Region.FarYards : 0))));
                static bool Alike(double a, double b, double by = 2.2) => a < by * b && b < by * a;
                more = at >= 0;
                if (more) judged[at] = (SketchKinds.Tree, judged[at].Region, SketchWhy.BesideTree);
            }
            var shapes = new List<PenShape>();
            foreach (var (kind, r, why) in judged)
            {
                if (kind == SketchKinds.Other && (r.Yards < 100 || r.Mended)) continue;      // the loop of a letter
                // There is little paper inside a tree this small: it is shown to the far side of its line.
                bool tiny = kind == SketchKinds.Tree && r.Yards < 100;
                shapes.Add(new PenShape(kind, Offset(tiny ? r.Far : r.Outline), tiny ? r.FarYards : r.Yards) { Why = AllOf(why, r) });
            }
            return shapes;
        }
    }

    // ───────────────────────────── shapes ─────────────────────────────

    /// <summary>
    /// A closed area. Rough: its outline's length over its hull's (scallops lengthen it); Solid: its area over its
    /// hull's; Aspect: length over width; Ring: another shape takes up much of its inside.
    /// </summary>
    sealed record Region(double Yards, double Rough, double Solid, double Aspect, bool Ring, bool HasCross, SKPoint Centre, List<(float X, float Y)> Outline)
    {
        /// <summary>How many separate bites its edge takes out of its hull: a scalloped edge takes one between every two curves.</summary>
        public int Bites { get; init; }

        /// <summary>The far side of the pen line round it, with that side's <see cref="Bites"/> (by 2 px), <see cref="Rough"/> and area.</summary>
        public List<(float X, float Y)> Far { get; init; } = Outline;
        public int FarBites { get; init; }
        public double FarRough { get; init; } = 1;
        public double FarYards { get; init; }

        /// <summary>
        /// A small tree with a squiggle in it that crosses itself like an X. Inside a thick pen line its curves all but
        /// vanish; on the far side of the line they show. A bunker drawn with an X has a plain edge on both sides.
        /// </summary>
        public bool IsSmallTree => Yards < 200 && Aspect < 2 && Solid > 0.8 && FarBites >= 4 && FarRough > 1.04;

        /// <summary>Something is drawn inside, whatever it is.</summary>
        public bool HoldsInk { get; init; }

        /// <summary>Cut off from a larger shape: it shares a good part of that one's edge.</summary>
        public bool IsPartOf(Region o)
        {
            int on = 0;
            foreach (var p in Outline) if (Away(p, o.Outline) < 9) on++;
            return on > 0.3 * Outline.Count;
        }

        /// <summary>Curves all the way round it, as trees are drawn; one long side may be straight, against something else.</summary>
        public bool IsScalloped => Bites >= 4 && Rough > 1.05 && Solid > 0.76 && Aspect < 2.6 && Yards < 1300;

        /// <summary>How many separate marks (not dots) are inside.</summary>
        public int Marks { get; init; }

        /// <summary>A plain X or + inside, not just some mark.</summary>
        public bool IsX { get; init; }
        /// <summary>A dot inside: a tree's trunk, a tee's middle.</summary>
        public bool HasDot { get; init; }
        /// <summary>Its outline was drawn with breaks, closed by <see cref="Mend"/>.</summary>
        public bool Mended { get; init; }


        public bool Contains(SKPoint p)
        {
            bool inside = false;
            for (int i = 0, j = Outline.Count - 1; i < Outline.Count; j = i++)
            {
                var (xi, yi) = Outline[i]; var (xj, yj) = Outline[j];
                if (yi > p.Y != yj > p.Y && p.X < (xj - xi) * (p.Y - yi) / (yj - yi) + xi) inside = !inside;
            }
            return inside;
        }
    }

    /// <param name="marksIn">The ink to look for marks inside shapes in, when <paramref name="ink"/> has had them taken out.</param>
    static List<Region> Regions(bool[] ink, int w, int h, double k, int close = 4, bool[]? marksIn = null)
    {
        marksIn ??= ink;
        // Small breaks closed (a disc of 4 px out and back, or more for a shape that doesn't close), then every patch of paper that doesn't reach the edge.
        var walls = Dilate(ink, w, h, close);
        var open = new bool[walls.Length];
        for (int i = 0; i < open.Length; i++) open[i] = !walls[i];
        open = Dilate(open, w, h, close);
        for (int i = 0; i < open.Length; i++) open[i] = open[i] && !ink[i];

        var regions = new List<Region>();
        var patches = Blobs(open, w, h, corners: false);
        var quartered = Quartered(patches, ink, w, h, k);
        foreach (var patch in quartered.Concat(patches))
        {
            if (patch.Count < 10 * k * k) continue;
            var (x0, y0, x1, y1) = Bounds(patch, w);
            if (x0 == 0 || y0 == 0 || x1 == w - 1 || y1 == h - 1) continue;
            // The patch with its holes filled, in a box of its own with a margin.
            int bw = x1 - x0 + 7, bh = y1 - y0 + 7;
            var own = new bool[bw * bh];
            foreach (int i in patch) own[(i / w - y0 + 3) * bw + i % w - x0 + 3] = true;
            var full = Fill(own, bw, bh);
            int area = full.Count(f => f);
            var grown = Dilate(full, bw, bh, 2);
            var outline = Outline(grown, bw, bh);
            if (outline.Count < 8) continue;
            var simple = Simplify(outline, 1.5);
            var hull = Hull(simple);
            double hullArea = Math.Max(1, Area(hull));

            // The marks inside: strokes that don't touch the outline.
            var inner = Erode(full, bw, bh, 4);
            var marks = new bool[own.Length];
            for (int y = 0; y < bh; y++)
            for (int x = 0; x < bw; x++)
            {
                int gx = x + x0 - 3, gy = y + y0 - 3;
                marks[y * bw + x] = inner[y * bw + x] && gx >= 0 && gy >= 0 && gx < w && gy < h && marksIn[gy * w + gx];
            }
            var lone = new List<((float X, float Y) At, bool Crossing)>();
            int strokes = 0, count = 0; bool cross = false, dotted = false, isX = quartered.Contains(patch);
            if (!isX && area < 1300 * k * k)
                foreach (var mark in Blobs(marks, bw, bh))
                {
                    var (mx0, my0, mx1, my1) = Bounds(mark, bw);
                    int mw = mx1 - mx0 + 3, mh = my1 - my0 + 3;
                    if (Math.Max(mw, mh) < 15) continue;
                    var m = new bool[mw * mh];
                    foreach (int i in mark) m[(i / bw - my0 + 1) * mw + i % bw - mx0 + 1] = true;
                    double thick = Thickness(m, mw, mh);
                    if (IsCross(m, mw, mh)) { isX = true; continue; }
                    if (thick >= 8 || thick >= 5.2 && mark.Count > 0.45 * (mw - 2) * (mh - 2)) { dotted = true; continue; }   // a dot, not a cross in a thick pen
                    SketchTracer.Thin(m, mw, mh);
                    int len = m.Count(v => v);
                    count++;
                    strokes += len;
                    cross |= len >= 13;
                    int tips = Enumerable.Range(0, m.Length).Count(i => m[i] && Neighbours(m, i, mw, mh) == 1);
                    bool meets = Enumerable.Range(0, m.Length).Any(i => m[i] && Neighbours(m, i, mw, mh) >= 3);
                    lone.Add((((float)mark.Average(i => i % bw), (float)mark.Average(i => i / bw)), len >= 9 && meets && tips >= 2 && mark.Count < 0.78 * HullOf(mark, bw) && Math.Min(mw, mh) > 0.45 * Math.Max(mw, mh)));
                }
            // One lone mark whose strokes cross, in the middle of a small shape, is an X that lost an arm to the outline.
            if (!isX && lone.Count == 1 && area < 700 * k * k && Length(simple) < 1.07 * Length(hull))
            {
                var (at, crossing) = lone[0];
                isX = crossing && Distance(at, ((float)simple.Average(p => p.X), (float)simple.Average(p => p.Y))) < 0.4 * Math.Sqrt(area);
            }
            // The squiggle in a small tree can cross itself too: its scallops say what it is.
            int bites = BitesOf(outline, hull);
            if (isX && bites >= 4 && area < 300 * k * k && AspectOf(outline) < 2 && Length(simple) > 1.07 * Length(hull)) isX = false;
            // The far side of the pen line shows a small tree's curves that the paper inside it is too narrow to.
            var far = Outline(Through(full, bw, bh, x0 - 3, y0 - 3, ink, w, h, area < 40 * k * k ? 14 : 8), bw, bh);
            if (far.Count < 8) far = outline;
            var farHull = Hull(far);
            bool holdsInk = Enumerable.Range(0, marks.Length).Count(i => marks[i]) > 0.03 * area;
            double cx = simple.Average(p => p.X), cy = simple.Average(p => p.Y);
            regions.Add(new Region(area / (k * k), Length(simple) / Math.Max(1, Length(hull)), Area(simple) / hullArea, AspectOf(outline),
                patch.Count < 0.75 * area && !((cross || isX) && patch.Count > 0.6 * area), isX || cross && strokes >= 16,
                new SKPoint((float)cx + x0 - 3, (float)cy + y0 - 3), simple.Select(p => (p.X + x0 - 3, p.Y + y0 - 3)).ToList()) { IsX = isX, HasDot = dotted, Marks = count, Bites = bites, HoldsInk = holdsInk,
                FarBites = BitesOf(far, farHull, 2), FarRough = Length(Simplify(far, 1)) / Math.Max(1, Length(farHull)), Far = Simplify(far, 1.5).Select(p => (p.X + x0 - 3, p.Y + y0 - 3)).ToList(), FarYards = Area(far) / (k * k) });
        }
        return regions;
    }

    /// <summary>A shape grown out through the ink round it, <paramref name="reach"/> px at most; it doesn't cross paper.</summary>
    static bool[] Through(bool[] shape, int bw, int bh, int left, int top, bool[] ink, int w, int h, int reach)
    {
        var grown = (bool[])shape.Clone();
        var edge = Enumerable.Range(0, shape.Length).Where(i => shape[i]).ToList();
        for (int step = 0; step < reach && edge.Count > 0; step++)
        {
            var next = new List<int>();
            foreach (int i in edge)
                foreach (int j in Beside(i, bw, bh))
                {
                    int x = j % bw + left, y = j / bw + top;
                    if (grown[j] || j % bw == 0 || j % bw == bw - 1 || j / bw == 0 || j / bw == bh - 1 || x < 0 || y < 0 || x >= w || y >= h || !ink[y * w + x]) continue;
                    grown[j] = true; next.Add(j);
                }
            edge = next;
        }
        return Fill(grown, bw, bh);
    }

    /// <summary>
    /// Shapes cut in four by an X drawn right out to their edge: four small patches of paper that meet where two strokes
    /// cross, put back together with the X between them.
    /// </summary>
    static List<List<int>> Quartered(List<List<int>> patches, bool[] ink, int w, int h, double k)
    {
        const int reach = 14;
        var wholes = new List<List<int>>();
        var small = patches.Where(p => p.Count >= 3 * k * k && p.Count < 200 * k * k).ToList();
        if (small.Count < 4) return wholes;
        var by = new Dictionary<int, List<int>>();   // ink within reach of a small patch, and which patches those are
        for (int n = 0; n < small.Count; n++)
        {
            var (x0, y0, x1, y1) = Bounds(small[n], w);
            int left = Math.Max(0, x0 - reach), top = Math.Max(0, y0 - reach), bw = Math.Min(w - 1, x1 + reach) - left + 1, bh = Math.Min(h - 1, y1 + reach) - top + 1;
            var own = new bool[bw * bh];
            foreach (int i in small[n]) own[(i / w - top) * bw + i % w - left] = true;
            var wide = Dilate(own, bw, bh, reach);
            for (int j = 0; j < wide.Length; j++)
            {
                int i = (j / bw + top) * w + j % bw + left;
                if (!wide[j] || !ink[i]) continue;
                if (!by.TryGetValue(i, out var list)) by[i] = list = [];
                list.Add(n);
            }
        }
        var used = new HashSet<int>();
        foreach (var (_, four) in by.Where(b => b.Value.Count == 4).OrderBy(b => b.Key))
        {
            if (four.Any(used.Contains)) continue;
            var parts = four.Select(n => small[n]).ToList();
            if (parts.Max(p => p.Count) > 4 * parts.Min(p => p.Count)) continue;
            var box = parts.Select(p => Bounds(p, w)).Aggregate((a, b) => (Math.Min(a.X0, b.X0), Math.Min(a.Y0, b.Y0), Math.Max(a.X1, b.X1), Math.Max(a.Y1, b.Y1)));
            const int margin = 12;
            int left = box.X0 - margin, top = box.Y0 - margin, bw = box.X1 - left + margin + 1, bh = box.Y1 - top + margin + 1;
            // The strokes between the four are thinner than this closing; the outline round them is on one side only, and stays out.
            var whole = new bool[bw * bh];
            foreach (var p in parts) foreach (int i in p) whole[(i / w - top) * bw + i % w - left] = true;
            whole = Fill(Erode(Dilate(whole, bw, bh, 8), bw, bh, 8), bw, bh);
            var edge = Simplify(Outline(whole, bw, bh), 1.5);
            if (edge.Count < 4 || Area(edge) < 0.88 * Area(Hull(edge))) continue;
            used.UnionWith(four);
            wholes.Add(Enumerable.Range(0, whole.Length).Where(j => whole[j]).Select(j => (j / bw + top) * w + j % bw + left).ToList());
        }
        return wholes;
    }

    /// <summary>
    /// Whether a mark (its box with an empty margin) is an X or a +: much of its hull is empty, and it has an arm out to
    /// each side of where it crosses. Told by shape, not weight, so a thick pen's X isn't taken for a dot.
    /// </summary>
    static bool IsCross(bool[] mark, int w, int h)
    {
        int mw = w - 2, mh = h - 2, big = Math.Max(mw, mh);
        if (big is < 12 or > 70 || Math.Min(mw, mh) < 0.45 * big) return false;
        var at = Enumerable.Range(0, mark.Length).Where(i => mark[i]).ToList();
        double hull = Math.Max(1, Area(Hull(at.Select(i => ((float)(i % w), (float)(i / w))).ToList())));
        if (at.Count > 0.8 * hull) return false;
        // Round some point near its middle, ink and paper take turns: four arms, spread all round, on two circles running.
        int mx = (int)Math.Round(at.Average(i => i % w)), my = (int)Math.Round(at.Average(i => i / w)), off = Math.Max(2, big / 6);
        for (int cy = my - off; cy <= my + off; cy += 2)
        for (int cx = mx - off; cx <= mx + off; cx += 2)
        {
            int running = 0;
            for (double r = 0.24 * big; r <= 0.42 * big; r += 1)
            {
                running = FourArms(mark, w, h, cx, cy, r) ? running + 1 : 0;
                if (running >= 2) return true;
            }
        }
        return false;
    }

    static bool FourArms(bool[] mark, int w, int h, int cx, int cy, double r)
    {
        bool On(int deg)
        {
            int x = (int)Math.Round(cx + r * Math.Cos(deg * Math.PI / 180)), y = (int)Math.Round(cy + r * Math.Sin(deg * Math.PI / 180));
            return x >= 0 && y >= 0 && x < w && y < h && mark[y * w + x];
        }
        int start = Enumerable.Range(0, 90).Select(i => 4 * i).FirstOrDefault(a => !On(a), -1);
        if (start < 0) return false;
        var arms = new List<int>();
        int from = -1;
        for (int a = start; a <= start + 360; a += 4)
        {
            bool now = On(a);
            if (now && from < 0) from = a;
            else if (!now && from >= 0) { arms.Add((from + a) / 2); from = -1; }
        }
        return arms.Count == 4 && Enumerable.Range(0, 4).All(i => (i < 3 ? arms[i + 1] - arms[i] : arms[0] + 360 - arms[3]) is >= 45 and <= 135);
    }

    /// <summary>The area of a blob's hull, in pixels.</summary>
    static double HullOf(List<int> blob, int w) =>
        Math.Max(1, Area(Hull(blob.SelectMany(i => new[] { ((float)(i % w), (float)(i / w)), (i % w + 1, i / w), (i % w, i / w + 1), (i % w + 1, i / w + 1) }).ToList())));

    static double Distance((float X, float Y) a, (float X, float Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>A point's distance to a closed outline.</summary>
    static double Away((float X, float Y) p, List<(float X, float Y)> closed)
    {
        double best = double.MaxValue;
        for (int i = 0; i < closed.Count; i++)
        {
            var (ax, ay) = closed[i]; var (bx, by) = closed[(i + 1) % closed.Count];
            double dx = bx - ax, dy = by - ay, l2 = dx * dx + dy * dy, t = l2 < 1e-9 ? 0 : Math.Clamp(((p.X - ax) * dx + (p.Y - ay) * dy) / l2, 0, 1);
            double ex = p.X - ax - t * dx, ey = p.Y - ay - t * dy;
            best = Math.Min(best, ex * ex + ey * ey);
        }
        return Math.Sqrt(best);
    }

    /// <summary>How many times an outline dips into its hull and comes back, by 3 px or more each way.</summary>
    static int BitesOf(List<(float X, float Y)> outline, List<(float X, float Y)> hull, double least = 3)
    {
        var deep = outline.Select(p => Away(p, hull)).ToList();
        int start = deep.IndexOf(deep.Min()), bites = 0;
        double low = deep[start], high = low;
        bool rising = true;
        for (int n = 1; n <= deep.Count; n++)
        {
            double d = deep[(start + n) % deep.Count];
            if (rising)
            {
                high = Math.Max(high, d);
                if (high - low >= least && high - d >= least) { bites++; rising = false; low = d; }
                else if (high - low < least && d < low) low = high = d;
            }
            else
            {
                low = Math.Min(low, d);
                if (d - low >= least) { rising = true; high = d; }
            }
        }
        return bites;
    }

    static double Length(List<(float X, float Y)> closed)
    {
        double sum = 0;
        for (int i = 0; i < closed.Count; i++)
        {
            var (ax, ay) = closed[i]; var (bx, by) = closed[(i + 1) % closed.Count];
            sum += Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
        }
        return sum;
    }

    static double Area(List<(float X, float Y)> closed)
    {
        double sum = 0;
        for (int i = 0; i < closed.Count; i++)
        {
            var (ax, ay) = closed[i]; var (bx, by) = closed[(i + 1) % closed.Count];
            sum += (double)ax * by - (double)bx * ay;
        }
        return Math.Abs(sum) / 2;
    }

    static List<(float X, float Y)> Hull(List<(float X, float Y)> pts)
    {
        var p = pts.OrderBy(a => a.X).ThenBy(a => a.Y).ToList();
        static double Cross((float X, float Y) o, (float X, float Y) a, (float X, float Y) b) => (double)(a.X - o.X) * (b.Y - o.Y) - (double)(a.Y - o.Y) * (b.X - o.X);
        List<(float X, float Y)> Half(IEnumerable<(float X, float Y)> run)
        {
            var hull = new List<(float X, float Y)>();
            foreach (var q in run)
            {
                while (hull.Count >= 2 && Cross(hull[^2], hull[^1], q) <= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(q);
            }
            hull.RemoveAt(hull.Count - 1);
            return hull;
        }
        return [.. Half(p), .. Half(Enumerable.Reverse(p))];
    }

    /// <summary>Length over width along the outline's own principal axes.</summary>
    static double AspectOf(List<(float X, float Y)> pts)
    {
        double mx = pts.Average(p => p.X), my = pts.Average(p => p.Y), xx = 0, xy = 0, yy = 0;
        foreach (var (x, y) in pts) { xx += (x - mx) * (x - mx); xy += (x - mx) * (y - my); yy += (y - my) * (y - my); }
        double a = 0.5 * Math.Atan2(2 * xy, xx - yy), c = Math.Cos(a), s = Math.Sin(a);
        var u = pts.Select(p => p.X * c + p.Y * s).ToList();
        var v = pts.Select(p => -p.X * s + p.Y * c).ToList();
        double l = u.Max() - u.Min(), t = v.Max() - v.Min();
        return Math.Max(l, t) / Math.Max(1, Math.Min(l, t));
    }

    /// <summary>Douglas–Peucker on a closed outline.</summary>
    internal static List<(float X, float Y)> Simplify(List<(float X, float Y)> pts, double tolerance)
    {
        // Split at the point furthest from the first, so both halves have real ends.
        int far = 0; double best = -1;
        for (int i = 1; i < pts.Count; i++)
        {
            double d = Math.Pow(pts[i].X - pts[0].X, 2) + Math.Pow(pts[i].Y - pts[0].Y, 2);
            if (d > best) { best = d; far = i; }
        }
        var ring = pts.Append(pts[0]).ToList();
        var keep = new bool[ring.Count];
        keep[0] = keep[far] = true;
        var stack = new Stack<(int, int)>([(0, far), (far, ring.Count - 1)]);
        while (stack.Count > 0)
        {
            var (a, z) = stack.Pop();
            double dx = ring[z].X - ring[a].X, dy = ring[z].Y - ring[a].Y, len = Math.Sqrt(dx * dx + dy * dy), worstD = tolerance;
            int worst = -1;
            for (int i = a + 1; i < z; i++)
            {
                double ex = ring[i].X - ring[a].X, ey = ring[i].Y - ring[a].Y;
                double d = len < 1e-9 ? Math.Sqrt(ex * ex + ey * ey) : Math.Abs(ex * dy - ey * dx) / len;
                if (d > worstD) { worstD = d; worst = i; }
            }
            if (worst < 0) continue;
            keep[worst] = true;
            stack.Push((a, worst)); stack.Push((worst, z));
        }
        return ring.Take(ring.Count - 1).Where((_, i) => keep[i]).ToList();
    }

    // ───────────────────────────── joining ─────────────────────────────

    /// <summary>
    /// Joins stroke ends that point at each other across a break. A short break (5 pt) is joined on direction alone;
    /// a longer one (up to 18 pt, where a stroke runs along the printed route) only when <paramref name="dark"/> shows ink all the
    /// way across, which is what a pen line under printed ink looks like.
    /// </summary>
    static bool[] Join(bool[] ink, byte[]? dark, int w, int h)
    {
        const double shortBreak = 21, reach = 72;
        var ends = Ends(ink, w, h);
        var pairs = new List<(double Cost, int A, int B)>();
        for (int a = 0; a < ends.Count; a++)
        for (int b = a + 1; b < ends.Count; b++)
        {
            double dx = ends[b].X - ends[a].X, dy = ends[b].Y - ends[a].Y, d = Math.Sqrt(dx * dx + dy * dy);
            if (d < 2 || d > reach) continue;
            double ca = (ends[a].Dx * dx + ends[a].Dy * dy) / d, cb = -(ends[b].Dx * dx + ends[b].Dy * dy) / d;
            if (Math.Min(ca, cb) < (d < shortBreak ? 0.35 : 0.75)) continue;
            if (d >= shortBreak)
            {
                if (dark is null) continue;
                int steps = (int)d, covered = 0;
                for (int s = 0; s <= steps; s++)
                    if (DarkNear(dark, w, h, (int)Math.Round(ends[a].X + dx * s / steps), (int)Math.Round(ends[a].Y + dy * s / steps)) > 150) covered++;
                if (covered < 0.8 * (steps + 1)) continue;
            }
            pairs.Add((d * (2 - 0.5 * ca - 0.5 * cb), a, b));
        }
        var joined = (bool[])ink.Clone();
        var used = new HashSet<int>();
        foreach (var (_, a, b) in pairs.OrderBy(p => p.Cost))
        {
            if (used.Contains(a) || used.Contains(b)) continue;
            used.Add(a); used.Add(b);
            Stroke(joined, w, h, new(ends[a].X, ends[a].Y), new(ends[b].X, ends[b].Y), 2);
        }
        return joined;
    }

    /// <summary>The ink less its small marks: crosses, dots, letters. Bits of a broken outline (short curves) stay.</summary>
    static bool[] WithoutMarks(bool[] ink, int w, int h)
    {
        var rest = (bool[])ink.Clone();
        foreach (var blob in Blobs(ink, w, h))
        {
            var (x0, y0, x1, y1) = Bounds(blob, w);
            int bw = x1 - x0 + 3, bh = y1 - y0 + 3;
            if (Math.Max(bw, bh) > 70) continue;
            var m = new bool[bw * bh];
            foreach (int i in blob) m[(i / w - y0 + 1) * bw + i % w - x0 + 1] = true;
            bool dot = blob.Count > 0.55 * (bw - 2) * (bh - 2) && Math.Max(bw, bh) < 2.2 * Math.Min(bw, bh) && Fill(m, bw, bh).Count(f => f) < 1.15 * blob.Count;
            if (!dot && !IsCross(m, bw, bh))
            {
                if (Fill(m, bw, bh).Count(f => f) > 1.5 * blob.Count) continue;   // a small closed shape
                SketchTracer.Thin(m, bw, bh);
                if (Enumerable.Range(0, m.Length).Count(i => m[i] && Neighbours(m, i, bw, bh) == 1) < 3) continue;
            }
            foreach (int i in blob) rest[i] = false;
        }
        return rest;
    }

    /// <summary>
    /// The strokes less their short branches (up to 11 pt): an X whose arm touches the outline it is in, the tail of an
    /// overrun corner. A stroke's own ends are kept, and so is anything that is nothing but short.
    /// </summary>
    static bool[] WithoutSpurs(bool[] ink, int w, int h)
    {
        const int most = 44;
        var thin = (bool[])ink.Clone();
        SketchTracer.Thin(thin, w, h);
        var rest = (bool[])thin.Clone();
        // Eaten back from every end…
        var ends = Enumerable.Range(0, rest.Length).Where(i => rest[i] && Neighbours(rest, i, w, h) == 1).ToList();
        for (int step = 1; step <= most; step++)
        {
            foreach (int i in ends) rest[i] = false;
            var next = new HashSet<int>();
            foreach (int i in ends)
                foreach (int j in Beside(i, w, h))
                    if (rest[j] && Neighbours(rest, j, w, h) <= 1) next.Add(j);
            ends = next.ToList();
            // Where branches met, a knot of pixels can be left that has no end: thinned, it has one again.
            if (step % 11 == 0 && step < most)
            {
                SketchTracer.Thin(rest, w, h);
                ends = Enumerable.Range(0, rest.Length).Where(i => rest[i] && Neighbours(rest, i, w, h) == 1).ToList();
            }
        }
        // … and grown again from the ends left, which a branch, gone altogether, hasn't got.
        var grow = Enumerable.Range(0, rest.Length).Where(i => rest[i] && Neighbours(rest, i, w, h) <= 1).ToList();
        for (int step = 0; step < most && grow.Count > 0; step++)
        {
            var next = new List<int>();
            foreach (int i in grow)
                foreach (int j in Beside(i, w, h))
                    if (thin[j] && !rest[j]) { rest[j] = true; next.Add(j); }
            grow = next;
        }
        foreach (var blob in Blobs(thin, w, h))
            if (!blob.Any(i => rest[i])) foreach (int i in blob) rest[i] = true;
        return Dilate(rest, w, h, 2);
    }

    static IEnumerable<int> Beside(int i, int w, int h)
    {
        int x = i % w, y = i / w;
        for (int yy = Math.Max(0, y - 1); yy <= Math.Min(h - 1, y + 1); yy++)
        for (int xx = Math.Max(0, x - 1); xx <= Math.Min(w - 1, x + 1); xx++)
            if (xx != x || yy != y) yield return yy * w + xx;
    }

    /// <summary>
    /// Strokes' loose ends and the way each was heading.
    /// </summary>
    static List<(int X, int Y, double Dx, double Dy)> Ends(bool[] ink, int w, int h)
    {
        var thin = (bool[])ink.Clone();
        SketchTracer.Thin(thin, w, h);
        var ends = new List<(int X, int Y, double Dx, double Dy)>();
        foreach (var blob in Blobs(thin, w, h))
        {
            if (blob.Count < 10) continue;
            foreach (int end in blob)
            {
                if (Neighbours(thin, end, w, h) != 1) continue;
                // Back along the stroke 13 px, for the way it was heading.
                int prev = -1, cur = end;
                for (int step = 0; step < 13; step++)
                {
                    int next = -1;
                    for (int dy = -1; dy <= 1 && next < 0; dy++)
                    for (int dx = -1; dx <= 1 && next < 0; dx++)
                    {
                        int x = cur % w + dx, y = cur / w + dy, j = y * w + x;
                        if (x < 0 || y < 0 || x >= w || y >= h || j == cur || j == prev || !thin[j]) continue;
                        if (prev >= 0 && Math.Abs(x - prev % w) <= 1 && Math.Abs(y - prev / w) <= 1) continue;
                        next = j;
                    }
                    if (next < 0) break;
                    prev = cur; cur = next;
                }
                double ex = end % w - cur % w, ey = end / w - cur / w, len = Math.Sqrt(ex * ex + ey * ey);
                if (len > 0) ends.Add((end % w, end / w, ex / len, ey / len));
            }
        }
        return ends;
    }

    /// <summary>
    /// The ink with loose ends led on, up to <paramref name="reach"/> px, for finding closed shapes: to the end each faces
    /// best, or failing that to a line close ahead. Looser than <see cref="Join"/>, as a scallop's ends point anywhere, so it is
    /// only for asking whether a shape would close, never for the lines themselves.
    /// </summary>
    static bool[] Mend(bool[] ink, int w, int h, int reach)
    {
        var ends = Ends(ink, w, h);
        var pairs = new List<(double Cost, int A, int B)>();
        for (int a = 0; a < ends.Count; a++)
        for (int b = a + 1; b < ends.Count; b++)
        {
            double dx = ends[b].X - ends[a].X, dy = ends[b].Y - ends[a].Y, d = Math.Sqrt(dx * dx + dy * dy);
            if (d < 1 || d > reach) continue;
            double ca = (ends[a].Dx * dx + ends[a].Dy * dy) / d, cb = -(ends[b].Dx * dx + ends[b].Dy * dy) / d;
            if (Math.Min(ca, cb) < (d < 24 ? -0.3 : 0.3)) continue;
            pairs.Add((d * (3 - ca - cb), a, b));
        }
        var mended = (bool[])ink.Clone();
        var used = new HashSet<int>();
        foreach (var (_, a, b) in pairs.OrderBy(p => p.Cost))
        {
            if (used.Contains(a) || used.Contains(b)) continue;
            used.Add(a); used.Add(b);
            Stroke(mended, w, h, new(ends[a].X, ends[a].Y), new(ends[b].X, ends[b].Y), 2);
        }
        for (int a = 0; a < ends.Count; a++)
        {
            if (used.Contains(a)) continue;
            var e = ends[a];
            // Clear of its own ink first, then the nearest line within 45° of straight ahead.
            (double Far, SKPointI At) best = (double.MaxValue, default);
            for (int turn = -45; turn <= 45; turn += 5)
            {
                double t = turn * Math.PI / 180, vx = e.Dx * Math.Cos(t) - e.Dy * Math.Sin(t), vy = e.Dx * Math.Sin(t) + e.Dy * Math.Cos(t);
                bool clear = false;
                for (int r = 1; r <= Math.Min(reach, 30); r++)
                {
                    int x = (int)Math.Round(e.X + vx * r), y = (int)Math.Round(e.Y + vy * r);
                    if (x < 0 || y < 0 || x >= w || y >= h) break;
                    if (!ink[y * w + x]) { clear = true; continue; }
                    if (clear) { if (r < best.Far) best = (r, new SKPointI(x, y)); break; }
                    if (r > 8) break;
                }
            }
            if (best.Far < double.MaxValue) Stroke(mended, w, h, new(e.X, e.Y), best.At, 2);
        }
        return mended;
    }

    static int DarkNear(byte[] dark, int w, int h, int x, int y)
    {
        int most = 0;
        for (int yy = Math.Max(0, y - 2); yy <= Math.Min(h - 1, y + 2); yy++)
        for (int xx = Math.Max(0, x - 2); xx <= Math.Min(w - 1, x + 2); xx++) most = Math.Max(most, dark[yy * w + xx]);
        return most;
    }

    internal static void Stroke(bool[] m, int w, int h, SKPointI a, SKPointI b, int r) => Stroke(a, b, r, w, h, i => m[i] = true);

    internal static void Stroke(SKPointI a, SKPointI b, int r, int w, int h, Action<int> mark)
    {
        int steps = Math.Max(1, Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)));
        for (int s = 0; s <= steps; s++)
        {
            int cx = a.X + (int)Math.Round((b.X - a.X) * (double)s / steps), cy = a.Y + (int)Math.Round((b.Y - a.Y) * (double)s / steps);
            for (int y = Math.Max(0, cy - r); y <= Math.Min(h - 1, cy + r); y++)
            for (int x = Math.Max(0, cx - r); x <= Math.Min(w - 1, cx + r); x++)
                if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r) mark(y * w + x);
        }
    }

    // ───────────────────────────── flattening ─────────────────────────────

    /// <summary>
    /// The scan moved, a little differently across the page, so its print sits where the sheet's does: paper that
    /// wasn't flat is several pixels off in places after its corners are squared up. Each 30 pt tile finds the shift
    /// (up to 6 pt) where the two agree best, first at half size, then to the pixel; its neighbours' median is used.
    /// Moving the scan, not the sheet, also puts the drawing where it was drawn on the ground.
    /// </summary>
    static SKBitmap Flatten(SKBitmap scan, byte[] scanNorm, byte[] printNorm, int w, int h)
    {
        const int tile = 120, half = 100, reach = 24;
        int tx = (w + tile - 1) / tile, ty = (h + tile - 1) / tile, hw = w / 2, hh = h / 2;
        byte[] a2 = Halve(scanNorm, w, h), b2 = Halve(printNorm, w, h);
        var dx = new double[tx * ty];
        var dy = new double[tx * ty];
        Parallel.For(0, tx * ty, t =>
        {
            int cx = t % tx * tile + tile / 2, cy = t / tx * tile + tile / 2;
            var coarse = Best(a2, b2, hw, hh, cx / 2, cy / 2, half / 2, 0, 0, reach / 2);
            if (coarse.Score < 0.3) { dx[t] = dy[t] = double.NaN; return; }
            var fine = Best(scanNorm, printNorm, w, h, cx, cy, half, 2 * coarse.X, 2 * coarse.Y, 1);
            (dx[t], dy[t]) = (fine.X, fine.Y);
        });
        double[] mx = Medians(dx, tx, ty), my = Medians(dy, tx, ty);

        var flat = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        var from = scan.GetPixelSpan().ToArray();
        var to = new byte[4 * w * h];
        Parallel.For(0, h, y =>
        {
            double fy = Math.Clamp((y - tile / 2.0) / tile, 0, ty - 1);
            int j0 = (int)fy, j1 = Math.Min(ty - 1, j0 + 1);
            double ay = fy - j0;
            for (int x = 0; x < w; x++)
            {
                double fx = Math.Clamp((x - tile / 2.0) / tile, 0, tx - 1);
                int i0 = (int)fx, i1 = Math.Min(tx - 1, i0 + 1);
                double ax = fx - i0;
                double Blend(double[] v) => (v[j0 * tx + i0] * (1 - ax) + v[j0 * tx + i1] * ax) * (1 - ay) + (v[j1 * tx + i0] * (1 - ax) + v[j1 * tx + i1] * ax) * ay;
                double sx = Math.Clamp(x + Blend(mx), 0, w - 1.001), sy = Math.Clamp(y + Blend(my), 0, h - 1.001);
                int xi = (int)sx, yi = (int)sy, o = 4 * (y * w + x), q = 4 * (yi * w + xi);
                double u = sx - xi, v2 = sy - yi;
                for (int c = 0; c < 4; c++)
                    to[o + c] = (byte)(from[q + c] * (1 - u) * (1 - v2) + from[q + 4 + c] * u * (1 - v2)
                                       + from[q + 4 * w + c] * (1 - u) * v2 + from[q + 4 * w + 4 + c] * u * v2 + 0.5);
            }
        });
        to.CopyTo(flat.GetPixelSpan());
        return flat;
    }

    /// <summary>The shift of <paramref name="scan"/> that matches the print round a point best (normalised cross-correlation).</summary>
    static (int X, int Y, double Score) Best(byte[] scan, byte[] print, int w, int h, int cx, int cy, int half, int ox, int oy, int reach)
    {
        int x0 = Math.Max(0, cx - half), x1 = Math.Min(w, cx + half), y0 = Math.Max(0, cy - half), y1 = Math.Min(h, cy + half);
        int n = (x1 - x0) * (y1 - y0);
        if (n <= 0) return (0, 0, -1);
        long pSum = 0, pSq = 0;
        for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) { int v = print[y * w + x]; pSum += v; pSq += v * v; }
        double pVar = pSq - (double)pSum * pSum / n;
        if (pVar < 64.0 * n) return (0, 0, -1);   // too little print to tell
        (int X, int Y, double Score) best = (0, 0, -1);
        for (int sy = oy - reach; sy <= oy + reach; sy++)
        for (int sx = ox - reach; sx <= ox + reach; sx++)
        {
            if (x0 + sx < 0 || y0 + sy < 0 || x1 + sx > w || y1 + sy > h) continue;
            long sSum = 0, sSq = 0, both = 0;
            for (int y = y0; y < y1; y++)
            {
                var s = scan.AsSpan((y + sy) * w + x0 + sx, x1 - x0);
                var p = print.AsSpan(y * w + x0, x1 - x0);
                for (int x = 0; x < s.Length; x++) { int v = s[x]; sSum += v; sSq += v * v; both += v * p[x]; }
            }
            double sVar = sSq - (double)sSum * sSum / n;
            if (sVar <= 0) continue;
            double score = (both - (double)sSum * pSum / n) / Math.Sqrt(sVar * pVar);
            if (score > best.Score) best = (sx, sy, score);
        }
        return best;
    }

    static byte[] Halve(byte[] v, int w, int h)
    {
        int hw = w / 2, hh = h / 2;
        var r = new byte[hw * hh];
        for (int y = 0; y < hh; y++)
        for (int x = 0; x < hw; x++)
        {
            int i = 2 * y * w + 2 * x;
            r[y * hw + x] = (byte)((v[i] + v[i + 1] + v[i + w] + v[i + w + 1] + 2) / 4);
        }
        return r;
    }

    /// <summary>Each tile's median of the 3 × 3 round it, over tiles that found a shift; one with none takes the page's median.</summary>
    static double[] Medians(double[] v, int tx, int ty)
    {
        static double Mid(List<double> l) { l.Sort(); return l.Count % 2 == 1 ? l[l.Count / 2] : (l[l.Count / 2 - 1] + l[l.Count / 2]) / 2; }
        var known = v.Where(d => !double.IsNaN(d)).ToList();
        double page = known.Count > 0 ? Mid(known) : 0;
        var m = new double[v.Length];
        for (int j = 0; j < ty; j++)
        for (int i = 0; i < tx; i++)
        {
            var near = new List<double>();
            for (int b = Math.Max(0, j - 1); b <= Math.Min(ty - 1, j + 1); b++)
            for (int a = Math.Max(0, i - 1); a <= Math.Min(tx - 1, i + 1); a++)
                if (!double.IsNaN(v[b * tx + a])) near.Add(v[b * tx + a]);
            m[j * tx + i] = near.Count > 0 ? Mid(near) : page;
        }
        return m;
    }

    // ───────────────────────────── pixels ─────────────────────────────

    static double MedianWarmth(ReadOnlySpan<byte> rgba, byte[] norm)
    {
        var tint = new long[511];
        for (int i = 0; i < norm.Length; i += 3) if (norm[i] > 235) tint[rgba[4 * i] - rgba[4 * i + 2] + 255]++;
        long total = tint.Sum(), run = 0;
        for (int v = 0; v < tint.Length && total > 0; v++) { run += tint[v]; if (2 * run >= total) return v - 255; }
        return 0;
    }

    static byte[] MaxFilter3(byte[] v, int w, int h)
    {
        var r = new byte[v.Length];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            byte m = 0;
            for (int yy = Math.Max(0, y - 1); yy <= Math.Min(h - 1, y + 1); yy++)
            for (int xx = Math.Max(0, x - 1); xx <= Math.Min(w - 1, x + 1); xx++) m = Math.Max(m, v[yy * w + xx]);
            r[y * w + x] = m;
        }
        return r;
    }

    static int Neighbours(bool[] m, int i, int w, int h)
    {
        int x = i % w, y = i / w, n = 0;
        for (int yy = Math.Max(0, y - 1); yy <= Math.Min(h - 1, y + 1); yy++)
        for (int xx = Math.Max(0, x - 1); xx <= Math.Min(w - 1, x + 1); xx++) if (m[yy * w + xx] && (xx != x || yy != y)) n++;
        return n;
    }

    /// <summary>Everything within <paramref name="r"/> px of the mask.</summary>
    internal static bool[] Dilate(bool[] m, int w, int h, int r)
    {
        var spans = Enumerable.Range(-r, 2 * r + 1).Select(dy => (Dy: dy, Half: (int)Math.Sqrt(r * r - dy * dy + 0.5))).ToArray();
        var o = (bool[])m.Clone();
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int i = y * w + x;
            if (!m[i]) continue;
            // Inside the mask nothing new is reached.
            if (x > 0 && x < w - 1 && y > 0 && y < h - 1 && m[i - 1] && m[i + 1] && m[i - w] && m[i + w]) continue;
            foreach (var (dy, half) in spans)
            {
                int yy = y + dy;
                if (yy < 0 || yy >= h) continue;
                int from = Math.Max(0, x - half), to = Math.Min(w - 1, x + half);
                Array.Fill(o, true, yy * w + from, to - from + 1);
            }
        }
        return o;
    }

    static bool[] Erode(bool[] m, int w, int h, int r)
    {
        var not = new bool[m.Length];
        for (int i = 0; i < m.Length; i++) not[i] = !m[i];
        not = Dilate(not, w, h, r);
        for (int i = 0; i < m.Length; i++) not[i] = !not[i];
        return not;
    }

    /// <summary>The mask with its holes filled; its box must have an empty margin.</summary>
    internal static bool[] Fill(bool[] m, int w, int h)
    {
        var outside = new bool[m.Length];
        var stack = new Stack<int>([0]);
        outside[0] = true;
        while (stack.Count > 0)
        {
            int i = stack.Pop(), x = i % w, y = i / w;
            void Go(int j) { if (!m[j] && !outside[j]) { outside[j] = true; stack.Push(j); } }
            if (x > 0) Go(i - 1);
            if (x < w - 1) Go(i + 1);
            if (y > 0) Go(i - w);
            if (y < h - 1) Go(i + w);
        }
        for (int i = 0; i < m.Length; i++) outside[i] = !outside[i];
        return outside;
    }

    /// <summary>Half the width of the mask at its thickest (px).</summary>
    static double Thickness(bool[] m, int w, int h)
    {
        for (int r = 1; ; r++)
            if (!Erode(m, w, h, r).Contains(true)) return r;
    }

    static (int X0, int Y0, int X1, int Y1) Bounds(List<int> blob, int w)
    {
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = 0, y1 = 0;
        foreach (int i in blob)
        {
            int x = i % w, y = i / w;
            x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
        }
        return (x0, y0, x1, y1);
    }

    /// <summary>Connected groups of the mask's pixels (through corners too, unless <paramref name="corners"/> is false).</summary>
    internal static List<List<int>> Blobs(bool[] m, int w, int h, bool corners = true)
    {
        var seen = new bool[m.Length];
        var all = new List<List<int>>();
        var stack = new Stack<int>();
        for (int start = 0; start < m.Length; start++)
        {
            if (!m[start] || seen[start]) continue;
            var blob = new List<int>();
            stack.Push(start);
            seen[start] = true;
            while (stack.Count > 0)
            {
                int i = stack.Pop(), x = i % w, y = i / w;
                blob.Add(i);
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (!corners && dx != 0 && dy != 0) continue;
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int j = ny * w + nx;
                    if (m[j] && !seen[j]) { seen[j] = true; stack.Push(j); }
                }
            }
            all.Add(blob);
        }
        return all;
    }

    static List<(float X, float Y)> Outline(List<int> blob, int w, int h)
    {
        var (x0, y0, x1, y1) = Bounds(blob, w);
        int bw = x1 - x0 + 3, bh = y1 - y0 + 3;
        var m = new bool[bw * bh];
        foreach (int i in blob) m[(i / w - y0 + 1) * bw + i % w - x0 + 1] = true;
        return Simplify(Outline(m, bw, bh), 0.7).Select(p => (p.X + x0 - 1, p.Y + y0 - 1)).ToList();
    }

    /// <summary>Only the largest blob.</summary>
    internal static bool[] Largest(bool[] m, int w, int h)
    {
        var only = new bool[m.Length];
        if (Blobs(m, w, h).MaxBy(b => b.Count) is { } blob) foreach (int i in blob) only[i] = true;
        return only;
    }

    /// <summary>The outer edge of a single blob, pixel by pixel (Moore tracing); its box must have an empty margin.</summary>
    internal static List<(float X, float Y)> Outline(bool[] m, int w, int h)
    {
        (int X, int Y)[] round = [(-1, 0), (-1, -1), (0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1)];
        int start = Array.IndexOf(m, true);
        var pts = new List<(float X, float Y)>();
        if (start < 0) return pts;
        int x = start % w, y = start / w, back = 0;   // came from the left
        int firstBack = -1;
        for (int guard = 0; guard < 4 * m.Length; guard++)
        {
            int found = -1;
            for (int k = 1; k <= 8; k++)
            {
                int d = (back + k) % 8, nx = x + round[d].X, ny = y + round[d].Y;
                if (nx >= 0 && ny >= 0 && nx < w && ny < h && m[ny * w + nx]) { found = d; break; }
            }
            if (found < 0) { pts.Add((x, y)); break; }   // a single pixel
            if (y * w + x == start)
            {
                if (firstBack == found) break;           // leaving the start the way it was first left
                if (firstBack < 0) firstBack = found;
            }
            pts.Add((x, y));
            x += round[found].X; y += round[found].Y;
            // Look next from the neighbour just before the one stepped to.
            back = (found + 4) % 8;
        }
        return pts;
    }
}
