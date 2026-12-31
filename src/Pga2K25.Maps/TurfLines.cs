using System.Runtime.CompilerServices;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// The fairway and rough a course draws as open lines rather than filled outlines, and the slits left between fairway
/// pieces laid side by side.
/// <para>Designers use open fairway lines to shape the uneven edge round a bunker, leaving a narrow strip of rough between
/// sand and fairway (Alex on Blackwolf Lenz Heights 4, 13 and 17, 31 Dec 2026), and open rough lines as walks and collars.</para>
/// <para>The game's fairway runs about a metre past its outline on each side (<see cref="FairwayArea"/>), so a slit narrower
/// than twice that shows as fairway. Near sand nothing is closed: the strip there is meant. Any wider patch shut in by
/// fairway is left as the file has it, such as the planted knoll short of Blackwolf 5's green.</para>
/// </summary>
/// <param name="Fairway">Outlines of the open fairway lines.</param>
/// <param name="Rough">Outlines of the open light rough lines.</param>
/// <param name="HeavyRough">Outlines of the open heavy rough lines.</param>
/// <param name="Slits">The closed slits between fairways.</param>
public sealed record TurfLines(IReadOnlyList<List<Vec2>> Fairway, IReadOnlyList<List<Vec2>> Rough, IReadOnlyList<List<Vec2>> HeavyRough, IReadOnlyList<List<Vec2>> Slits)
{
    /// <summary>How far the game's fairway runs past its outline, each side (m): the median of 138 measure lines.</summary>
    public const double EdgeMetres = 1.04;
    /// <summary>No slit is closed this near sand (m).</summary>
    public const double SandMetres = 3;
    const double Cell = 0.25, SmallestSquareMetres = 1;

    static readonly ConditionalWeakTable<CourseModel, TurfLines> Known = new();

    /// <summary>Worked out once a course.</summary>
    public static TurfLines For(CourseModel course) => Known.GetValue(course, c =>
    {
        var walled = WalledWaterRules.Find(c).Select(w => w.SplineIndex).ToHashSet();
        List<List<Vec2>> Lines(int surface) => c.SurfaceSplines.Where(s => !s.Closed && s.Surface == surface && s.Points.Count >= 2)
            .SelectMany(s => Outlines(Geometry.SampleSpline(s, 12), Math.Max(s.Width, 0.5))).ToList();
        List<List<Vec2>> Filled(int surface) => c.SurfaceSplines.Where(s => s.Closed && s.Surface == surface && s.Points.Count >= 3 && !walled.Contains(s.Index))
            .Select(s => Geometry.OneWayRound(Geometry.SampleSpline(s, 12))).ToList();
        var fairway = Lines(Surfaces.Fairway);
        return new TurfLines(fairway, Lines(Surfaces.Rough), Lines(Surfaces.HeavyRough), FindSlits(c, [.. Filled(Surfaces.Fairway), .. fairway], Filled(Surfaces.Green)));
    });

    // ---- lines ------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The ground a line covers, with round ends, as closed outlines that all run the same way round. A line that loops
    /// round and meets itself comes in several, since one outline can't hold the ground inside the loop open.
    /// </summary>
    public static List<List<Vec2>> Outlines(IReadOnlyList<Vec2> line, double width)
    {
        var at = new List<Vec2> { line[0] }; double step = Math.Max(0.25, width / 8);
        for (int i = 1; i < line.Count; i++) if (i == line.Count - 1 || Vec2.Distance(at[^1], line[i]) >= step) at.Add(line[i]);
        if (at.Count == 1) at.Add(line[0]);
        var pieces = Enumerable.Range(1, at.Count - 1).Select(i => Capsule(at[i - 1], at[i], width / 2)).ToList();
        try { var found = new List<List<Vec2>>(); Add(0, pieces.Count); return found; void Add(int from, int to)
        {
            using var joined = PathUnion.OfMany(pieces.GetRange(from, to - from)); using var plain = joined.Simplify();
            var rings = SitePlanRenderer.RingsOf(plain ?? joined).Select(r => r.Select(p => new Vec2(p.X, p.Y)).ToList()).Where(r => Geometry.Area(r) > 0.05).ToList();
            if (rings.Count > 1 && to - from > 1) { int middle = (from + to) / 2; Add(from, middle); Add(middle, to); }
            else found.AddRange(rings.Select(Geometry.OneWayRound));
        } }
        finally { foreach (var p in pieces) p.Dispose(); }
    }

