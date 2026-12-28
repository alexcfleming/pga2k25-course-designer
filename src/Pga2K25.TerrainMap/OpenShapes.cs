using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.TerrainMap;

/// <summary>
/// A shape the import left alone because its outline has gaps, found again from a point inside it: the loose ends of the
/// lines round the point are joined two by two, nearest first, until the paper there is closed in. Used when a person
/// clicks in one to say what it is; the import never fills one by itself.
/// </summary>
public static class OpenShapes
{
    /// <summary>How far round the point is looked at, and the raster's cell (metres).</summary>
    const double Reach = 60, Cell = 0.25;
    /// <summary>
    /// The widest gap joined. A line shorter than <see cref="Spur"/> with a loose end is a spur off another line or a tick,
    /// and lines that add up to less than <see cref="Mark"/> are a cross or a letter: neither is outline (metres).
    /// </summary>
    const double Widest = 14, Spur = 3, Mark = 6;
    /// <summary>Ends this close already meet (metres).</summary>
    const double Met = 0.6;
    /// <summary>Smallest and largest shape (square yards), and the least of its outline that must be drawn.</summary>
    public const double Smallest = 8, Largest = 1500, Drawn = 0.5;

    /// <summary>
    /// The shape round <paramref name="at"/> on one sheet, or null when no drawn line goes most of the way round it. One too
    /// large to look for closely, such as a fairway, is found as the import finds them (<see cref="SheetFairways.Round"/>).
    /// </summary>
    /// <param name="large">Whether to look for one that large at all.</param>
    public static SketchShape? Find(SketchLines sheet, Vec2 at, bool large = true) => FindSmall(sheet, at) ?? (large ? SheetFairways.Round(sheet, at) : null);

    static SketchShape? FindSmall(SketchLines sheet, Vec2 at)
    {
        int n = (int)(2 * Reach / Cell) + 1, mid = n / 2;
        SKPointI At(Vec2 p) => new((int)Math.Round((p.X - at.X) / Cell) + mid, (int)Math.Round((p.Z - at.Z) / Cell) + mid);
        var lines = sheet.Lines.Where(l => l is { Construction: false, Boundary: false })
            .Select(l => Enumerable.Range(0, l.Xz.Length / 2).Select(i => new Vec2(l.Xz[2 * i], l.Xz[2 * i + 1])).ToList())
            .Where(l => l.Count > 1 && l.Any(p => Math.Abs(p.X - at.X) < Reach && Math.Abs(p.Z - at.Z) < Reach)).ToList();
        bool Touches(List<Vec2> line, Vec2 end) => lines.Any(l => l != line && Far(l, end) < Met);
        bool Round(List<Vec2> line) => Vec2.Distance(line[0], line[^1]) <= Met;
        while (lines.RemoveAll(lines.Where(l => Length(l) < Spur && !Round(l) && !(Touches(l, l[0]) && Touches(l, l[^1]))).ToHashSet().Contains) > 0) { }
        lines.RemoveAll(Marks(lines).Contains);
        if (lines.Count == 0) return null;
        var ink = new bool[n * n];
        foreach (var line in lines)
            for (int i = 1; i < line.Count; i++) PenSheet.Stroke(ink, n, n, At(line[i - 1]), At(line[i]), 1);

        // Loose ends: where a line stops and no other line passes.
        var ends = lines.SelectMany((l, i) => new[] { (Line: i, At: l[0], Other: l[^1]), (Line: i, At: l[^1], Other: l[0]) })
            .Where(e => Vec2.Distance(e.At, e.Other) > Met && !Touches(lines[e.Line], e.At)).ToList();
        var pairs = (from i in Enumerable.Range(0, ends.Count)
                     from j in Enumerable.Range(i + 1, ends.Count - i - 1)
                     let gap = Vec2.Distance(ends[i].At, ends[j].At)
                     // A line closes on itself only when it goes well past halfway round.
                     where gap <= Widest && (ends[i].Line != ends[j].Line || Length(lines[ends[i].Line]) > 1.5 * gap)
                     orderby gap
                     select (i, j)).ToList();

        var walls = (bool[])ink.Clone();
        if (Closed(walls) is { } already) return already;
        // One gap first, whichever closes it: a dashed line ending nearby may be nearer to an end than its other side is.
        foreach (var (i, j) in pairs)
        {
            var one = (bool[])ink.Clone();
            PenSheet.Stroke(one, n, n, At(ends[i].At), At(ends[j].At), 1);
            if (Closed(one) is { } shape) return shape;
        }
        var used = new HashSet<int>();
        foreach (var (i, j) in pairs)
        {
            if (used.Contains(i) || used.Contains(j)) continue;
            used.Add(i); used.Add(j);
            PenSheet.Stroke(walls, n, n, At(ends[i].At), At(ends[j].At), 1);
            if (Closed(walls) is { } shape) return shape;
        }
        return null;

        SketchShape? Closed(bool[] walls)
        {
            // A click on or by a line counts for the paper nearest it.
            if (Nearest(walls, n, mid, 6) is not { } start || Flood(walls, n, start) is not { } room) return null;
            var shape = PenSheet.Fill(PenSheet.Dilate(room, n, n, 1), n, n);
            double area = shape.Count(v => v) * Cell * Cell * TerrainSurvey.YardsPerMetre * TerrainSurvey.YardsPerMetre;
            if (area is < Smallest or > Largest || Share(shape, PenSheet.Dilate(ink, n, n, 2), n) < Drawn) return null;
            var outline = PenSheet.Simplify(PenSheet.Outline(shape, n, n), 1.5);
            return outline.Count < 3 ? null : new SketchShape(SketchKinds.Other,
                outline.SelectMany(p => new[] { Math.Round(at.X + (p.X - mid) * Cell, 2), Math.Round(at.Z + (p.Y - mid) * Cell, 2) }).ToArray(), Math.Round(area), Added: true);
        }
    }

