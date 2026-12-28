using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.TerrainMap;

/// <summary>
/// Finds the fairways on a set of sketched hole sheets by reading every sheet's lines on the ground at once. A fairway's
/// edge is seldom one unbroken line: it stops at the green, runs behind a bunker, or, where two holes share it, has its
/// other side on the neighbour's sheet. So the ends of lines are carried on to the next line they point at, and any gap
/// left is judged the way a ball would find it: a ball too big for the gap, rolled about inside, reaches the whole fairway
/// and never gets out. The smallest ball that works is used for each hole.
/// That is how shared fairways are found; one drawn whole on its own sheet, in however many pieces, is found there first
/// (<see cref="SheetFairways"/>). Out-of-bounds lines are no fairway's edge (<see cref="OutOfBounds"/>).
/// </summary>
public static class SketchFairways
{
    const double YardsPerMetre = TerrainSurvey.YardsPerMetre;
    /// <summary>Smallest fairway, square yards.</summary>
    const double SmallestYards = 700;
    /// <summary>Smallest patch cut off by a carried-on line that is put back, square yards.</summary>
    const double PocketYards = 40;
    /// <summary>A fairway holds at least this much of a hole's line of play, or a quarter of it on a short hole (yards).</summary>
    const double PlayInside = 110, PlayShare = 0.25;
    /// <summary>… and holes with at least this much of theirs in it share it (yards).</summary>
    const double PlaySharing = 50;
    /// <summary>Nearly all of a fairway (95%) lies within this of the holes' lines of play (yards); beyond it the fill has leaked.</summary>
    const double FurthestYards = 55;
    /// <summary>How far a line's end is carried on, and how far either side of straight ahead it looks (metres, degrees).</summary>
    const double Carry = 36, Swing = 40;
    /// <summary>Widest open end closed straight across (metres).</summary>
    const double OpenEnd = 55;
    /// <summary>An unsketched patch at least this big inside a fairway is left out of it (square yards).</summary>
    const double IslandYards = 1200;

    /// <param name="sheets">Each sketched hole's lines and shapes.</param>
    /// <param name="play">Each hole's line of play: back tee, aim points, green.</param>
    public static List<SketchShape> Find(IReadOnlyDictionary<int, SketchLines> sheets, IReadOnlyDictionary<int, IReadOnlyList<Vec2>> play) =>
        new SheetFairways(sheets, play).Find(() => AcrossSheets(sheets, play));

    /// <summary>
    /// A green with its approach drawn on to it reads as one green, or as two: the part at the end of the hole's play is
    /// the green and the rest is fairway. Shapes set by hand, and other holes' greens, are left alone.
    /// </summary>
    public static SketchLines PartGreens(SketchLines sheet, IReadOnlyList<Vec2> play, IEnumerable<Vec2>? otherGreens = null)
    {
        const double least = 250;
        var end = play[^1];
        var others = otherGreens?.ToList() ?? [];
        bool Mine(SketchShape s) => s is { Kind: SketchKinds.Green, Picked: false } && !others.Any(o => s.Contains(o) || Vec2.Distance(s.Centre(), o) < 15 && Vec2.Distance(s.Centre(), o) < Vec2.Distance(s.Centre(), end));
        var shapes = new List<SketchShape>();
        foreach (var s in sheet.Shapes)
        {
            var parts = Mine(s) && s.SquareYards >= 2 * least ? SheetFairways.Parts(sheet, s, least) : [];
            if (parts.Count > 1) shapes.AddRange(parts.Select(p => s with { Xz = p, SquareYards = SheetFairways.YardsOf(p) }));
            else shapes.Add(s);
        }
        double From(SketchShape s) => s.Contains(end) ? 0 : s.Points().Min(p => Vec2.Distance(p, end));
        var green = shapes.Where(s => Mine(s) && s.SquareYards >= least).OrderBy(From).ThenBy(s => Vec2.Distance(s.Centre(), end)).FirstOrDefault();
        return sheet with { Shapes = shapes.Select(s => s != green && green is not null && Mine(s) && s.SquareYards >= least ? s with { Kind = SketchKinds.Fairway } : s).ToList() };
    }

