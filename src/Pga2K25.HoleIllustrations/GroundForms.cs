using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;
using Pga2K25.YardageBook;

namespace Pga2K25.HoleIllustrations;

/// <summary>A rounded mound or a grassy hollow found in the ground. Places are yards right of and along the line from the back tee to the green.</summary>
/// <param name="Feet">A mound's height over the ground it stands on, or the depth of water a hollow would hold.</param>
/// <param name="Long">Yards along its longer axis, and <paramref name="Wide"/> across it.</param>
/// <param name="FromTurf">Yards from its middle to the hole's nearest fairway or green.</param>
/// <param name="Ring">The edge of a mound's top, or a hollow's rim: where its ticks start.</param>
public sealed record GroundForm(bool Mound, Vec2 At, double Feet, double Long, double Wide, double FromTurf, List<Vec2> Ring)
{
    /// <summary>Yards across, as a circle of the same area.</summary>
    public double Across => Math.Sqrt(Long * Wide);
}

/// <summary>A shallow channel across a green.</summary>
/// <param name="Line">Its bottom, in world metres, from the high end to the low one.</param>
/// <param name="Inches">How far it lies below the green on both sides, at its deepest.</param>
public sealed record GreenSwale(List<Vec2> Line, double Inches, double Feet, double FallInches);

/// <summary>What lies on a hole, in yards right of and along the line from the back tee to the green.</summary>
public sealed record GroundShapes
{
    /// <summary>The hole's own fairways and greens.</summary>
    public IReadOnlyList<List<Vec2>> Turf { get; init; } = [];
    public IReadOnlyList<List<Vec2>> Greens { get; init; } = [];
    public IReadOnlyList<List<Vec2>> Bunkers { get; init; } = [];
    public IReadOnlyList<List<Vec2>> Water { get; init; } = [];
    public required IReadOnlyList<Vec2> Route { get; init; }
    public IReadOnlyList<Vec2> Tees { get; init; } = [];
}

/// <summary>
/// Finds the ground William Watson's plans gave a symbol of its own: rounded mounds, grassy hollows, and swales in greens.
/// A mound falls away on every side and a hollow would hold water, so each is the inside of a closed contour;
/// a bank or a tilted fairway, however steep, never closes one.
/// </summary>
public static class GroundForms
{
    /// <summary>The least height or depth (feet), and the least and most yards across.</summary>
    public const double LeastFeet = 3, LeastAcross = 8, MostAcross = 60;

    /// <summary>A form longer than this many times its width is a ridge or a valley.</summary>
    public const double MostStretch = 2.6;

    /// <summary>The swale's least and most depth (inches; deeper is a drop between two levels), least length (feet), and how far to each side the higher ground may be (feet).</summary>
    public const double LeastSwaleInches = 2.5, MostSwaleInches = 60, LeastSwaleFeet = 24, SwaleSideFeet = 14;

    const double Yd = HoleAnalysis.Yard, Ft = HoleAnalysis.Foot, Inch = 0.0254;

    /// <summary>A form's nearer edge is within this many yards of the turf, or its middle this near the line of play.</summary>
    const double FromTurfYards = 28, FromRouteYards = 45;

    /// <summary>Yards of ground read round the hole, and feet between the contours tried.</summary>
    const double Around = 80, Step = 0.5;

    // ───────────────────────── mounds and hollows ─────────────────────────

    public static List<GroundForm> Find(HoleAnalysis a)
    {
        if (a.Field is not { } field) return [];
        var up = (a.Green - a.BackTee).Normalized(); var right = new Vec2(up.Z, -up.X);
        Vec2 Yards(Vec2 w) { var d = w - a.BackTee; return new((d.X * right.X + d.Z * right.Z) / Yd, (d.X * up.X + d.Z * up.Z) / Yd); }
        List<List<Vec2>> Shapes(IEnumerable<List<Vec2>> rings) => rings.Where(r => r.Count > 2).Select(r => r.Select(Yards).ToList()).ToList();
        var route = a.Route.Select(Yards).ToList();
        return Find(y => field.Sample(a.BackTee + right * (y.X * Yd) + up * (y.Z * Yd)) / Ft, new GroundShapes
        {
            Turf = Shapes(a.Fairways.Concat(a.Greens).Where(f => !a.Foreign.Contains(f))).Where(f => f.Any(p => ToLine(p, route) < 75)).ToList(),
            Greens = Shapes(a.Greens), Bunkers = Shapes(a.Bunkers), Water = Shapes(a.WaterBodies.SelectMany(b => b.Take(1)).Concat(a.Water)),
            Route = route, Tees = a.TeeSets.Select(t => Yards(t.Tee)).ToList(),
        });
    }