    /// <summary>The lines in groups that touch each other and add up to less than <see cref="Mark"/>.</summary>
    static HashSet<List<Vec2>> Marks(List<List<Vec2>> lines)
    {
        var marks = new HashSet<List<Vec2>>();
        var left = lines.ToList();
        while (left.Count > 0)
        {
            var group = new List<List<Vec2>> { left[^1] };
            left.RemoveAt(left.Count - 1);
            for (int i = 0; i < group.Count; i++)
            {
                var near = left.Where(l => new[] { l[0], l[^1] }.Any(p => Far(group[i], p) < Met) || new[] { group[i][0], group[i][^1] }.Any(p => Far(l, p) < Met)).ToList();
                group.AddRange(near);
                left.RemoveAll(near.Contains);
            }
            if (group.Sum(Length) < Mark) marks.UnionWith(group);
        }
        return marks;
    }

    static double Length(List<Vec2> line) => line.Zip(line.Skip(1), Vec2.Distance).Sum();

    static double Far(List<Vec2> line, Vec2 p)
    {
        double best = double.MaxValue;
        for (int i = 1; i < line.Count; i++)
        {
            Vec2 a = line[i - 1], d = line[i] - a;
            double t = Math.Clamp(((p.X - a.X) * d.X + (p.Z - a.Z) * d.Z) / Math.Max(1e-9, d.X * d.X + d.Z * d.Z), 0, 1);
            best = Math.Min(best, Vec2.Distance(p, a + d * t));
        }
        return best;
    }

    static int? Nearest(bool[] m, int n, int mid, int reach)
    {
        (int At, int Far)? best = null;
        for (int dy = -reach; dy <= reach; dy++)
        for (int dx = -reach; dx <= reach; dx++)
        {
            int far = dx * dx + dy * dy, i = (mid + dy) * n + mid + dx;
            if (far <= reach * reach && !m[i] && (best is null || far < best.Value.Far)) best = (i, far);
        }
        return best?.At;
    }

    /// <summary>The paper reached from a point, or null when it gets out to the raster's edge.</summary>
    static bool[]? Flood(bool[] walls, int n, int start)
    {
        var seen = new bool[walls.Length];
        var stack = new Stack<int>([start]);
        seen[start] = true;
        while (stack.Count > 0)
        {
            int i = stack.Pop(), x = i % n, y = i / n;
            if (x == 0 || y == 0 || x == n - 1 || y == n - 1) return null;
            foreach (int j in new[] { i - 1, i + 1, i - n, i + n })
                if (!walls[j] && !seen[j]) { seen[j] = true; stack.Push(j); }
        }
        return seen;
    }

    /// <summary>How much of a shape's edge (0–1) runs along ink.</summary>
    static double Share(bool[] shape, bool[] near, int n)
    {
        int all = 0, on = 0;
        for (int i = n; i < shape.Length - n; i++)
        {
            if (!shape[i] || shape[i - 1] && shape[i + 1] && shape[i - n] && shape[i + n]) continue;
            all++;
            if (near[i]) on++;
        }
        return all == 0 ? 0 : (double)on / all;
    }
}