    static List<SketchShape> AcrossSheets(IReadOnlyDictionary<int, SketchLines> sheets, IReadOnlyDictionary<int, IReadOnlyList<Vec2>> play)
    {
        // The strips' long lines, and the greens and bunkers the edges run up to.
        var lines = new List<List<Vec2>>();
        foreach (var sheet in sheets.Values)
        {
            if (sheet.Shapes.Count == 0) continue;
            lines.AddRange(sheet.Lines.Where(l => l is { Fine: false, Construction: false, Boundary: false }).Select(l => Points(l.Xz)));
            lines.AddRange(sheet.Shapes.Where(s => s.Kind is SketchKinds.Green or SketchKinds.Bunker).Select(s => Points(s.Xz)).Select(p => p.Append(p[0]).ToList()));
        }
        lines.RemoveAll(l => l.Count < 2 || Math.Max(l.Max(p => p.X) - l.Min(p => p.X), l.Max(p => p.Z) - l.Min(p => p.Z)) <= 12);
        if (lines.Count == 0) return [];

        const double margin = 30;
        double x0 = lines.Min(l => l.Min(p => p.X)) - margin, x1 = lines.Max(l => l.Max(p => p.X)) + margin;
        double z0 = lines.Min(l => l.Min(p => p.Z)) - margin, z1 = lines.Max(l => l.Max(p => p.Z)) + margin;
        double cell = Math.Max(0.5, Math.Sqrt((x1 - x0) * (z1 - z0) / 12e6));   // metres a pixel
        int w = (int)((x1 - x0) / cell) + 1, h = (int)((z1 - z0) / cell) + 1;
        SKPointI At(Vec2 p) => new(Math.Clamp((int)Math.Round((p.X - x0) / cell), 0, w - 1), Math.Clamp((int)Math.Round((p.Z - z0) / cell), 0, h - 1));

        var ink = new bool[w * h];
        var whose = new int[w * h];
        for (int l = 0; l < lines.Count; l++)
            for (int i = 0; i + 1 < lines[l].Count; i++)
                PenSheet.Stroke(At(lines[l][i]), At(lines[l][i + 1]), 1, w, h, j => { ink[j] = true; whose[j] = l + 1; });
        var carried = (bool[])ink.Clone();
        foreach (var (from, to) in CarryOn(lines, whose, w, h, cell, At)) PenSheet.Stroke(carried, w, h, from, to, 1);
        var closed = (bool[])carried.Clone();
        foreach (var (from, to) in OpenEnds(lines)) PenSheet.Stroke(closed, w, h, At(from), At(to), 1);

        // Each hole's line of play, a point a yard.
        var yards = play.Where(p => sheets.ContainsKey(p.Key)).ToDictionary(p => p.Key, p => ByTheYard(p.Value).Select(At).ToList());
        var asDrawn = Clearance(ink, w, h);
        var asCarried = Clearance(carried, w, h);
        var asClosed = Clearance(closed, w, h);
        double squareYards = cell * cell * YardsPerMetre * YardsPerMetre;

        var found = new List<SketchShape>();
        var done = new HashSet<int>();
        foreach (var (ball, walls) in new[] { (1.0, ink), (2.5, ink), (1.1, carried), (2.6, carried), (4, ink), (4.1, carried), (6, ink), (6.1, carried), (8, ink), (8.1, carried), (10, ink), (10.1, carried), (12, ink), (12.1, carried), (1.2, closed), (4.2, closed) })
        {
            if (yards.Keys.All(done.Contains)) break;
            var clear = walls == ink ? asDrawn : walls == carried ? asCarried : asClosed;
            float reach = (float)(ball / cell);
            var room = new bool[w * h];
            for (int i = 0; i < room.Length; i++) room[i] = clear[i] > reach;
            var patches = new List<Patch>();
            var on = new int[w * h];
            foreach (var blob in PenSheet.Blobs(room, w, h))
            {
                if (blob.Count * squareYards < PocketYards) continue;
                if (blob.Any(i => i % w == 0 || i % w == w - 1 || i / w == 0 || i / w == h - 1)) continue;
                patches.Add(new Patch(blob, new Dictionary<int, int>()));
                foreach (int i in blob) on[i] = patches.Count;
            }
            foreach (var (hole, route) in yards)
                foreach (var p in route)
                    if (on[p.Y * w + p.X] is var n and > 0) patches[n - 1].Play[hole] = patches[n - 1].Play.GetValueOrDefault(hole) + 1;

            var starts = new List<int>();
            for (int n = 0; n < patches.Count; n++)
            {
                if (patches[n].Pixels.Count * squareYards < SmallestYards) continue;
                var holes = patches[n].Play.Where(p => p.Value >= PlaySharing).ToList();
                if (holes.Any(p => !done.Contains(p.Key) && p.Value >= Math.Min(PlayInside, PlayShare * yards[p.Key].Count)) && KeepsToPlay(patches[n], holes.Select(p => p.Key), yards, w, cell)) starts.Add(n);
            }
            var used = new HashSet<int>();
            foreach (int n in starts)
            {
                if (!used.Add(n)) continue;
                var holes = patches[n].Play.Where(p => p.Value >= PlaySharing).Select(p => p.Key).ToHashSet();
                var own = new HashSet<int>(patches[n].Pixels);
                // A line carried on across a fairway cuts it in two: take the far side in as well.
                if (walls != ink)
                    for (bool grew = true; grew;)
                    {
                        grew = false;
                        foreach (var (m, across) in Across(patches, on, used, own, walls, ink, w, h, (int)reach + 5))
                        {
                            bool pocket = patches[m].Pixels.Count * squareYards < SmallestYards;
                            if (!KeepsToPlay(patches[m], holes, yards, w, cell) || !pocket && !NearPlay(patches[m], holes, yards, w, cell)) continue;
                            // The ground in front of a tee isn't fairway.
                            var pixels = patches[m].Pixels.ToHashSet();
                            if (yards.Values.Any(route => route.Take(route.Count / 5).Count(p => pixels.Contains(p.Y * w + p.X)) > 10)) continue;
                            used.Add(m);
                            own.UnionWith(patches[m].Pixels); own.UnionWith(across);
                            foreach (var p in patches[m].Play.Where(p => p.Value >= PlaySharing)) holes.Add(p.Key);
                            grew = true;
                            break;
                        }
                    }
                done.UnionWith(holes);
                found.Add(ToShape(own, ink, holes, w, h, reach, cell, x0, z0));
            }
        }
        return found.OrderByDescending(f => f.SquareYards).ToList();
    }