    static SKPath Capsule(Vec2 a, Vec2 b, double r)
    {
        const int half = 10; double turn = Vec2.Distance(a, b) < 1e-9 ? 0 : Math.Atan2(b.Z - a.Z, b.X - a.X) + Math.PI / 2; var ring = new SKPoint[2 * (half + 1)];
        for (int i = 0; i <= half; i++)
        {
            double t = turn + Math.PI * i / half;
            ring[i] = new((float)(a.X + r * Math.Cos(t)), (float)(a.Z + r * Math.Sin(t)));
            ring[half + 1 + i] = new((float)(b.X - r * Math.Cos(t)), (float)(b.Z - r * Math.Sin(t)));
        }
        using var path = new SKPathBuilder(); path.AddPoly(ring, close: true); return path.Detach();
    }

    // ---- slits ------------------------------------------------------------------------------------------------------

    static List<List<Vec2>> FindSlits(CourseModel course, List<List<Vec2>> fairways, List<List<Vec2>> greens)
    {
        fairways = fairways.Where(f => f.Count >= 3).ToList(); if (fairways.Count == 0) return [];
        double x0 = fairways.Min(f => f.Min(p => p.X)) - 3, x1 = fairways.Max(f => f.Max(p => p.X)) + 3, z0 = fairways.Min(f => f.Min(p => p.Z)) - 3, z1 = fairways.Max(f => f.Max(p => p.Z)) + 3;
        int w = (int)Math.Ceiling((x1 - x0) / Cell), h = (int)Math.Ceiling((z1 - z0) / Cell); if (w > 12000 || h > 12000) return [];

        byte[] Cover(Action<SKCanvas> draw)
        {
            using var map = new SKBitmap(new SKImageInfo(w, h, SKColorType.Alpha8, SKAlphaType.Premul), w); map.Erase(SKColors.Transparent);
            using (var c = new SKCanvas(map)) { c.Scale((float)(1 / Cell)); c.Translate((float)-x0, (float)-z0); draw(c); c.Flush(); }
            var bits = map.GetPixelSpan().ToArray();
            return bits;
        }
        void Rings(SKCanvas c, IEnumerable<IReadOnlyList<Vec2>> rings, double grow)
        {
            using var ink = new SKPaint { IsAntialias = true, Style = grow > 0 ? SKPaintStyle.StrokeAndFill : SKPaintStyle.Fill, StrokeWidth = (float)(2 * grow), StrokeJoin = SKStrokeJoin.Round };
            foreach (var r in rings.Where(r => r.Count >= 3)) { using var b = new SKPathBuilder(); b.AddPoly(r.Select(p => new SKPoint((float)p.X, (float)p.Z)).ToArray(), close: true); using var path = b.Detach(); c.DrawPath(path, ink); }
        }
        void Strokes(SKCanvas c, IEnumerable<SurfaceSpline> lines, double grow)
        {
            foreach (var s in lines.Where(s => !s.Closed && s.Points.Count >= 2))
            {
                using var ink = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = (float)(Math.Max(s.Width, 0.5) + 2 * grow), StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
                using var b = new SKPathBuilder(); b.AddPoly(Geometry.SampleSpline(s, 12).Select(p => new SKPoint((float)p.X, (float)p.Z)).ToArray(), close: false); using var path = b.Detach(); c.DrawPath(path, ink);
            }
        }

        var mown = Cover(c => Rings(c, fairways, 0)); var turf = Cover(c => { Rings(c, fairways, 0); Rings(c, greens, 0); }); var grown = Cover(c => { Rings(c, fairways, EdgeMetres); Rings(c, greens, EdgeMetres); });
        // Ground that stays as it is: sand with its strip, and every path, road, waste area and stretch of water.
        var kept = Cover(c =>
        {
            var other = course.SurfaceSplines.Where(s => s.Surface is not (Surfaces.Fairway or Surfaces.Green or Surfaces.Rough or Surfaces.HeavyRough or Surfaces.Weathering or Surfaces.Bunker) && s.Surface is not (14 or 16 or 17)).ToList();
            var sand = course.SurfaceSplines.Where(s => s.Surface == Surfaces.Bunker).ToList();
            Rings(c, other.Where(s => s.Closed).Select(s => Geometry.SampleSpline(s, 12)), 0); Strokes(c, other, 0);
            Rings(c, sand.Where(s => s.Closed).Select(s => Geometry.SampleSpline(s, 12)), SandMetres); Strokes(c, sand, SandMetres);
            using var ink = new SKPaint { IsAntialias = true };
            foreach (var b in course.SurfaceBrushes.Where(b => b.Scale > 0 && b.Value >= 0.3 && b.Category is Surfaces.Bunker or Surfaces.Waste)) c.DrawCircle((float)b.Position.X, (float)b.Position.Z, (float)(b.Scale / 2 + (b.Category == Surfaces.Bunker ? SandMetres : 0)), ink);
            foreach (var (centre, radius) in ObjectInventory.PotBunkers(course)) c.DrawCircle((float)centre.X, (float)centre.Z, (float)(radius + SandMetres), ink);
            Rings(c, course.WaterPaths.Where(p => p.IsBody).Select(p => Geometry.SampleSpline(p.Path, 12)), 0); Strokes(c, course.WaterPaths.Where(p => !p.IsBody).Select(p => p.Path), 0);
        });

        // A slit is ground the grown fairways cover for a full edge's width all round it.
        double reach = EdgeMetres / Cell; int most = (int)Math.Ceiling(reach);
        var round = (from y in Enumerable.Range(-most, 2 * most + 1) from x in Enumerable.Range(-most, 2 * most + 1) where x * x + y * y <= reach * reach && (x != 0 || y != 0) orderby -(x * x + y * y) select y * w + x).ToArray();
        var slit = new bool[w * h];
        Parallel.For(most, h - most, y =>
        {
            for (int x = most; x < w - most; x++)
            {
                int q = y * w + x; if (grown[q] < 128 || turf[q] >= 128 || kept[q] > 0) continue;
                bool all = true; foreach (int o in round) if (grown[q + o] < 128) { all = false; break; }
                slit[q] = all;
            }
        });

        var found = new List<List<Vec2>>(); var stack = new Stack<int>(); var seen = new bool[slit.Length];
        for (int start = 0; start < slit.Length; start++)
        {
            if (!slit[start] || seen[start]) continue;
            var cells = new List<int>(); bool byFairway = false; seen[start] = true; stack.Push(start);
            while (stack.Count > 0)
            {
                int q = stack.Pop(); cells.Add(q);
                foreach (int o in new[] { 1, -1, w, -w }) { if (mown[q + o] >= 128) byFairway = true; if (slit[q + o] && !seen[q + o]) { seen[q + o] = true; stack.Push(q + o); } }
            }
            if (byFairway && cells.Count * Cell * Cell >= SmallestSquareMetres) found.AddRange(Trace(cells));
        }
        return found;

        // The cells with those of the turf they touch, so the slit's outline laps under the fairway's and leaves no seam.
        IEnumerable<List<Vec2>> Trace(List<int> cells)
        {
            var on = new HashSet<int>(cells);
            foreach (int q in cells) for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) if (turf[q + dy * w + dx] >= 128) on.Add(q + dy * w + dx);
            var strips = new List<SKPath>();
            foreach (var row in on.GroupBy(q => q / w))
            {
                var xs = row.Select(q => q % w).Order().ToList();
                for (int i = 0; i < xs.Count;) { int j = i; while (j + 1 < xs.Count && xs[j + 1] == xs[j] + 1) j++; using var b = new SKPathBuilder(); b.AddRect(new SKRect(xs[i], row.Key, xs[j] + 1, row.Key + 1)); strips.Add(b.Detach()); i = j + 1; }
            }
            using var joined = PathUnion.OfMany(strips); using var plain = joined.Simplify(); foreach (var s in strips) s.Dispose();
            foreach (var ring in SitePlanRenderer.RingsOf(plain ?? joined).ToList())
            {
                // The middles of the edges: the cells' steps become slopes.
                var smooth = ring.Select((p, i) => { var n = ring[(i + 1) % ring.Count]; return new Vec2(x0 + (p.X + n.X) / 2 * Cell, z0 + (p.Y + n.Y) / 2 * Cell); }).ToList();
                if (smooth.Count >= 3 && Geometry.Area(smooth) > 0.05) yield return Geometry.OneWayRound(smooth);
            }
        }
    }
}
