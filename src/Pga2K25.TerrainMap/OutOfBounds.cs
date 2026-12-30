using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.TerrainMap;

/// <summary>
/// Tells the out-of-bounds lines on sketched sheets from the edges of fairways. A long line with "OB" written by it is one,
/// and so is the same line on the next sheet, or one that carries on where it stops. They are marked
/// <see cref="SketchLine.Boundary"/>, letters and all, and never take part in finding a fairway. A line set by hand stays as set.
/// </summary>
public static class OutOfBounds
{
    /// <summary>A letter's strokes: none longer than this across, and this close together (metres).</summary>
    const double LetterAtMost = 17, Touching = 1.6;
    /// <summary>How tall the letters are, and how far apart the O and the B may be (metres).</summary>
    const double Shortest = 5, Tallest = 24, Apart = 7;
    /// <summary>The line a label belongs to: at least this long, this straight (ends' distance over length), this near (metres).</summary>
    const double Long = 100, Straight = 0.7, Near = 40;

    public static Dictionary<int, SketchLines> Mark(IReadOnlyDictionary<int, SketchLines> sheets)
    {
        var all = new List<Stroke>();
        foreach (var (hole, sheet) in sheets)
            for (int i = 0; i < sheet.Lines.Count; i++)
                if (sheet.Lines[i] is { Fine: false, Construction: false } l && Points(l.Xz) is { Count: > 1 } p && Length(p) > 18) all.Add(new Stroke(hole, i, l, p));
        var marked = all.Where(s => s.Line is { Picked: true, Boundary: true }).ToHashSet();
        var letters = new HashSet<(int Hole, int Line)>();
        foreach (var (hole, sheet) in sheets)
            foreach (var (at, strokes) in Labels(sheet))
            {
                var line = all.Where(s => s.Hole == hole && s.Length > Long && s.Straightness > Straight && !strokes.Contains(s.Index)).MinBy(s => s.From(at));
                if (line is null || line.From(at) > Near || line.Line is { Picked: true, Boundary: false }) continue;
                marked.Add(line);
                letters.UnionWith(strokes.Select(i => (hole, i)));
            }

        for (bool grew = marked.Count > 0; grew;)
        {
            grew = false;
            foreach (var s in all)
                if (!marked.Contains(s) && !s.Line.Picked && marked.Any(m => SameLine(s, m) || CarriesOn(s, m))) grew = marked.Add(s);
        }

        var lines = marked.Select(s => (s.Hole, s.Index)).ToHashSet();
        return sheets.ToDictionary(p => p.Key, p => p.Value with
        {
            Lines = p.Value.Lines.Select((l, i) => l.Picked ? l : l with { Boundary = lines.Contains((p.Key, i)) || letters.Contains((p.Key, i)) }).ToList(),
        });
    }

    /// <summary>A line of a sheet, with points every couple of metres along it.</summary>
    sealed class Stroke(int hole, int index, SketchLine line, List<Vec2> points)
    {
        public int Hole { get; } = hole;
        public int Index { get; } = index;
        public SketchLine Line { get; } = line;
        public List<Vec2> Points { get; } = points;
        public double Length { get; } = OutOfBounds.Length(points);
        public double Straightness => Vec2.Distance(Points[0], Points[^1]) / Math.Max(Length, 1e-6);
        public List<Vec2> Dense { get; } = Along(points, 2).ToList();
        public double From(Vec2 p) => Dense.Min(q => Vec2.Distance(p, q));
    }

    /// <summary>The boundary drawn again on another sheet.</summary>
    static bool SameLine(Stroke s, Stroke boundary)
    {
        if (s.Hole == boundary.Hole || s.Length <= 50 && s.Straightness < 0.97) return false;
        return s.Dense.Count(p => boundary.From(p) < 7) > 0.85 * s.Dense.Count;
    }

    /// <summary>A straight line that starts about where the boundary stops, and goes the same way.</summary>
    static bool CarriesOn(Stroke s, Stroke boundary)
    {
        if (s.Length < 40 || s.Straightness < 0.97) return false;
        foreach (var (from, to) in new[] { (s.Points[0], s.Points[^1]), (s.Points[^1], s.Points[0]) })
            foreach (var line in new[] { boundary.Points, Enumerable.Reverse(boundary.Points).ToList() })
            {
                double gap = Vec2.Distance(from, line[^1]);
                if (gap >= 45) continue;
                Vec2 on = Unit(to - from), was = Unit(line[^1] - line[Math.Max(0, line.Count - 4)]);
                // Right at its end it may turn a corner; further off it must be the same straight line.
                var over = Unit(from - line[^1]);
                if (gap > 12 ? on.X * was.X + on.Z * was.Z > 0.97 && over.X * was.X + over.Z * was.Z > 0.9 : on.X * was.X + on.Z * was.Z > 0.3) return true;
            }
        return false;
    }