    /// <summary>An enclosed area, less the ball's radius all round, and the yards of each hole's play in it.</summary>
    sealed record Patch(List<int> Pixels, Dictionary<int, int> Play);

    static List<Vec2> Points(double[] xz)
    {
        var p = new List<Vec2>(xz.Length / 2);
        for (int i = 0; i + 1 < xz.Length; i += 2) p.Add(new Vec2(xz[i], xz[i + 1]));
        return p;
    }

    static IEnumerable<Vec2> ByTheYard(IReadOnlyList<Vec2> line)
    {
        for (int i = 0; i + 1 < line.Count; i++)
        {
            int n = Math.Max(1, (int)(Vec2.Distance(line[i], line[i + 1]) * YardsPerMetre));
            for (int s = 0; s < n; s++) yield return line[i] + (line[i + 1] - line[i]) * ((s + 0.5) / n);
        }
    }

    /// <summary>Each open line's ends, carried on to the nearest other line more or less ahead of them.</summary>
    static List<(SKPointI From, SKPointI To)> CarryOn(List<List<Vec2>> lines, int[] whose, int w, int h, double cell, Func<Vec2, SKPointI> at)
    {
        var added = new List<(SKPointI, SKPointI)>();
        for (int l = 0; l < lines.Count; l++)
        {
            if (Vec2.Distance(lines[l][0], lines[l][^1]) < 3) continue;
            foreach (var line in new[] { lines[l], Enumerable.Reverse(lines[l]).ToList() })
            {
                var end = line[0];
                int back = line.FindIndex(p => Vec2.Distance(p, end) >= 6);
                if (back < 0) continue;
                var ahead = (end - line[back]) * (1 / Vec2.Distance(end, line[back]));
                double best = double.MaxValue;
                SKPointI to = default;
                for (double turn = -Swing; turn <= Swing; turn += 4)
                {
                    double a = turn * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
                    var way = new Vec2(ahead.X * c - ahead.Z * s, ahead.X * s + ahead.Z * c);
                    for (double r = 3; r < Carry; r += cell)
                    {
                        var p = at(end + way * r);
                        int hit = whose[p.Y * w + p.X];
                        if (hit == 0 || hit == l + 1) continue;
                        double cost = r * (1 + Math.Abs(turn) / Swing);
                        if (cost < best) { best = cost; to = p; }
                        break;
                    }
                }
                if (best < double.MaxValue) added.Add((at(end), to));
            }
        }
        return added;
    }

