using System.Globalization;
using Pga2K25.CourseFormat;
using Pga2K25.Maps;

namespace Pga2K25.CompareSaves;

/// <summary>What changed between two saves apart from the ground: holes, surfaces, water, planting and objects, each as a line of text.</summary>
static class SaveChanges
{
    const double Yard = 0.9144, SquareYards = 1.0936133 * 1.0936133;
    /// <summary>A tee or pin nudged less than this hasn't moved.</summary>
    const double StillMetres = 0.45;
    /// <summary>Past this many pieces of one surface, one line sums them up.</summary>
    const int MostPieces = 6;

    static readonly Dictionary<int, string> Names = new()
    {
        [CourseFormat.Surfaces.Fairway] = "Fairway", [CourseFormat.Surfaces.Green] = "Green", [CourseFormat.Surfaces.Bunker] = "Bunker", [CourseFormat.Surfaces.Rough] = "Rough",
        [CourseFormat.Surfaces.HeavyRough] = "Heavy rough", [CourseFormat.Surfaces.Waste] = "Waste area", [CourseFormat.Surfaces.CartPath] = "Cart path", [CourseFormat.Surfaces.Road] = "Road",
        [CourseFormat.Surfaces.Path3] = "Path", [CourseFormat.Surfaces.Weathering] = "Weathering",
    };

    public static double DistanceTo(IReadOnlyList<Vec2> line, Vec2 p)
    {
        double best = line.Count == 1 ? Vec2.Distance(line[0], p) : double.MaxValue;
        for (int i = 1; i < line.Count; i++)
        {
            Vec2 a = line[i - 1], ab = line[i] - a, ap = p - a;
            double len2 = ab.X * ab.X + ab.Z * ab.Z, t = len2 < 1e-12 ? 0 : Math.Clamp((ap.X * ab.X + ap.Z * ab.Z) / len2, 0, 1);
            best = Math.Min(best, Vec2.Distance(a + ab * t, p));
        }
        return best;
    }

    public static IEnumerable<string> Holes(CourseModel before, CourseModel after)
    {
        foreach (int n in before.Holes.Concat(after.Holes).Select(h => h.Number).Distinct().Order())
        {
            Hole? a = before.Holes.FirstOrDefault(h => h.Number == n), b = after.Holes.FirstOrDefault(h => h.Number == n);
            if (a is null || b is null) { yield return $"Hole {n} is only in the {(a is null ? "later" : "earlier")} save"; continue; }
            var parts = new List<string>();
            if (a.Par != b.Par) parts.Add($"par {a.Par} is now {b.Par}");
            Moves(a.Tees, b.Tees, i => i == b.Tees.Count - 1 && a.Tees.Count == b.Tees.Count ? "back tee" : $"tee {i + 1}", parts);
            Moves(a.Pins, b.Pins, i => $"pin {i + 1}", parts);
            if (a.Route.Count > 1 && b.Route.Count > 1)
            {
                if (Vec2.Distance(a.GreenAnchor, b.GreenAnchor) is > StillMetres and var g) parts.Add($"green moved {Far(g)}");
                if (!a.Route.Skip(1).SkipLast(1).SequenceEqual(b.Route.Skip(1).SkipLast(1))) parts.Add("line of play changed");
            }
            if (parts.Count > 0) yield return $"Hole {n}: {string.Join(", ", parts)}";
        }
    }

    /// <summary>What happened to a hole's tees or pins. A different count is said as that: which one went can't be told.</summary>
    static void Moves(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b, Func<int, string> name, List<string> parts)
    {
        if (a.Count != b.Count) { parts.Add($"{a.Count} {name(0).Split(' ')[0]}s are now {b.Count}"); return; }
        for (int i = 0; i < a.Count; i++)
            if (Vec2.Distance(a[i], b[i]) is > StillMetres and var d) parts.Add($"{name(i)} moved {Far(d)}");
    }

    static string Far(double metres) => Math.Round(metres / Yard) is var y && y <= 1 ? "1 yd" : $"{y:0} yds";

    sealed record Piece(SurfaceSpline Spline, List<Vec2> Outline, double Area, IReadOnlyList<int> Holes);

    public static IEnumerable<string> Surfaces(CourseModel before, CourseModel after, CourseLayers now, CourseLayers old)
    {
        var (gone, added) = Different(before.SurfaceSplines, after.SurfaceSplines, Key);
        foreach (var (surface, name) in Names)
        {
            var a = gone.Where(s => s.Surface == surface).Select(s => Of(s, old)).ToList();
            var b = added.Where(s => s.Surface == surface).Select(s => Of(s, now)).ToList();
            // A piece in the same place as one that went is that piece, reshaped.
            var pairs = new List<(Piece Was, Piece Is)>();
            foreach (var piece in b.ToList())
            {
                if (a.Where(q => Touch(q, piece)).OrderBy(q => Vec2.Distance(Middle(q), Middle(piece))).FirstOrDefault() is not { } was) continue;
                pairs.Add((was, piece)); a.Remove(was); b.Remove(piece);
            }
            if (a.Count + b.Count + pairs.Count <= MostPieces)
            {
                foreach (var p in b) yield return $"{name} added on {On(p)}, {Size(p.Area)}";
                foreach (var p in a) yield return $"{name} removed on {On(p)}, {Size(p.Area)}";
                foreach (var (was, p) in pairs)
                    yield return $"{name} reshaped on {On(p)}, {(Math.Abs(p.Area - was.Area) < 1 ? "the same size" : $"{Size(Math.Abs(p.Area - was.Area))} {(p.Area > was.Area ? "larger" : "smaller")}")}";
            }
            else
            {
                var counts = new[] { (b.Count, "added"), (a.Count, "removed"), (pairs.Count, "reshaped") }.Where(c => c.Item1 > 0).Select(c => $"{c.Item1:N0} {c.Item2}");
                yield return $"{name} pieces: {string.Join(", ", counts)}, on {SaveComparison.HoleList(a.Concat(b).Concat(pairs.Select(p => p.Is)).SelectMany(p => p.Holes).Distinct().Order().ToList())}";
            }
        }
        var (rubbed, painted) = Different(before.SurfaceBrushes, after.SurfaceBrushes, b => b with { Index = 0, Bunker = null });
        if (rubbed.Count + painted.Count > 0) yield return $"Painted surface strokes: {AddedRemoved(painted.Count, rubbed.Count)}";
    }