    /// <param name="feet">The ground's height in feet at a place in yards.</param>
    public static List<GroundForm> Find(Func<Vec2, double> feet, GroundShapes hole)
    {
        var all = hole.Turf.SelectMany(r => r).Concat(hole.Route).ToList();
        var origin = new Vec2(all.Min(p => p.X) - Around, all.Min(p => p.Z) - Around / 2);
        var g = new Heightfield(origin, 1, (int)(all.Max(p => p.X) + Around - origin.X), (int)(all.Max(p => p.Z) + Around - origin.Z));
        for (int z = 0; z < g.Height; z++) for (int x = 0; x < g.Width; x++) g[x, z] = feet(g.CellCentre(x, z));
        Blur(g.Values, g.Width, g.Height, 1.5);
        return [.. Closed(g, g.Values, mound: true, hole), .. Closed(g, Array.ConvertAll(g.Values, v => -v), mound: false, hole)];
    }

    /// <summary>
    /// The rises in these heights (the hollows, when they are turned over). Each level is tried from the lowest up, so a form is
    /// measured at the widest closed contour that is small and round enough; what stands inside it is not looked at again.
    /// </summary>
    static IEnumerable<GroundForm> Closed(Heightfield g, double[] h, bool mound, GroundShapes hole)
    {
        int w = g.Width, rows = g.Height; var done = new bool[h.Length]; double high = h.Max();
        for (double level = Math.Floor(h.Min() / Step) * Step; level < high; level += Step)
        {
            var seen = new bool[h.Length];
            for (int s = 0; s < h.Length; s++)
            {
                if (seen[s] || done[s] || h[s] < level) continue;
                var cells = Patch(s, seen, w, rows, i => h[i] >= level);
                double feet = cells.Max(i => h[i]) - level;
                bool open = cells.Any(i => i % w == 0 || i % w == w - 1 || i < w || i >= h.Length - w);
                if (open || feet < 1.5) continue;
                var (centre, length, width) = Oval(g, cells);
                if (length > MostAcross * 1.35 || cells.Count > MostAcross * MostAcross * Math.PI / 4) continue;   // too wide here: look higher up it
                bool odd = length / width > MostStretch || cells.Count < 0.8 * length * width * Math.PI / 4;       // 0.8 of the oval: a horseshoe isn't a mound
                if (odd && feet > LeastFeet + 1) continue;                                                         // its upper part may be round
                foreach (int i in cells) done[i] = true;
                double turf = hole.Turf.Count == 0 ? double.MaxValue : hole.Turf.Min(t => Geometry.Contains(t, centre) ? 0 : Geometry.DistanceToEdge(t, centre));
                var form = new GroundForm(mound, centre, feet, length, width, turf, []);
                if (odd || feet < LeastFeet || form.Across < LeastAcross || !Belongs(form, g, cells, hole)) continue;
                var ring = Ring(g, cells, i => h[i] >= level + feet * (mound ? 0.62 : 0.12), mound ? 3 : (int)Math.Clamp(Math.Sqrt(cells.Count) * 0.14, 2, 5));
                if (ring.Count > 5) yield return form with { Ring = ring };
            }
        }
    }

    /// <summary>Near play, and not something the sheets already draw: a green, a tee, a bunker or a pond.</summary>
    static bool Belongs(GroundForm form, Heightfield g, List<int> cells, GroundShapes hole)
    {
        if (form.FromTurf - form.Across / 2 > FromTurfYards && ToLine(form.At, hole.Route) > FromRouteYards) return false;
        double Share(IReadOnlyList<List<Vec2>> rings) => rings.Count == 0 ? 0 : (double)cells.Count(i => { var p = g.CellCentre(i % g.Width, i / g.Width); return rings.Any(r => Geometry.Contains(r, p)); }) / cells.Count;
        if (Share(hole.Greens) > 0.15) return false;
        return form.Mound ? hole.Tees.All(t => Vec2.Distance(t, form.At) >= form.Across / 2 + 3) : Share(hole.Bunkers) <= 0.3 && Share(hole.Water) <= 0.2;
    }

