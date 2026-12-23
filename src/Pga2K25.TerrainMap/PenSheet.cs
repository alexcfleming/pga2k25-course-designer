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

/// <summary>A traced line in straightened pixels; <see cref="Mark"/> for letters, arrows, hatching and the like.</summary>
public sealed record PenLine(IReadOnlyList<(float X, float Y)> Points, bool Mark);

/// <summary>
/// A closed shape in straightened pixels: its outline and what it looks to be (<see cref="SketchKinds"/>).
/// </summary>
public sealed record PenShape(string Kind, IReadOnlyList<(float X, float Y)> Outline, double SquareYards);

/// <summary>What a part of a sheet (its map strip or its green detail) needs known about it to judge its shapes, in pixels of that part.</summary>
public sealed record PenPlace(double PixelsPerYard, SKPoint Tee, SKPoint Green, IReadOnlyList<SKPoint> Greens);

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
    /// <summary>A sheet is a pen sheet when this share of its hand-drawn ink is as dark as pen.</summary>
    const double PenShare = 0.5;

    readonly int _w, _h;
    readonly byte[] _dark;
    readonly bool[] _ink;

    public int Width => _w;
    public int Height => _h;
    /// <summary>The hand-drawn ink, with everything printed taken out.</summary>
    public bool[] Ink => _ink;
    /// <summary>Whether the sheet was drawn in pen; if not, its ink here isn't to be relied on.</summary>
    public bool IsPen { get; }

    PenSheet(int w, int h, byte[] dark, bool[] ink, bool isPen) => (_w, _h, _dark, _ink, IsPen) = (w, h, dark, ink, isPen);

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
            ink[i] = Math.Abs(r - b) < 38 * 9 && g - Math.Max(r, b) < 14 * 9;
        }
        // Whole blobs that are firm somewhere, whatever they are drawn with.
        var blobs = Blobs(ink, w, h);
        foreach (var blob in blobs)
        {
            int firm = blob.Count(i => dark[i] > Firm);
            if (blob.Count < 38 || firm < 0.25 * blob.Count) foreach (int i in blob) ink[i] = false;
        }
        int all = 0, pen = 0;
        var middle = (bool[])ink.Clone();
        SketchTracer.Thin(middle, w, h);
        for (int i = 0; i < n; i++) if (middle[i]) { all++; if (core[i] > PenDark) pen++; }
        bool isPen = all > 0 && pen >= PenShare * all;

        // Only pen from here: what lies on a printed contour must be as dark as pen, and so must most of each stroke.
        for (int i = 0; i < n; i++) if (ink[i] && brown[i] && core[i] < PenDark + 5) ink[i] = false;
        SketchTracer.Close(ink, w, h);
        middle = (bool[])ink.Clone();
        SketchTracer.Thin(middle, w, h);
        foreach (var blob in Blobs(ink, w, h))
        {
            int length = 0, penned = 0;
            foreach (int i in blob) if (middle[i]) { length++; if (core[i] > PenDark) penned++; }
            if (blob.Count < 42 || penned < 0.55 * length || blob.Count < 3.4 * length) foreach (int i in blob) ink[i] = false;
        }
        return new PenSheet(w, h, dark, ink, isPen);
    }

    /// <summary>One part of the sheet (the map strip or the green detail), its strokes joined where the print had cut them.</summary>
    public Part Cut(SKRectI box)
    {
        box = SKRectI.Intersect(box, new SKRectI(0, 0, _w, _h));
        int w = box.Width, h = box.Height;
        var ink = new bool[w * h];
        var dark = new byte[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int i = (y + box.Top) * _w + x + box.Left;
            ink[y * w + x] = _ink[i];
            dark[y * w + x] = _dark[i];
        }
        return new Part(box, Join(ink, dark, w, h));
    }

    /// <summary>The ink of a part of the sheet. Coordinates handed out are the whole frame's.</summary>
    public sealed class Part(SKRectI box, bool[] ink)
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
            var ink = (bool[])Ink.Clone();
            if (instead is not null)
                for (int i = 0; i < ink.Length; i++) if (ink[i] && instead(i % W + Box.Left, i / W + Box.Top)) ink[i] = false;
            foreach (var (px, py) in points)
            {
                int x = (int)Math.Round(px) - Box.Left, y = (int)Math.Round(py) - Box.Top;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    if (x + dx >= 0 && y + dy >= 0 && x + dx < W && y + dy < H) ink[(y + dy) * W + x + dx] = true;
            }
            return new Part(Box, Join(ink, null, W, H));
        }

        /// <summary>The closed shapes of the green detail: the green, and the bunkers and trees round it.</summary>
        public List<PenShape> GreenShapes(PenPlace place)
        {
            var found = Regions(Ink, W, H, place.PixelsPerYard).Where(r => r.Yards >= 25).ToList();
            // The green is the largest closed shape near the middle of the square.
            var centre = new SKPoint(place.Green.X - Box.Left, place.Green.Y - Box.Top);
            bool IsGreen(Region r) => r.Yards >= 250 && !r.Ring && SKPoint.Distance(r.Centre, centre) < 17 * place.PixelsPerYard;
            var green = found.Where(IsGreen).MaxBy(r => r.Yards) ?? Gappy(place.PixelsPerYard, 2.8, IsGreen);
            if (green is not null && !found.Contains(green)) found.Add(green);
            return found.Where(r => !r.Ring).Select(r => new PenShape(
                r == green ? SketchKinds.Green
                : r.HasCross ? SketchKinds.Bunker
                : r.Rough > 1.13 && r.Aspect < 2.5 ? SketchKinds.Tree
                : r.Yards > 250 ? SketchKinds.Other : SketchKinds.Bunker, Offset(r.Outline), r.Yards)).ToList();
        }

        /// <summary>A shape whose outline has gaps, up to <paramref name="yards"/> across: the smallest closing that makes one that will do.</summary>
        Region? Gappy(double k, double yards, Func<Region, bool> wanted)
        {
            for (double gap = 0.4; gap < 1.01; gap += 0.2)
                if (Regions(Ink, W, H, k, Math.Max(4, (int)(gap * yards * k / 2))).Where(wanted).MaxBy(r => r.Yards) is { } found) return found;
            return null;
        }

        /// <summary>
        /// The closed shapes of the map strip. A cross marks a bunker and a scalloped edge trees, as is usual on a
        /// sketch; a plain box by the tee is a tee; the large shape along the hole is a fairway
        /// (<see cref="SketchFairways"/> finds those drawn open, or shared).
        /// </summary>
        public List<PenShape> StripShapes(PenPlace place, bool findGreen)
        {
            double k = place.PixelsPerYard;
            SKPoint tee = new(place.Tee.X - Box.Left, place.Tee.Y - Box.Top), green = new(place.Green.X - Box.Left, place.Green.Y - Box.Top);
            var up = green - tee;
            double length = Math.Max(1, up.Length);
            double Along(SKPoint p) => ((p.X - tee.X) * up.X + (p.Y - tee.Y) * up.Y) / length;
            var regions = Regions(Ink, W, H, k).Where(r => r.Yards >= 40).ToList();
            bool IsFairway(Region r) => !r.Contains(tee) && r.Yards >= FairwayYards && Along(r.Centre) > 0.15 * length;

            bool IsGreen(Region r) => r.Contains(green) && r.Yards is > 150 and < 1500;
            if (findGreen && !regions.Any(IsGreen) && Gappy(k, 9, IsGreen) is { } gappy) regions.Add(gappy);
            var greens = place.Greens.Select(g => new SKPoint(g.X - Box.Left, g.Y - Box.Top)).ToList();

            var rings = regions.Where(r => r.Ring && r.Yards < 1500).ToList();
            var shapes = new List<PenShape>();
            foreach (var r in regions)
            {
                double along = Along(r.Centre);
                string kind;
                if (r.Yards is > 150 and < 1500 && greens.Any(r.Contains)) kind = SketchKinds.Green;
                else if (r.Contains(tee)) kind = r.Yards < FairwayYards ? SketchKinds.Tee : SketchKinds.Other;
                else if (IsFairway(r)) kind = SketchKinds.Fairway;
                else if (r.Ring) kind = SketchKinds.Other;                                   // the lip round a bunker
                else if (r.HasCross) kind = SketchKinds.Bunker;
                else if (r.Rough > 1.17 && r.Aspect < 2 && r.Solid > 0.76) kind = SketchKinds.Tree;
                else if (rings.Any(o => o.Contains(r.Centre))) kind = SketchKinds.Bunker;    // bunkers cut in one mound
                else if (along < 0.42 * length && r.Yards > 150 && r.Rough < 1.07 && r.Solid > 0.92) kind = SketchKinds.Tee;
                else if (r.Rough > 1.04 && r.Solid > 0.86 && r.Aspect < 2 && r.Yards < 700) kind = SketchKinds.Tree;
                else if (r.Aspect > 2 && r.Yards < 650) kind = SketchKinds.Bunker;
                else if (r.Yards > 500 && along > 0.5 * length) kind = SketchKinds.Fairway;  // a short hole's approach
                else kind = SketchKinds.Other;
                if (kind == SketchKinds.Other && r.Yards < 100) continue;                    // the loop of a letter
                shapes.Add(new PenShape(kind, Offset(r.Outline), r.Yards));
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

    static List<Region> Regions(bool[] ink, int w, int h, double k, int close = 4)
    {
        // Small breaks closed (a disc of 4 px out and back, or more for a shape that doesn't close), then every patch of paper that doesn't reach the edge.
        var walls = Dilate(ink, w, h, close);
        var open = new bool[walls.Length];
        for (int i = 0; i < open.Length; i++) open[i] = !walls[i];
        open = Dilate(open, w, h, close);
        for (int i = 0; i < open.Length; i++) open[i] = open[i] && !ink[i];

        var regions = new List<Region>();
        foreach (var patch in Blobs(open, w, h, corners: false))
        {
            if (patch.Count < 12 * k * k) continue;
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
                marks[y * bw + x] = inner[y * bw + x] && gx >= 0 && gy >= 0 && gx < w && gy < h && ink[gy * w + gx];
            }
            int strokes = 0; bool cross = false;
            if (area < 1300 * k * k)
                foreach (var mark in Blobs(marks, bw, bh))
                {
                    var (mx0, my0, mx1, my1) = Bounds(mark, bw);
                    int mw = mx1 - mx0 + 3, mh = my1 - my0 + 3;
                    if (Math.Max(mw, mh) < 15) continue;
                    var m = new bool[mw * mh];
                    foreach (int i in mark) m[(i / bw - my0 + 1) * mw + i % bw - mx0 + 1] = true;
                    double thick = Thickness(m, mw, mh);
                    if (thick >= 8 || thick >= 5.2 && mark.Count > 0.45 * (mw - 2) * (mh - 2)) continue;   // a dot, not a cross in a thick pen
                    SketchTracer.Thin(m, mw, mh);
                    int len = m.Count(v => v);
                    strokes += len;
                    cross |= len >= 13;
                }
            double cx = simple.Average(p => p.X), cy = simple.Average(p => p.Y);
            regions.Add(new Region(area / (k * k), Length(simple) / Math.Max(1, Length(hull)), Area(simple) / hullArea, AspectOf(outline),
                patch.Count < 0.75 * area && !(cross && patch.Count > 0.6 * area), cross && strokes >= 16,
                new SKPoint((float)cx + x0 - 3, (float)cy + y0 - 3), simple.Select(p => (p.X + x0 - 3, p.Y + y0 - 3)).ToList()));
        }
        return regions;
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
    static bool[] Dilate(bool[] m, int w, int h, int r)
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
    static bool[] Fill(bool[] m, int w, int h)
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