    /// <summary>
    /// Pairs of line ends that stop side by side, heading the same way, no further apart than a fairway is wide: an end
    /// left open, such as short of the green. Used only for holes nothing else finds a fairway for.
    /// </summary>
    static IEnumerable<(Vec2 From, Vec2 To)> OpenEnds(List<List<Vec2>> lines)
    {
        var ends = new List<(Vec2 At, Vec2 Way)>();
        foreach (var line in lines.Where(l => Vec2.Distance(l[0], l[^1]) >= 3))
            foreach (var l in new[] { line, Enumerable.Reverse(line).ToList() })
                if (l.FindIndex(p => Vec2.Distance(p, l[0]) >= 6) is var back and > 0)
                    ends.Add((l[0], (l[0] - l[back]) * (1 / Vec2.Distance(l[0], l[back]))));
        for (int a = 0; a < ends.Count; a++)
        for (int b = a + 1; b < ends.Count; b++)
        {
            double apart = Vec2.Distance(ends[a].At, ends[b].At);
            if (apart is < 3 or > OpenEnd || ends[a].Way.X * ends[b].Way.X + ends[a].Way.Z * ends[b].Way.Z < 0.5) continue;
            // Side by side, not one behind the other.
            var across = (ends[b].At - ends[a].At) * (1 / apart);
            if (Math.Abs(across.X * ends[a].Way.X + across.Z * ends[a].Way.Z) < 0.7) yield return (ends[a].At, ends[b].At);
        }
    }

    /// <summary>Nearly all of the patch is within <see cref="FurthestYards"/> of the holes' play.</summary>
    static bool KeepsToPlay(Patch patch, IEnumerable<int> holes, Dictionary<int, List<SKPointI>> yards, int w, double cell)
    {
        var play = holes.SelectMany(n => yards[n].Where((_, i) => i % 4 == 0)).ToList();
        double far = FurthestYards / YardsPerMetre / cell;
        int seen = 0, beyond = 0;
        for (int i = 0; i < patch.Pixels.Count; i += 60)
        {
            int x = patch.Pixels[i] % w, y = patch.Pixels[i] / w;
            seen++;
            if (!play.Any(p => (double)(p.X - x) * (p.X - x) + (double)(p.Y - y) * (p.Y - y) <= far * far)) beyond++;
        }
        return beyond <= 0.05 * seen;
    }

    /// <summary>A good length of one of these holes' play is in the patch or along its edge.</summary>
    static bool NearPlay(Patch patch, IEnumerable<int> holes, Dictionary<int, List<SKPointI>> yards, int w, double cell)
    {
        double near = 8 / cell;
        var some = patch.Pixels.Where((_, i) => i % 40 == 0).Select(i => new SKPointI(i % w, i / w)).ToList();
        return holes.Any(n => yards[n].Count(p => some.Any(q => (double)(p.X - q.X) * (p.X - q.X) + (double)(p.Y - q.Y) * (p.Y - q.Y) <= near * near)) >= PlaySharing);
    }