    /// <summary>The middle of a patch of cells, and the axes of the oval that spreads as it does.</summary>
    static (Vec2 Centre, double Long, double Wide) Oval(Heightfield g, List<int> cells)
    {
        var at = cells.Select(i => g.CellCentre(i % g.Width, i / g.Width)).ToList();
        var c = new Vec2(at.Average(p => p.X), at.Average(p => p.Z));
        double xx = at.Average(p => (p.X - c.X) * (p.X - c.X)), zz = at.Average(p => (p.Z - c.Z) * (p.Z - c.Z)), xz = at.Average(p => (p.X - c.X) * (p.Z - c.Z));
        double half = (xx + zz) / 2, apart = Math.Sqrt(Math.Max(0, half * half - (xx * zz - xz * xz)));
        return (c, 4 * Math.Sqrt(half + apart), 4 * Math.Sqrt(Math.Max(0.1, half - apart)));
    }

    /// <summary>The outline of the cells kept, its spurs narrower than twice the radius opened away and its corners rounded.</summary>
    static List<Vec2> Ring(Heightfield g, List<int> cells, Func<int, bool> keep, int radius)
    {
        int w = g.Width, rows = g.Height; var on = new bool[w * rows];
        foreach (int i in cells) on[i] = keep(i);
        bool[] Spread(bool[] from, bool value)   // cells within the radius of one that has this value
        {
            var to = new bool[from.Length];
            foreach (int i in cells)
                for (int dz = -radius; dz <= radius && !to[i]; dz++)
                    for (int dx = -radius; dx <= radius && !to[i]; dx++)
                    {
                        int x = i % w + dx, z = i / w + dz;
                        if (dx * dx + dz * dz <= radius * radius && x >= 0 && z >= 0 && x < w && z < rows && from[z * w + x] == value) to[i] = true;
                    }
            return to;
        }
        var near = Spread(on, false);
        for (int i = 0; i < on.Length; i++) on[i] &= !near[i];
        var soft = Array.ConvertAll(Spread(on, true), b => b ? 1.0 : 0);
        Blur(soft, w, rows, 2);
        return MarchingSquares.Trace(g, soft, Enumerable.Repeat(true, soft.Length).ToArray(), 0.5).MaxBy(r => Math.Abs(Geometry.Area(r))) ?? [];
    }

    // ───────────────────────── swales ─────────────────────────

    /// <summary>The green's best swale: ground lower than the green on both sides for a length of it. Null when it has none.</summary>
    /// <param name="green">The green's heights in metres.</param>
    public static GreenSwale? Swale(Heightfield green, IReadOnlyList<Vec2> outline)
    {
        var rim = outline.ToList();
        var origin = new Vec2(rim.Min(p => p.X) - 2, rim.Min(p => p.Z) - 2);
        var g = new Heightfield(origin, Ft, (int)((rim.Max(p => p.X) + 2 - origin.X) / Ft), (int)((rim.Max(p => p.Z) + 2 - origin.Z) / Ft));
        for (int z = 0; z < g.Height; z++) for (int x = 0; x < g.Width; x++) g[x, z] = green.Sample(g.CellCentre(x, z)) / Inch;
        Blur(g.Values, g.Width, g.Height, 1.5);

        var depth = Depths(g, rim); var seen = new bool[depth.Length]; GreenSwale? best = null;
        const double Edge = LeastSwaleInches * 0.6;
        for (int s = 0; s < depth.Length; s++)
        {
            if (seen[s] || depth[s] < Edge) continue;
            var cells = Patch(s, seen, g.Width, g.Height, i => depth[i] >= Edge);
            double deep = cells.Max(i => depth[i]);
            if (cells.Count < 30 || deep is < LeastSwaleInches or > MostSwaleInches) continue;
            var line = Bottom(g, cells, depth);
            if (line.Count < 2) continue;
            double wide = cells.Count / Math.Max(1, Length(line));
            if (g.Sample(line[0]) < g.Sample(line[^1])) line.Reverse();
            // It ends at its lowest point: past that the channel climbs again.
            int low = Enumerable.Range(0, line.Count).MinBy(i => g.Sample(line[i]));
            if (low >= 2 && g.Sample(line[^1]) - g.Sample(line[low]) > 0.5) line = line[..(low + 1)];
            double feet = Length(line);
            if (feet < LeastSwaleFeet || feet <= wide * 1.3) continue;
            if (best is null || deep * feet > best.Inches * best.Feet) best = new(line, deep, feet, g.Sample(line[0]) - g.Sample(line[^1]));
        }
        return best;

        static double Length(List<Vec2> line) => line.Zip(line.Skip(1), (p, q) => Vec2.Distance(p, q) / Ft).Sum();
    }