    /// <summary>Where "OB" is written on a sheet, and the lines it is written with: a letter with one loop by one with two.</summary>
    static List<(Vec2 At, HashSet<int> Lines)> Labels(SketchLines sheet)
    {
        var strokes = sheet.Lines.Select((l, i) => (Index: i, Line: l)).Where(s => s.Line is { Fine: false, Construction: false })
            .Select(s => (s.Index, Points: Points(s.Line.Xz))).Where(s => s.Points.Count > 1 && Across(s.Points) < LetterAtMost).ToList();
        var letters = new List<(HashSet<int> Lines, List<Vec2> Points, double Size, List<double> Loops)>();
        while (strokes.Count > 0)
        {
            var group = new List<(int Index, List<Vec2> Points)> { strokes[^1] };
            strokes.RemoveAt(strokes.Count - 1);
            for (int g = 0; g < group.Count; g++)
            {
                var touching = strokes.Where(s => Closest(s.Points, group[g].Points) < Touching).ToList();
                group.AddRange(touching);
                strokes.RemoveAll(s => touching.Any(t => t.Index == s.Index));
            }
            var points = group.SelectMany(s => s.Points).ToList();
            double size = Across(points);
            if (size is > 4 and < Tallest) letters.Add((group.Select(s => s.Index).ToHashSet(), points, size, Loops(group.Select(s => s.Points))));
        }
        var found = new List<(Vec2, HashSet<int>)>();
        for (int a = 0; a < letters.Count; a++)
        {
            var x = letters[a];
            // The two run together. A lone B, as for a landing spot, crossing a contour or its own pen has a sliver for a third loop.
            if (x.Loops.Count == 3 && x.Size > 8 && x.Loops.Min() > 4) found.Add((Middle(x.Points), x.Lines));
            for (int b = 0; b < a; b++)
            {
                var y = letters[b];
                if (x.Loops.Count + y.Loops.Count != 3 || x.Loops.Count is < 1 or > 2 || x.Size / y.Size is < 0.55 or > 1.8 || Math.Min(x.Size, y.Size) < Shortest) continue;
                var o = x.Loops.Count == 1 ? x : y;
                if (o.Loops[0] > 4 && Closest(x.Points, y.Points) < Apart) found.Add(((Middle(x.Points) + Middle(y.Points)) * 0.5, [.. x.Lines, .. y.Lines]));
            }
        }
        return found;
    }

    /// <summary>The areas (square metres) closed in by a letter's strokes, small gaps in them closed.</summary>
    static List<double> Loops(IEnumerable<List<Vec2>> strokes)
    {
        const double cell = 0.125;
        const int close = 4, margin = 14;
        var lines = strokes.ToList();
        double x0 = lines.Min(l => l.Min(p => p.X)), z0 = lines.Min(l => l.Min(p => p.Z));
        int w = (int)((lines.Max(l => l.Max(p => p.X)) - x0) / cell) + 2 * margin, h = (int)((lines.Max(l => l.Max(p => p.Z)) - z0) / cell) + 2 * margin;
        SKPointI At(Vec2 p) => new((int)Math.Round((p.X - x0) / cell) + margin, (int)Math.Round((p.Z - z0) / cell) + margin);
        var ink = new bool[w * h];
        foreach (var l in lines)
            for (int i = 1; i < l.Count; i++) PenSheet.Stroke(ink, w, h, At(l[i - 1]), At(l[i]), 1);
        var paper = PenSheet.Dilate(ink, w, h, close);
        for (int i = 0; i < paper.Length; i++) paper[i] = !paper[i];
        paper = PenSheet.Dilate(paper, w, h, close);
        return PenSheet.Blobs(paper, w, h, corners: false).Where(b => !b.Any(i => i % w == 0 || i / w == 0 || i % w == w - 1 || i / w == h - 1))
            .Select(b => b.Count * cell * cell).Where(a => a > 1).ToList();
    }

    internal static List<Vec2> Points(double[] xz)
    {
        var p = new List<Vec2>(xz.Length / 2);
        for (int i = 0; i + 1 < xz.Length; i += 2) p.Add(new Vec2(xz[i], xz[i + 1]));
        return p;
    }

    internal static double Length(List<Vec2> line) => line.Zip(line.Skip(1), Vec2.Distance).Sum();

    /// <summary>Points along a line, no more than <paramref name="step"/> apart.</summary>
    internal static IEnumerable<Vec2> Along(List<Vec2> line, double step)
    {
        yield return line[0];
        for (int i = 1; i < line.Count; i++)
        {
            int n = Math.Max(1, (int)Math.Ceiling(Vec2.Distance(line[i - 1], line[i]) / step));
            for (int s = 1; s <= n; s++) yield return line[i - 1] + (line[i] - line[i - 1]) * ((double)s / n);
        }
    }

    static double Across(List<Vec2> p) => Math.Max(p.Max(q => q.X) - p.Min(q => q.X), p.Max(q => q.Z) - p.Min(q => q.Z));
    static Vec2 Middle(List<Vec2> p) => new(p.Average(q => q.X), p.Average(q => q.Z));
    static Vec2 Unit(Vec2 v) => v * (1 / Math.Max(1e-9, Vec2.Distance(v, new Vec2(0, 0))));

    static double Closest(List<Vec2> a, List<Vec2> b)
    {
        double best = double.MaxValue;
        var dense = Along(b, 1).ToList();
        foreach (var p in Along(a, 1)) foreach (var q in dense) best = Math.Min(best, Vec2.Distance(p, q));
        return best;
    }
}