    /// <summary>The unused patches on the other side of a carried-on line from this one, and the line's own pixels between them.</summary>
    static IEnumerable<(int Patch, List<int> Between)> Across(List<Patch> patches, int[] on, HashSet<int> used, HashSet<int> own, bool[] walls, bool[] ink, int w, int h, int reach)
    {
        var between = new Dictionary<int, List<int>>();
        for (int i = 0; i < walls.Length; i++)
        {
            if (!walls[i] || ink[i]) continue;
            int x = i % w, y = i / w, other = -1;
            bool mine = false;
            for (int dy = -reach; dy <= reach; dy++)
            for (int dx = -reach; dx <= reach; dx++)
            {
                if (x + dx < 0 || y + dy < 0 || x + dx >= w || y + dy >= h) continue;
                int j = (y + dy) * w + x + dx;
                if (on[j] == 0) continue;
                if (own.Contains(j)) mine = true;
                else if (!used.Contains(on[j] - 1)) other = on[j] - 1;
            }
            if (!mine || other < 0) continue;
            if (!between.TryGetValue(other, out var list)) between[other] = list = [];
            list.Add(i);
        }
        // A few metres of it at least, not a corner touching.
        return between.Where(b => b.Value.Count >= 12).Select(b => (b.Key, b.Value));
    }

    static SketchShape ToShape(HashSet<int> own, bool[] ink, HashSet<int> holes, int w, int h, float reach, double cell, double x0, double z0)
    {
        // Grown back out by the ball's radius, to the lines.
        int m = (int)Math.Ceiling(reach) + 4;
        int left = own.Min(i => i % w) - m, top = own.Min(i => i / w) - m, bw = own.Max(i => i % w) + m - left + 1, bh = own.Max(i => i / w) + m - top + 1;
        var core = new bool[bw * bh];
        foreach (int i in own) core[(i / w - top) * bw + i % w - left] = true;
        var away = Clearance(core, bw, bh);
        var full = new bool[bw * bh];
        for (int i = 0; i < full.Length; i++) full[i] = away[i] <= reach + 0.5f;
        full = PenSheet.Largest(full, bw, bh);

        double toYards = cell * cell * YardsPerMetre * YardsPerMetre;
        double[] Ring(List<(float X, float Y)> edge) => PenSheet.Simplify(edge, 1.2).SelectMany(p => new[] { Math.Round(x0 + (p.X + left) * cell, 2), Math.Round(z0 + (p.Y + top) * cell, 2) }).ToArray();
        var islands = new List<double[]>();
        int area = full.Count(f => f);
        var gaps = new bool[full.Length];
        for (int i = 0; i < gaps.Length; i++) gaps[i] = !full[i];
        foreach (var gap in PenSheet.Blobs(gaps, bw, bh, corners: false))
            if (gap.Count * toYards >= IslandYards && !gap.Any(i => i % bw == 0 || i / bw == 0 || i % bw == bw - 1 || i / bw == bh - 1))
            {
                var hole = new bool[full.Length];
                foreach (int i in gap) hole[i] = true;
                islands.Add(Ring(PenSheet.Outline(hole, bw, bh)));
            }
        return new SketchShape(SketchKinds.Fairway, Ring(PenSheet.Outline(full, bw, bh)), Math.Round(area * toYards),
            Holes: holes.Order().ToArray(), Islands: islands.Count > 0 ? islands.ToArray() : null);
    }

    /// <summary>Each pixel's distance to the nearest marked one, in pixels (chamfer, within a few percent).</summary>
    internal static float[] Clearance(bool[] marked, int w, int h)
    {
        const float side = 1f, corner = 1.4142f, knight = 2.2361f;
        var d = new float[w * h];
        for (int i = 0; i < d.Length; i++) d[i] = marked[i] ? 0 : 1e6f;
        void Pass(int from, int to, int step)
        {
            for (int y = from; y != to; y += step)
            for (int x = from == 0 ? 0 : w - 1; x >= 0 && x < w; x += step)
            {
                float best = d[y * w + x];
                void Try(int dx, int dy, float cost)
                {
                    int nx = x + dx * step, ny = y + dy * step;
                    if (nx >= 0 && ny >= 0 && nx < w && ny < h) best = Math.Min(best, d[ny * w + nx] + cost);
                }
                Try(-1, 0, side); Try(0, -1, side); Try(-1, -1, corner); Try(1, -1, corner);
                Try(-2, -1, knight); Try(2, -1, knight); Try(-1, -2, knight); Try(1, -2, knight);
                d[y * w + x] = best;
            }
        }
        Pass(0, h, 1);
        Pass(h - 1, -1, -1);
        return d;
    }
}