    /// <summary>Inches each cell lies below the green to both sides of it, across whichever of 12 directions shows the most.</summary>
    static double[] Depths(Heightfield g, List<Vec2> rim)
    {
        var depth = new double[g.Width * g.Height];
        for (int i = 0; i < depth.Length; i++)
        {
            var p = g.CellCentre(i % g.Width, i / g.Width);
            if (!Geometry.Contains(rim, p)) continue;
            double Rise(Vec2 way)
            {
                double most = 0;
                for (double r = 2; r <= SwaleSideFeet; r += 2)
                {
                    var q = p + way * (r * Ft);
                    if (!Geometry.Contains(rim, q)) break;
                    most = Math.Max(most, g.Sample(q) - g.Values[i]);
                }
                return most;
            }
            for (int k = 0; k < 12; k++)
            {
                var way = new Vec2(Math.Cos(k * Math.PI / 12), Math.Sin(k * Math.PI / 12));
                depth[i] = Math.Max(depth[i], Math.Min(Rise(way), Rise(way * -1)));
            }
        }
        return depth;
    }

    /// <summary>A line down a channel: its deepest ground in each 4 ft along it.</summary>
    static List<Vec2> Bottom(Heightfield g, List<int> cells, double[] depth)
    {
        Vec2 Middle(IReadOnlyCollection<int> some)
        {
            double all = some.Sum(i => depth[i]);
            return new(some.Sum(i => depth[i] * g.CellCentre(i % g.Width, 0).X) / all, some.Sum(i => depth[i] * g.CellCentre(0, i / g.Width).Z) / all);
        }
        var c = Middle(cells); double xx = 0, zz = 0, xz = 0;
        foreach (int i in cells) { var d = g.CellCentre(i % g.Width, i / g.Width) - c; xx += d.X * d.X; zz += d.Z * d.Z; xz += d.X * d.Z; }
        double turn = 0.5 * Math.Atan2(2 * xz, xx - zz); var along = new Vec2(Math.Cos(turn), Math.Sin(turn));
        return cells.GroupBy(i => { var d = g.CellCentre(i % g.Width, i / g.Width) - c; return (int)Math.Floor((d.X * along.X + d.Z * along.Z) / (4 * Ft)); })
            .OrderBy(b => b.Key).Where(b => b.Count() > 2).Select(b => Middle(b.ToList())).ToList();
    }

    // ───────────────────────── grids ─────────────────────────

    /// <summary>The cells joined to this one, side to side, that pass the test.</summary>
    static List<int> Patch(int start, bool[] seen, int w, int rows, Func<int, bool> keep)
    {
        var cells = new List<int> { start }; seen[start] = true;
        void Add(int i) { if (!seen[i] && keep(i)) { seen[i] = true; cells.Add(i); } }
        for (int k = 0; k < cells.Count; k++)
        {
            int i = cells[k], x = i % w, z = i / w;
            if (x > 0) Add(i - 1);
            if (x < w - 1) Add(i + 1);
            if (z > 0) Add(i - w);
            if (z < rows - 1) Add(i + w);
        }
        return cells;
    }

    static double ToLine(Vec2 p, IReadOnlyList<Vec2> line)
    {
        double best = double.MaxValue;
        for (int i = 1; i < line.Count; i++)
        {
            var (ab, ap) = (line[i] - line[i - 1], p - line[i - 1]); double l = ab.X * ab.X + ab.Z * ab.Z;
            best = Math.Min(best, Vec2.Distance(p, line[i - 1] + ab * (l == 0 ? 0 : Math.Clamp((ap.X * ab.X + ap.Z * ab.Z) / l, 0, 1))));
        }
        return best;
    }

    static void Blur(double[] f, int w, int h, double sigma)
    {
        int r = (int)Math.Ceiling(3 * sigma); var k = Enumerable.Range(-r, 2 * r + 1).Select(i => Math.Exp(-i * i / (2 * sigma * sigma))).ToArray(); double sum = k.Sum();
        var g = new double[f.Length];
        for (int z = 0; z < h; z++)
            for (int x = 0; x < w; x++) { double t = 0; for (int i = -r; i <= r; i++) t += k[i + r] * f[z * w + Math.Clamp(x + i, 0, w - 1)]; g[z * w + x] = t / sum; }
        for (int z = 0; z < h; z++)
            for (int x = 0; x < w; x++) { double t = 0; for (int i = -r; i <= r; i++) t += k[i + r] * g[Math.Clamp(z + i, 0, h - 1) * w + x]; f[z * w + x] = t / sum; }
    }
}