    static Piece Of(SurfaceSpline s, CourseLayers layers)
    {
        var line = Geometry.SampleSpline(s);
        double length = line.Zip(line.Skip(1), Vec2.Distance).Sum();
        bool Reaches(HoleLayout h) => line.Any(p => DistanceTo(h.Route, p) <= SaveComparison.ReachYards * Yard) || s.Closed && line.Count > 2 && h.Route.Any(p => Geometry.Contains(line, p));
        return new Piece(s, line, s.Closed ? Math.Abs(Geometry.Area(line)) : length * s.Width, layers.Holes.Where(Reaches).Select(h => h.Hole.Number).Order().ToList());
    }

    static bool Touch(Piece a, Piece b) => a.Spline.Closed && b.Spline.Closed && a.Outline.Count > 2 && b.Outline.Count > 2
        ? Geometry.Overlaps(a.Outline, b.Outline)
        : a.Outline.Count > 0 && b.Outline.Count > 0 && a.Outline.Any(p => DistanceTo(b.Outline, p) <= Math.Max(a.Spline.Width, b.Spline.Width) / 2);

    static Vec2 Middle(Piece p) => p.Outline.Count == 0 ? default : new(p.Outline.Average(q => q.X), p.Outline.Average(q => q.Z));
    static string On(Piece p) => SaveComparison.HoleList(p.Holes);
    static string Size(double squareMetres) => $"{Math.Round(squareMetres * SquareYards):N0} sq yds";

    static string Key(SurfaceSpline s) => string.Create(CultureInfo.InvariantCulture,
        $"{s.Surface} {s.Closed} {s.Outline} {s.Width:0.00} {string.Join(' ', s.Points.Select(p => $"{p.In.X:0.00},{p.In.Z:0.00},{p.Anchor.X:0.00},{p.Anchor.Z:0.00},{p.Out.X:0.00},{p.Out.Z:0.00}"))}");

    public static IEnumerable<string> Water(CourseModel before, CourseModel after)
    {
        var (dry, wet) = Different(before.Water, after.Water, w => w with { Index = 0 });
        var (oldPaths, newPaths) = Different(before.WaterPaths, after.WaterPaths, w => $"{Key(w.Path)} {w.Level:0.00}");
        int gone = dry.Count + oldPaths.Count, added = wet.Count + newPaths.Count;
        if (gone + added > 0) yield return $"Water pieces: {AddedRemoved(added, gone)}";
    }

    public static IEnumerable<string> Objects(CourseModel before, CourseModel after)
    {
        static IEnumerable<(string Kind, string Key, int Count)> All(CourseModel c) =>
            c.PlacedObjects.Select(o => (ObjectInventory.KindOf(o.AssetPath, o.Species), $"{o.AssetPath} {o.Position.X:0.0},{o.Position.Z:0.0}", 1))
                .Concat(c.PlacedClusters.Select(o => (ObjectInventory.KindOf(o.AssetPath, o.Species), $"{o.AssetPath} {o.Centre.X:0.0},{o.Centre.Z:0.0},{o.Radius:0.0}", o.Count)))
                .Concat(c.PlacedAreas.Select(o => (ObjectInventory.KindOf(o.AssetPath, o.Species), $"{o.AssetPath} {o.FillPerSquareMetre:0.000} {string.Join(' ', o.Outline.Select(p => $"{p.X:0.0},{p.Z:0.0}"))}", 1)))
                .Concat(c.ObjectPaths.Select(o => (ObjectInventory.KindOf(o.AssetPath), o.AssetPath + " " + string.Join(' ', o.Points.Select(p => $"{p.X:0.0},{p.Z:0.0}")), 1)));
        var (gone, added) = Different(All(before).ToList(), All(after).ToList(), o => o);
        foreach (string kind in ObjectInventory.Kinds)
        {
            int Of(List<(string Kind, string Key, int Count)> list) => list.Where(o => o.Kind == kind).Sum(o => o.Count);
            if ((Of(added), Of(gone)) is var (a, g) && a + g > 0) yield return $"{kind}: {AddedRemoved(a, g)}";
        }
    }

    static string AddedRemoved(int added, int removed) =>
        added > 0 && removed > 0 ? $"{added:N0} added, {removed:N0} removed" : added > 0 ? $"{added:N0} added" : $"{removed:N0} removed";

    /// <summary>What is only in the first list and only in the second, counting repeats.</summary>
    static (List<T> Gone, List<T> Added) Different<T, TKey>(IReadOnlyList<T> before, IReadOnlyList<T> after, Func<T, TKey> key) where TKey : notnull
    {
        var left = new Dictionary<TKey, List<T>>();
        foreach (var x in before) { var k = key(x); if (!left.TryGetValue(k, out var l)) left[k] = l = []; l.Add(x); }
        var added = new List<T>();
        foreach (var x in after)
            if (left.TryGetValue(key(x), out var l) && l.Count > 0) l.RemoveAt(l.Count - 1); else added.Add(x);
        return (left.Values.SelectMany(l => l).ToList(), added);
    }
}
